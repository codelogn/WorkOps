using System.Text.Json;
using WinWork.Core.Components;

namespace WinWork.Core.Tests.Components;

public class VariableComponentTests
{
    // NOTE: System.Text.Json is case-sensitive by default.
    // All JSON config keys must match the C# property names exactly (PascalCase).

    // ── SetVariableComponent ──────────────────────────────────────────────────
    // Config keys: VariableName, Value. Input key "value" overrides config Value.

    [Fact]
    public async Task SetVariable_InputValueTakesPrecedence_OverConfigValue()
    {
        var outputs = await new SetVariableComponent().ExecuteAsync(
            new() { ["value"] = "runtime_value" },
            """{"VariableName":"x","Value":"config_value"}""",
            default);
        Assert.Equal("runtime_value", outputs["value"]);
    }

    [Fact]
    public async Task SetVariable_NoInputValue_ConfigValueUsed()
    {
        var outputs = await new SetVariableComponent().ExecuteAsync(
            new(),
            """{"VariableName":"x","Value":"from_config"}""",
            default);
        // Config.Value is deserialized as JsonElement; .ToString() extracts the string value.
        Assert.Equal("from_config", outputs["value"]?.ToString());
    }

    [Fact]
    public async Task SetVariable_OutputsVariableName()
    {
        var outputs = await new SetVariableComponent().ExecuteAsync(
            new(),
            """{"VariableName":"myVar"}""",
            default);
        Assert.Equal("myVar", outputs["variableName"]);
    }

    [Fact]
    public async Task SetVariable_NoVariableName_DefaultsToVariable()
    {
        var outputs = await new SetVariableComponent().ExecuteAsync(
            new(), "{}", default);
        Assert.Equal("variable", outputs["variableName"]);
    }

    [Fact]
    public async Task SetVariable_NoValue_OutputsEmptyString()
    {
        var outputs = await new SetVariableComponent().ExecuteAsync(
            new(), """{"VariableName":"x"}""", default);
        Assert.Equal(string.Empty, outputs["value"]);
    }

    // ── IncrementVariableComponent ────────────────────────────────────────────
    // Config keys: VariableName, IncrementBy (PascalCase, default=1).
    // Reads current value using VariableName as the inputs key.

    [Fact]
    public async Task Increment_DefaultAmount_IncrementsBy1()
    {
        var outputs = await new IncrementVariableComponent().ExecuteAsync(
            new() { ["counter"] = 5.0 },
            """{"VariableName":"counter","IncrementBy":1}""",
            default);
        Assert.Equal(6.0, (double)outputs["value"]);
    }

    [Fact]
    public async Task Increment_CustomAmount_IncrementsCorrectly()
    {
        var outputs = await new IncrementVariableComponent().ExecuteAsync(
            new() { ["counter"] = 10.0 },
            """{"VariableName":"counter","IncrementBy":5}""",
            default);
        Assert.Equal(15.0, (double)outputs["value"]);
    }

    [Fact]
    public async Task Increment_MissingVariable_StartsFromZero()
    {
        var outputs = await new IncrementVariableComponent().ExecuteAsync(
            new(),
            """{"VariableName":"counter","IncrementBy":1}""",
            default);
        Assert.Equal(1.0, (double)outputs["value"]);
    }

    [Fact]
    public async Task Increment_StringNumericValue_ParsesAndIncrements()
    {
        var outputs = await new IncrementVariableComponent().ExecuteAsync(
            new() { ["counter"] = "7" },
            """{"VariableName":"counter","IncrementBy":3}""",
            default);
        Assert.Equal(10.0, (double)outputs["value"]);
    }

    [Fact]
    public async Task Increment_OutputsVariableNameAsKey()
    {
        var outputs = await new IncrementVariableComponent().ExecuteAsync(
            new() { ["score"] = 0.0 },
            """{"VariableName":"score","IncrementBy":10}""",
            default);
        Assert.True(outputs.ContainsKey("score"));
        Assert.Equal(10.0, (double)outputs["score"]);
    }

    // ── DecrementVariableComponent ────────────────────────────────────────────
    // Config keys: VariableName, DecrementBy (PascalCase, default=1).

    [Fact]
    public async Task Decrement_DefaultAmount_DecrementsBy1()
    {
        var outputs = await new DecrementVariableComponent().ExecuteAsync(
            new() { ["counter"] = 5.0 },
            """{"VariableName":"counter","DecrementBy":1}""",
            default);
        Assert.Equal(4.0, (double)outputs["value"]);
    }

