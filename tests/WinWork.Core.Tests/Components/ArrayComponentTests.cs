using WinWork.Core.Components;

namespace WinWork.Core.Tests.Components;

public class ArrayComponentTests
{
    // ── ArrayFilterComponent ──────────────────────────────────────────────────

    [Fact]
    public async Task ArrayFilter_RemovesNullItems()
    {
        var inputs = new Dictionary<string, object>
        {
            ["array"] = new List<object?> { "a", null, "b", null } as IEnumerable<object>
        };
        var outputs = await new ArrayFilterComponent().ExecuteAsync(inputs!, "{}", default);
        Assert.Equal(2, (int)outputs["count"]);
    }

    [Fact]
    public async Task ArrayFilter_RemovesWhitespaceOnlyStrings()
    {
        var inputs = new Dictionary<string, object>
        {
            ["array"] = new List<object> { "hello", "   ", "", "world" }
        };
        var outputs = await new ArrayFilterComponent().ExecuteAsync(inputs, "{}", default);
        Assert.Equal(2, (int)outputs["count"]);
    }

    [Fact]
    public async Task ArrayFilter_AllValid_CountMatchesInput()
    {
        var inputs = new Dictionary<string, object>
        {
            ["array"] = new List<object> { "a", "b", "c" }
        };
        var outputs = await new ArrayFilterComponent().ExecuteAsync(inputs, "{}", default);
        Assert.Equal(3, (int)outputs["count"]);
        Assert.Equal(3, (int)outputs["originalCount"]);
    }

    [Fact]
    public async Task ArrayFilter_EmptyArray_ReturnsZeroCount()
    {
        var inputs = new Dictionary<string, object>
        {
            ["array"] = new List<object>()
        };
        var outputs = await new ArrayFilterComponent().ExecuteAsync(inputs, "{}", default);
        Assert.Equal(0, (int)outputs["count"]);
    }

    [Fact]
    public async Task ArrayFilter_MissingKey_ReturnsZeroCount()
    {
        var outputs = await new ArrayFilterComponent().ExecuteAsync(new(), "{}", default);
        Assert.Equal(0, (int)outputs["count"]);
    }

    [Fact]
    public async Task ArrayFilter_OriginalCount_ReflectsInputSizeBeforeFiltering()
    {
        var inputs = new Dictionary<string, object>
        {
            ["array"] = new List<object?> { "a", null, "b" } as IEnumerable<object>
        };
        var outputs = await new ArrayFilterComponent().ExecuteAsync(inputs!, "{}", default);
        Assert.Equal(3, (int)outputs["originalCount"]);
        Assert.Equal(2, (int)outputs["count"]);
    }

    // ── ArrayJoinComponent ────────────────────────────────────────────────────
    // Config key: Separator (PascalCase). Default separator is ", ".

    [Fact]
    public async Task ArrayJoin_DefaultSeparator_JoinsWithCommaSpace()
    {
        var inputs = new Dictionary<string, object>
        {
            ["array"] = new List<object> { "a", "b", "c" }
        };
        var outputs = await new ArrayJoinComponent().ExecuteAsync(inputs, "{}", default);
        Assert.Equal("a, b, c", outputs["result"]);
    }

    [Fact]
    public async Task ArrayJoin_PipeSeparator_JoinsWithPipe()
    {
        var inputs = new Dictionary<string, object>
        {
            ["array"] = new List<object> { "x", "y", "z" }
        };
        var outputs = await new ArrayJoinComponent().ExecuteAsync(
            inputs, """{"Separator":"|"}""", default);
        Assert.Equal("x|y|z", outputs["result"]);
    }

    [Fact]
    public async Task ArrayJoin_EmptySeparator_ConcatenatesDirectly()
    {
        var inputs = new Dictionary<string, object>
        {
            ["array"] = new List<object> { "foo", "bar" }
        };
        var outputs = await new ArrayJoinComponent().ExecuteAsync(
            inputs, """{"Separator":""}""", default);
        Assert.Equal("foobar", outputs["result"]);
    }

