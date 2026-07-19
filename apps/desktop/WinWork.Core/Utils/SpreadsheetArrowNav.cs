namespace WinWork.Core.Utils;

public enum SpreadsheetNavDirection { Up, Down, Left, Right }

/// <summary>
/// Decides whether an arrow key press inside the spreadsheet cell editor should
/// move the caret (return null) or commit the cell and move to the neighboring
/// cell (return the direction). Only fires when the caret is already at the
/// relevant edge of the text, so normal in-cell caret movement still works.
/// </summary>
public static class SpreadsheetArrowNav
{
    public static SpreadsheetNavDirection? Decide(
        SpreadsheetNavDirection key,
        int caretIndex, int selectionLength, int textLength,
        int caretLineIndex, int lineCount)
    {
        if (selectionLength > 0) return null;

        return key switch
        {
            SpreadsheetNavDirection.Left => caretIndex == 0 ? key : null,
            SpreadsheetNavDirection.Right => caretIndex == textLength ? key : null,
            SpreadsheetNavDirection.Up => caretLineIndex == 0 ? key : null,
            SpreadsheetNavDirection.Down => caretLineIndex == lineCount - 1 ? key : null,
            _ => null
        };
    }
}
