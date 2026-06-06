using System.Text.Json;
using WinWork.Core.Components;

namespace WinWork.Core.Tests.Components;

public class StringComponentTests
{
    // ── StringReplaceComponent ─────────────────────────────────────────────────

    private static Task<Dictionary<string, object>> RunReplace(string text, string search, string replace) =>
        new StringReplaceComponent().ExecuteAsync(
            new Dictionary<string, object> { ["text"] = text },
            JsonSerializer.Serialize(new { Search = search, Replace = replace }));

    [Fact]
    public async Task Replace_ExistingSubstring_Replaces()
    {
        var result = await RunReplace("Hello World", "World", "There");
        Assert.Equal("Hello There", result["result"]);
    }

    [Fact]
    public async Task Replace_EmptySearch_DoesNotModify()
    {
        var result = await RunReplace("Hello World", "", "X");
        Assert.Equal("Hello World", result["result"]);
        Assert.Equal(0, result["count"]);
    }

    [Fact]
    public async Task Replace_MultipleOccurrences_ReplacesAll()
    {
        var result = await RunReplace("aaa", "a", "b");
        Assert.Equal("bbb", result["result"]);
        Assert.Equal(3, result["count"]);
    }

    [Fact]
    public async Task Replace_NoMatch_ReturnsOriginalWithCountZero()
    {
        var result = await RunReplace("Hello", "xyz", "ABC");
        Assert.Equal("Hello", result["result"]);
        Assert.Equal(0, result["count"]);
    }

    [Fact]
    public async Task Replace_MissingTextInput_UsesEmptyString()
    {
        var result = await new StringReplaceComponent().ExecuteAsync(
            new Dictionary<string, object>(),
            JsonSerializer.Serialize(new { Search = "a", Replace = "b" }));
        Assert.Equal("", result["result"]);
    }

    // ── StringConcatComponent ──────────────────────────────────────────────────

    private static Task<Dictionary<string, object>> RunConcat(string? s1, string? s2, string? s3, string separator) =>
        new StringConcatComponent().ExecuteAsync(
            new Dictionary<string, object>
            {
                ["string1"] = s1 ?? (object)string.Empty,
                ["string2"] = s2 ?? (object)string.Empty,
                ["string3"] = s3 ?? (object)string.Empty
            }.Where(kv => kv.Value != null).ToDictionary(kv => kv.Key, kv => kv.Value),
            JsonSerializer.Serialize(new { Separator = separator }));

    [Fact]
    public async Task Concat_TwoStringsWithSeparator_JoinsCorrectly()
    {
        var result = await new StringConcatComponent().ExecuteAsync(
            new Dictionary<string, object> { ["string1"] = "Hello", ["string2"] = "World" },
            JsonSerializer.Serialize(new { Separator = " " }));
        Assert.Equal("Hello World", result["result"]);
    }

    [Fact]
    public async Task Concat_EmptySeparator_ConcatenatesDirect()
    {
        var result = await new StringConcatComponent().ExecuteAsync(
            new Dictionary<string, object> { ["string1"] = "Hello", ["string2"] = "World" },
            JsonSerializer.Serialize(new { Separator = "" }));
        Assert.Equal("HelloWorld", result["result"]);
    }

    [Fact]
    public async Task Concat_ThreeStrings_AllIncluded()
    {
        var result = await new StringConcatComponent().ExecuteAsync(
            new Dictionary<string, object> { ["string1"] = "A", ["string2"] = "B", ["string3"] = "C" },
            JsonSerializer.Serialize(new { Separator = "-" }));
        Assert.Equal("A-B-C", result["result"]);
    }

    [Fact]
    public async Task Concat_NoInputs_ReturnsEmpty()
    {
        var result = await new StringConcatComponent().ExecuteAsync(
            new Dictionary<string, object>(),
            JsonSerializer.Serialize(new { Separator = "," }));
        Assert.Equal("", result["result"]);
    }

    [Fact]
    public async Task Concat_ResultLengthIsCorrect()
    {
        var result = await new StringConcatComponent().ExecuteAsync(
            new Dictionary<string, object> { ["string1"] = "Hello", ["string2"] = "World" },
            JsonSerializer.Serialize(new { Separator = " " }));
        Assert.Equal(11, result["length"]);
    }

    // ── StringToUpperComponent ─────────────────────────────────────────────────

    [Fact]
    public async Task ToUpper_LowercaseInput_ReturnsAllUppercase()
    {
        var result = await new StringToUpperComponent().ExecuteAsync(
            new Dictionary<string, object> { ["text"] = "hello world" },
            "{}");
        Assert.Equal("HELLO WORLD", result["result"]);
    }

