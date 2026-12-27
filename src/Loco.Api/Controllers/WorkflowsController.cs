using Loco.Api.Middleware;
using Loco.Core.Interfaces;
using Loco.Core.Models;
using Loco.Core.Workflows;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;

namespace Loco.Api.Controllers;

/// <summary>
/// Workflow Management API
/// </summary>
[ApiController]
[Route("api/v1/[controller]")]
[Authorize]
[Produces("application/json")]
public class WorkflowsController : ControllerBase
{
    private static readonly ConcurrentDictionary<string, WorkflowDto> Workflows = new();
    private static readonly ConcurrentDictionary<string, ExecutionStatusDto> Executions = new();

    private readonly IAutomationEngine _engine;
    private readonly IRuleStore _ruleStore;
    private readonly ILogger<WorkflowsController> _logger;

    // Converts stored workflow DTOs into executable flows through the same
    // loader the CLI uses for workflow files, so both surfaces share one
    // validation/conversion path.
    private readonly WorkflowLoader _workflowLoader = new();

    public WorkflowsController(
        IAutomationEngine engine,
        IRuleStore ruleStore,
        ILogger<WorkflowsController> logger)
    {
        _engine = engine;
        _ruleStore = ruleStore;
        _logger = logger;
    }

    /// <summary>
    /// Get all workflows
    /// </summary>
    /// <param name="skip">Number of records to skip (pagination)</param>
    /// <param name="take">Number of records to take (max 100)</param>
    /// <returns>List of workflows</returns>
    [HttpGet]
    [Authorize(Policy = "CanViewWorkflows")]
    [ProducesResponseType(typeof(PaginatedResponse<WorkflowDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [EnableRateLimiting("moderate")]
    public async Task<ActionResult<PaginatedResponse<WorkflowDto>>> GetWorkflows(
        [FromQuery] int skip = 0,
        [FromQuery] int take = 20)
    {
        _logger.LogInformation("Getting workflows: skip={Skip}, take={Take}", skip, take);

        // Pagination parameters are clamped, not rejected: a negative skip
        // counts as 0 and take is capped at the page-size limit of 100.
        skip = Math.Max(0, skip);
        take = Math.Clamp(take, 1, 100);

        try
        {
            var workflows = Workflows.Values
                .OrderBy(workflow => workflow.CreatedAt)
                .ThenBy(workflow => workflow.Id, StringComparer.Ordinal)
                .ToList();
            var items = workflows.Skip(skip).Take(take).ToList();

            return Ok(new PaginatedResponse<WorkflowDto>
            {
                Items = items,
                Total = workflows.Count,
                Skip = skip,
                Take = take,
                HasMore = (long)skip + items.Count < workflows.Count
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving workflows");
            throw;
        }
    }

    /// <summary>
    /// Get a specific workflow by ID
    /// </summary>
    /// <param name="id">Workflow identifier</param>
    /// <returns>Workflow details</returns>
    [HttpGet("{id}")]
    [Authorize(Policy = "CanViewWorkflows")]
    [ProducesResponseType(typeof(WorkflowDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [EnableRateLimiting("moderate")]
    public async Task<ActionResult<WorkflowDto>> GetWorkflow(string id)
    {
        _logger.LogInformation("Getting workflow: {WorkflowId}", id);

        if (string.IsNullOrWhiteSpace(id))
            return BadRequest(new { message = "Workflow ID is required" });

        try
        {
            if (Workflows.TryGetValue(id, out var workflow))
                return Ok(workflow);

            return NotFound(new { code = "NOT_FOUND", message = $"Workflow '{id}' not found" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving workflow {WorkflowId}", id);
            throw;
        }
    }

    /// <summary>
    /// Create a new workflow
    /// </summary>
    /// <param name="request">Workflow creation request</param>
    /// <returns>Created workflow with ID</returns>
    [HttpPost]
    [Authorize(Policy = "CanManageWorkflows")]
    [ProducesResponseType(typeof(WorkflowDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [EnableRateLimiting("moderate")]
    public async Task<ActionResult<WorkflowDto>> CreateWorkflow(
        [FromBody] CreateWorkflowRequest request,
        [FromHeader(Name = "X-Idempotency-Key")] string? idempotencyKey = null)
    {
        _logger.LogInformation("Creating workflow: {WorkflowName}", request.Name);

        // Validation. The error body is the public ApiErrorResponse type (the
        // same shape GlobalExceptionHandlingMiddleware returns): an anonymous
        // type here would be internal to this assembly and its members could
        // not be inspected by API clients binding dynamically or by tests.
        if (string.IsNullOrWhiteSpace(request.Name))
            return BadRequest(new ApiErrorResponse
            {
                Code = "VALIDATION_FAILED",
                Message = "Validation failed",
                Errors = new Dictionary<string, string[]>
                {
                    ["Name"] = new[] { "Workflow name is required" }
                },
                TraceId = HttpContext?.TraceIdentifier ?? string.Empty
            });

        var stepErrors = ValidateRetryConfiguration(request.Steps);
        if (stepErrors.Count > 0)
            return BadRequest(new ApiErrorResponse
            {
                Code = "VALIDATION_FAILED",
                Message = "Validation failed",
                Errors = stepErrors,
                TraceId = HttpContext?.TraceIdentifier ?? string.Empty
            });

        try
        {
            var workflow = new WorkflowDto
            {
                Id = Guid.NewGuid().ToString(),
                Name = request.Name,
                Description = request.Description,
                Steps = MapSteps(request.Steps),
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };
            Workflows[workflow.Id] = workflow;
            SyncFlowRegistration(workflow);

            _logger.LogInformation("Workflow created: {WorkflowId}", workflow.Id);

            return CreatedAtAction(nameof(GetWorkflow), new { id = workflow.Id }, workflow);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error creating workflow");
            throw;
        }
    }

    /// <summary>
    /// Update an existing workflow
    /// </summary>
    /// <param name="id">Workflow identifier</param>
    /// <param name="request">Update request</param>
    /// <returns>Updated workflow</returns>
    [HttpPut("{id}")]
    [Authorize(Policy = "CanManageWorkflows")]
    [ProducesResponseType(typeof(WorkflowDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [EnableRateLimiting("moderate")]
    public async Task<ActionResult<WorkflowDto>> UpdateWorkflow(
        string id,
        [FromBody] UpdateWorkflowRequest request)
    {
        _logger.LogInformation("Updating workflow: {WorkflowId}", id);

        if (string.IsNullOrWhiteSpace(id))
            return BadRequest(new { message = "Workflow ID is required" });

        // Steps are only replaced when supplied; validate the replacement
        // the same way CreateWorkflow validates new steps.
        if (request.Steps != null)
        {
            var stepErrors = ValidateRetryConfiguration(request.Steps);
            if (stepErrors.Count > 0)
                return BadRequest(new ApiErrorResponse
                {
                    Code = "VALIDATION_FAILED",
                    Message = "Validation failed",
                    Errors = stepErrors,
                    TraceId = HttpContext?.TraceIdentifier ?? string.Empty
                });
        }

        try
        {
            while (Workflows.TryGetValue(id, out var existingWorkflow))
            {
                var updatedWorkflow = new WorkflowDto
                {
                    Id = existingWorkflow.Id,
                    Name = request.Name ?? existingWorkflow.Name,
                    Description = request.Description ?? existingWorkflow.Description,
                    Steps = request.Steps != null ? MapSteps(request.Steps) : existingWorkflow.Steps,
                    CreatedAt = existingWorkflow.CreatedAt,
                    UpdatedAt = DateTime.UtcNow
                };

                if (Workflows.TryUpdate(id, updatedWorkflow, existingWorkflow))
                {
                    SyncFlowRegistration(updatedWorkflow);
                    return Ok(updatedWorkflow);
                }
            }

            return NotFound(new { code = "NOT_FOUND", message = $"Workflow '{id}' not found" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating workflow {WorkflowId}", id);
            throw;
        }
    }

    /// <summary>
    /// Delete a workflow
    /// </summary>
    /// <param name="id">Workflow identifier</param>
    /// <returns>No content on success</returns>
    [HttpDelete("{id}")]
    [Authorize(Policy = "CanManageWorkflows")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [EnableRateLimiting("moderate")]
    public async Task<IActionResult> DeleteWorkflow(string id)
    {
        _logger.LogInformation("Deleting workflow: {WorkflowId}", id);

        if (string.IsNullOrWhiteSpace(id))
            return BadRequest(new { message = "Workflow ID is required" });

        try
        {
            if (Workflows.TryRemove(id, out _))
            {
                // The engine registration must go with the stored workflow:
                // without this a deleted workflow stayed executable.
                _engine.RemoveFlow(id);
                return NoContent();
            }

            return NotFound(new { code = "NOT_FOUND", message = $"Workflow '{id}' not found" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error deleting workflow {WorkflowId}", id);
            throw;
        }
    }

    /// <summary>
    /// Execute a workflow
    /// </summary>
    /// <param name="id">Workflow identifier</param>
    /// <param name="request">Execution request with parameters</param>
    /// <returns>Execution result</returns>
    [HttpPost("{id}/execute")]
    [Authorize(Policy = "CanExecuteWorkflows")]
    [ProducesResponseType(typeof(ExecutionResultDto), StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [EnableRateLimiting("moderate")]
    public async Task<ActionResult<ExecutionResultDto>> ExecuteWorkflow(
        string id,
        [FromBody] ExecuteWorkflowRequest request)
    {
        _logger.LogInformation("Executing workflow: {WorkflowId}", id);

        if (string.IsNullOrWhiteSpace(id))
            return BadRequest(new { message = "Workflow ID is required" });

        try
        {
            var executionId = Guid.NewGuid().ToString();
            var startedAt = DateTime.UtcNow;

            // The request fields are execution inputs, not decoration: the
            // parameters are forwarded to the engine (which seeds the action
            // context variables with them) and AsyncExecution selects between
            // background execution and waiting for the final result. Both
            // used to be accepted and silently ignored. A missing body keeps
            // the DTO defaults (no parameters, async execution).
            var parameters = ToEngineParameters(request?.Parameters);
            var asyncExecution = request?.AsyncExecution ?? true;

            // The stored definition is the source of truth for what runs:
            // refresh the engine registration from it before executing, in
            // this request thread (the background branch below must not be
            // the one to register). A workflow this API does not store is
            // left to the engine as before (it may have been registered by
            // another surface).
            if (Workflows.TryGetValue(id, out var storedWorkflow))
                SyncFlowRegistration(storedWorkflow);

            var executionStatus = new ExecutionStatusDto
            {
                ExecutionId = executionId,
                WorkflowId = id,
                Status = "Running",
                StartedAt = startedAt,
                CompletedAt = null,
                Progress = 0
            };
            Executions[executionId] = executionStatus;

            if (asyncExecution)
            {
                // Background execution: return immediately and let callers
                // poll GetExecutionStatus. The run is deliberately not tied
                // to RequestAborted, which fires when this response returns.
                _ = Task.Run(() => RunExecutionInBackgroundAsync(id, executionId, parameters));

                var accepted = new ExecutionResultDto
                {
                    ExecutionId = executionId,
                    WorkflowId = id,
                    Status = "Running",
                    StartedAt = startedAt,
                    CompletedAt = null,
                    Progress = 0
                };

                return Accepted($"/api/v1/workflows/{id}/executions/{executionId}", accepted);
            }

            bool succeeded;
            try
            {
                succeeded = await _engine.ExecuteFlowAsync(id, parameters, HttpContext?.RequestAborted ?? CancellationToken.None);
            }
            catch
            {
                executionStatus.Status = "Failed";
                executionStatus.CompletedAt = DateTime.UtcNow;
                executionStatus.Progress = 100;
                Executions[executionId] = executionStatus;
                throw;
            }

            var completedAt = DateTime.UtcNow;
            var status = succeeded ? "Completed" : "Failed";

            executionStatus.Status = status;
            executionStatus.CompletedAt = completedAt;
            executionStatus.Progress = 100;
            Executions[executionId] = executionStatus;

            var result = new ExecutionResultDto
            {
                ExecutionId = executionId,
                WorkflowId = id,
                Status = status,
                StartedAt = startedAt,
                CompletedAt = completedAt,
                Progress = 100
            };

            _logger.LogInformation("Workflow execution finished: {ExecutionId} with status {Status}", executionId, status);

            return Accepted($"/api/v1/workflows/{id}/executions/{executionId}", result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error executing workflow {WorkflowId}", id);
            throw;
        }
    }

    private static IReadOnlyDictionary<string, object?> ToEngineParameters(Dictionary<string, object>? parameters)
    {
        // Null parameters are normalized to an empty set: the engine always
        // receives the parameters the caller supplied, never a silent drop.
        if (parameters is null || parameters.Count == 0)
            return new Dictionary<string, object?>();

        return parameters.ToDictionary(pair => pair.Key, pair => (object?)pair.Value);
    }

    /// <summary>
    /// Keeps the engine's flow registry in sync with the stored workflow.
    /// Called on create, on update and again before execution, so the
    /// definition that runs is always the one this API currently stores.
    /// Previously nothing ever registered API workflows with the engine,
    /// so every execution of an API-created workflow failed with
    /// "Flow not found". A definition that no longer converts (validation
    /// errors in the loader) unregisters any earlier registration instead
    /// of silently running a stale definition; the execution then fails
    /// honestly as not found.
    /// </summary>
    private void SyncFlowRegistration(WorkflowDto workflow)
    {
        var flow = _workflowLoader.LoadFromDefinition(ToWorkflowDefinition(workflow));
        if (flow is not null)
        {
            _engine.AddFlow(flow);
            return;
        }

        _engine.RemoveFlow(workflow.Id);
        _logger.LogWarning(
            "Workflow {WorkflowId} could not be converted to an executable flow; any previous registration was removed",
            workflow.Id);
    }

    private static WorkflowDefinition ToWorkflowDefinition(WorkflowDto workflow)
    {
        return new WorkflowDefinition
        {
            Id = workflow.Id,
            Name = workflow.Name,
            Description = workflow.Description,
            Steps = workflow.Steps?
                .OrderBy(step => step.Order)
                .Select(step => new WorkflowStep
                {
                    Id = step.Id,
                    Name = step.ActionName,
                    Type = step.Type,
                    Message = ConfigurationString(step, "message"),
                    Duration = ConfigurationString(step, "duration"),
                    Command = ConfigurationString(step, "command"),
                    Url = ConfigurationString(step, "url"),
                    Method = ConfigurationString(step, "method"),
                    Path = ConfigurationString(step, "path"),
                    Source = ConfigurationString(step, "source"),
                    Destination = ConfigurationString(step, "destination"),
                    SaveOutput = ConfigurationString(step, "saveOutput"),
                    // Retry/timeout are part of the step definition the
                    // loader consumes (WorkflowStep.RetryCount etc.); without
                    // this mapping the values an API caller sets in the step
                    // configuration were silently dropped and the step ran
                    // with no retry and no timeout, unlike the same step in
                    // a workflow file.
                    RetryCount = ConfigurationInt32(step, "retryCount"),
                    RetryDelay = ConfigurationString(step, "retryDelay"),
                    TimeoutSeconds = ConfigurationInt32(step, "timeoutSeconds")
                })
                .ToList()
        };
    }

    private static string? ConfigurationString(WorkflowStepDto step, string key)
    {
        return ConfigurationString(step.Configuration, key);
    }

    private static string? ConfigurationString(Dictionary<string, object>? configuration, string key)
    {
        // Step configuration values arrive as JSON values at runtime, so a
        // string field may be a string, a JsonElement, or another primitive
        // supplied directly by a test/SDK caller.
        if (configuration is null)
            return null;

        foreach (var pair in configuration)
        {
            if (!string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase))
                continue;

            return pair.Value switch
            {
                null => null,
                string text => text,
                JsonElement element when element.ValueKind == JsonValueKind.String => element.GetString(),
                JsonElement element => element.GetRawText(),
                _ => Convert.ToString(pair.Value, CultureInfo.InvariantCulture)
            };
        }

        return null;
    }

    private enum ConfigurationInt32State
    {
        Absent,
        Parsed,
        Invalid
    }

    /// <summary>
    /// Reads an integer step-configuration value in every shape it can
    /// arrive in (CLR primitives from direct callers, strings, and
    /// JsonElement values from JSON binding). A key that is missing or has
    /// a null value is Absent; a present value that is not an integer is
    /// Invalid, so callers can distinguish "not configured" from
    /// "configured wrong" instead of silently dropping both.
    /// </summary>
    private static ConfigurationInt32State GetConfigurationInt32(
        Dictionary<string, object>? configuration, string key, out int value)
    {
        value = 0;
        if (configuration is null)
            return ConfigurationInt32State.Absent;

        foreach (var pair in configuration)
        {
            if (!string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase))
                continue;

            return pair.Value switch
            {
                null => ConfigurationInt32State.Absent,
                int number => Parsed(number, out value),
                long number when number is >= int.MinValue and <= int.MaxValue
                    => Parsed((int)number, out value),
                double number when number == Math.Truncate(number) && number is >= int.MinValue and <= int.MaxValue
                    => Parsed((int)number, out value),
                string text => int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value)
                    ? ConfigurationInt32State.Parsed
                    : ConfigurationInt32State.Invalid,
                JsonElement element when element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out var jsonNumber)
                    => Parsed(jsonNumber, out value),
                JsonElement element when element.ValueKind == JsonValueKind.String
                    => int.TryParse(element.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value)
                        ? ConfigurationInt32State.Parsed
                        : ConfigurationInt32State.Invalid,
                _ => ConfigurationInt32State.Invalid
            };
        }

        return ConfigurationInt32State.Absent;

        static ConfigurationInt32State Parsed(int parsed, out int value)
        {
            value = parsed;
            return ConfigurationInt32State.Parsed;
        }
    }

    private static int? ConfigurationInt32(WorkflowStepDto step, string key)
    {
        // Unparsable values map to null here; they cannot reach this point
        // from the API write path because CreateWorkflow/UpdateWorkflow
        // reject them at the entry point (ValidateRetryConfiguration).
        return GetConfigurationInt32(step.Configuration, key, out var value) == ConfigurationInt32State.Parsed
            ? value
            : null;
    }

    /// <summary>
    /// Entry-point validation for the retry/timeout step configuration,
    /// mirroring the error-level rules MainWorkflowValidator applies to
    /// workflow files (retry count cannot be negative, timeout must be
    /// positive, retry delay must be a time span). The live request DTOs
    /// carry no data-annotation attributes for the framework to apply —
    /// the only annotated DTOs sit in files excluded from compilation —
    /// so, like the workflow-name check above, validation is done by hand
    /// at the controller entry. Without it, an invalid value would only
    /// surface at registration time (loader validation), after the write
    /// already returned success, and the workflow would lose its engine
    /// registration with the reason visible only in a log line.
    /// </summary>
    private static Dictionary<string, string[]> ValidateRetryConfiguration(List<WorkflowStepRequest>? steps)
    {
        var errors = new Dictionary<string, List<string>>();

        if (steps != null)
        {
            for (var i = 0; i < steps.Count; i++)
            {
                var configuration = steps[i].Configuration;

                switch (GetConfigurationInt32(configuration, "retryCount", out var retryCount))
                {
                    case ConfigurationInt32State.Invalid:
                        AddError(errors, $"Steps[{i}].retryCount", "RetryCount must be an integer");
                        break;
                    case ConfigurationInt32State.Parsed when retryCount < 0:
                        AddError(errors, $"Steps[{i}].retryCount", "RetryCount cannot be negative");
                        break;
                }

                switch (GetConfigurationInt32(configuration, "timeoutSeconds", out var timeoutSeconds))
                {
                    case ConfigurationInt32State.Invalid:
                        AddError(errors, $"Steps[{i}].timeoutSeconds", "TimeoutSeconds must be an integer");
                        break;
                    case ConfigurationInt32State.Parsed when timeoutSeconds <= 0:
                        AddError(errors, $"Steps[{i}].timeoutSeconds", "TimeoutSeconds must be positive");
                        break;
                }

                var retryDelay = ConfigurationString(configuration, "retryDelay");
                if (!string.IsNullOrWhiteSpace(retryDelay) && !TimeSpan.TryParse(retryDelay, CultureInfo.InvariantCulture, out _))
                    AddError(errors, $"Steps[{i}].retryDelay", $"Invalid RetryDelay format: {retryDelay}");
            }
        }

        return errors.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray());

        static void AddError(Dictionary<string, List<string>> errors, string key, string message)
        {
            if (!errors.TryGetValue(key, out var list))
                errors[key] = list = new List<string>();
            list.Add(message);
        }
    }

    private async Task RunExecutionInBackgroundAsync(
        string workflowId,
        string executionId,
        IReadOnlyDictionary<string, object?> parameters)
    {
        string status;
        try
        {
            var succeeded = await _engine.ExecuteFlowAsync(workflowId, parameters, CancellationToken.None);
            status = succeeded ? "Completed" : "Failed";
        }
        catch (Exception ex)
        {
            // A background execution has no caller left to throw to; the
            // failure is recorded on the execution status instead.
            _logger.LogError(ex, "Background workflow execution failed: {ExecutionId}", executionId);
            status = "Failed";
        }

        if (Executions.TryGetValue(executionId, out var executionStatus))
        {
            executionStatus.Status = status;
            executionStatus.CompletedAt = DateTime.UtcNow;
            executionStatus.Progress = 100;
            Executions[executionId] = executionStatus;
        }

        _logger.LogInformation("Workflow execution finished: {ExecutionId} with status {Status}", executionId, status);
    }

    /// <summary>
    /// Get workflow execution status
    /// </summary>
    /// <param name="id">Workflow identifier</param>
    /// <param name="executionId">Execution identifier</param>
    /// <returns>Execution status</returns>
    [HttpGet("{id}/executions/{executionId}")]
    [Authorize(Policy = "CanViewWorkflows")]
    [ProducesResponseType(typeof(ExecutionStatusDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [EnableRateLimiting("moderate")]
    public async Task<ActionResult<ExecutionStatusDto>> GetExecutionStatus(
        string id,
        string executionId)
    {
        _logger.LogInformation("Getting execution status: {WorkflowId}/{ExecutionId}", id, executionId);

        try
        {
            if (Executions.TryGetValue(executionId, out var execution) && execution.WorkflowId == id)
                return Ok(execution);

            return NotFound(new { code = "NOT_FOUND", message = $"Execution '{executionId}' not found" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving execution status");
            throw;
        }
    }

    private static List<WorkflowStepDto>? MapSteps(List<WorkflowStepRequest>? steps)
    {
        return steps?.Select(step => new WorkflowStepDto
        {
            Id = Guid.NewGuid().ToString(),
            Order = step.Order,
            Type = step.Type,
            ActionName = step.ActionName,
            Configuration = step.Configuration
        }).ToList();
    }
}

// Request/Response DTOs
public class CreateWorkflowRequest
{
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public List<WorkflowStepRequest>? Steps { get; set; }
}

public class UpdateWorkflowRequest
{
    public string? Name { get; set; }
    public string? Description { get; set; }
    public List<WorkflowStepRequest>? Steps { get; set; }
}

public class ExecuteWorkflowRequest
{
    public Dictionary<string, object>? Parameters { get; set; }
    public bool AsyncExecution { get; set; } = true;
}

public class WorkflowStepRequest
{
    public int Order { get; set; }
    public string Type { get; set; } = "";
    public string ActionName { get; set; } = "";
    public Dictionary<string, object>? Configuration { get; set; }
}

public class WorkflowDto
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public List<WorkflowStepDto>? Steps { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public class WorkflowStepDto
{
    public string Id { get; set; } = "";
    public int Order { get; set; }
    public string Type { get; set; } = "";
    public string ActionName { get; set; } = "";
    public Dictionary<string, object>? Configuration { get; set; }
}

public class ExecutionResultDto
{
    public string ExecutionId { get; set; } = "";
    public string WorkflowId { get; set; } = "";
    public string Status { get; set; } = "";
    public DateTime StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public int Progress { get; set; }
    public object? Result { get; set; }
}

public class ExecutionStatusDto
{
    public string ExecutionId { get; set; } = "";
    public string WorkflowId { get; set; } = "";
    public string Status { get; set; } = "";
    public DateTime StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public int Progress { get; set; }
    public List<StepExecutionDto>? StepExecutions { get; set; }
}

public class StepExecutionDto
{
    public string StepId { get; set; } = "";
    public string Status { get; set; } = "";
    public DateTime? StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public object? Result { get; set; }
}

public class PaginatedResponse<T>
{
    public List<T> Items { get; set; } = new();
    public int Total { get; set; }
    public int Skip { get; set; }
    public int Take { get; set; }
    public bool HasMore { get; set; }
}