    [Fact]
    public async Task ArrayJoin_SingleElement_ReturnsJustThatElement()
    {
        var inputs = new Dictionary<string, object>
        {
            ["array"] = new List<object> { "only" }
        };
        var outputs = await new ArrayJoinComponent().ExecuteAsync(inputs, "{}", default);
        Assert.Equal("only", outputs["result"]);
    }

    [Fact]
    public async Task ArrayJoin_MissingKey_ReturnsEmptyString()
    {
        var outputs = await new ArrayJoinComponent().ExecuteAsync(new(), "{}", default);
        Assert.Equal("", outputs["result"]);
    }

    [Fact]
    public async Task ArrayJoin_OutputsItemCount()
    {
        var inputs = new Dictionary<string, object>
        {
            ["array"] = new List<object> { "a", "b", "c" }
        };
        var outputs = await new ArrayJoinComponent().ExecuteAsync(inputs, "{}", default);
        Assert.Equal(3, (int)outputs["itemCount"]);
    }

    // ── ArrayMapComponent ─────────────────────────────────────────────────────
    // Input key: "items". Config keys: Template, AsString (PascalCase).
    // Template replacement only returned when AsString=true; otherwise returns original item.

    [Fact]
    public async Task ArrayMap_DefaultConfig_ReturnsItemsUnchanged()
    {
        var inputs = new Dictionary<string, object>
        {
            ["items"] = new List<object> { "foo", "bar" }
        };
        var outputs = await new ArrayMapComponent().ExecuteAsync(inputs, "{}", default);
        var mapped = (object[])outputs["mapped"];
        Assert.Equal(2, mapped.Length);
        Assert.Equal("foo", mapped[0]);
    }

    [Fact]
    public async Task ArrayMap_WithTemplateAndAsString_WrapsEachItem()
    {
        var inputs = new Dictionary<string, object>
        {
            ["items"] = new List<object> { "apple", "banana" }
        };
        var outputs = await new ArrayMapComponent().ExecuteAsync(
            inputs, """{"Template":"[{{item}}]","AsString":true}""", default);
        var mapped = (object[])outputs["mapped"];
        Assert.Equal("[apple]", mapped[0]);
        Assert.Equal("[banana]", mapped[1]);
    }

    [Fact]
    public async Task ArrayMap_EmptyInput_ReturnsEmptyMapped()
    {
        var inputs = new Dictionary<string, object>
        {
            ["items"] = new List<object>()
        };
        var outputs = await new ArrayMapComponent().ExecuteAsync(inputs, "{}", default);
        Assert.Equal(0, (int)outputs["count"]);
    }

    [Fact]
    public async Task ArrayMap_MissingInput_ReturnsEmptyMapped()
    {
        var outputs = await new ArrayMapComponent().ExecuteAsync(new(), "{}", default);
        Assert.Equal(0, (int)outputs["count"]);
    }

    [Fact]
    public async Task ArrayMap_OutputsCorrectCount()
    {
        var inputs = new Dictionary<string, object>
        {
            ["items"] = new List<object> { "x", "y", "z" }
        };
        var outputs = await new ArrayMapComponent().ExecuteAsync(inputs, "{}", default);
        Assert.Equal(3, (int)outputs["count"]);
    }

    // ── ArrayReverseComponent ─────────────────────────────────────────────────
    // Input key: "items". Output: "reversed" (string[]), "count".

    [Fact]
    public async Task ArrayReverse_ReversesOrder()
    {
        var inputs = new Dictionary<string, object>
        {
            ["items"] = new List<object> { "a", "b", "c" }
        };
        var outputs = await new ArrayReverseComponent().ExecuteAsync(inputs, "{}", default);
        var reversed = (string[])outputs["reversed"];
        Assert.Equal(new[] { "c", "b", "a" }, reversed);
    }

