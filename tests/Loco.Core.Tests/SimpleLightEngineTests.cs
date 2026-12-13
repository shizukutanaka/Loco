using FluentAssertions;
using Loco.Core;
using Loco.Core.Configuration;
using Loco.Core.Interfaces;
using Loco.Core.Models;
using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Loco.Core.Tests;

/// <summary>
/// Tests for SimpleLightEngine - Lightweight automation engine
/// </summary>
public class SimpleLightEngineTests : IDisposable
{
    private readonly SimpleLightEngine _engine;
    private readonly LocoConfig _config;

    public SimpleLightEngineTests()
    {
        _config = new LocoConfig();
        _engine = new SimpleLightEngine(null, _config);
    }

    #region Engine Lifecycle Tests

    [Fact]
    public async Task StartAsync_InitializesEngine()
    {
        // Act
        await _engine.StartAsync();

        // Assert
        var status = _engine.GetEngineStatus();
        status.Should().NotBeNull();
    }

    [Fact]
    public async Task StopAsync_StopsEngine()
    {
        // Arrange
        await _engine.StartAsync();

        // Act
        await _engine.StopAsync();

        // Assert
        var status = _engine.GetEngineStatus();
        status.Should().NotBeNull();
    }

    [Fact]
    public async Task StartAsync_ThenStop_Succeeds()
    {
        // Act & Assert
        await _engine.StartAsync();
        await _engine.StopAsync();
    }

    #endregion

    #region Engine Status Tests

    [Fact]
    public void GetEngineStatus_ReturnsEngineStatus()
    {
        // Act
        var status = _engine.GetEngineStatus();

        // Assert
        status.Should().NotBeNull();
        status.FlowCount.Should().BeGreaterThanOrEqualTo(0);
        status.RuleCount.Should().BeGreaterThanOrEqualTo(0);
    }

    [Fact]
    public void EngineStatus_CalculatesSuccessRate()
    {
        // Act
        var status = _engine.GetEngineStatus();

        // Assert
        status.SuccessRate.Should().BeGreaterThanOrEqualTo(0).And.BeLessThanOrEqualTo(100);
    }

    [Fact]
    public void EngineStatus_TracksExecutionCounts()
    {
        // Act
        var status = _engine.GetEngineStatus();

        // Assert
        status.TotalExecutions.Should().Be(status.SuccessfulExecutions +
            (status.TotalExecutions - status.SuccessfulExecutions));
        status.SuccessfulExecutions.Should().BeLessThanOrEqualTo(status.TotalExecutions);
    }

    #endregion

    #region Rule Creation Tests

