using WinWork.Core.Components;

namespace WinWork.Core.Tests.Components;

public class StringSplitComponentTests
{
    // Input key: "input". Config key: Delimiter (PascalCase). Default delimiter is ",".

    private static Task<Dictionary<string, object>> Run(
        Dictionary<string, object> inputs, string config = "{}")
        => new StringSplitComponent().ExecuteAsync(inputs, config, default);

    // ── Basic splitting ───────────────────────────────────────────────────────

    [Fact]
    public async Task Split_DefaultDelimiter_SplitsByComma()
    {
        var outputs = await Run(new() { ["input"] = "a,b,c" });
        var parts = (string[])outputs["parts"];
        Assert.Equal(3, parts.Length);
        Assert.Equal("a", parts[0]);
        Assert.Equal("b", parts[1]);
        Assert.Equal("c", parts[2]);
    }

    [Fact]
    public async Task Split_PipeDelimiter_SplitsByPipe()
    {
        var outputs = await Run(
            new() { ["input"] = "x|y|z" },
            """{"Delimiter":"|"}""");
        var parts = (string[])outputs["parts"];
        Assert.Equal(3, parts.Length);
        Assert.Equal("x", parts[0]);
    }

    [Fact]
    public async Task Split_PipeDelimiter_ProducesCorrectCount()
    {
        var outputs = await Run(
            new() { ["input"] = "one|two|three|four" },
            """{"Delimiter":"|"}""");
        Assert.Equal(4, (int)outputs["count"]);
    }

    [Fact]
    public async Task Split_NoDelimiterInString_ReturnsOneElement()
    {
        var outputs = await Run(new() { ["input"] = "nomatches" });
        Assert.Equal(1, (int)outputs["count"]);
    }

    [Fact]
    public async Task Split_EmptyInput_ReturnsOneEmptyElement()
    {
        var outputs = await Run(new() { ["input"] = "" });
        Assert.Equal(1, (int)outputs["count"]);
    }

    [Fact]
    public async Task Split_MissingInput_ReturnsOneEmptyElement()
    {
        var outputs = await Run(new());
        Assert.Equal(1, (int)outputs["count"]);
    }

    // ── First/last parts ─────────────────────────────────────────────────────

    [Fact]
    public async Task Split_ReturnsFirstPart()
    {
        var outputs = await Run(new() { ["input"] = "alpha,beta,gamma" });
        Assert.Equal("alpha", outputs["firstPart"]);
    }

    [Fact]
    public async Task Split_ReturnsLastPart()
    {
        var outputs = await Run(new() { ["input"] = "alpha,beta,gamma" });
        Assert.Equal("gamma", outputs["lastPart"]);
    }

    [Fact]
    public async Task Split_SingleElement_FirstAndLastAreSame()
    {
        var outputs = await Run(new() { ["input"] = "only" });
        Assert.Equal("only", outputs["firstPart"]);
        Assert.Equal("only", outputs["lastPart"]);
    }

    // ── Edge cases ────────────────────────────────────────────────────────────

    [Fact]
    public async Task Split_MultiCharDelimiter_SplitsCorrectly()
    {
        var outputs = await Run(
            new() { ["input"] = "hello::world::foo" },
            """{"Delimiter":"::"}""");
        Assert.Equal(3, (int)outputs["count"]);
    }

    [Fact]
    public async Task Split_ConsecutiveDelimiters_ProducesEmptyMiddlePart()
    {
        var outputs = await Run(new() { ["input"] = "a,,b" });
        Assert.Equal(3, (int)outputs["count"]);
    }
}
