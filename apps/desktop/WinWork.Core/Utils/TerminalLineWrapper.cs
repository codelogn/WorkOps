using System.Text;

namespace WinWork.Core.Utils;

/// <summary>One logical (unwrapped) line, and the physical buffer rows it occupies.</summary>
public sealed record LogicalLine(int FirstRow, int RowCount, string Text);

/// <summary>
/// Rejoins physically wrapped terminal rows into logical lines so a search can match across a
/// wrap point.
///
/// The VT buffer stores a wrapped line as consecutive rows of exactly the terminal width, and
/// exposes no "this row was wrapped" flag — so the join is necessarily a heuristic: a row whose
/// *content* fills the full width is treated as continuing into the next row. Trailing blanks
/// do not count, because shells routinely pad a short line out to the full width and joining on
/// that padding would glue unrelated lines together. The remaining false positive is a line
/// whose real text happens to be exactly the terminal width; it will be joined with the line
/// below it. That is the same trade-off other terminals make when reflowing.
/// </summary>
public static class TerminalLineWrapper
{
    /// <summary>
    /// Groups <paramref name="rows"/> into logical lines, dropping the padding the VT buffer
    /// adds to the end of each row. Row indices in the result are offsets into
    /// <paramref name="rows"/>; callers holding buffer-absolute rows should add their own base
    /// offset. A non-positive width disables joining.
    /// </summary>
    public static IReadOnlyList<LogicalLine> Join(IReadOnlyList<string>? rows, int terminalWidth)
    {
        var result = new List<LogicalLine>();
        if (rows == null || rows.Count == 0)
            return result;

        int i = 0;
        while (i < rows.Count)
        {
            int firstRow = i;
            var current = (rows[i] ?? string.Empty).TrimEnd();

            // Fast path: an unwrapped line needs no StringBuilder.
            if (terminalWidth <= 0 || current.Length < terminalWidth || i + 1 >= rows.Count)
            {
                result.Add(new LogicalLine(firstRow, 1, current));
                i++;
                continue;
            }

            var sb = new StringBuilder(current);
            while (i + 1 < rows.Count && (rows[i] ?? string.Empty).TrimEnd().Length >= terminalWidth)
            {
                i++;
                sb.Append((rows[i] ?? string.Empty).TrimEnd());
            }

            result.Add(new LogicalLine(firstRow, i - firstRow + 1, sb.ToString()));
            i++;
        }

        return result;
    }

    /// <summary>
    /// Maps a character offset within a logical line back to the physical (row, column) that
    /// holds it.
    /// </summary>
    public static (int Row, int Column) ToBufferPosition(LogicalLine line, int offset, int terminalWidth)
    {
        if (offset < 0) offset = 0;
        if (terminalWidth <= 0)
            return (line.FirstRow, offset);

        return (line.FirstRow + (offset / terminalWidth), offset % terminalWidth);
    }
}
