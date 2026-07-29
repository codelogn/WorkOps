using WinWork.Core.Utils;
using Xunit;

namespace WinWork.Core.Tests.Utils;

public class TerminalSearchTests
{
    private static readonly TerminalSearchOptions Literal = new();
    private static readonly TerminalSearchOptions CaseSensitive = new(MatchCase: true);
    private static readonly TerminalSearchOptions WholeWord = new(WholeWord: true);
    private static readonly TerminalSearchOptions Regex = new(UseRegex: true);

    // ── FindAll: literal ───────────────────────────────────────────────────

    [Fact]
    public void FindAll_LiteralMatch_ReturnsRowAndColumn()
    {
        var rows = new[] { "hello world", "nothing here" };

        var matches = TerminalSearch.FindAll(rows, "world", Literal, terminalWidth: 80);

        var match = Assert.Single(matches);
        Assert.Equal(0, match.Row);
        Assert.Equal(6, match.Column);
        Assert.Equal(5, match.Length);
    }

    [Fact]
    public void FindAll_MultipleMatchesPerLine_ReturnsAllInOrder()
    {
        var rows = new[] { "aa bb aa cc aa" };

        var matches = TerminalSearch.FindAll(rows, "aa", Literal, terminalWidth: 80);

        Assert.Equal(3, matches.Count);
        Assert.Equal(new[] { 0, 6, 12 }, matches.Select(m => m.Column).ToArray());
    }

    [Fact]
    public void FindAll_OverlappingCandidates_DoesNotReturnOverlappingMatches()
    {
        // "aaaa" contains "aa" twice without overlap, not three times.
        var matches = TerminalSearch.FindAll(new[] { "aaaa" }, "aa", Literal, terminalWidth: 80);

        Assert.Equal(2, matches.Count);
        Assert.Equal(new[] { 0, 2 }, matches.Select(m => m.Column).ToArray());
    }

    [Fact]
    public void FindAll_CaseInsensitiveByDefault_MatchesRegardlessOfCase()
    {
        var matches = TerminalSearch.FindAll(new[] { "ERROR: failed" }, "error", Literal, terminalWidth: 80);

        Assert.Single(matches);
    }

    [Fact]
    public void FindAll_MatchCase_IgnoresDifferentlyCasedText()
    {
        var matches = TerminalSearch.FindAll(new[] { "ERROR: failed" }, "error", CaseSensitive, terminalWidth: 80);

        Assert.Empty(matches);
    }

    [Fact]
    public void FindAll_MatchesAcrossMultipleRows_CarriesRowIndex()
    {
        var rows = new[] { "a hit here", "b hit there", "c hit yonder" };

        var matches = TerminalSearch.FindAll(rows, "hit", CaseSensitive, terminalWidth: 80);

        Assert.Equal(new[] { 0, 1, 2 }, matches.Select(m => m.Row).ToArray());
    }

    [Fact]
    public void FindAll_FirstRowIndexOffset_ShiftsReturnedRows()
    {
        // The alternate screen buffer searches a window that starts partway down the buffer.
        var matches = TerminalSearch.FindAll(new[] { "hit" }, "hit", Literal, terminalWidth: 80, firstRowIndex: 500);

        Assert.Equal(500, Assert.Single(matches).Row);
    }

    // ── FindAll: whole word ────────────────────────────────────────────────

    [Fact]
    public void FindAll_WholeWord_IgnoresSubstringHits()
    {
        var matches = TerminalSearch.FindAll(new[] { "testing a test here" }, "test", WholeWord, terminalWidth: 80);

        var match = Assert.Single(matches);
        Assert.Equal(10, match.Column);
    }

    [Fact]
    public void FindAll_WholeWord_TreatsUnderscoreAsWordCharacter()
    {
        var matches = TerminalSearch.FindAll(new[] { "my_test value" }, "test", WholeWord, terminalWidth: 80);

        Assert.Empty(matches);
    }

    [Fact]
    public void FindAll_WholeWord_MatchesAtStartAndEndOfLine()
    {
        var matches = TerminalSearch.FindAll(new[] { "test" }, "test", WholeWord, terminalWidth: 80);

        Assert.Single(matches);
    }

    [Fact]
    public void FindAll_WholeWord_MatchesAdjacentToPunctuation()
    {
        var matches = TerminalSearch.FindAll(new[] { "(test)" }, "test", WholeWord, terminalWidth: 80);

        Assert.Single(matches);
    }