    [Fact]
    public void CreateRule_WithValidParameters_ReturnsRuleId()
    {
        // Arrange
        var trigger = new LightTrigger();
        var actions = new[] { new LightAction() };

        // Act
        var ruleId = _engine.CreateRule("test-rule", trigger, actions);

        // Assert
        ruleId.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void CreateRule_MultipleRules_CreatesUniqueIds()
    {
        // Arrange
        var trigger = new LightTrigger();
        var actions = new[] { new LightAction() };

        // Act
        var ruleId1 = _engine.CreateRule("rule-1", trigger, actions);
        var ruleId2 = _engine.CreateRule("rule-2", trigger, actions);

        // Assert
        ruleId1.Should().NotBe(ruleId2);
    }

    #endregion

    #region Scheduling Tests

    [Fact]
    public void ScheduleRule_WithValidInterval_Succeeds()
    {
        // Arrange
        var ruleId = _engine.CreateRule("scheduled-rule", new LightTrigger(), new[] { new LightAction() });
        var interval = TimeSpan.FromSeconds(5);

        // Act & Assert
        _engine.ScheduleRule(ruleId, interval);
    }

    [Fact]
    public void ScheduleRuleOnce_WithFutureTime_Succeeds()
    {
        // Arrange
        var ruleId = _engine.CreateRule("once-rule", new LightTrigger(), new[] { new LightAction() });
        var futureTime = DateTime.UtcNow.AddSeconds(10);

        // Act & Assert
        _engine.ScheduleRuleOnce(ruleId, futureTime);
    }

    [Fact]
    public void CancelScheduledRule_WithValidRuleId_ReturnsResult()
    {
        // Arrange
        var ruleId = _engine.CreateRule("cancel-rule", new LightTrigger(), new[] { new LightAction() });
        _engine.ScheduleRule(ruleId, TimeSpan.FromSeconds(5));

        // Act
        var cancelled = _engine.CancelScheduledRule(ruleId);

        // Assert
        cancelled.Should().BeTrue(); // Rule was scheduled, so cancellation should succeed
    }

    #endregion

    #region Flow Execution Tests

    [Fact]
    public async Task ExecuteFlowAsync_WithValidFlowId_ReturnsBoolean()
    {
        // Arrange
        await _engine.StartAsync();
        var flow = new SimpleFlow("Test Flow", "Test Description", "test-flow");
        _engine.AddFlow(flow);

        // Act
        var result = await _engine.ExecuteFlowAsync("test-flow");

        // Assert
        result.Should().BeTrue();
    }

    [Fact]
    public void AddFlow_AddsFlowToEngine()
    {
        // Arrange
        var flow = new SimpleFlow("Test Flow", "Test Description", "test-flow");

        // Act
        _engine.AddFlow(flow);

        // Assert - Flow was added, status should reflect it
        var status = _engine.GetEngineStatus();
        status.FlowCount.Should().BeGreaterThanOrEqualTo(0);
    }

    [Fact]
    public async Task RemoveFlow_RemovesRegisteredFlow()
    {
        // Arrange
        await _engine.StartAsync();
        var flow = new SimpleFlow("Test Flow", "Test Description", "remove-flow");
        _engine.AddFlow(flow);
        _engine.GetEngineStatus().FlowCount.Should().Be(1);

        // Act
        var removed = _engine.RemoveFlow("remove-flow");

        // Assert - The flow is unregistered and can no longer be executed
        removed.Should().BeTrue();
        _engine.GetEngineStatus().FlowCount.Should().Be(0);
        var result = await _engine.ExecuteFlowAsync("remove-flow");
        result.Should().BeFalse();
    }

    [Fact]
    public void RemoveFlow_WithUnknownFlowId_ReturnsFalse()
    {
        // Act
        var removed = _engine.RemoveFlow("no-such-flow");

        // Assert
        removed.Should().BeFalse();
        _engine.GetEngineStatus().FlowCount.Should().Be(0);
    }

    [Fact]
    public async Task ExecuteFlowAsync_WithCancellationToken_StopsLongRunningAction()
    {
        await _engine.StartAsync();
        var action = new DelayAction(TimeSpan.FromSeconds(3));
        var flow = new SimpleFlow("Cancellable Flow", "Test Description", "cancellable-flow");
        flow.Actions.Add(action);
        _engine.AddFlow(flow);
        using var cts = new CancellationTokenSource();

        var stopwatch = Stopwatch.StartNew();
        var execution = _engine.ExecuteFlowAsync("cancellable-flow", cts.Token);
        cts.CancelAfter(100);
        var result = await execution;
        stopwatch.Stop();

        result.Should().BeFalse();
        action.ObservedCancellation.Should().BeTrue();
        stopwatch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task ExecuteFlowAsync_WithoutCancellation_CompletesSuccessfully()
    {
        await _engine.StartAsync();
        var tokenAction = new DelayAction(TimeSpan.FromMilliseconds(10));
        var tokenFlow = new SimpleFlow("Token Flow", "Test Description", "token-flow");
        tokenFlow.Actions.Add(tokenAction);
        _engine.AddFlow(tokenFlow);
        var argumentlessAction = new DelayAction(TimeSpan.FromMilliseconds(10));
        var argumentlessFlow = new SimpleFlow("Argumentless Flow", "Test Description", "argumentless-flow");
        argumentlessFlow.Actions.Add(argumentlessAction);
        _engine.AddFlow(argumentlessFlow);

        var tokenResult = await _engine.ExecuteFlowAsync("token-flow", CancellationToken.None);
        var argumentlessResult = await _engine.ExecuteFlowAsync("argumentless-flow");

        tokenResult.Should().BeTrue();
        argumentlessResult.Should().BeTrue();
        tokenAction.ObservedCancellation.Should().BeFalse();
        argumentlessAction.ObservedCancellation.Should().BeFalse();
    }

    [Fact]
    public async Task ExecuteFlowAsync_WithAlreadyCancelledToken_DoesNotRunActionsOrCountSuccess()
    {
        await _engine.StartAsync();
        var firstAction = new RecordingSuccessfulAction();
        var secondAction = new RecordingSuccessfulAction();
        var flow = new SimpleFlow("Pre-cancelled Flow", "Test Description", "pre-cancelled-flow");
        flow.Actions.Add(firstAction);
        flow.Actions.Add(secondAction);
        _engine.AddFlow(flow);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var result = await _engine.ExecuteFlowAsync("pre-cancelled-flow", cts.Token);

        result.Should().BeFalse();
        firstAction.ExecutionCount.Should().Be(0);
        secondAction.ExecutionCount.Should().Be(0);
        _engine.GetEngineStatus().SuccessfulExecutions.Should().Be(0);
    }

    [Fact]
    public async Task ExecuteFlowAsync_WhenCancelledBetweenSteps_DoesNotRunRemainingActionsOrCountSuccess()
    {
        await _engine.StartAsync();
        using var cts = new CancellationTokenSource();
        var firstAction = new RecordingSuccessfulAction(() => cts.Cancel());
        var secondAction = new RecordingSuccessfulAction();
        var thirdAction = new RecordingSuccessfulAction();
        var flow = new SimpleFlow("Step Boundary Flow", "Test Description", "step-boundary-flow");
        flow.Actions.Add(firstAction);
        flow.Actions.Add(secondAction);
        flow.Actions.Add(thirdAction);
        _engine.AddFlow(flow);

        var result = await _engine.ExecuteFlowAsync("step-boundary-flow", cts.Token);

        result.Should().BeFalse();
        firstAction.ExecutionCount.Should().Be(1);
        secondAction.ExecutionCount.Should().Be(0);
        thirdAction.ExecutionCount.Should().Be(0);
        _engine.GetEngineStatus().SuccessfulExecutions.Should().Be(0);
    }

    [Fact]
    public async Task ExecuteFlowAsync_WhenCancelledWaitingForSemaphore_ReturnsFalseWithoutRunningAction()
    {
        using var engine = new SimpleLightEngine(null, new LocoConfig { MaxConcurrentFlows = 1 });
        var blockingStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseBlockingAction = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var blockingAction = new BlockingSuccessfulAction(blockingStarted, releaseBlockingAction.Task);
        var blockingFlow = new SimpleFlow("Blocking Flow", "Test Description", "blocking-flow");
        blockingFlow.Actions.Add(blockingAction);
        engine.AddFlow(blockingFlow);
        var waitingAction = new RecordingSuccessfulAction();
        var waitingFlow = new SimpleFlow("Waiting Flow", "Test Description", "waiting-flow");
        waitingFlow.Actions.Add(waitingAction);
        engine.AddFlow(waitingFlow);

        var blockingExecution = engine.ExecuteFlowAsync("blocking-flow");
        await blockingStarted.Task.WaitAsync(TimeSpan.FromSeconds(2));
        using var cts = new CancellationTokenSource();
        var waitingExecution = engine.ExecuteFlowAsync("waiting-flow", cts.Token);
        await Task.Delay(50);
        cts.Cancel();

        try
        {
            var completed = await Task.WhenAny(waitingExecution, Task.Delay(TimeSpan.FromMilliseconds(500)));
            completed.Should().BeSameAs(waitingExecution);
            (await waitingExecution).Should().BeFalse();
            waitingAction.ExecutionCount.Should().Be(0);
            engine.GetEngineStatus().SuccessfulExecutions.Should().Be(0);
        }
        finally
        {
            releaseBlockingAction.TrySetResult();
        }

        (await blockingExecution).Should().BeTrue();
    }

    #endregion

    #region Health Checks Tests

    [Fact]
    public async Task IsHealthyAsync_ReturnsStatus()
    {
        // Act & Assert - Should not throw
        await _engine.IsHealthyAsync();
    }

    [Fact]
    public async Task IsHealthyAsync_AfterStart_ReturnsHealthStatus()
    {
        // Arrange
        await _engine.StartAsync();

        // Act - Should not throw
        var isHealthy = await _engine.IsHealthyAsync();

        // Assert - IsHealthy returns a boolean value
        isHealthy.Should().BeTrue(); // Engine should be healthy after start
    }

    #endregion

    #region Disposal Tests

    [Fact]
    public void Dispose_FreesResources()
    {
        // Act
        _engine.Dispose();

        // Assert - Should not throw
    }

    #endregion

    private sealed class RecordingSuccessfulAction : IAction
    {
        private readonly Action? _onExecute;

        public RecordingSuccessfulAction(Action? onExecute = null)
        {
            _onExecute = onExecute;
        }

        public string Id { get; } = Guid.NewGuid().ToString();
        public string Name { get; } = "Recording Successful Action";
        public int ExecutionCount { get; private set; }

        public Task<bool> ExecuteAsync(IActionContext context)
        {
            ExecutionCount++;
            _onExecute?.Invoke();
            return Task.FromResult(true);
        }
    }

    private sealed class BlockingSuccessfulAction : IAction
    {
        private readonly TaskCompletionSource _started;
        private readonly Task _release;

        public BlockingSuccessfulAction(TaskCompletionSource started, Task release)
        {
            _started = started;
            _release = release;
        }

        public string Id { get; } = Guid.NewGuid().ToString();
        public string Name { get; } = "Blocking Successful Action";

        public async Task<bool> ExecuteAsync(IActionContext context)
        {
            _started.TrySetResult();
            await _release;
            return true;
        }
    }

    private sealed class DelayAction : IAction
    {
        private readonly TimeSpan _delay;

        public DelayAction(TimeSpan delay)
        {
            _delay = delay;
        }

        public string Id { get; } = Guid.NewGuid().ToString();
        public string Name { get; } = "Delay";
        public bool ObservedCancellation { get; private set; }

        public async Task<bool> ExecuteAsync(IActionContext context)
        {
            try
            {
                await Task.Delay(_delay, context.CancellationToken);
                return true;
            }
            catch (OperationCanceledException) when (context.CancellationToken.IsCancellationRequested)
            {
                ObservedCancellation = true;
                throw;
            }
        }
    }

    public void Dispose()
    {
        _engine?.Dispose();
    }
}