    [Fact]
    public async Task ArrayReverse_OutputsCount()
    {
        var inputs = new Dictionary<string, object>
        {
            ["items"] = new List<object> { "a", "b" }
        };
        var outputs = await new ArrayReverseComponent().ExecuteAsync(inputs, "{}", default);
        Assert.Equal(2, (int)outputs["count"]);
    }

    [Fact]
    public async Task ArrayReverse_MissingItems_ReturnsEmpty()
    {
        var outputs = await new ArrayReverseComponent().ExecuteAsync(new(), "{}", default);
        Assert.Equal(0, (int)outputs["count"]);
    }

    // ── ArrayUniqueComponent ──────────────────────────────────────────────────
    // Input key: "items". Output: "unique" (string[]), "count". Config: Stringify (default true).

    [Fact]
    public async Task ArrayUnique_RemovesDuplicates()
    {
        var inputs = new Dictionary<string, object>
        {
            ["items"] = new List<object> { "a", "b", "a", "c", "b" }
        };
        var outputs = await new ArrayUniqueComponent().ExecuteAsync(inputs, "{}", default);
        var unique = (string[])outputs["unique"];
        Assert.Equal(3, unique.Length);
        Assert.Equal(new[] { "a", "b", "c" }, unique);
    }

    [Fact]
    public async Task ArrayUnique_AllDistinct_CountUnchanged()
    {
        var inputs = new Dictionary<string, object>
        {
            ["items"] = new List<object> { "x", "y", "z" }
        };
        var outputs = await new ArrayUniqueComponent().ExecuteAsync(inputs, "{}", default);
        Assert.Equal(3, (int)outputs["count"]);
    }

    [Fact]
    public async Task ArrayUnique_MissingItems_ReturnsEmpty()
    {
        var outputs = await new ArrayUniqueComponent().ExecuteAsync(new(), "{}", default);
        Assert.Equal(0, (int)outputs["count"]);
    }

    // ── AppendToArrayComponent ────────────────────────────────────────────────
    // Config: VariableName (default "array"), Value. Input "value" overrides config Value.
    // Outputs: [VariableName], "array" (List<object>), "length".

    [Fact]
    public async Task AppendToArray_AppendsInputValue()
    {
        var inputs = new Dictionary<string, object>
        {
            ["myList"] = new List<object> { "a", "b" },
            ["value"] = "c"
        };
        var outputs = await new AppendToArrayComponent().ExecuteAsync(
            inputs, """{"VariableName":"myList"}""", default);
        var array = (List<object>)outputs["array"];
        Assert.Equal(3, array.Count);
        Assert.Equal("c", array[2]);
        Assert.Equal(3, (int)outputs["length"]);
    }

    [Fact]
    public async Task AppendToArray_MissingArray_InitializesNewList()
    {
        var inputs = new Dictionary<string, object> { ["value"] = "first" };
        var outputs = await new AppendToArrayComponent().ExecuteAsync(
            inputs, """{"VariableName":"items"}""", default);
        var array = (List<object>)outputs["array"];
        Assert.Single(array);
        Assert.Equal("first", array[0]);
    }

    [Fact]
    public async Task AppendToArray_UsesConfigValueWhenNoInputValue()
    {
        var inputs = new Dictionary<string, object>
        {
            ["items"] = new List<object> { "x" }
        };
        var outputs = await new AppendToArrayComponent().ExecuteAsync(
            inputs, """{"VariableName":"items","Value":"fromConfig"}""", default);
        var array = (List<object>)outputs["array"];
        Assert.Equal(2, array.Count);
        Assert.Equal("fromConfig", array[1]);
    }

    [Fact]
    public async Task AppendToArray_OutputsUnderVariableNameKey()
    {
        var inputs = new Dictionary<string, object> { ["value"] = "v" };
        var outputs = await new AppendToArrayComponent().ExecuteAsync(
            inputs, """{"VariableName":"queue"}""", default);
        Assert.True(outputs.ContainsKey("queue"));
    }
}
