using WinWork.Core.Utils;
using Xunit;

namespace WinWork.Core.Tests.Utils;

public class SpreadsheetArrowNavTests
{
    // --- Left: navigates only when caret is at index 0 ---

    [Fact]
    public void Decide_Left_CaretAtStart_ReturnsLeft()
    {
        var result = SpreadsheetArrowNav.Decide(
            SpreadsheetNavDirection.Left, caretIndex: 0, selectionLength: 0, textLength: 5,
            caretLineIndex: 0, lineCount: 1);
        Assert.Equal(SpreadsheetNavDirection.Left, result);
    }

    [Fact]
    public void Decide_Left_CaretInMiddle_ReturnsNull()
    {
        var result = SpreadsheetArrowNav.Decide(
            SpreadsheetNavDirection.Left, caretIndex: 2, selectionLength: 0, textLength: 5,
            caretLineIndex: 0, lineCount: 1);
        Assert.Null(result);
    }

    [Fact]
    public void Decide_Left_EmptyText_ReturnsLeft()
    {
        var result = SpreadsheetArrowNav.Decide(
            SpreadsheetNavDirection.Left, caretIndex: 0, selectionLength: 0, textLength: 0,
            caretLineIndex: 0, lineCount: 1);
        Assert.Equal(SpreadsheetNavDirection.Left, result);
    }

    // --- Right: navigates only when caret is at the end ---

    [Fact]
    public void Decide_Right_CaretAtEnd_ReturnsRight()
    {
        var result = SpreadsheetArrowNav.Decide(
            SpreadsheetNavDirection.Right, caretIndex: 5, selectionLength: 0, textLength: 5,
            caretLineIndex: 0, lineCount: 1);
        Assert.Equal(SpreadsheetNavDirection.Right, result);
    }

    [Fact]
    public void Decide_Right_CaretInMiddle_ReturnsNull()
    {
        var result = SpreadsheetArrowNav.Decide(
            SpreadsheetNavDirection.Right, caretIndex: 3, selectionLength: 0, textLength: 5,
            caretLineIndex: 0, lineCount: 1);
        Assert.Null(result);
    }

    [Fact]
    public void Decide_Right_EmptyText_ReturnsRight()
    {
        var result = SpreadsheetArrowNav.Decide(
            SpreadsheetNavDirection.Right, caretIndex: 0, selectionLength: 0, textLength: 0,
            caretLineIndex: 0, lineCount: 1);
        Assert.Equal(SpreadsheetNavDirection.Right, result);
    }

    // --- Up: navigates only when caret is on the first display line ---

    [Fact]
    public void Decide_Up_CaretOnFirstLine_ReturnsUp()
    {
        var result = SpreadsheetArrowNav.Decide(
            SpreadsheetNavDirection.Up, caretIndex: 3, selectionLength: 0, textLength: 20,
            caretLineIndex: 0, lineCount: 3);
        Assert.Equal(SpreadsheetNavDirection.Up, result);
    }

    [Fact]
    public void Decide_Up_CaretOnLaterLine_ReturnsNull()
    {
        var result = SpreadsheetArrowNav.Decide(
            SpreadsheetNavDirection.Up, caretIndex: 15, selectionLength: 0, textLength: 20,
            caretLineIndex: 1, lineCount: 3);
        Assert.Null(result);
    }

    [Fact]
    public void Decide_Up_SingleLine_ReturnsUp()
    {
        var result = SpreadsheetArrowNav.Decide(
            SpreadsheetNavDirection.Up, caretIndex: 3, selectionLength: 0, textLength: 5,
            caretLineIndex: 0, lineCount: 1);
        Assert.Equal(SpreadsheetNavDirection.Up, result);
    }

    // --- Down: navigates only when caret is on the last display line ---

    [Fact]
    public void Decide_Down_CaretOnLastLine_ReturnsDown()
    {
        var result = SpreadsheetArrowNav.Decide(
            SpreadsheetNavDirection.Down, caretIndex: 18, selectionLength: 0, textLength: 20,
            caretLineIndex: 2, lineCount: 3);
        Assert.Equal(SpreadsheetNavDirection.Down, result);
    }

    [Fact]
    public void Decide_Down_CaretOnEarlierLine_ReturnsNull()
    {
        var result = SpreadsheetArrowNav.Decide(
            SpreadsheetNavDirection.Down, caretIndex: 5, selectionLength: 0, textLength: 20,
            caretLineIndex: 0, lineCount: 3);
        Assert.Null(result);
    }

    [Fact]
    public void Decide_Down_SingleLine_ReturnsDown()
    {
        var result = SpreadsheetArrowNav.Decide(
            SpreadsheetNavDirection.Down, caretIndex: 3, selectionLength: 0, textLength: 5,
            caretLineIndex: 0, lineCount: 1);
        Assert.Equal(SpreadsheetNavDirection.Down, result);
    }

    // --- Active selection always defers to the TextBox regardless of caret position ---

    [Theory]
    [InlineData(SpreadsheetNavDirection.Left)]
    [InlineData(SpreadsheetNavDirection.Right)]
    [InlineData(SpreadsheetNavDirection.Up)]
    [InlineData(SpreadsheetNavDirection.Down)]
    public void Decide_ActiveSelection_ReturnsNull(SpreadsheetNavDirection key)
    {
        var result = SpreadsheetArrowNav.Decide(
            key, caretIndex: 0, selectionLength: 3, textLength: 5,
            caretLineIndex: 0, lineCount: 1);
        Assert.Null(result);
    }
}
