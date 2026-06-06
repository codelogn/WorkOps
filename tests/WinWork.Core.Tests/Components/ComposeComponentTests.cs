using WinWork.Core.Components;

namespace WinWork.Core.Tests.Components;

/// <summary>
/// ComposeComponent — fills a template, replacing {{inputKey}} tokens with input values.
/// Config key: Template (PascalCase). Outputs: "output", "length".
/// ComposeComponent has an optional ILogger ctor parameter (pass null).
/// </summary>
public class ComposeComponentTests
{
    private static Task<Dictionary<string, object>> Run(
        Dictionary<string, object> inputs, string config)
        => new ComposeComponent(null).ExecuteAsync(inputs, config, default);

    [Fact]
    public async Task Compose_SingleToken_Replaced()
    {
        var outputs = await Run(
            new() { ["name"] = "Bob" },
            """{"Template":"Hi {{name}}"}""");
        Assert.Equal("Hi Bob", outputs["output"]);
    }

    [Fact]
    public async Task Compose_MultipleTokens_AllReplaced()
    {
        var outputs = await Run(
            new() { ["first"] = "Ada", ["last"] = "Lovelace" },
            """{"Template":"{{first}} {{last}}"}""");
        Assert.Equal("Ada Lovelace", outputs["output"]);
    }

    [Fact]
    public async Task Compose_UnknownToken_LeftLiteral()
    {
        var outputs = await Run(
            new(),
            """{"Template":"value={{missing}}"}""");
        Assert.Equal("value={{missing}}", outputs["output"]);
    }

    [Fact]
    public async Task Compose_NoInputs_TemplateUnchanged()
    {
        var outputs = await Run(
            new(),
            """{"Template":"static text"}""");
        Assert.Equal("static text", outputs["output"]);
    }

    [Fact]
    public async Task Compose_EmptyTemplate_ReturnsEmpty()
    {
        var outputs = await Run(new() { ["x"] = "y" }, """{"Template":""}""");
        Assert.Equal(string.Empty, outputs["output"]);
    }

    [Fact]
    public async Task Compose_NullTemplate_ReturnsEmpty()
    {
        var outputs = await Run(new() { ["x"] = "y" }, "{}");
        Assert.Equal(string.Empty, outputs["output"]);
    }

    [Fact]
    public async Task Compose_OutputsLengthOfResult()
    {
        var outputs = await Run(
            new() { ["v"] = "abc" },
            """{"Template":"[{{v}}]"}""");
        Assert.Equal("[abc]", outputs["output"]);
        Assert.Equal(5, (int)outputs["length"]);
    }

    [Fact]
    public async Task Compose_RepeatedToken_AllOccurrencesReplaced()
    {
        var outputs = await Run(
            new() { ["x"] = "Z" },
            """{"Template":"{{x}}{{x}}{{x}}"}""");
        Assert.Equal("ZZZ", outputs["output"]);
    }
}
