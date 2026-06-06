using WinWork.Core.Components;

namespace WinWork.Core.Tests.Components;

/// <summary>
/// VariableSetComponent / VariableGetComponent — static set and named retrieval.
/// Config keys PascalCase. Note: object? config values (Value/DefaultValue) deserialize to
/// JsonElement, so assert via .ToString().
/// </summary>
public class VariableAccessComponentTests
{
    // ── VariableSetComponent ──────────────────────────────────────────────────
    // Config: VariableName (default "result"), Value (object?). Output key == VariableName.

    [Fact]
    public async Task VariableSet_OutputsValueUnderVariableNameKey()
    {
        var outputs = await new VariableSetComponent().ExecuteAsync(
            new(), """{"VariableName":"x","Value":"hello"}""", default);
        Assert.True(outputs.ContainsKey("x"));
        Assert.Equal("hello", outputs["x"]?.ToString());
    }

    [Fact]
    public async Task VariableSet_DefaultVariableName_IsResult()
    {
        var outputs = await new VariableSetComponent().ExecuteAsync(
            new(), """{"Value":"v"}""", default);
        Assert.True(outputs.ContainsKey("result"));
        Assert.Equal("v", outputs["result"]?.ToString());
    }

    [Fact]
    public async Task VariableSet_NoValue_OutputsEmptyString()
    {
        var outputs = await new VariableSetComponent().ExecuteAsync(
            new(), """{"VariableName":"x"}""", default);
        Assert.Equal(string.Empty, outputs["x"]);
    }

    // ── VariableGetComponent ──────────────────────────────────────────────────
    // Config: VariableName, DefaultValue (object?). Output: "value".
    // Optional ILogger ctor — pass null.

    [Fact]
    public async Task VariableGet_ExistingVariable_ReturnsValue()
    {
        var outputs = await new VariableGetComponent(null).ExecuteAsync(
            new() { ["x"] = "hi" }, """{"VariableName":"x"}""", default);
        Assert.Equal("hi", outputs["value"]);
    }

    [Fact]
    public async Task VariableGet_MissingVariable_ReturnsDefaultValue()
    {
        var outputs = await new VariableGetComponent(null).ExecuteAsync(
            new(), """{"VariableName":"x","DefaultValue":"def"}""", default);
        Assert.Equal("def", outputs["value"]?.ToString());
    }

    [Fact]
    public async Task VariableGet_MissingVariableNoDefault_ReturnsEmptyString()
    {
        var outputs = await new VariableGetComponent(null).ExecuteAsync(
            new(), """{"VariableName":"x"}""", default);
        Assert.Equal(string.Empty, outputs["value"]);
    }

    [Fact]
    public async Task VariableGet_NumericValue_PreservedAsObject()
    {
        var outputs = await new VariableGetComponent(null).ExecuteAsync(
            new() { ["count"] = 99 }, """{"VariableName":"count"}""", default);
        Assert.Equal(99, outputs["value"]);
    }
}
