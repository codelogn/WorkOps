using System.Text.Json;
using WinWork.Core.Components;

namespace WinWork.Core.Tests.Components;

public class JsonParseComponentTests
{
    private static Task<Dictionary<string, object>> Run(string? jsonInput, string configJson) =>
        new JsonParseComponent().ExecuteAsync(
            string.IsNullOrWhiteSpace(jsonInput)
                ? new Dictionary<string, object>()
                : new Dictionary<string, object> { ["json"] = jsonInput },
            configJson);

    [Fact]
    public async Task Execute_ValidJson_SuccessTrue()
    {
        var result = await Run(@"{""name"":""Alice""}", "{}");
        Assert.True((bool)result["success"]);
    }

    [Fact]
    public async Task Execute_InvalidJson_SuccessFalse()
    {
        var result = await Run("NOT_JSON", "{}");
        Assert.False((bool)result["success"]);
    }

    [Fact]
    public async Task Execute_EmptyInput_SuccessFalse()
    {
        var result = await Run(null, "{}");
        Assert.False((bool)result["success"]);
    }

    [Fact]
    public async Task Execute_ExtractSinglePath_ReturnsValue()
    {
        var config = JsonSerializer.Serialize(new
        {
            Extractions = new[]
            {
                new { OutputName = "firstName", JsonPath = "$.name", DefaultValue = "" }
            }
        });
        var result = await Run(@"{""name"":""Alice""}", config);
        Assert.Equal("Alice", result["firstName"]);
    }

    [Fact]
    public async Task Execute_PathNotFound_UsesDefault()
    {
        var config = JsonSerializer.Serialize(new
        {
            Extractions = new[]
            {
                new { OutputName = "missing", JsonPath = "$.doesNotExist", DefaultValue = "fallback" }
            }
        });
        var result = await Run(@"{""name"":""Alice""}", config);
        Assert.Equal("fallback", result["missing"]);
    }

    [Fact]
    public async Task Execute_NoExtractionConfigured_FlattensTopLevel()
    {
        var result = await Run(@"{""foo"":""bar"",""num"":42}", "{}");
        Assert.True((bool)result["success"]);
        Assert.True(result.ContainsKey("foo") || result.ContainsKey("parsed"));
    }

    [Fact]
    public async Task Execute_LegacyPathExtraction_ReturnsObject()
    {
        var config = JsonSerializer.Serialize(new { Path = "$.name" });
        var result = await Run(@"{""name"":""Bob""}", config);
        Assert.True((bool)result["success"]);
        Assert.True(result.ContainsKey("object"));
    }

    [Fact]
    public async Task Execute_ExtractMultiplePaths_ReturnsAllValues()
    {
        var config = JsonSerializer.Serialize(new
        {
            Extractions = new[]
            {
                new { OutputName = "first", JsonPath = "$.first", DefaultValue = "" },
                new { OutputName = "last", JsonPath = "$.last", DefaultValue = "" }
            }
        });
        var result = await Run(@"{""first"":""Alice"",""last"":""Smith""}", config);
        Assert.Equal("Alice", result["first"]);
        Assert.Equal("Smith", result["last"]);
    }

    [Fact]
    public async Task Execute_ValidJson_ContainsRawJson()
    {
        var json = @"{""x"":1}";
        var result = await Run(json, "{}");
        Assert.True((bool)result["success"]);
        Assert.True(result.ContainsKey("rawJson"));
    }

    [Fact]
    public async Task Execute_InputViaBodyKey_IsAccepted()
    {
        var result = await new JsonParseComponent().ExecuteAsync(
            new Dictionary<string, object> { ["body"] = @"{""key"":""value""}" },
            "{}");
        Assert.True((bool)result["success"]);
    }
}