    [Fact]
    public void FindAll_WholeWord_KeepsSearchingAfterRejectedBoundary()
    {
        // The first "cat" is embedded; the second stands alone and must still be found.
        var matches = TerminalSearch.FindAll(new[] { "catalog cat" }, "cat", WholeWord, terminalWidth: 80);

        var match = Assert.Single(matches);
        Assert.Equal(8, match.Column);
    }

    // ── FindAll: regex ─────────────────────────────────────────────────────

    [Fact]
    public void FindAll_Regex_MatchesPattern()
    {
        var rows = new[] { "ERROR: disk full", "INFO: ok", "WARN: slow" };

        var matches = TerminalSearch.FindAll(rows, "ERROR|WARN", Regex, terminalWidth: 80);

        Assert.Equal(2, matches.Count);
        Assert.Equal(new[] { 0, 2 }, matches.Select(m => m.Row).ToArray());
    }

    [Fact]
    public void FindAll_InvalidRegex_ReturnsEmptyWithoutThrowing()
    {
        // The user types a pattern one character at a time; "[" must not crash the find bar.
        var matches = TerminalSearch.FindAll(new[] { "anything" }, "[", Regex, terminalWidth: 80);

        Assert.Empty(matches);
    }

    [Fact]
    public void FindAll_RegexZeroWidthMatches_AreSkipped()
    {
        // "a*" matches empty at every position; those are noise, not hits.
        var matches = TerminalSearch.FindAll(new[] { "bbb" }, "a*", Regex, terminalWidth: 80);

        Assert.Empty(matches);
    }

    [Fact]
    public void FindAll_RegexWithZeroWidthAndRealMatches_ReturnsOnlyReal()
    {
        var matches = TerminalSearch.FindAll(new[] { "xaay" }, "a*", Regex, terminalWidth: 80);

        var match = Assert.Single(matches);
        Assert.Equal(1, match.Column);
        Assert.Equal(2, match.Length);
    }

    [Fact]
    public void FindAll_RegexRespectsMatchCase()
    {
        Assert.Empty(TerminalSearch.FindAll(new[] { "error" }, "ERROR", new TerminalSearchOptions(MatchCase: true, UseRegex: true), 80));
        Assert.Single(TerminalSearch.FindAll(new[] { "error" }, "ERROR", Regex, 80));
    }

    [Fact]
    public void FindAll_RegexWithWholeWord_AppliesBoundaryCheck()
    {
        var matches = TerminalSearch.FindAll(new[] { "testing test" }, "t.st", new TerminalSearchOptions(WholeWord: true, UseRegex: true), 80);

        var match = Assert.Single(matches);
        Assert.Equal(8, match.Column);
    }

    // ── FindAll: wrapped lines ─────────────────────────────────────────────

    [Fact]
    public void FindAll_MatchStraddlingWrap_IsFoundAtWrapStart()
    {
        // 5-wide terminal: "helloworld" is stored as "hello" + "world".
        var rows = new[] { "hello", "world" };

        var matches = TerminalSearch.FindAll(rows, "owor", Literal, terminalWidth: 5);

        var match = Assert.Single(matches);
        Assert.Equal(0, match.Row);
        Assert.Equal(4, match.Column);
        Assert.Equal(4, match.Length);
    }

    [Fact]
    public void FindAll_EmptyPattern_ReturnsEmpty()
    {
        Assert.Empty(TerminalSearch.FindAll(new[] { "text" }, "", Literal, 80));
        Assert.Empty(TerminalSearch.FindAll(new[] { "text" }, null, Literal, 80));
    }

    [Fact]
    public void FindAll_NullOrEmptyRows_ReturnsEmpty()
    {
        Assert.Empty(TerminalSearch.FindAll(null, "x", Literal, 80));
        Assert.Empty(TerminalSearch.FindAll(System.Array.Empty<string>(), "x", Literal, 80));
    }

    [Fact]
    public void FindAll_PatternLongerThanLine_ReturnsEmpty()
    {
        Assert.Empty(TerminalSearch.FindAll(new[] { "ab" }, "abcdef", Literal, 80));
    }

    // ── ToSegments ─────────────────────────────────────────────────────────

    [Fact]
    public void ToSegments_MatchWithinOneRow_ReturnsSingleSegment()
    {
        var match = new TerminalMatch(Row: 3, Column: 2, Length: 4, LineIndex: 0);

        var segments = TerminalSearch.ToSegments(match, terminalWidth: 80);

        var segment = Assert.Single(segments);
        Assert.Equal(new TerminalMatchSegment(3, 2, 4), segment);
    }

