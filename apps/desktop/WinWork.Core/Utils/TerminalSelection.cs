using System.Text;

namespace WinWork.Core.Utils;

/// <summary>A single buffer cell — the anchor type for a drag selection.</summary>
public readonly record struct TerminalCell(int Row, int Column);

/// <summary>
/// Pure text extraction for mouse selection in a terminal.
///
/// Selections are "stream" selections (like a text editor, not a column block) and the end cell
/// is inclusive — it is the cell under the cursor, not one past it. Extracted lines are joined
/// with CRLF and right-trimmed, because the VT buffer pads every row out to the terminal width
/// with spaces and pasting that padding elsewhere is never what anyone wants.
/// </summary>
public static class TerminalSelection
{
    /// <summary>Orders two drag anchors, so a bottom-up or right-to-left drag behaves the same.</summary>
    public static (TerminalCell Start, TerminalCell End) Normalize(TerminalCell a, TerminalCell b)
    {
        if (a.Row < b.Row) return (a, b);
        if (a.Row > b.Row) return (b, a);
        return a.Column <= b.Column ? (a, b) : (b, a);
    }

    /// <summary>
    /// Extracts the selected text. <paramref name="firstRowIndex"/> is the buffer row that
    /// <paramref name="rows"/>[0] represents, so callers can pass a window of the buffer.
    /// </summary>
    public static string ExtractText(
        IReadOnlyList<string>? rows,
        TerminalCell start,
        TerminalCell end,
        int firstRowIndex = 0)
    {
        if (rows == null || rows.Count == 0)
            return string.Empty;

        var (from, to) = Normalize(start, end);

        int firstIndex = from.Row - firstRowIndex;
        int lastIndex = to.Row - firstRowIndex;

        // Nothing of the selection overlaps the supplied rows.
        if (lastIndex < 0 || firstIndex > rows.Count - 1)
            return string.Empty;

        // Clamp to the rows we actually have, keeping the column anchors only where their row
        // survived the clamp.
        int fromColumn = from.Column;
        int toColumn = to.Column;
        if (firstIndex < 0) { firstIndex = 0; fromColumn = 0; }
        if (lastIndex > rows.Count - 1) { lastIndex = rows.Count - 1; toColumn = int.MaxValue; }

        if (firstIndex == lastIndex)
            return Slice(rows[firstIndex], fromColumn, toColumn).TrimEnd();

        var sb = new StringBuilder();
        sb.Append(Slice(rows[firstIndex], fromColumn, int.MaxValue).TrimEnd());

        for (int i = firstIndex + 1; i < lastIndex; i++)
        {
            sb.Append("\r\n");
            sb.Append((rows[i] ?? string.Empty).TrimEnd());
        }

        sb.Append("\r\n");
        sb.Append(Slice(rows[lastIndex], 0, toColumn).TrimEnd());

        return sb.ToString();
    }

    /// <summary>
    /// The word under <paramref name="column"/>, as a half-open [start, end) range, for
    /// double-click selection. A click on a non-word character selects just that character.
    /// </summary>
    public static (int Start, int End) WordAt(string? row, int column)
    {
        if (string.IsNullOrEmpty(row) || column < 0 || column >= row.Length)
            return (0, 0);

        if (!IsWordChar(row[column]))
            return (column, column + 1);

        int start = column;
        while (start > 0 && IsWordChar(row[start - 1]))
            start--;

        int end = column;
        while (end < row.Length && IsWordChar(row[end]))
            end++;

        return (start, end);
    }

    /// <summary>Inclusive-end substring, tolerant of columns past the end of the row.</summary>
    private static string Slice(string? row, int startColumn, int endColumnInclusive)
    {
        if (string.IsNullOrEmpty(row)) return string.Empty;

        if (startColumn < 0) startColumn = 0;
        if (startColumn >= row.Length) return string.Empty;

        int last = endColumnInclusive;
        if (last > row.Length - 1) last = row.Length - 1;
        if (last < startColumn) return string.Empty;

        return row.Substring(startColumn, last - startColumn + 1);
    }

    private static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c == '_';
}
