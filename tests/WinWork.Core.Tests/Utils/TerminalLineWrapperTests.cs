using WinWork.Core.Utils;
using Xunit;

namespace WinWork.Core.Tests.Utils;

public class TerminalLineWrapperTests
{
    [Fact]
    public void Join_ShortRows_EachBecomesItsOwnLogicalLine()
    {
        var rows = new[] { "hello", "world" };

        var lines = TerminalLineWrapper.Join(rows, terminalWidth: 10);

        Assert.Equal(2, lines.Count);
        Assert.Equal(new LogicalLine(0, 1, "hello"), lines[0]);
        Assert.Equal(new LogicalLine(1, 1, "world"), lines[1]);
    }

    [Fact]
    public void Join_FullWidthRow_JoinsWithFollowingRow()
    {
        // "abcde" fills the 5-wide terminal, so it is treated as wrapping into "fg".
        var rows = new[] { "abcde", "fg" };

        var lines = TerminalLineWrapper.Join(rows, terminalWidth: 5);

        var line = Assert.Single(lines);
        Assert.Equal(new LogicalLine(0, 2, "abcdefg"), line);
    }

    [Fact]
    public void Join_MultipleConsecutiveWraps_JoinsAll()
    {
        var rows = new[] { "aaaaa", "bbbbb", "cc" };

        var lines = TerminalLineWrapper.Join(rows, terminalWidth: 5);

        var line = Assert.Single(lines);
        Assert.Equal(new LogicalLine(0, 3, "aaaaabbbbbcc"), line);
    }

    [Fact]
    public void Join_WrapFollowedByNormalLine_SplitsCorrectly()
    {
        var rows = new[] { "aaaaa", "bb", "ccc" };

        var lines = TerminalLineWrapper.Join(rows, terminalWidth: 5);

        Assert.Equal(2, lines.Count);
        Assert.Equal(new LogicalLine(0, 2, "aaaaabb"), lines[0]);
        Assert.Equal(new LogicalLine(2, 1, "ccc"), lines[1]);
    }

    [Fact]
    public void Join_TrailingFullWidthRowWithNoSuccessor_StandsAlone()
    {
        var rows = new[] { "x", "de" };

        var lines = TerminalLineWrapper.Join(rows, terminalWidth: 2);

        // "de" fills the width, but there is no next row for it to wrap into.
        Assert.Equal(2, lines.Count);
        Assert.Equal(new LogicalLine(1, 1, "de"), lines[1]);
    }

    [Fact]
    public void Join_ExactlyFullWidthRealLine_IsFalselyJoined_DocumentedLimitation()
    {
        // The VT buffer exposes no "wrapped" flag, so a line that genuinely happens to be
        // exactly the terminal width is indistinguishable from a wrapped one. This test pins
        // the known false positive so the behaviour change is deliberate if it ever moves.
        var rows = new[] { "12345", "next" };

        var lines = TerminalLineWrapper.Join(rows, terminalWidth: 5);

        var line = Assert.Single(lines);
        Assert.Equal("12345next", line.Text);
    }

    [Fact]
    public void Join_RowPaddedOutToFullWidth_IsNotTreatedAsWrapped()
    {
        // Regression: cmd pads a short line out to the terminal width with spaces. Treating that
        // padding as a wrap glued the next line onto it, so copying a match returned
        // "\"hello 2\"                    C:\>" instead of just the matched line.
        var rows = new[] { "hi" + new string(' ', 8), "C:\\>" };

        var lines = TerminalLineWrapper.Join(rows, terminalWidth: 10);

        Assert.Equal(2, lines.Count);
        Assert.Equal("hi", lines[0].Text);
        Assert.Equal("C:\\>", lines[1].Text);
    }

    [Fact]
    public void Join_StripsTrailingPaddingFromLogicalText()
    {
        var lines = TerminalLineWrapper.Join(new[] { "text      " }, terminalWidth: 40);

        Assert.Equal("text", Assert.Single(lines).Text);
    }

    [Fact]
    public void Join_WrappedRowsWithPaddedTail_JoinsContentWithoutPadding()
    {
        // First row is genuinely full (a real wrap); the continuation is padded.
        var rows = new[] { "aaaaa", "bb   " };

        var line = Assert.Single(TerminalLineWrapper.Join(rows, terminalWidth: 5));

        Assert.Equal("aaaaabb", line.Text);
        Assert.Equal(2, line.RowCount);
    }

    [Fact]
    public void Join_ZeroWidth_DisablesJoining()
    {
        var rows = new[] { "aaaaa", "bbbbb" };

        var lines = TerminalLineWrapper.Join(rows, terminalWidth: 0);

        Assert.Equal(2, lines.Count);
    }

    [Fact]
    public void Join_NullRows_ReturnsEmpty()
    {
        Assert.Empty(TerminalLineWrapper.Join(null, 80));
    }

    [Fact]
    public void Join_EmptyRows_ReturnsEmpty()
    {
        Assert.Empty(TerminalLineWrapper.Join(System.Array.Empty<string>(), 80));
    }

    [Fact]
    public void Join_NullEntryWithinRows_TreatedAsEmptyLine()
    {
        // ViewPort.GetLines pads past the end of the buffer with nulls.
        var rows = new string[] { "abc", null!, "def" };

        var lines = TerminalLineWrapper.Join(rows, terminalWidth: 10);

        Assert.Equal(3, lines.Count);
        Assert.Equal(string.Empty, lines[1].Text);
    }

    // ── ToBufferPosition ───────────────────────────────────────────────────

    [Fact]
    public void ToBufferPosition_OffsetWithinFirstRow_ReturnsFirstRow()
    {
        var line = new LogicalLine(FirstRow: 7, RowCount: 3, Text: "aaaaabbbbbcc");

        Assert.Equal((7, 3), TerminalLineWrapper.ToBufferPosition(line, 3, terminalWidth: 5));
    }

    [Fact]
    public void ToBufferPosition_OffsetPastWrap_AdvancesRow()
    {
        var line = new LogicalLine(FirstRow: 7, RowCount: 3, Text: "aaaaabbbbbcc");

        Assert.Equal((8, 0), TerminalLineWrapper.ToBufferPosition(line, 5, terminalWidth: 5));
        Assert.Equal((9, 1), TerminalLineWrapper.ToBufferPosition(line, 11, terminalWidth: 5));
    }

    [Fact]
    public void ToBufferPosition_ZeroWidth_KeepsOffsetAsColumn()
    {
        var line = new LogicalLine(FirstRow: 2, RowCount: 1, Text: "abc");

        Assert.Equal((2, 2), TerminalLineWrapper.ToBufferPosition(line, 2, terminalWidth: 0));
    }

    [Fact]
    public void ToBufferPosition_NegativeOffset_TreatedAsZero()
    {
        var line = new LogicalLine(FirstRow: 4, RowCount: 1, Text: "abc");

        Assert.Equal((4, 0), TerminalLineWrapper.ToBufferPosition(line, -3, terminalWidth: 5));
    }
}
