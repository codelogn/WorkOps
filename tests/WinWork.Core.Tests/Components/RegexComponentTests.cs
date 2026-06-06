using System.Text.Json;
using WinWork.Core.Components;

namespace WinWork.Core.Tests.Components;

public class RegexComponentTests
{
    // ── RegexMatchComponent ────────────────────────────────────────────────────

    private static Task<Dictionary<string, object>> RunMatch(string text, string pattern, bool ignoreCase = true) =>
        new RegexMatchComponent().ExecuteAsync(
            new Dictionary<string, object> { ["text"] = text },
            JsonSerializer.Serialize(new { Pattern = pattern, IgnoreCase = ignoreCase }));

    [Fact]
    public async Task Match_PatternFound_IsMatchTrue()
    {
        var result = await RunMatch("test123", @"\d+");
        Assert.True((bool)result["isMatch"]);
    }

    [Fact]
    public async Task Match_PatternNotFound_IsMatchFalse()
    {
        var result = await RunMatch("abcdef", @"^\d+$");
        Assert.False((bool)result["isMatch"]);
    }

    [Fact]
    public async Task Match_MultipleMatches_ReturnsAllMatches()
    {
        var result = await RunMatch("abc 123 def 456", @"\d+");
        var matches = (string[])result["matches"];
        Assert.Equal(2, matches.Length);
        Assert.Contains("123", matches);
        Assert.Contains("456", matches);
    }

    [Fact]
    public async Task Match_EmptyPattern_IsMatchFalse()
    {
        var result = await RunMatch("some text", "");
        Assert.False((bool)result["isMatch"]);
    }

    [Fact]
    public async Task Match_CaseInsensitive_MatchesLowercase()
    {
        var result = await RunMatch("HELLO", "hello", ignoreCase: true);
        Assert.True((bool)result["isMatch"]);
    }

    [Fact]
    public async Task Match_CaseSensitive_NoMatchForDifferentCase()
    {
        var result = await RunMatch("HELLO", "hello", ignoreCase: false);
        Assert.False((bool)result["isMatch"]);
    }

    [Fact]
    public async Task Match_FirstMatch_PopulatedCorrectly()
    {
        var result = await RunMatch("abc 123 def", @"\d+");
        Assert.Equal("123", result["firstMatch"]);
    }

    [Fact]
    public async Task Match_NoMatch_FirstMatchIsEmpty()
    {
        var result = await RunMatch("abcdef", @"\d+");
        Assert.Equal(string.Empty, result["firstMatch"]);
    }

    [Fact]
    public async Task Match_EmptyText_IsMatchFalse()
    {
        var result = await RunMatch("", @"\d+");
        Assert.False((bool)result["isMatch"]);
    }

    // ── RegexReplaceComponent ──────────────────────────────────────────────────

    private static Task<Dictionary<string, object>> RunReplace(string text, string pattern, string replace, bool ignoreCase = true) =>
        new RegexReplaceComponent().ExecuteAsync(
            new Dictionary<string, object> { ["text"] = text },
            JsonSerializer.Serialize(new { Pattern = pattern, Replace = replace, IgnoreCase = ignoreCase }));

    [Fact]
    public async Task Replace_MatchingPattern_ReplacesText()
    {
        var result = await RunReplace("Hello World", "World", "There");
        Assert.Equal("Hello There", result["result"]);
    }

    [Fact]
    public async Task Replace_NoMatch_ReturnsOriginalWithCountZero()
    {
        var result = await RunReplace("Hello", @"\d+", "NUM");
        Assert.Equal("Hello", result["result"]);
        Assert.Equal(0, result["count"]);
    }

    [Fact]
    public async Task Replace_EmptyPattern_ReturnsOriginal()
    {
        var result = await RunReplace("Hello", "", "X");
        Assert.Equal("Hello", result["result"]);
    }

    [Fact]
    public async Task Replace_CaseInsensitive_ReplacesRegardlessOfCase()
    {
        var result = await RunReplace("Hello WORLD", "world", "There", ignoreCase: true);
        Assert.Equal("Hello There", result["result"]);
    }
}