    [Fact]
    public async Task ToUpper_MixedCase_AllUppercase()
    {
        var result = await new StringToUpperComponent().ExecuteAsync(
            new Dictionary<string, object> { ["text"] = "Hello World" },
            "{}");
        Assert.Equal("HELLO WORLD", result["result"]);
    }

    [Fact]
    public async Task ToUpper_MissingInput_UsedFallback()
    {
        var result = await new StringToUpperComponent().ExecuteAsync(
            new Dictionary<string, object>(),
            JsonSerializer.Serialize(new { Fallback = "default" }));
        Assert.Equal("DEFAULT", result["result"]);
    }

    // ── StringToLowerComponent ─────────────────────────────────────────────────

    [Fact]
    public async Task ToLower_UppercaseInput_ReturnsAllLowercase()
    {
        var result = await new StringToLowerComponent().ExecuteAsync(
            new Dictionary<string, object> { ["text"] = "HELLO WORLD" },
            "{}");
        Assert.Equal("hello world", result["result"]);
    }

    // ── StringTrimComponent ────────────────────────────────────────────────────

    [Fact]
    public async Task Trim_WhitespacePadded_BothSides_RemovesWhitespace()
    {
        var result = await new StringTrimComponent().ExecuteAsync(
            new Dictionary<string, object> { ["text"] = "  hello  " },
            "{}");
        Assert.Equal("hello", result["result"]);
    }

    [Fact]
    public async Task Trim_StartMode_RemovesLeadingOnly()
    {
        var result = await new StringTrimComponent().ExecuteAsync(
            new Dictionary<string, object> { ["text"] = "  hello  " },
            JsonSerializer.Serialize(new { Mode = "start" }));
        Assert.Equal("hello  ", result["result"]);
    }

    [Fact]
    public async Task Trim_EndMode_RemovesTrailingOnly()
    {
        var result = await new StringTrimComponent().ExecuteAsync(
            new Dictionary<string, object> { ["text"] = "  hello  " },
            JsonSerializer.Serialize(new { Mode = "end" }));
        Assert.Equal("  hello", result["result"]);
    }

    [Fact]
    public async Task Trim_NoWhitespace_ReturnsUnchanged()
    {
        var result = await new StringTrimComponent().ExecuteAsync(
            new Dictionary<string, object> { ["text"] = "hello" },
            "{}");
        Assert.Equal("hello", result["result"]);
    }

    // ── AppendToStringComponent ────────────────────────────────────────────────
    // Config: VariableName (default "text"), Value, Separator. Input "value" overrides config Value.
    // Current value is read from inputs[VariableName]. Outputs: [VariableName], "value", "length".

    [Fact]
    public async Task AppendToString_ConcatenatesInputValue()
    {
        var result = await new AppendToStringComponent().ExecuteAsync(
            new Dictionary<string, object> { ["msg"] = "Hello", ["value"] = " World" },
            JsonSerializer.Serialize(new { VariableName = "msg" }));
        Assert.Equal("Hello World", result["value"]);
    }

    [Fact]
    public async Task AppendToString_WithSeparator_InsertsBetweenNonEmptyParts()
    {
        var result = await new AppendToStringComponent().ExecuteAsync(
            new Dictionary<string, object> { ["csv"] = "a", ["value"] = "b" },
            JsonSerializer.Serialize(new { VariableName = "csv", Separator = "," }));
        Assert.Equal("a,b", result["value"]);
    }

    [Fact]
    public async Task AppendToString_EmptyCurrent_NoLeadingSeparator()
    {
        var result = await new AppendToStringComponent().ExecuteAsync(
            new Dictionary<string, object> { ["value"] = "first" },
            JsonSerializer.Serialize(new { VariableName = "csv", Separator = "," }));
        Assert.Equal("first", result["value"]);
    }

    [Fact]
    public async Task AppendToString_UsesConfigValueWhenNoInputValue()
    {
        var result = await new AppendToStringComponent().ExecuteAsync(
            new Dictionary<string, object> { ["text"] = "ab" },
            JsonSerializer.Serialize(new { VariableName = "text", Value = "c" }));
        Assert.Equal("abc", result["value"]);
    }

    [Fact]
    public async Task AppendToString_OutputsLength()
    {
        var result = await new AppendToStringComponent().ExecuteAsync(
            new Dictionary<string, object> { ["text"] = "ab", ["value"] = "cd" },
            JsonSerializer.Serialize(new { VariableName = "text" }));
        Assert.Equal(4, (int)result["length"]);
    }
}