    [Fact]
    public void ToSegments_MatchCrossesWrap_SplitsPerRow()
    {
        // Starts at column 4 of a 5-wide row and runs 4 chars: 1 on this row, 3 on the next.
        var match = new TerminalMatch(Row: 0, Column: 4, Length: 4, LineIndex: 0);

        var segments = TerminalSearch.ToSegments(match, terminalWidth: 5);

        Assert.Equal(2, segments.Count);
        Assert.Equal(new TerminalMatchSegment(0, 4, 1), segments[0]);
        Assert.Equal(new TerminalMatchSegment(1, 0, 3), segments[1]);
    }

    [Fact]
    public void ToSegments_MatchSpanningThreeRows_SplitsIntoThree()
    {
        var match = new TerminalMatch(Row: 0, Column: 3, Length: 12, LineIndex: 0);

        var segments = TerminalSearch.ToSegments(match, terminalWidth: 5);

        Assert.Equal(3, segments.Count);
        Assert.Equal(new TerminalMatchSegment(0, 3, 2), segments[0]);
        Assert.Equal(new TerminalMatchSegment(1, 0, 5), segments[1]);
        Assert.Equal(new TerminalMatchSegment(2, 0, 5), segments[2]);
    }

    [Fact]
    public void ToSegments_ZeroWidth_ReturnsSingleUnsplitSegment()
    {
        var match = new TerminalMatch(Row: 1, Column: 0, Length: 9, LineIndex: 0);

        var segment = Assert.Single(TerminalSearch.ToSegments(match, terminalWidth: 0));
        Assert.Equal(9, segment.Length);
    }

    [Fact]
    public void ToSegments_ZeroLength_ReturnsEmpty()
    {
        Assert.Empty(TerminalSearch.ToSegments(new TerminalMatch(0, 0, 0, 0), 80));
    }

    // ── Navigation ─────────────────────────────────────────────────────────

    [Fact]
    public void NextIndex_Advances()
    {
        Assert.Equal(1, TerminalSearch.NextIndex(0, 3));
    }

    [Fact]
    public void NextIndex_AtLastMatch_WrapsToZero()
    {
        Assert.Equal(0, TerminalSearch.NextIndex(2, 3));
    }

    [Fact]
    public void NextIndex_FromUnset_SelectsFirst()
    {
        Assert.Equal(0, TerminalSearch.NextIndex(-1, 3));
    }

    [Fact]
    public void NextIndex_NoMatches_ReturnsMinusOne()
    {
        Assert.Equal(-1, TerminalSearch.NextIndex(0, 0));
    }

    [Fact]
    public void PreviousIndex_Retreats()
    {
        Assert.Equal(1, TerminalSearch.PreviousIndex(2, 3));
    }

    [Fact]
    public void PreviousIndex_AtFirstMatch_WrapsToLast()
    {
        Assert.Equal(2, TerminalSearch.PreviousIndex(0, 3));
    }

    [Fact]
    public void PreviousIndex_FromUnset_WrapsToLast()
    {
        Assert.Equal(2, TerminalSearch.PreviousIndex(-1, 3));
    }

    [Fact]
    public void PreviousIndex_NoMatches_ReturnsMinusOne()
    {
        Assert.Equal(-1, TerminalSearch.PreviousIndex(0, 0));
    }

    [Fact]
    public void FirstIndexAtOrAfter_PicksNearestFollowingMatch()
    {
        var matches = new[]
        {
            new TerminalMatch(5, 0, 1, 0),
            new TerminalMatch(20, 0, 1, 1),
            new TerminalMatch(90, 0, 1, 2),
        };

        Assert.Equal(1, TerminalSearch.FirstIndexAtOrAfter(matches, 10));
    }

    [Fact]
    public void FirstIndexAtOrAfter_ExactRow_SelectsThatMatch()
    {
        var matches = new[] { new TerminalMatch(5, 0, 1, 0), new TerminalMatch(20, 0, 1, 1) };

        Assert.Equal(1, TerminalSearch.FirstIndexAtOrAfter(matches, 20));
    }

    [Fact]
    public void FirstIndexAtOrAfter_AllMatchesAbove_WrapsToFirst()
    {
        var matches = new[] { new TerminalMatch(5, 0, 1, 0), new TerminalMatch(9, 0, 1, 1) };

        Assert.Equal(0, TerminalSearch.FirstIndexAtOrAfter(matches, 500));
    }

