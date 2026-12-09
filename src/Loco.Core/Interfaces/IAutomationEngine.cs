using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Loco.Core.Interfaces
{
    /// <summary>
    /// Base interface for automation engines
    /// </summary>
    public interface IAutomationEngine : IDisposable
    {
        Task StartAsync(CancellationToken cancellationToken = default);
        Task StopAsync(CancellationToken cancellationToken = default);
        Task<bool> ExecuteFlowAsync(string flowId, CancellationToken cancellationToken = default);

        /// <summary>
        /// Execute a flow, seeding the action context variables with the
        /// caller-supplied execution parameters. Parameters are inputs to the
        /// execution: an implementation must expose them to actions through
        /// <see cref="IActionContext.Variables"/> rather than silently
        /// discarding them.
        /// </summary>
        Task<bool> ExecuteFlowAsync(string flowId, IReadOnlyDictionary<string, object?>? parameters, CancellationToken cancellationToken = default);
        void AddFlow(IFlow flow);

        /// <summary>
        /// Remove a previously registered flow so it can no longer be
        /// executed. Returns true when a flow with that ID was registered.
        /// Callers that own a flow's definition (e.g. the API's workflow
        /// store) must call this when the definition is deleted, otherwise
        /// the deleted flow stays executable.
        /// </summary>
        bool RemoveFlow(string flowId);
    }

    /// <summary>
    /// Base interface for flows
    /// </summary>
    public interface IFlow
    {
        string Id { get; }
        string Name { get; }
        string Description { get; }
        bool IsEnabled { get; }
        Task ExecuteAsync(IActionContext context, CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// Base interface for action context
    /// </summary>
    public interface IActionContext
    {
        Dictionary<string, object?> Variables { get; }
        ILogger? Logger { get; }
        CancellationToken CancellationToken { get; }
        string? FlowId { get; set; }
        string? ActionId { get; set; }
    }

    /// <summary>
    /// Base interface for actions
    /// </summary>
    public interface IAction
    {
        string Id { get; }
        string Name { get; }
        Task<bool> ExecuteAsync(IActionContext context);
    }
}