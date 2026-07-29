using WinWork.Core.Utils;
using Xunit;

namespace WinWork.Core.Tests.Utils;

public class TerminalSelectionTests
{
    // ── Normalize ──────────────────────────────────────────────────────────

    [Fact]
    public void Normalize_ForwardSelection_KeepsOrder()
    {
        var a = new TerminalCell(1, 2);
        var b = new TerminalCell(3, 4);

        Assert.Equal((a, b), TerminalSelection.Normalize(a, b));
    }

    [Fact]
    public void Normalize_BackwardsDragUpwards_SwapsAnchors()
    {
        var a = new TerminalCell(5, 0);
        var b = new TerminalCell(2, 7);

        Assert.Equal((b, a), TerminalSelection.Normalize(a, b));
    }

    [Fact]
    public void Normalize_SameRowRightToLeft_SwapsColumns()
    {
        var a = new TerminalCell(4, 9);
        var b = new TerminalCell(4, 1);

        Assert.Equal((b, a), TerminalSelection.Normalize(a, b));
    }

    [Fact]
    public void Normalize_SameCell_ReturnsUnchanged()
    {
        var a = new TerminalCell(3, 3);

        Assert.Equal((a, a), TerminalSelection.Normalize(a, a));
    }

    // ── ExtractText: single row ────────────────────────────────────────────

    [Fact]
    public void ExtractText_WithinOneRow_ReturnsInclusiveRange()
    {
        var rows = new[] { "hello world" };

        // Columns 6..10 inclusive is "world" — the end cell is the one under the cursor.
        var text = TerminalSelection.ExtractText(rows, new TerminalCell(0, 6), new TerminalCell(0, 10));

        Assert.Equal("world", text);
    }

    [Fact]
    public void ExtractText_SingleCell_ReturnsOneCharacter()
    {
        var rows = new[] { "abc" };

        Assert.Equal("b", TerminalSelection.ExtractText(rows, new TerminalCell(0, 1), new TerminalCell(0, 1)));
    }

    [Fact]
    public void ExtractText_BackwardsDrag_NormalizesAndReturnsSameText()
    {
        var rows = new[] { "hello world" };

        var forward = TerminalSelection.ExtractText(rows, new TerminalCell(0, 6), new TerminalCell(0, 10));
        var backward = TerminalSelection.ExtractText(rows, new TerminalCell(0, 10), new TerminalCell(0, 6));

        Assert.Equal(forward, backward);
    }

    [Fact]
    public void ExtractText_TrimsTrailingPadding()
    {
        // VT rows are space-padded out to the terminal width.
        var rows = new[] { "hi        " };

        Assert.Equal("hi", TerminalSelection.ExtractText(rows, new TerminalCell(0, 0), new TerminalCell(0, 9)));
    }

    // ── ExtractText: multiple rows ─────────────────────────────────────────

    [Fact]
    public void ExtractText_AcrossRows_JoinsWithCrLf()
    {
        var rows = new[] { "first line", "second line", "third line" };

        var text = TerminalSelection.ExtractText(rows, new TerminalCell(0, 6), new TerminalCell(2, 4));

        Assert.Equal("line\r\nsecond line\r\nthird", text);
    }

    [Fact]
    public void ExtractText_TwoAdjacentRows_HasNoMiddleSection()
    {
        var rows = new[] { "abcde", "fghij" };

        var text = TerminalSelection.ExtractText(rows, new TerminalCell(0, 3), new TerminalCell(1, 1));

        Assert.Equal("de\r\nfg", text);
    }

    [Fact]
    public void ExtractText_MiddleRowsAreTrimmed()
    {
        var rows = new[] { "aa", "bb        ", "cc" };

        var text = TerminalSelection.ExtractText(rows, new TerminalCell(0, 0), new TerminalCell(2, 1));

        Assert.Equal("aa\r\nbb\r\ncc", text);
    }

    // ── ExtractText: bounds and offsets ────────────────────────────────────

    [Fact]
    public void ExtractText_WithFirstRowIndex_MapsBufferRowsToWindow()
    {
        // rows[0] represents buffer row 100.
        var rows = new[] { "alpha", "beta" };

        var text = TerminalSelection.ExtractText(rows, new TerminalCell(101, 0), new TerminalCell(101, 3), firstRowIndex: 100);

        Assert.Equal("beta", text);
    }

