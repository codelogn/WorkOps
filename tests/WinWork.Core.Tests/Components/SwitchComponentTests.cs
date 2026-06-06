using WinWork.Core.Components;

namespace WinWork.Core.Tests.Components;

/// <summary>
/// SwitchComponent — routes execution based on a value (switch/case).
/// Input key: "value". Config keys: Cases (dict), DefaultOutput (PascalCase).
/// Outputs: "output", "matchedCase", "inputValue".
/// </summary>
public class SwitchComponentTests
{
    private const string CasesConfig =
        """{"Cases":{"a":"Apple","b":"Banana"},"DefaultOutput":"none"}""";

    [Fact]
    public async Task Switch_MatchingCase_ReturnsThatOutput()
    {
        var outputs = await new SwitchComponent().ExecuteAsync(
            new() { ["value"] = "a" }, CasesConfig, default);
        Assert.Equal("Apple", outputs["output"]);
        Assert.Equal("a", outputs["matchedCase"]);
    }

    [Fact]
    public async Task Switch_MatchIsCaseInsensitive()
    {
        var outputs = await new SwitchComponent().ExecuteAsync(
            new() { ["value"] = "B" }, CasesConfig, default);
        Assert.Equal("Banana", outputs["output"]);
        Assert.Equal("b", outputs["matchedCase"]);
    }

    [Fact]
    public async Task Switch_NoMatch_UsesDefaultOutput()
    {
        var outputs = await new SwitchComponent().ExecuteAsync(
            new() { ["value"] = "z" }, CasesConfig, default);
        Assert.Equal("none", outputs["output"]);
        Assert.Equal("default", outputs["matchedCase"]);
    }

    [Fact]
    public async Task Switch_EmptyCases_FallsBackToDefault()
    {
        var outputs = await new SwitchComponent().ExecuteAsync(
            new() { ["value"] = "a" },
            """{"DefaultOutput":"fallback"}""", default);
        Assert.Equal("fallback", outputs["output"]);
        Assert.Equal("default", outputs["matchedCase"]);
    }

    [Fact]
    public async Task Switch_NoDefaultOutput_ReturnsEmptyStringOnNoMatch()
    {
        var outputs = await new SwitchComponent().ExecuteAsync(
            new() { ["value"] = "z" },
            """{"Cases":{"a":"Apple"}}""", default);
        Assert.Equal(string.Empty, outputs["output"]);
    }

    [Fact]
    public async Task Switch_MissingValueInput_TreatedAsEmptyString()
    {
        var outputs = await new SwitchComponent().ExecuteAsync(
            new(), CasesConfig, default);
        Assert.Equal(string.Empty, outputs["inputValue"]);
        Assert.Equal("default", outputs["matchedCase"]);
    }

    [Fact]
    public async Task Switch_EchoesInputValue()
    {
        var outputs = await new SwitchComponent().ExecuteAsync(
            new() { ["value"] = "a" }, CasesConfig, default);
        Assert.Equal("a", outputs["inputValue"]);
    }
}