    [Fact]
    public void FirstIndexAtOrAfter_NoMatches_ReturnsMinusOne()
    {
        Assert.Equal(-1, TerminalSearch.FirstIndexAtOrAfter(System.Array.Empty<TerminalMatch>(), 0));
        Assert.Equal(-1, TerminalSearch.FirstIndexAtOrAfter(null, 0));
    }

    // ── FormatStatus ───────────────────────────────────────────────────────

    [Fact]
    public void FormatStatus_WithSelection_ReadsNOfM()
    {
        Assert.Equal("3 of 17", TerminalSearch.FormatStatus(2, 17));
    }

    [Fact]
    public void FormatStatus_NoMatches_ReturnsNoMatches()
    {
        Assert.Equal("No matches", TerminalSearch.FormatStatus(0, 0));
    }

    [Fact]
    public void FormatStatus_NoSelectionYet_ReportsCount()
    {
        Assert.Equal("17 matches", TerminalSearch.FormatStatus(-1, 17));
        Assert.Equal("1 match", TerminalSearch.FormatStatus(-1, 1));
    }

    [Fact]
    public void FormatStatus_IndexOutOfRange_ReportsCount()
    {
        Assert.Equal("5 matches", TerminalSearch.FormatStatus(99, 5));
    }

    // ── MatchingLines ──────────────────────────────────────────────────────

    [Fact]
    public void MatchingLines_ReturnsOnlyLinesContainingMatches()
    {
        var rows = new[] { "ERROR one", "fine", "ERROR two" };
        var matches = TerminalSearch.FindAll(rows, "ERROR", Literal, terminalWidth: 80);

        var lines = TerminalSearch.MatchingLines(rows, matches, terminalWidth: 80);

        Assert.Equal(new[] { "ERROR one", "ERROR two" }, lines);
    }

    [Fact]
    public void MatchingLines_LineMatchedTwice_AppearsOnce()
    {
        var rows = new[] { "ERROR and ERROR" };
        var matches = TerminalSearch.FindAll(rows, "ERROR", Literal, terminalWidth: 80);

        Assert.Equal(2, matches.Count);
        Assert.Single(TerminalSearch.MatchingLines(rows, matches, terminalWidth: 80));
    }

    [Fact]
    public void MatchingLines_TrimsTrailingPadding()
    {
        // VT rows are space-padded to the terminal width; that padding must not be copied.
        var rows = new[] { "ERROR here      " };
        var matches = TerminalSearch.FindAll(rows, "ERROR", Literal, terminalWidth: 80);

        Assert.Equal("ERROR here", Assert.Single(TerminalSearch.MatchingLines(rows, matches, 80)));
    }

    [Fact]
    public void MatchingLines_WrappedLine_ReturnsWholeLogicalLine()
    {
        var rows = new[] { "hello", "world" };
        var matches = TerminalSearch.FindAll(rows, "owor", Literal, terminalWidth: 5);

        Assert.Equal("helloworld", Assert.Single(TerminalSearch.MatchingLines(rows, matches, 5)));
    }

    [Fact]
    public void MatchingLines_NoMatches_ReturnsEmpty()
    {
        Assert.Empty(TerminalSearch.MatchingLines(new[] { "a" }, System.Array.Empty<TerminalMatch>(), 80));
        Assert.Empty(TerminalSearch.MatchingLines(new[] { "a" }, null, 80));
        Assert.Empty(TerminalSearch.MatchingLines(null, System.Array.Empty<TerminalMatch>(), 80));
    }

    // ── Pattern validation ─────────────────────────────────────────────────

    [Fact]
    public void IsValidPattern_LiteralAlwaysValid()
    {
        Assert.True(TerminalSearch.IsValidPattern("[", Literal));
    }

    [Fact]
    public void IsValidPattern_EmptyIsInvalid()
    {
        Assert.False(TerminalSearch.IsValidPattern("", Literal));
        Assert.False(TerminalSearch.IsValidPattern(null, Literal));
    }

    [Fact]
    public void IsValidPattern_WellFormedRegex_IsValid()
    {
        Assert.True(TerminalSearch.IsValidPattern(@"\d+", Regex));
    }

    [Fact]
    public void IsValidPattern_MalformedRegex_IsInvalid()
    {
        Assert.False(TerminalSearch.IsValidPattern("(unclosed", Regex));
    }

    [Fact]
    public void TryCompile_MalformedRegex_ReturnsNull()
    {
        Assert.Null(TerminalSearch.TryCompile("[z-a]", Regex));
    }
}
