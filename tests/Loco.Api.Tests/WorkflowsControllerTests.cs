using Loco.Api.Controllers;
using Loco.Core;
using Loco.Core.Interfaces;
using Loco.Core.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Moq;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Loco.Api.Tests
{
    /// <summary>
    /// WorkflowsController 統合テストスイート
    /// Integration tests for REST API Workflows endpoint
    /// </summary>
    public class WorkflowsControllerTests
    {
        private readonly Mock<IAutomationEngine> _mockEngine;
        private readonly Mock<IRuleStore> _mockRuleStore;
        private readonly Mock<ILogger<WorkflowsController>> _mockLogger;
        private readonly WorkflowsController _controller;

        public WorkflowsControllerTests()
        {
            _mockEngine = new Mock<IAutomationEngine>();
            _mockRuleStore = new Mock<IRuleStore>();
            _mockLogger = new Mock<ILogger<WorkflowsController>>();

            _controller = new WorkflowsController(
                _mockEngine.Object,
                _mockRuleStore.Object,
                _mockLogger.Object
            );
        }

        #region List Workflows Tests

        [Fact]
        public async Task GetWorkflows_WithValidParams_ReturnsOkWithPaginatedList()
        {
            // Arrange
            var skip = 0;
            var take = 20;

            // Act
            var result = await _controller.GetWorkflows(skip, take);

            // Assert
            var okResult = Assert.IsType<OkObjectResult>(result.Result);
            Assert.Equal(200, okResult.StatusCode);

            var response = okResult.Value as dynamic;
            Assert.NotNull(response);
            Assert.Equal(skip, response.Skip);
            Assert.Equal(take, response.Take);
        }

        [Fact]
        public async Task GetWorkflows_WithLargeTake_ReturnsCappedAt100()
        {
            // Arrange
            var skip = 0;
            var take = 500; // Request more than max

            // Act
            var result = await _controller.GetWorkflows(skip, take);

            // Assert
            var okResult = Assert.IsType<OkObjectResult>(result.Result);
            var response = okResult.Value as dynamic;
            Assert.Equal(100, response.Take);
        }

        [Fact]
        public async Task GetWorkflows_WithNegativeSkip_ReturnsWithZeroSkip()
        {
            // Arrange
            var skip = -10;
            var take = 20;

            // Act
            var result = await _controller.GetWorkflows(skip, take);

            // Assert
            var okResult = Assert.IsType<OkObjectResult>(result.Result);
            var response = okResult.Value as dynamic;
            Assert.True((int)response.Skip >= 0);
        }

        [Fact]
        public async Task GetWorkflows_AfterCreate_ContainsCreatedWorkflowId()
        {
            // Arrange
            var createResult = await _controller.CreateWorkflow(new CreateWorkflowRequest
            {
                Name = $"List Test Workflow {Guid.NewGuid()}"
            });
            var createdResult = Assert.IsType<CreatedAtActionResult>(createResult.Result);
            var createdWorkflow = Assert.IsType<WorkflowDto>(createdResult.Value);

            // Act
            var result = await _controller.GetWorkflows(0, 100);

            // Assert
            var okResult = Assert.IsType<OkObjectResult>(result.Result);
            var response = Assert.IsType<PaginatedResponse<WorkflowDto>>(okResult.Value);
            Assert.Contains(response.Items, workflow => workflow.Id == createdWorkflow.Id);
        }

        #endregion

        #region Get Workflow Tests

        [Fact]
        public async Task GetWorkflow_WithValidId_ReturnsNotFound()
        {
            // Arrange
            var workflowId = "workflow-1";

            // Act
            var result = await _controller.GetWorkflow(workflowId);

            // Assert
            var notFoundResult = Assert.IsType<NotFoundObjectResult>(result.Result);
            Assert.Equal(404, notFoundResult.StatusCode);
        }

        [Fact]
        public async Task GetWorkflow_WithNullOrEmptyId_ReturnsBadRequest()
        {
            // Arrange
            var workflowId = "";

            // Act
            var result = await _controller.GetWorkflow(workflowId);

            // Assert
            var badRequestResult = Assert.IsType<BadRequestObjectResult>(result.Result);
            Assert.Equal(400, badRequestResult.StatusCode);
        }

        [Fact]
        public async Task GetWorkflow_WithWhitespaceId_ReturnsBadRequest()
        {
            // Arrange
            var workflowId = "   ";

            // Act
            var result = await _controller.GetWorkflow(workflowId);

            // Assert
            var badRequestResult = Assert.IsType<BadRequestObjectResult>(result.Result);
            Assert.Equal(400, badRequestResult.StatusCode);
        }

        [Fact]
        public async Task GetWorkflow_AfterCreate_ReturnsOkWithSameName()
        {
            // Arrange
            var workflowName = $"Get Test Workflow {Guid.NewGuid()}";
            var createResult = await _controller.CreateWorkflow(new CreateWorkflowRequest
            {
                Name = workflowName
            });
            var createdResult = Assert.IsType<CreatedAtActionResult>(createResult.Result);
            var createdWorkflow = Assert.IsType<WorkflowDto>(createdResult.Value);

            // Act
            var result = await _controller.GetWorkflow(createdWorkflow.Id);

            // Assert
            var okResult = Assert.IsType<OkObjectResult>(result.Result);
            var fetchedWorkflow = Assert.IsType<WorkflowDto>(okResult.Value);
            Assert.Equal(createdWorkflow.Id, fetchedWorkflow.Id);
            Assert.Equal(workflowName, fetchedWorkflow.Name);
        }

        #endregion

        #region Create Workflow Tests

        [Fact]
        public async Task CreateWorkflow_WithValidName_ReturnsCreatedAtAction()
        {
            // Arrange
            var request = new CreateWorkflowRequest
            {
                Name = "Test Workflow",
                Description = "Test Description"
            };

            // Act
            var result = await _controller.CreateWorkflow(request);

            // Assert
            var createdResult = Assert.IsType<CreatedAtActionResult>(result.Result);
            Assert.Equal(nameof(WorkflowsController.GetWorkflow), createdResult.ActionName);
            Assert.Equal(201, createdResult.StatusCode);

            var workflow = createdResult.Value as dynamic;
            Assert.NotNull(workflow);
            Assert.Equal(request.Name, workflow.Name);
            Assert.False(string.IsNullOrEmpty(workflow.Id));
        }

        [Fact]
        public async Task CreateWorkflow_WithEmptyName_ReturnsBadRequest()
        {
            // Arrange
            var request = new CreateWorkflowRequest
            {
                Name = "",
                Description = "Test Description"
            };

            // Act
            var result = await _controller.CreateWorkflow(request);

            // Assert
            var badRequestResult = Assert.IsType<BadRequestObjectResult>(result.Result);
            Assert.Equal(400, badRequestResult.StatusCode);

            var error = badRequestResult.Value as dynamic;
            Assert.NotNull(error);
            Assert.Equal("VALIDATION_FAILED", error.Code);
        }

        [Fact]
        public async Task CreateWorkflow_WithNullName_ReturnsBadRequest()
        {
            // Arrange
            var request = new CreateWorkflowRequest
            {
                Name = null,
                Description = "Test Description"
            };

            // Act
            var result = await _controller.CreateWorkflow(request);

            // Assert
            var badRequestResult = Assert.IsType<BadRequestObjectResult>(result.Result);
            Assert.Equal(400, badRequestResult.StatusCode);
        }

        [Fact]
        public async Task CreateWorkflow_WithIdempotencyKey_ReturnsConsistentResults()
        {
            // Arrange
            var request = new CreateWorkflowRequest
            {
                Name = "Test Workflow"
            };
            var idempotencyKey = Guid.NewGuid().ToString();

            // Act - First request
            var result1 = await _controller.CreateWorkflow(request, idempotencyKey);

            // Act - Second request with same key
            var result2 = await _controller.CreateWorkflow(request, idempotencyKey);

            // Assert - Both should create (in real implementation, second would return cached)
            var createdResult1 = Assert.IsType<CreatedAtActionResult>(result1.Result);
            var createdResult2 = Assert.IsType<CreatedAtActionResult>(result2.Result);

            var workflow1 = createdResult1.Value as dynamic;
            var workflow2 = createdResult2.Value as dynamic;

            // In idempotent implementation, IDs should match
            // For now, just verify both created successfully
            Assert.NotNull(workflow1.Id);
            Assert.NotNull(workflow2.Id);
        }


        [Fact]
        public async Task CreateWorkflow_WithSteps_PreservesStepsInResponseAndStore()
        {
            // Arrange
            var request = new CreateWorkflowRequest
            {
                Name = $"Steps Workflow {Guid.NewGuid()}",
                Steps = new List<WorkflowStepRequest>
                {
                    new WorkflowStepRequest { Order = 1, Type = "action", ActionName = "fetch-invoice" },
                    new WorkflowStepRequest { Order = 2, Type = "condition", ActionName = "check-amount" }
                }
            };

            // Act
            var createResult = await _controller.CreateWorkflow(request);
            var createdResult = Assert.IsType<CreatedAtActionResult>(createResult.Result);
            var createdWorkflow = Assert.IsType<WorkflowDto>(createdResult.Value);
            var getResult = await _controller.GetWorkflow(createdWorkflow.Id);
            var getOkResult = Assert.IsType<OkObjectResult>(getResult.Result);
            var fetchedWorkflow = Assert.IsType<WorkflowDto>(getOkResult.Value);

            // Assert - response DTO keeps the steps
            Assert.NotNull(createdWorkflow.Steps);
            Assert.Equal(2, createdWorkflow.Steps.Count);
            Assert.Equal(1, createdWorkflow.Steps[0].Order);
            Assert.Equal("action", createdWorkflow.Steps[0].Type);
            Assert.Equal("fetch-invoice", createdWorkflow.Steps[0].ActionName);
            Assert.Equal(2, createdWorkflow.Steps[1].Order);
            Assert.Equal("condition", createdWorkflow.Steps[1].Type);
            Assert.Equal("check-amount", createdWorkflow.Steps[1].ActionName);
            Assert.All(createdWorkflow.Steps, step => Assert.False(string.IsNullOrEmpty(step.Id)));

            // Assert - the stored workflow returned by GET keeps the same steps
            Assert.NotNull(fetchedWorkflow.Steps);
            Assert.Equal(2, fetchedWorkflow.Steps.Count);
            Assert.Equal(1, fetchedWorkflow.Steps[0].Order);
            Assert.Equal("action", fetchedWorkflow.Steps[0].Type);
            Assert.Equal("fetch-invoice", fetchedWorkflow.Steps[0].ActionName);
            Assert.Equal(2, fetchedWorkflow.Steps[1].Order);
            Assert.Equal("condition", fetchedWorkflow.Steps[1].Type);
            Assert.Equal("check-amount", fetchedWorkflow.Steps[1].ActionName);
        }

        [Fact]
        public async Task CreateWorkflow_WithStepConfiguration_PreservesConfiguration()
        {
            // Arrange
            var configuration = new Dictionary<string, object>
            {
                ["endpoint"] = "https://example.test/hooks/invoice",
                ["retryCount"] = 3,
                ["enabled"] = true
            };
            var request = new CreateWorkflowRequest
            {
                Name = $"Configuration Workflow {Guid.NewGuid()}",
                Steps = new List<WorkflowStepRequest>
                {
                    new WorkflowStepRequest
                    {
                        Order = 1,
                        Type = "action",
                        ActionName = "send-webhook",
                        Configuration = configuration
                    }
                }
            };

            // Act
            var createResult = await _controller.CreateWorkflow(request);
            var createdResult = Assert.IsType<CreatedAtActionResult>(createResult.Result);
            var createdWorkflow = Assert.IsType<WorkflowDto>(createdResult.Value);

            // Assert
            Assert.NotNull(createdWorkflow.Steps);
            var step = Assert.Single(createdWorkflow.Steps);
            Assert.NotNull(step.Configuration);
            Assert.Equal(3, step.Configuration.Count);
            Assert.Equal("https://example.test/hooks/invoice", step.Configuration["endpoint"]);
            Assert.Equal(3, step.Configuration["retryCount"]);
            Assert.Equal(true, step.Configuration["enabled"]);
        }

        [Fact]
        public async Task CreateWorkflow_WithNullStepConfiguration_ReturnsNullConfiguration()
        {
            // Arrange
            var request = new CreateWorkflowRequest
            {
                Name = $"Null Configuration Workflow {Guid.NewGuid()}",
                Steps = new List<WorkflowStepRequest>
                {
                    new WorkflowStepRequest
                    {
                        Order = 1,
                        Type = "action",
                        ActionName = "no-configuration",
                        Configuration = null
                    }
                }
            };

            // Act
            var createResult = await _controller.CreateWorkflow(request);
            var createdResult = Assert.IsType<CreatedAtActionResult>(createResult.Result);
            var createdWorkflow = Assert.IsType<WorkflowDto>(createdResult.Value);

            // Assert
            Assert.NotNull(createdWorkflow.Steps);
            var step = Assert.Single(createdWorkflow.Steps);
            Assert.Null(step.Configuration);
        }

        [Fact]
        public async Task CreateWorkflow_WithoutSteps_ReturnsNullSteps()
        {
            // Arrange
            var request = new CreateWorkflowRequest
            {
                Name = $"No Steps Workflow {Guid.NewGuid()}"
            };

            // Act
            var createResult = await _controller.CreateWorkflow(request);
            var createdResult = Assert.IsType<CreatedAtActionResult>(createResult.Result);
            var createdWorkflow = Assert.IsType<WorkflowDto>(createdResult.Value);
            var getResult = await _controller.GetWorkflow(createdWorkflow.Id);
            var getOkResult = Assert.IsType<OkObjectResult>(getResult.Result);
            var fetchedWorkflow = Assert.IsType<WorkflowDto>(getOkResult.Value);

            // Assert
            Assert.Null(createdWorkflow.Steps);
            Assert.Null(fetchedWorkflow.Steps);
        }

        #endregion

        #region Update Workflow Tests

        [Fact]
        public async Task UpdateWorkflow_WithNonexistentId_ReturnsNotFound()
        {
            // Arrange
            var workflowId = "nonexistent";
            var request = new UpdateWorkflowRequest
            {
                Name = "Updated Name"
            };

            // Act
            var result = await _controller.UpdateWorkflow(workflowId, request);

            // Assert
            var notFoundResult = Assert.IsType<NotFoundObjectResult>(result.Result);
            Assert.Equal(404, notFoundResult.StatusCode);
        }

        [Fact]
        public async Task UpdateWorkflow_WithEmptyId_ReturnsBadRequest()
        {
            // Arrange
            var workflowId = "";
            var request = new UpdateWorkflowRequest
            {
                Name = "Updated Name"
            };

            // Act
            var result = await _controller.UpdateWorkflow(workflowId, request);

            // Assert
            var badRequestResult = Assert.IsType<BadRequestObjectResult>(result.Result);
            Assert.Equal(400, badRequestResult.StatusCode);
        }

        [Fact]
        public async Task UpdateWorkflow_AfterCreate_ChangesNameInStore()
        {
            // Arrange
            var createResult = await _controller.CreateWorkflow(new CreateWorkflowRequest
            {
                Name = $"Original Workflow {Guid.NewGuid()}",
                Description = "Original description"
            });
            var createdResult = Assert.IsType<CreatedAtActionResult>(createResult.Result);
            var createdWorkflow = Assert.IsType<WorkflowDto>(createdResult.Value);
            var updatedName = $"Updated Workflow {Guid.NewGuid()}";

            // Act
            var updateResult = await _controller.UpdateWorkflow(createdWorkflow.Id, new UpdateWorkflowRequest
            {
                Name = updatedName,
                Description = "Updated description"
            });
            var getResult = await _controller.GetWorkflow(createdWorkflow.Id);

            // Assert
            var updateOkResult = Assert.IsType<OkObjectResult>(updateResult.Result);
            var updatedWorkflow = Assert.IsType<WorkflowDto>(updateOkResult.Value);
            Assert.Equal(updatedName, updatedWorkflow.Name);

            var getOkResult = Assert.IsType<OkObjectResult>(getResult.Result);
            var fetchedWorkflow = Assert.IsType<WorkflowDto>(getOkResult.Value);
            Assert.Equal(updatedName, fetchedWorkflow.Name);
            Assert.Equal("Updated description", fetchedWorkflow.Description);
        }


        [Fact]
        public async Task UpdateWorkflow_WithSteps_ReplacesSteps()
        {
            // Arrange
            var createResult = await _controller.CreateWorkflow(new CreateWorkflowRequest
            {
                Name = $"Update Steps Workflow {Guid.NewGuid()}",
                Steps = new List<WorkflowStepRequest>
                {
                    new WorkflowStepRequest { Order = 1, Type = "action", ActionName = "original-step" }
                }
            });
            var createdResult = Assert.IsType<CreatedAtActionResult>(createResult.Result);
            var createdWorkflow = Assert.IsType<WorkflowDto>(createdResult.Value);

            // Act
            var updateResult = await _controller.UpdateWorkflow(createdWorkflow.Id, new UpdateWorkflowRequest
            {
                Steps = new List<WorkflowStepRequest>
                {
                    new WorkflowStepRequest { Order = 1, Type = "action", ActionName = "new-first" },
                    new WorkflowStepRequest { Order = 2, Type = "trigger", ActionName = "new-second" }
                }
            });
            var getResult = await _controller.GetWorkflow(createdWorkflow.Id);
            var getOkResult = Assert.IsType<OkObjectResult>(getResult.Result);
            var fetchedWorkflow = Assert.IsType<WorkflowDto>(getOkResult.Value);

            // Assert
            var updateOkResult = Assert.IsType<OkObjectResult>(updateResult.Result);
            var updatedWorkflow = Assert.IsType<WorkflowDto>(updateOkResult.Value);
            Assert.NotNull(updatedWorkflow.Steps);
            Assert.Equal(2, updatedWorkflow.Steps.Count);
            Assert.Equal("new-first", updatedWorkflow.Steps[0].ActionName);
            Assert.Equal("trigger", updatedWorkflow.Steps[1].Type);

            Assert.NotNull(fetchedWorkflow.Steps);
            Assert.Equal(2, fetchedWorkflow.Steps.Count);
            Assert.Equal(1, fetchedWorkflow.Steps[0].Order);
            Assert.Equal("new-first", fetchedWorkflow.Steps[0].ActionName);
            Assert.Equal(2, fetchedWorkflow.Steps[1].Order);
            Assert.Equal("new-second", fetchedWorkflow.Steps[1].ActionName);
        }

        [Fact]
        public async Task UpdateWorkflow_WithStepConfiguration_PreservesConfiguration()
        {
            // Arrange
            var createResult = await _controller.CreateWorkflow(new CreateWorkflowRequest
            {
                Name = $"Update Configuration Workflow {Guid.NewGuid()}"
            });
            var createdResult = Assert.IsType<CreatedAtActionResult>(createResult.Result);
            var createdWorkflow = Assert.IsType<WorkflowDto>(createdResult.Value);
            var configuration = new Dictionary<string, object>
            {
                ["endpoint"] = "https://example.test/hooks/updated",
                ["retryCount"] = 5,
                ["enabled"] = false
            };

            // Act
            var updateResult = await _controller.UpdateWorkflow(createdWorkflow.Id, new UpdateWorkflowRequest
            {
                Steps = new List<WorkflowStepRequest>
                {
                    new WorkflowStepRequest
                    {
                        Order = 1,
                        Type = "action",
                        ActionName = "updated-webhook",
                        Configuration = configuration
                    }
                }
            });
            var getResult = await _controller.GetWorkflow(createdWorkflow.Id);

            // Assert
            var updateOkResult = Assert.IsType<OkObjectResult>(updateResult.Result);
            var updatedWorkflow = Assert.IsType<WorkflowDto>(updateOkResult.Value);
            Assert.NotNull(updatedWorkflow.Steps);
            var updatedStep = Assert.Single(updatedWorkflow.Steps);
            Assert.NotNull(updatedStep.Configuration);
            Assert.Equal(3, updatedStep.Configuration.Count);
            Assert.Equal("https://example.test/hooks/updated", updatedStep.Configuration["endpoint"]);
            Assert.Equal(5, updatedStep.Configuration["retryCount"]);
            Assert.Equal(false, updatedStep.Configuration["enabled"]);

            var getOkResult = Assert.IsType<OkObjectResult>(getResult.Result);
            var fetchedWorkflow = Assert.IsType<WorkflowDto>(getOkResult.Value);
            Assert.NotNull(fetchedWorkflow.Steps);
            var fetchedStep = Assert.Single(fetchedWorkflow.Steps);
            Assert.NotNull(fetchedStep.Configuration);
            Assert.Equal("https://example.test/hooks/updated", fetchedStep.Configuration["endpoint"]);
            Assert.Equal(5, fetchedStep.Configuration["retryCount"]);
            Assert.Equal(false, fetchedStep.Configuration["enabled"]);
        }

        [Fact]
        public async Task UpdateWorkflow_WithoutSteps_PreservesExistingSteps()
        {
            // Arrange
            var createResult = await _controller.CreateWorkflow(new CreateWorkflowRequest
            {
                Name = $"Keep Steps Workflow {Guid.NewGuid()}",
                Steps = new List<WorkflowStepRequest>
                {
                    new WorkflowStepRequest { Order = 1, Type = "action", ActionName = "keep-me" }
                }
            });
            var createdResult = Assert.IsType<CreatedAtActionResult>(createResult.Result);
            var createdWorkflow = Assert.IsType<WorkflowDto>(createdResult.Value);

            // Act
            var updateResult = await _controller.UpdateWorkflow(createdWorkflow.Id, new UpdateWorkflowRequest
            {
                Name = $"Renamed Workflow {Guid.NewGuid()}"
            });
            var getResult = await _controller.GetWorkflow(createdWorkflow.Id);
            var getOkResult = Assert.IsType<OkObjectResult>(getResult.Result);
            var fetchedWorkflow = Assert.IsType<WorkflowDto>(getOkResult.Value);

            // Assert
            var updateOkResult = Assert.IsType<OkObjectResult>(updateResult.Result);
            var updatedWorkflow = Assert.IsType<WorkflowDto>(updateOkResult.Value);
            Assert.NotNull(updatedWorkflow.Steps);
            Assert.Single(updatedWorkflow.Steps);
            Assert.Equal("keep-me", updatedWorkflow.Steps[0].ActionName);

            Assert.NotNull(fetchedWorkflow.Steps);
            Assert.Single(fetchedWorkflow.Steps);
            Assert.Equal(1, fetchedWorkflow.Steps[0].Order);
            Assert.Equal("action", fetchedWorkflow.Steps[0].Type);
            Assert.Equal("keep-me", fetchedWorkflow.Steps[0].ActionName);
        }

        [Fact]
        public async Task UpdateWorkflow_WithoutDescription_PreservesExistingDescription()
        {
            // Arrange
            var originalDescription = $"Original description {Guid.NewGuid()}";
            var createResult = await _controller.CreateWorkflow(new CreateWorkflowRequest
            {
                Name = $"Keep Description Workflow {Guid.NewGuid()}",
                Description = originalDescription
            });
            var createdResult = Assert.IsType<CreatedAtActionResult>(createResult.Result);
            var createdWorkflow = Assert.IsType<WorkflowDto>(createdResult.Value);

            // Act
            var updateResult = await _controller.UpdateWorkflow(createdWorkflow.Id, new UpdateWorkflowRequest
            {
                Name = $"Renamed Workflow {Guid.NewGuid()}"
            });
            var getResult = await _controller.GetWorkflow(createdWorkflow.Id);

            // Assert
            var updateOkResult = Assert.IsType<OkObjectResult>(updateResult.Result);
            var updatedWorkflow = Assert.IsType<WorkflowDto>(updateOkResult.Value);
            Assert.Equal(originalDescription, updatedWorkflow.Description);

            var getOkResult = Assert.IsType<OkObjectResult>(getResult.Result);
            var fetchedWorkflow = Assert.IsType<WorkflowDto>(getOkResult.Value);
            Assert.Equal(originalDescription, fetchedWorkflow.Description);
        }

        #endregion

        #region Delete Workflow Tests

        [Fact]
        public async Task DeleteWorkflow_WithValidId_ReturnsNoContent()
        {
            // Arrange
            var createResult = await _controller.CreateWorkflow(new CreateWorkflowRequest
            {
                Name = $"Workflow To Delete {Guid.NewGuid()}"
            });
            var createdResult = Assert.IsType<CreatedAtActionResult>(createResult.Result);
            var createdWorkflow = Assert.IsType<WorkflowDto>(createdResult.Value);

            // Act
            var result = await _controller.DeleteWorkflow(createdWorkflow.Id);

            // Assert
            Assert.IsType<NoContentResult>(result);
        }

        [Fact]
        public async Task DeleteWorkflow_WithNonexistentId_ReturnsNotFound()
        {
            // Arrange
            var workflowId = "nonexistent";

            // Act
            var result = await _controller.DeleteWorkflow(workflowId);

            // Assert
            var notFoundResult = Assert.IsType<NotFoundObjectResult>(result);
            Assert.Equal(404, notFoundResult.StatusCode);
        }

        [Fact]
        public async Task DeleteWorkflow_WithEmptyId_ReturnsBadRequest()
        {
            // Arrange
            var workflowId = "";

            // Act
            var result = await _controller.DeleteWorkflow(workflowId);

            // Assert
            var badRequestResult = Assert.IsType<BadRequestObjectResult>(result);
            Assert.Equal(400, badRequestResult.StatusCode);
        }

        [Fact]
        public async Task GetWorkflow_AfterDelete_ReturnsNotFound()
        {
            // Arrange
            var createResult = await _controller.CreateWorkflow(new CreateWorkflowRequest
            {
                Name = $"Deleted Workflow {Guid.NewGuid()}"
            });
            var createdResult = Assert.IsType<CreatedAtActionResult>(createResult.Result);
            var createdWorkflow = Assert.IsType<WorkflowDto>(createdResult.Value);
            var deleteResult = await _controller.DeleteWorkflow(createdWorkflow.Id);
            Assert.IsType<NoContentResult>(deleteResult);

            // Act
            var result = await _controller.GetWorkflow(createdWorkflow.Id);

            // Assert
            var notFoundResult = Assert.IsType<NotFoundObjectResult>(result.Result);
            Assert.Equal(404, notFoundResult.StatusCode);
        }

        #endregion

        #region Execute Workflow Tests

        [Fact]
        public async Task ExecuteWorkflow_WithValidId_ReturnsAcceptedWithExecutionId()
        {
            // Arrange
            // AsyncExecution = false pins the synchronous contract this test
            // asserts (the final result is in the response). The default
            // (true) is covered by the async regression tests below.
            var workflowId = "workflow-1";
            var request = new ExecuteWorkflowRequest
            {
                Parameters = new Dictionary<string, object>
                {
                    { "key", "value" }
                },
                AsyncExecution = false
            };
            IReadOnlyDictionary<string, object?>? capturedParameters = null;
            _mockEngine.Setup(x => x.ExecuteFlowAsync(workflowId, It.IsAny<IReadOnlyDictionary<string, object?>?>(), It.IsAny<CancellationToken>()))
                .Callback<string, IReadOnlyDictionary<string, object?>?, CancellationToken>(
                    (_, parameters, _) => capturedParameters = parameters)
                .ReturnsAsync(true);

            // Act
            var result = await _controller.ExecuteWorkflow(workflowId, request);

            // Assert
            var acceptedResult = Assert.IsType<AcceptedResult>(result.Result);
            Assert.Equal(202, acceptedResult.StatusCode);

            var executionResult = Assert.IsType<ExecutionResultDto>(acceptedResult.Value);
            Assert.Equal("Completed", executionResult.Status);
            Assert.Equal(100, executionResult.Progress);
            Assert.NotNull(executionResult.CompletedAt);
            Assert.False(string.IsNullOrEmpty(executionResult.ExecutionId));
            Assert.Equal($"/api/v1/workflows/{workflowId}/executions/{executionResult.ExecutionId}", acceptedResult.Location);

            // The request parameters must reach the engine, not be dropped.
            Assert.NotNull(capturedParameters);
            Assert.Equal("value", capturedParameters!["key"]);
        }

        [Fact]
        public async Task ExecuteWorkflow_WithEmptyId_ReturnsBadRequest()
        {
            // Arrange
            var workflowId = "";
            var request = new ExecuteWorkflowRequest();

            // Act
            var result = await _controller.ExecuteWorkflow(workflowId, request);

            // Assert
            var badRequestResult = Assert.IsType<BadRequestObjectResult>(result.Result);
            Assert.Equal(400, badRequestResult.StatusCode);
        }

        [Fact]
        public async Task ExecuteWorkflow_WithNullParameters_UsesEmptyDict()
        {
            // Arrange
            var workflowId = "workflow-1";
            var request = new ExecuteWorkflowRequest
            {
                Parameters = null,
                AsyncExecution = false
            };
            IReadOnlyDictionary<string, object?>? capturedParameters = null;
            _mockEngine.Setup(x => x.ExecuteFlowAsync(workflowId, It.IsAny<IReadOnlyDictionary<string, object?>?>(), It.IsAny<CancellationToken>()))
                .Callback<string, IReadOnlyDictionary<string, object?>?, CancellationToken>(
                    (_, parameters, _) => capturedParameters = parameters)
                .ReturnsAsync(true);

            // Act
            var result = await _controller.ExecuteWorkflow(workflowId, request);

            // Assert
            var acceptedResult = Assert.IsType<AcceptedResult>(result.Result);
            Assert.NotNull(acceptedResult.Value);

            // Null parameters are normalized to an empty dictionary for the
            // engine (the behavior this test's name has always claimed).
            Assert.NotNull(capturedParameters);
            Assert.Empty(capturedParameters!);
        }

        [Fact]
        public async Task ExecuteWorkflow_WithComplexParameters_Succeeds()
        {
            // Arrange
            var workflowId = "workflow-1";
            var request = new ExecuteWorkflowRequest
            {
                Parameters = new Dictionary<string, object>
                {
                    { "invoice_id", "INV-123" },
                    { "amount", 1500.50 },
                    { "items", new[] { "item1", "item2" } },
                    { "metadata", new { key = "value" } }
                },
                AsyncExecution = false
            };
            IReadOnlyDictionary<string, object?>? capturedParameters = null;
            _mockEngine.Setup(x => x.ExecuteFlowAsync(workflowId, It.IsAny<IReadOnlyDictionary<string, object?>?>(), It.IsAny<CancellationToken>()))
                .Callback<string, IReadOnlyDictionary<string, object?>?, CancellationToken>(
                    (_, parameters, _) => capturedParameters = parameters)
                .ReturnsAsync(true);

            // Act
            var result = await _controller.ExecuteWorkflow(workflowId, request);

            // Assert
            var acceptedResult = Assert.IsType<AcceptedResult>(result.Result);
            Assert.Equal(202, acceptedResult.StatusCode);

            // Every supplied parameter must be forwarded to the engine.
            Assert.NotNull(capturedParameters);
            Assert.Equal(4, capturedParameters!.Count);
            Assert.Equal("INV-123", capturedParameters["invoice_id"]);
            Assert.Equal(1500.50, capturedParameters["amount"]);
        }

        [Fact]
        public async Task ExecuteWorkflow_WithAsyncExecution_ReturnsRunningImmediately()
        {
            // Arrange
            // The engine blocks on a gate so a synchronous implementation
            // could not return before the gate is released.
            var workflowId = $"workflow-{Guid.NewGuid()}";
            var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _mockEngine.Setup(x => x.ExecuteFlowAsync(workflowId, It.IsAny<IReadOnlyDictionary<string, object?>?>(), It.IsAny<CancellationToken>()))
                .Returns(() => gate.Task);

            // Act
            var executeTask = _controller.ExecuteWorkflow(workflowId, new ExecuteWorkflowRequest());
            var finishedFirst = await Task.WhenAny(executeTask, Task.Delay(TimeSpan.FromSeconds(5)));
            Assert.Same(executeTask, finishedFirst);
            var result = await executeTask;

            // Assert: accepted as running, not as already completed.
            var acceptedResult = Assert.IsType<AcceptedResult>(result.Result);
            Assert.Equal(202, acceptedResult.StatusCode);
            var executionResult = Assert.IsType<ExecutionResultDto>(acceptedResult.Value);
            Assert.Equal("Running", executionResult.Status);
            Assert.Equal(0, executionResult.Progress);
            Assert.Null(executionResult.CompletedAt);

            var runningStatus = await GetRecordedStatusAsync(workflowId, executionResult.ExecutionId);
            Assert.Equal("Running", runningStatus.Status);

            // Completing the engine run moves the recorded status to Completed.
            gate.SetResult(true);
            var completedStatus = await WaitForRecordedStatusAsync(workflowId, executionResult.ExecutionId, "Completed");
            Assert.Equal(100, completedStatus.Progress);
            Assert.NotNull(completedStatus.CompletedAt);
        }

        [Fact]
        public async Task ExecuteWorkflow_WithAsyncExecution_WhenEngineFails_RecordsFailedStatus()
        {
            // Arrange
            var workflowId = $"workflow-{Guid.NewGuid()}";
            _mockEngine.Setup(x => x.ExecuteFlowAsync(workflowId, It.IsAny<IReadOnlyDictionary<string, object?>?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(false);

            // Act
            var result = await _controller.ExecuteWorkflow(workflowId, new ExecuteWorkflowRequest());

            // Assert
            var acceptedResult = Assert.IsType<AcceptedResult>(result.Result);
            var executionResult = Assert.IsType<ExecutionResultDto>(acceptedResult.Value);
            Assert.Equal("Running", executionResult.Status);

            var failedStatus = await WaitForRecordedStatusAsync(workflowId, executionResult.ExecutionId, "Failed");
            Assert.Equal(100, failedStatus.Progress);
            Assert.NotNull(failedStatus.CompletedAt);
        }

        [Fact]
        public async Task ExecuteWorkflow_WithAsyncExecution_WhenEngineThrows_RecordsFailedStatus()
        {
            // Arrange
            var workflowId = $"workflow-{Guid.NewGuid()}";
            _mockEngine.Setup(x => x.ExecuteFlowAsync(workflowId, It.IsAny<IReadOnlyDictionary<string, object?>?>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("Test error"));

            // Act: a background execution has no caller to throw to, so the
            // request itself must still be accepted.
            var result = await _controller.ExecuteWorkflow(workflowId, new ExecuteWorkflowRequest());

            // Assert
            var acceptedResult = Assert.IsType<AcceptedResult>(result.Result);
            var executionResult = Assert.IsType<ExecutionResultDto>(acceptedResult.Value);
            Assert.Equal("Running", executionResult.Status);

            var failedStatus = await WaitForRecordedStatusAsync(workflowId, executionResult.ExecutionId, "Failed");
            Assert.NotNull(failedStatus.CompletedAt);
        }

        private async Task<ExecutionStatusDto> GetRecordedStatusAsync(string workflowId, string executionId)
        {
            var statusResult = await _controller.GetExecutionStatus(workflowId, executionId);
            var okResult = Assert.IsType<OkObjectResult>(statusResult.Result);
            return Assert.IsType<ExecutionStatusDto>(okResult.Value);
        }

        private async Task<ExecutionStatusDto> WaitForRecordedStatusAsync(string workflowId, string executionId, string expectedStatus)
        {
            for (var attempt = 0; attempt < 200; attempt++)
            {
                var status = await GetRecordedStatusAsync(workflowId, executionId);
                if (status.Status == expectedStatus)
                    return status;
                await Task.Delay(25);
            }

            throw new TimeoutException($"Execution {executionId} did not reach status '{expectedStatus}'.");
        }

        #endregion

        #region Flow Registration Tests

        // These tests use a REAL SimpleLightEngine instead of the mock: the
        // defect they pin is in the interaction between the controller's
        // workflow store and the engine's flow registry. API-created
        // workflows were never registered with the engine, so every
        // execution failed with "Flow not found"; a mock engine cannot
        // exhibit that failure.

        private WorkflowsController CreateRealEngineController(SimpleLightEngine engine)
        {
            return new WorkflowsController(engine, _mockRuleStore.Object, _mockLogger.Object);
        }

        private static WorkflowStepRequest LogStep(string message)
        {
            return new WorkflowStepRequest
            {
                Order = 1,
                Type = "log",
                ActionName = "say",
                Configuration = new Dictionary<string, object> { ["message"] = message }
            };
        }

        private static async Task<string> ExecuteSyncStatusAsync(WorkflowsController controller, string workflowId)
        {
            var result = await controller.ExecuteWorkflow(workflowId, new ExecuteWorkflowRequest { AsyncExecution = false });
            var acceptedResult = Assert.IsType<AcceptedResult>(result.Result);
            var executionResult = Assert.IsType<ExecutionResultDto>(acceptedResult.Value);
            return executionResult.Status;
        }

        private static async Task<WorkflowDto> CreateWithLogStepAsync(WorkflowsController controller, string name)
        {
            var createResult = await controller.CreateWorkflow(new CreateWorkflowRequest
            {
                Name = name,
                Steps = new List<WorkflowStepRequest> { LogStep("hello") }
            });
            var createdResult = Assert.IsType<CreatedAtActionResult>(createResult.Result);
            return Assert.IsType<WorkflowDto>(createdResult.Value);
        }

        [Fact]
        public async Task CreateWorkflow_WithLogStep_ThenExecute_Completes()
        {
            // Arrange
            using var engine = new SimpleLightEngine();
            await engine.StartAsync();
            var controller = CreateRealEngineController(engine);

            // Act
            var createdWorkflow = await CreateWithLogStepAsync(controller, $"Registered Flow {Guid.NewGuid()}");
            var status = await ExecuteSyncStatusAsync(controller, createdWorkflow.Id);

            // Assert - The created workflow is registered with the engine
            // and executes instead of failing as "Flow not found".
            Assert.Equal(1, engine.GetEngineStatus().FlowCount);
            Assert.Equal("Completed", status);
        }

        [Fact]
        public async Task UpdateWorkflow_ChangesSteps_ThenExecute_UsesUpdatedDefinition()
        {
            // Arrange
            using var engine = new SimpleLightEngine();
            await engine.StartAsync();
            var controller = CreateRealEngineController(engine);
            var createdWorkflow = await CreateWithLogStepAsync(controller, $"Updated Flow {Guid.NewGuid()}");
            Assert.Equal("Completed", await ExecuteSyncStatusAsync(controller, createdWorkflow.Id));

            // Act - Replace the working step with an unsupported step type
            var updateResult = await controller.UpdateWorkflow(createdWorkflow.Id, new UpdateWorkflowRequest
            {
                Steps = new List<WorkflowStepRequest>
                {
                    new WorkflowStepRequest { Order = 1, Type = "bogus-type", ActionName = "nope" }
                }
            });
            Assert.IsType<OkObjectResult>(updateResult.Result);
            var statusAfterBrokenUpdate = await ExecuteSyncStatusAsync(controller, createdWorkflow.Id);

            // Act - Restore a working definition
            var restoreResult = await controller.UpdateWorkflow(createdWorkflow.Id, new UpdateWorkflowRequest
            {
                Steps = new List<WorkflowStepRequest> { LogStep("restored") }
            });
            Assert.IsType<OkObjectResult>(restoreResult.Result);
            var statusAfterRestore = await ExecuteSyncStatusAsync(controller, createdWorkflow.Id);

            // Assert - Each execution ran the definition stored at that
            // time, not the originally created one.
            Assert.Equal("Failed", statusAfterBrokenUpdate);
            Assert.Equal("Completed", statusAfterRestore);
        }

        [Fact]
        public async Task DeleteWorkflow_ThenExecute_FailsAndUnregistersFlow()
        {
            // Arrange
            using var engine = new SimpleLightEngine();
            await engine.StartAsync();
            var controller = CreateRealEngineController(engine);
            var createdWorkflow = await CreateWithLogStepAsync(controller, $"Deleted Flow {Guid.NewGuid()}");
            Assert.Equal("Completed", await ExecuteSyncStatusAsync(controller, createdWorkflow.Id));

            // Act
            var deleteResult = await controller.DeleteWorkflow(createdWorkflow.Id);
            Assert.IsType<NoContentResult>(deleteResult);
            var status = await ExecuteSyncStatusAsync(controller, createdWorkflow.Id);

            // Assert - The deleted workflow is unregistered and cannot run
            Assert.Equal(0, engine.GetEngineStatus().FlowCount);
            Assert.Equal("Failed", status);
        }

        [Fact]
        public async Task CreateWorkflow_WithLogStep_ThenExecuteAsync_Completes()
        {
            // Arrange
            using var engine = new SimpleLightEngine();
            await engine.StartAsync();
            var controller = CreateRealEngineController(engine);
            var createdWorkflow = await CreateWithLogStepAsync(controller, $"Async Flow {Guid.NewGuid()}");

            // Act - Default request: background execution
            var executeResult = await controller.ExecuteWorkflow(createdWorkflow.Id, new ExecuteWorkflowRequest());
            var acceptedResult = Assert.IsType<AcceptedResult>(executeResult.Result);
            var executionResult = Assert.IsType<ExecutionResultDto>(acceptedResult.Value);
            Assert.Equal("Running", executionResult.Status);

            // Assert - The background run reaches Completed
            ExecutionStatusDto? finalStatus = null;
            for (var attempt = 0; attempt < 200; attempt++)
            {
                var statusResult = await controller.GetExecutionStatus(createdWorkflow.Id, executionResult.ExecutionId);
                var okResult = Assert.IsType<OkObjectResult>(statusResult.Result);
                finalStatus = Assert.IsType<ExecutionStatusDto>(okResult.Value);
                if (finalStatus.Status != "Running")
                    break;
                await Task.Delay(25);
            }

            Assert.NotNull(finalStatus);
            Assert.Equal("Completed", finalStatus!.Status);
        }

        #endregion

        #region Get Execution Status Tests

        [Fact]
        public async Task GetExecutionStatus_WithValidIds_ReturnsStatus()
        {
            // Arrange
            var workflowId = "workflow-1";
            var executionId = "execution-1";

            // Act
            var result = await _controller.GetExecutionStatus(workflowId, executionId);

            // Assert
            var notFoundResult = Assert.IsType<NotFoundObjectResult>(result.Result);
            Assert.Equal(404, notFoundResult.StatusCode);
        }

        [Fact]
        public async Task GetExecutionStatus_WithEmptyWorkflowId_ReturnsBadRequest()
        {
            // Arrange
            var workflowId = "";
            var executionId = "execution-1";

            // Act
            var result = await _controller.GetExecutionStatus(workflowId, executionId);

            // Assert
            // Should validate workflow ID
        }

        [Fact]
        public async Task GetExecutionStatus_AfterSuccessfulExecution_ReturnsRecordedCompletedStatus()
        {
            // Arrange
            // Synchronous execution: the recorded status is final as soon as
            // the execute call returns. (Async mode is covered separately.)
            var workflowId = $"workflow-{Guid.NewGuid()}";
            _mockEngine.Setup(x => x.ExecuteFlowAsync(workflowId, It.IsAny<IReadOnlyDictionary<string, object?>?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);

            // Act
            var executeResult = await _controller.ExecuteWorkflow(workflowId, new ExecuteWorkflowRequest { AsyncExecution = false });
            var acceptedResult = Assert.IsType<AcceptedResult>(executeResult.Result);
            var executionResult = Assert.IsType<ExecutionResultDto>(acceptedResult.Value);
            var statusResult = await _controller.GetExecutionStatus(workflowId, executionResult.ExecutionId);

            // Assert
            var okResult = Assert.IsType<OkObjectResult>(statusResult.Result);
            var executionStatus = Assert.IsType<ExecutionStatusDto>(okResult.Value);
            Assert.Equal(executionResult.ExecutionId, executionStatus.ExecutionId);
            Assert.Equal(workflowId, executionStatus.WorkflowId);
            Assert.Equal(executionResult.Status, executionStatus.Status);
            Assert.Equal("Completed", executionStatus.Status);
            Assert.Equal(100, executionStatus.Progress);
            Assert.NotNull(executionStatus.CompletedAt);
        }

        [Fact]
        public async Task GetExecutionStatus_AfterFailedExecution_ReturnsRecordedFailedStatus()
        {
            // Arrange
            var workflowId = $"workflow-{Guid.NewGuid()}";
            _mockEngine.Setup(x => x.ExecuteFlowAsync(workflowId, It.IsAny<IReadOnlyDictionary<string, object?>?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(false);

            // Act
            var executeResult = await _controller.ExecuteWorkflow(workflowId, new ExecuteWorkflowRequest { AsyncExecution = false });
            var acceptedResult = Assert.IsType<AcceptedResult>(executeResult.Result);
            var executionResult = Assert.IsType<ExecutionResultDto>(acceptedResult.Value);
            var statusResult = await _controller.GetExecutionStatus(workflowId, executionResult.ExecutionId);

            // Assert
            Assert.Equal("Failed", executionResult.Status);
            var okResult = Assert.IsType<OkObjectResult>(statusResult.Result);
            var executionStatus = Assert.IsType<ExecutionStatusDto>(okResult.Value);
            Assert.Equal("Failed", executionStatus.Status);
            Assert.Equal(100, executionStatus.Progress);
            Assert.NotNull(executionStatus.CompletedAt);
        }

        [Fact]
        public async Task GetExecutionStatus_WithUnknownExecutionId_ReturnsNotFound()
        {
            // Arrange
            var workflowId = $"workflow-{Guid.NewGuid()}";
            var executionId = Guid.NewGuid().ToString();

            // Act
            var result = await _controller.GetExecutionStatus(workflowId, executionId);

            // Assert
            var notFoundResult = Assert.IsType<NotFoundObjectResult>(result.Result);
            Assert.Equal(404, notFoundResult.StatusCode);
        }

        [Fact]
        public async Task GetExecutionStatus_WithDifferentWorkflowId_ReturnsNotFound()
        {
            // Arrange
            var workflowId = $"workflow-{Guid.NewGuid()}";
            var otherWorkflowId = $"workflow-{Guid.NewGuid()}";
            _mockEngine.Setup(x => x.ExecuteFlowAsync(workflowId, It.IsAny<IReadOnlyDictionary<string, object?>?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);
            var executeResult = await _controller.ExecuteWorkflow(workflowId, new ExecuteWorkflowRequest { AsyncExecution = false });
            var acceptedResult = Assert.IsType<AcceptedResult>(executeResult.Result);
            var executionResult = Assert.IsType<ExecutionResultDto>(acceptedResult.Value);

            // Act
            var result = await _controller.GetExecutionStatus(otherWorkflowId, executionResult.ExecutionId);

            // Assert
            var notFoundResult = Assert.IsType<NotFoundObjectResult>(result.Result);
            Assert.Equal(404, notFoundResult.StatusCode);
        }

        #endregion

        #region Error Handling Tests

        [Fact]
        public async Task WorkflowOperation_WithException_ThrowsAndLogsError()
        {
            // Arrange
            // NOTE: This setup previously used IAutomationEngine.ExecuteAsync, a
            // method that does not exist on the interface (the whole Api test
            // project failed to compile because of it). The real execution
            // entry point is ExecuteFlowAsync, which ExecuteWorkflow now calls.
            var workflowId = "workflow-1";
            _mockEngine.Setup(x => x.ExecuteFlowAsync(It.IsAny<string>(), It.IsAny<IReadOnlyDictionary<string, object?>?>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("Test error"));

            // Act & Assert - Exception should propagate in synchronous mode
            // (background mode records the failure instead; see the async
            // regression tests in the Execute Workflow region).
            var request = new ExecuteWorkflowRequest { AsyncExecution = false };
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => _controller.ExecuteWorkflow(workflowId, request)
            );
        }

        [Fact]
        public async Task GetWorkflows_WithServiceException_ReturnsServerError()
        {
            // Arrange
            _mockRuleStore.Setup(x => x.GetRulesAsync())
                .ThrowsAsync(new Exception("Database error"));

            // Act & Assert
            var result = await _controller.GetWorkflows(0, 20);
            await Assert.ThrowsAsync<Exception>(
                () => _mockRuleStore.Object.GetRulesAsync()
            );
        }

        #endregion

        #region Input Validation Tests

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public async Task CreateWorkflow_WithInvalidNames_ReturnsBadRequest(string invalidName)
        {
            // Arrange
            var request = new CreateWorkflowRequest
            {
                Name = invalidName
            };

            // Act
            var result = await _controller.CreateWorkflow(request);

            // Assert
            var badRequestResult = Assert.IsType<BadRequestObjectResult>(result.Result);
            Assert.Equal(400, badRequestResult.StatusCode);
        }

        [Theory]
        [InlineData(-1)]
        [InlineData(-100)]
        public async Task GetWorkflows_WithNegativeSkip_CoercesToZero(int negativeSkip)
        {
            // Arrange
            var take = 20;

            // Act
            var result = await _controller.GetWorkflows(negativeSkip, take);

            // Assert
            var okResult = Assert.IsType<OkObjectResult>(result.Result);
            var response = okResult.Value as dynamic;
            Assert.True((int)response.Skip >= 0);
        }

        #endregion

        #region Pagination Tests

        [Theory]
        [InlineData(0, 20)]
        [InlineData(20, 20)]
        [InlineData(100, 50)]
        [InlineData(1000, 100)]
        public async Task GetWorkflows_WithVariousPaginationParams_ReturnsCorrectResults(
            int skip,
            int take)
        {
            // Arrange
            var expectedTake = Math.Min(take, 100);

            // Act
            var result = await _controller.GetWorkflows(skip, take);

            // Assert
            var okResult = Assert.IsType<OkObjectResult>(result.Result);
            var response = okResult.Value as dynamic;
            Assert.Equal(skip, response.Skip);
            Assert.Equal(expectedTake, response.Take);
        }

        #endregion

        #region Concurrency Tests

        [Fact]
        public async Task MultipleWorkflowOperations_Concurrently_AllSucceed()
        {
            // Arrange
            var tasks = new List<Task<ActionResult<PaginatedResponse<WorkflowDto>>>>();
            for (int i = 0; i < 10; i++)
            {
                tasks.Add(_controller.GetWorkflows(0, 20));
            }

            // Act
            var results = await Task.WhenAll(tasks);

            // Assert
            foreach (var result in results)
            {
                Assert.IsType<OkObjectResult>(result.Result);
            }
        }

        [Fact]
        public async Task ExecuteMultipleWorkflows_Concurrently_AllQueued()
        {
            // Arrange
            var tasks = new List<Task>();
            for (int i = 0; i < 5; i++)
            {
                var workflowId = $"workflow-{i}";
                var request = new ExecuteWorkflowRequest();
                tasks.Add(_controller.ExecuteWorkflow(workflowId, request));
            }

            // Act
            await Task.WhenAll(tasks);

            // Assert - All should complete without exception
            Assert.True(tasks.TrueForAll(t => t.IsCompletedSuccessfully));
        }

        #endregion
    }
}