    [Fact]
    public void ExtractText_SelectionStartsBeforeWindow_ClampsToFirstRow()
    {
        var rows = new[] { "alpha", "beta" };

        var text = TerminalSelection.ExtractText(rows, new TerminalCell(90, 2), new TerminalCell(100, 4), firstRowIndex: 100);

        Assert.Equal("alpha", text);
    }

    [Fact]
    public void ExtractText_SelectionEndsAfterWindow_ClampsToLastRow()
    {
        var rows = new[] { "alpha", "beta" };

        var text = TerminalSelection.ExtractText(rows, new TerminalCell(100, 0), new TerminalCell(900, 0), firstRowIndex: 100);

        Assert.Equal("alpha\r\nbeta", text);
    }

    [Fact]
    public void ExtractText_SelectionEntirelyOutsideWindow_ReturnsEmpty()
    {
        var rows = new[] { "alpha" };

        Assert.Equal(string.Empty, TerminalSelection.ExtractText(rows, new TerminalCell(500, 0), new TerminalCell(501, 0), firstRowIndex: 100));
        Assert.Equal(string.Empty, TerminalSelection.ExtractText(rows, new TerminalCell(1, 0), new TerminalCell(2, 0), firstRowIndex: 100));
    }

    [Fact]
    public void ExtractText_ColumnPastEndOfRow_ClampsToRowLength()
    {
        var rows = new[] { "abc" };

        Assert.Equal("abc", TerminalSelection.ExtractText(rows, new TerminalCell(0, 0), new TerminalCell(0, 99)));
    }

    [Fact]
    public void ExtractText_StartColumnPastEndOfRow_ReturnsEmpty()
    {
        var rows = new[] { "abc" };

        Assert.Equal(string.Empty, TerminalSelection.ExtractText(rows, new TerminalCell(0, 50), new TerminalCell(0, 99)));
    }

    [Fact]
    public void ExtractText_NullOrEmptyRows_ReturnsEmpty()
    {
        Assert.Equal(string.Empty, TerminalSelection.ExtractText(null, new TerminalCell(0, 0), new TerminalCell(0, 1)));
        Assert.Equal(string.Empty, TerminalSelection.ExtractText(System.Array.Empty<string>(), new TerminalCell(0, 0), new TerminalCell(0, 1)));
    }

    [Fact]
    public void ExtractText_NullRowWithinWindow_TreatedAsBlankLine()
    {
        var rows = new string[] { "aa", null!, "cc" };

        Assert.Equal("aa\r\n\r\ncc", TerminalSelection.ExtractText(rows, new TerminalCell(0, 0), new TerminalCell(2, 1)));
    }

    // ── WordAt ─────────────────────────────────────────────────────────────

    [Fact]
    public void WordAt_MidWord_SelectsWholeWord()
    {
        Assert.Equal((6, 11), TerminalSelection.WordAt("hello world here", 8));
    }

    [Fact]
    public void WordAt_FirstCharacterOfWord_SelectsWholeWord()
    {
        Assert.Equal((0, 5), TerminalSelection.WordAt("hello world", 0));
    }

    [Fact]
    public void WordAt_LastCharacterOfWord_SelectsWholeWord()
    {
        Assert.Equal((0, 5), TerminalSelection.WordAt("hello world", 4));
    }

    [Fact]
    public void WordAt_IncludesDigitsAndUnderscores()
    {
        // Identifiers like log_file2 should select as one unit.
        Assert.Equal((4, 13), TerminalSelection.WordAt("cat log_file2 now", 7));
    }

    [Fact]
    public void WordAt_OnSeparator_SelectsJustThatCharacter()
    {
        Assert.Equal((5, 6), TerminalSelection.WordAt("hello world", 5));
    }

    [Fact]
    public void WordAt_OutOfRangeColumn_ReturnsEmptyRange()
    {
        Assert.Equal((0, 0), TerminalSelection.WordAt("abc", 99));
        Assert.Equal((0, 0), TerminalSelection.WordAt("abc", -1));
    }

    [Fact]
    public void WordAt_EmptyOrNullRow_ReturnsEmptyRange()
    {
        Assert.Equal((0, 0), TerminalSelection.WordAt("", 0));
        Assert.Equal((0, 0), TerminalSelection.WordAt(null, 0));
    }
}