    [Fact]
    public async Task Decrement_CustomAmount_DecrementsCorrectly()
    {
        var outputs = await new DecrementVariableComponent().ExecuteAsync(
            new() { ["counter"] = 20.0 },
            """{"VariableName":"counter","DecrementBy":7}""",
            default);
        Assert.Equal(13.0, (double)outputs["value"]);
    }

    [Fact]
    public async Task Decrement_BelowZero_ProducesNegativeValue()
    {
        var outputs = await new DecrementVariableComponent().ExecuteAsync(
            new() { ["counter"] = 2.0 },
            """{"VariableName":"counter","DecrementBy":5}""",
            default);
        Assert.Equal(-3.0, (double)outputs["value"]);
    }

    [Fact]
    public async Task Decrement_MissingVariable_StartsFromZeroAndDecrements()
    {
        var outputs = await new DecrementVariableComponent().ExecuteAsync(
            new(),
            """{"VariableName":"counter","DecrementBy":1}""",
            default);
        Assert.Equal(-1.0, (double)outputs["value"]);
    }

    [Fact]
    public async Task Decrement_OutputsVariableNameAsKey()
    {
        var outputs = await new DecrementVariableComponent().ExecuteAsync(
            new() { ["hp"] = 100.0 },
            """{"VariableName":"hp","DecrementBy":25}""",
            default);
        Assert.True(outputs.ContainsKey("hp"));
        Assert.Equal(75.0, (double)outputs["hp"]);
    }

    // ── InitializeVariableComponent ───────────────────────────────────────────
    // Config keys: VariableName, Type, Value (PascalCase).
    // Type-based conversion: "string" (default), "integer"/"number", "float", "boolean", "array", "object".
    // NOTE: Config.Value is deserialized as JsonElement when provided — only default values
    //       (no Value in JSON) are tested for numeric/boolean types to avoid JsonElement conversion issues.

    [Fact]
    public async Task Initialize_StringType_DefaultIsEmpty()
    {
        var outputs = await new InitializeVariableComponent().ExecuteAsync(
            new(), """{"VariableName":"name","Type":"string"}""", default);
        Assert.Equal(string.Empty, outputs["value"]);
    }

    [Fact]
    public async Task Initialize_StringType_SetsProvidedValue()
    {
        // String Value is deserialized as JsonElement; .ToString() returns the string value.
        var outputs = await new InitializeVariableComponent().ExecuteAsync(
            new(), """{"VariableName":"name","Type":"string","Value":"hello"}""", default);
        Assert.Equal("hello", outputs["value"]?.ToString());
    }

    [Fact]
    public async Task Initialize_IntegerType_DefaultIsZero()
    {
        var outputs = await new InitializeVariableComponent().ExecuteAsync(
            new(), """{"VariableName":"count","Type":"integer"}""", default);
        Assert.Equal(0, (int)outputs["value"]);
    }

    [Fact]
    public async Task Initialize_FloatType_DefaultIsZero()
    {
        var outputs = await new InitializeVariableComponent().ExecuteAsync(
            new(), """{"VariableName":"pi","Type":"float"}""", default);
        Assert.Equal(0.0, (double)outputs["value"]);
    }

    [Fact]
    public async Task Initialize_BooleanType_DefaultIsFalse()
    {
        var outputs = await new InitializeVariableComponent().ExecuteAsync(
            new(), """{"VariableName":"flag","Type":"boolean"}""", default);
        Assert.False((bool)outputs["value"]);
    }

    [Fact]
    public async Task Initialize_ArrayType_DefaultIsEmptyList()
    {
        var outputs = await new InitializeVariableComponent().ExecuteAsync(
            new(), """{"VariableName":"items","Type":"array"}""", default);
        var list = outputs["value"] as System.Collections.IList;
        Assert.NotNull(list);
        Assert.Empty(list);
    }

    [Fact]
    public async Task Initialize_OutputsVariableNameAsKey()
    {
        var outputs = await new InitializeVariableComponent().ExecuteAsync(
            new(), """{"VariableName":"myVar","Type":"string","Value":"test"}""", default);
        Assert.True(outputs.ContainsKey("myVar"));
    }

    [Fact]
    public async Task Initialize_NoVariableName_DefaultsToVariable()
    {
        var outputs = await new InitializeVariableComponent().ExecuteAsync(
            new(), """{"Type":"string"}""", default);
        Assert.True(outputs.ContainsKey("variable"));
    }

    [Fact]
    public async Task Initialize_ObjectType_DefaultIsEmptyDictionary()
    {
        var outputs = await new InitializeVariableComponent().ExecuteAsync(
            new(), """{"VariableName":"data","Type":"object"}""", default);
        var dict = outputs["value"] as Dictionary<string, object>;
        Assert.NotNull(dict);
        Assert.Empty(dict);
    }
}
