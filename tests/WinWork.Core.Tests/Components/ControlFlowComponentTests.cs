using WinWork.Core.Components;

namespace WinWork.Core.Tests.Components;

/// <summary>
/// Control-flow components: WaitComponent and LoopComponent (metadata-only loop).
/// Config keys PascalCase. LoopComponent has an optional ILogger ctor (pass null).
/// </summary>
public class ControlFlowComponentTests
{
    // ── WaitComponent ─────────────────────────────────────────────────────────
    // Config: Seconds (default 1). Outputs: "waited" (bool), "duration" (int seconds).

    [Fact]
    public async Task Wait_ZeroSeconds_CompletesAndReportsWaited()
    {
        var outputs = await new WaitComponent().ExecuteAsync(
            new(), """{"Seconds":0}""", default);
        Assert.True((bool)outputs["waited"]);
        Assert.Equal(0, (int)outputs["duration"]);
    }

    [Fact]
    public async Task Wait_PreCancelledToken_Throws()
    {
        var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new WaitComponent().ExecuteAsync(new(), """{"Seconds":0}""", cts.Token));
    }

    // ── LoopComponent ─────────────────────────────────────────────────────────
    // Config: Mode ("foreach" default | "count"), Count (default 10). Input "items" for foreach.
    // Outputs: "totalCount", "index", "completed", "item".

    [Fact]
    public async Task Loop_ForeachMode_TotalCountMatchesItemCount()
    {
        var inputs = new Dictionary<string, object>
        {
            ["items"] = new List<object> { "a", "b", "c" }
        };
        var outputs = await new LoopComponent(null).ExecuteAsync(
            inputs, """{"Mode":"foreach"}""", default);
        Assert.Equal(3, (int)outputs["totalCount"]);
    }

    [Fact]
    public async Task Loop_CountMode_UsesConfiguredCount()
    {
        var outputs = await new LoopComponent(null).ExecuteAsync(
            new(), """{"Mode":"count","Count":5}""", default);
        Assert.Equal(5, (int)outputs["totalCount"]);
    }

    [Fact]
    public async Task Loop_ForeachMode_NoItems_TotalCountZero()
    {
        var outputs = await new LoopComponent(null).ExecuteAsync(
            new(), """{"Mode":"foreach"}""", default);
        Assert.Equal(0, (int)outputs["totalCount"]);
    }

    [Fact]
    public async Task Loop_InitialIndexZeroAndNotCompleted()
    {
        var inputs = new Dictionary<string, object>
        {
            ["items"] = new List<object> { "x" }
        };
        var outputs = await new LoopComponent(null).ExecuteAsync(
            inputs, """{"Mode":"foreach"}""", default);
        Assert.Equal(0, (int)outputs["index"]);
        Assert.False((bool)outputs["completed"]);
    }

    [Fact]
    public async Task Loop_ForeachMode_FirstItemExposed()
    {
        var inputs = new Dictionary<string, object>
        {
            ["items"] = new List<object> { "first", "second" }
        };
        var outputs = await new LoopComponent(null).ExecuteAsync(
            inputs, """{"Mode":"foreach"}""", default);
        Assert.Equal("first", outputs["item"]);
    }
}
