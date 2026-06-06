using Moq;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;
using WinWork.Models;

namespace WinWork.Core.Tests.Services;

public class WorkflowExecutorTests
{
    private readonly Mock<IExpressionEvaluator> _evalMock = new(MockBehavior.Loose);
    private readonly Mock<IComponentExecutorFactory> _factoryMock = new(MockBehavior.Strict);
    private readonly WorkflowExecutor _sut;

    public WorkflowExecutorTests()
    {
        // Pass configuration and conditions through unchanged by default
        _evalMock.Setup(e => e.InterpolateString(It.IsAny<string>(), It.IsAny<ExpressionContext>()))
                 .Returns((string s, ExpressionContext _) => s);
        _evalMock.Setup(e => e.EvaluateCondition(It.IsAny<string>(), It.IsAny<ExpressionContext>()))
                 .Returns(true);
        _sut = new WorkflowExecutor(_evalMock.Object, _factoryMock.Object);
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private static AppStep MakeStep(int id, string name, string compName, int order = 0) => new()
    {
        Id = id,
        StepName = name,
        StepOrder = order == 0 ? id : order,
        Configuration = "{}",
        ComponentType = new ComponentType { Name = compName, ExecutorClass = compName }
    };

    private static App SingleStepApp(AppStep step)
    {
        var app = new App { Id = 1, Name = "TestApp" };
        app.Steps.Add(step);
        return app;
    }

    private Mock<IAppComponent> SetupExecutor(string compName,
        Dictionary<string, object>? outputs = null)
    {
        var mock = new Mock<IAppComponent>();
        mock.Setup(e => e.ExecuteAsync(
                It.IsAny<Dictionary<string, object>>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(outputs ?? new Dictionary<string, object>());
        _factoryMock.Setup(f => f.GetExecutor(compName)).Returns(mock.Object);
        return mock;
    }

    // ── Single step ───────────────────────────────────────────────────────────

    [Fact]
    public async Task Execute_SingleStep_ReturnsSuccess()
    {
        var step = MakeStep(1, "Step1", "comp_a");
        SetupExecutor("comp_a", new() { ["result"] = "ok" });

        var result = await _sut.ExecuteAsync(SingleStepApp(step));

        Assert.True(result.Success);
        Assert.Null(result.ErrorMessage);
    }

    [Fact]
    public async Task Execute_SingleStep_StepResultRecorded()
    {
        var step = MakeStep(1, "MyStep", "comp_a");
        SetupExecutor("comp_a", new() { ["x"] = 42 });

        var result = await _sut.ExecuteAsync(SingleStepApp(step));

        Assert.True(result.StepResults.ContainsKey("MyStep"));
        Assert.True(result.StepResults["MyStep"].Success);
    }

    [Fact]
    public async Task Execute_StepOutput_StoredInStepResults()
    {
        var step = MakeStep(1, "S1", "comp_a");
        SetupExecutor("comp_a", new() { ["greeting"] = "hello" });

        var result = await _sut.ExecuteAsync(SingleStepApp(step));

        Assert.Equal("hello", result.StepResults["S1"].Outputs["greeting"]);
    }

    // ── Empty app ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task Execute_NoSteps_ReturnsSuccess()
    {
        var app = new App { Id = 1, Name = "Empty" };

        var result = await _sut.ExecuteAsync(app);

        Assert.True(result.Success);
        Assert.Empty(result.StepResults);
    }

    // ── Two connected steps ───────────────────────────────────────────────────

    [Fact]
    public async Task Execute_TwoConnectedSteps_BothExecute()
    {
        var step1 = MakeStep(1, "S1", "comp_a");
        var step2 = MakeStep(2, "S2", "comp_b");

        var conn = new StepConnection
        {
            Id = 1, FromStepId = 1, ToStepId = 2,
            FromStep = step1, ToStep = step2,
            // Legacy: pass all outputs
            FromOutput = "result", ToInput = "input"
        };
        step1.OutgoingConnections.Add(conn);
        step2.IncomingConnections.Add(conn);

        var app = new App { Id = 1, Name = "TwoStep" };
        app.Steps.Add(step1);
        app.Steps.Add(step2);

        SetupExecutor("comp_a", new() { ["result"] = "data_from_s1" });
        SetupExecutor("comp_b", new() { ["output"] = "done" });

        var result = await _sut.ExecuteAsync(app);

        Assert.True(result.Success);
        Assert.Equal(2, result.StepResults.Count);
    }

    [Fact]
    public async Task Execute_TwoConnectedSteps_OutputPassedToNextStep()
    {
        var step1 = MakeStep(1, "S1", "comp_a");
        var step2 = MakeStep(2, "S2", "comp_b");

        var conn = new StepConnection
        {
            Id = 1, FromStepId = 1, ToStepId = 2,
            FromStep = step1, ToStep = step2,
            FromOutput = "msg", ToInput = "msg"
        };
        step1.OutgoingConnections.Add(conn);
        step2.IncomingConnections.Add(conn);

        var app = new App { Id = 1, Name = "TwoStep" };
        app.Steps.Add(step1);
        app.Steps.Add(step2);

        Dictionary<string, object>? capturedInputs = null;
        var compBMock = new Mock<IAppComponent>();
        compBMock.Setup(e => e.ExecuteAsync(
                It.IsAny<Dictionary<string, object>>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .Callback<Dictionary<string, object>, string, CancellationToken>((inputs, _, _) =>
                capturedInputs = inputs)
            .ReturnsAsync(new Dictionary<string, object>());

        var compAMock = new Mock<IAppComponent>();
        compAMock.Setup(e => e.ExecuteAsync(
                It.IsAny<Dictionary<string, object>>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, object> { ["msg"] = "passed_value" });
        _factoryMock.Setup(f => f.GetExecutor("comp_a")).Returns(compAMock.Object);
        _factoryMock.Setup(f => f.GetExecutor("comp_b")).Returns(compBMock.Object);

        await _sut.ExecuteAsync(app);

        Assert.NotNull(capturedInputs);
        Assert.Equal("passed_value", capturedInputs!["msg"]);
    }

    // ── Failure handling ──────────────────────────────────────────────────────

    [Fact]
    public async Task Execute_NullExecutor_StepFailsAndWorkflowFails()
    {
        var step = MakeStep(1, "S1", "unknown_comp");
        _factoryMock.Setup(f => f.GetExecutor("unknown_comp")).Returns((IAppComponent?)null);

        var result = await _sut.ExecuteAsync(SingleStepApp(step));

        Assert.False(result.Success);
        Assert.NotNull(result.ErrorMessage);
    }

    [Fact]
    public async Task Execute_ExecutorThrows_WorkflowFails()
    {
        var step = MakeStep(1, "S1", "comp_err");
        var errMock = new Mock<IAppComponent>();
        errMock.Setup(e => e.ExecuteAsync(
                It.IsAny<Dictionary<string, object>>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("component error"));
        _factoryMock.Setup(f => f.GetExecutor("comp_err")).Returns(errMock.Object);

        var result = await _sut.ExecuteAsync(SingleStepApp(step));

        Assert.False(result.Success);
        Assert.Contains("component error", result.ErrorMessage);
    }

    // ── ExecuteFromStepAsync ──────────────────────────────────────────────────

    [Fact]
    public async Task ExecuteFromStep_ValidStepId_ExecutesFromThatStep()
    {
        var step1 = MakeStep(1, "S1", "comp_a");
        var step2 = MakeStep(2, "S2", "comp_b");

        var app = new App { Id = 1, Name = "TestApp" };
        app.Steps.Add(step1);
        app.Steps.Add(step2);

        SetupExecutor("comp_b", new() { ["out"] = "ran" });

        var result = await _sut.ExecuteFromStepAsync(app, startStepId: 2);

        Assert.True(result.Success);
        Assert.True(result.StepResults.ContainsKey("S2"));
    }

    [Fact]
    public async Task ExecuteFromStep_InvalidStepId_ReturnsFailed()
    {
        var app = new App { Id = 1, Name = "TestApp" };
        app.Steps.Add(MakeStep(1, "S1", "comp_a"));

        var result = await _sut.ExecuteFromStepAsync(app, startStepId: 999);

        Assert.False(result.Success);
        Assert.Contains("999", result.ErrorMessage);
    }

    // ── Cancellation ──────────────────────────────────────────────────────────

    [Fact]
    public async Task Execute_PreCancelledToken_ExitsBeforeAnyStepRuns()
    {
        // WorkflowExecutor checks !ct.IsCancellationRequested before dequeuing each step.
        // A token cancelled before Execute is called causes the loop to skip immediately.
        var step = MakeStep(1, "S1", "comp_a");
        // Do NOT set up comp_a — Strict mock will fail if GetExecutor is called unexpectedly.
        var cts = new CancellationTokenSource();
        cts.Cancel();

        var result = await _sut.ExecuteAsync(SingleStepApp(step), cancellationToken: cts.Token);

        Assert.True(result.Success);
        Assert.Empty(result.StepResults);
    }

    [Fact]
    public async Task Execute_CancelledDuringStep_ReturnsFailedResult()
    {
        // Mid-execution cancellation: executor respects the token → OperationCanceledException
        // is caught by WorkflowExecutor and sets Success=false.
        var step = MakeStep(1, "S1", "comp_slow");
        var cts = new CancellationTokenSource();
        var execMock = new Mock<IAppComponent>();
        execMock.Setup(e => e.ExecuteAsync(
                It.IsAny<Dictionary<string, object>>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .Returns(async (Dictionary<string, object> _, string _, CancellationToken ct) =>
            {
                await cts.CancelAsync();   // cancel while running
                ct.ThrowIfCancellationRequested();
                return new Dictionary<string, object>();
            });
        _factoryMock.Setup(f => f.GetExecutor("comp_slow")).Returns(execMock.Object);

        var result = await _sut.ExecuteAsync(SingleStepApp(step), cancellationToken: cts.Token);

        Assert.False(result.Success);
        Assert.Contains("cancel", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    // ── Events ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Execute_SingleStep_RaisesStepStartedAndCompleted()
    {
        var step = MakeStep(1, "S1", "comp_a");
        SetupExecutor("comp_a");

        var startedFired = false;
        var completedFired = false;
        _sut.StepStarted += (_, e) => { startedFired = e.StepId == 1; };
        _sut.StepCompleted += (_, e) => { completedFired = e.StepId == 1; };

        await _sut.ExecuteAsync(SingleStepApp(step));

        Assert.True(startedFired);
        Assert.True(completedFired);
    }

    [Fact]
    public async Task Execute_FailingStep_RaisesStepFailed()
    {
        var step = MakeStep(1, "S1", "comp_fail");
        var failMock = new Mock<IAppComponent>();
        failMock.Setup(e => e.ExecuteAsync(
                It.IsAny<Dictionary<string, object>>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new Exception("boom"));
        _factoryMock.Setup(f => f.GetExecutor("comp_fail")).Returns(failMock.Object);

        var failedFired = false;
        _sut.StepFailed += (_, e) => { failedFired = e.StepId == 1; };

        await _sut.ExecuteAsync(SingleStepApp(step));

        Assert.True(failedFired);
    }

    // ── Initial variables ─────────────────────────────────────────────────────

    [Fact]
    public async Task Execute_WithInitialVariables_VariablesAvailableInResult()
    {
        var step = MakeStep(1, "S1", "comp_a");
        SetupExecutor("comp_a");

        var result = await _sut.ExecuteAsync(
            SingleStepApp(step),
            initialVariables: new() { ["userId"] = (object?)"abc123" });

        Assert.Equal("abc123", result.Variables["userId"]);
    }

    // ── Duration ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task Execute_RecordsDuration()
    {
        var step = MakeStep(1, "S1", "comp_a");
        SetupExecutor("comp_a");

        var result = await _sut.ExecuteAsync(SingleStepApp(step));

        Assert.True(result.Duration >= TimeSpan.Zero);
    }
}

/// <summary>Extension to allow fluent .Tap() on Mock for inline setup chaining.</summary>
file static class MockExtensions
{
    public static Mock<T> Tap<T>(this Mock<T> mock, Action<Mock<T>> action) where T : class
    {
        action(mock);
        return mock;
    }
}
