using System;
using System.Collections.Generic;
using System.Linq;

namespace WinWork.Models;

/// <summary>
/// Pure row/column matrix operations for spreadsheet editing (testable without WPF).
/// Values are a rectangular list of rows; each inner list is one row of cell strings.
/// </summary>
public static class SpreadsheetMatrixOps
{
    /// <summary>Move row <paramref name="rowIndex"/> by <paramref name="delta"/> (−1 up, +1 down). Returns false if no-op.</summary>
    public static bool TryMoveRow(IList<IList<string>> rows, int rowIndex, int delta)
    {
        if (rows == null || rows.Count == 0) return false;
        if (rowIndex < 0 || rowIndex >= rows.Count) return false;
        var target = rowIndex + delta;
        if (target < 0 || target >= rows.Count) return false;

        var temp = rows[rowIndex];
        rows[rowIndex] = rows[target];
        rows[target] = temp;
        return true;
    }

    /// <summary>Move column <paramref name="colIndex"/> by <paramref name="delta"/> (−1 left, +1 right). Returns false if no-op.</summary>
    public static bool TryMoveColumn(IList<IList<string>> rows, int colIndex, int delta)
    {
        if (rows == null || rows.Count == 0) return false;
        var colCount = rows[0].Count;
        if (colIndex < 0 || colIndex >= colCount) return false;
        var target = colIndex + delta;
        if (target < 0 || target >= colCount) return false;

        foreach (var row in rows)
        {
            if (row.Count != colCount) return false;
            var temp = row[colIndex];
            row[colIndex] = row[target];
            row[target] = temp;
        }

        return true;
    }

    /// <summary>Clear all cells in a row.</summary>
    public static bool TryClearRow(IList<IList<string>> rows, int rowIndex)
    {
        if (rows == null || rowIndex < 0 || rowIndex >= rows.Count) return false;
        for (int c = 0; c < rows[rowIndex].Count; c++)
            rows[rowIndex][c] = string.Empty;
        return true;
    }

    /// <summary>Clear all cells in a column.</summary>
    public static bool TryClearColumn(IList<IList<string>> rows, int colIndex)
    {
        if (rows == null || rows.Count == 0) return false;
        if (colIndex < 0 || colIndex >= rows[0].Count) return false;
        foreach (var row in rows)
        {
            if (colIndex < row.Count)
                row[colIndex] = string.Empty;
        }
        return true;
    }

    /// <summary>
    /// Insert a duplicate of <paramref name="rowIndex"/> immediately below it.
    /// Returns the new row index, or −1 on failure.
    /// </summary>
    public static int TryDuplicateRow(IList<IList<string>> rows, int rowIndex)
    {
        if (rows == null || rowIndex < 0 || rowIndex >= rows.Count) return -1;
        var copy = rows[rowIndex].Select(v => v ?? string.Empty).ToList();
        rows.Insert(rowIndex + 1, copy);
        return rowIndex + 1;
    }

    /// <summary>
    /// Fill down: copy the value at (fromRow, col) into every cell from fromRow+1 through toRow inclusive.
    /// </summary>
    public static bool TryFillDown(IList<IList<string>> rows, int colIndex, int fromRow, int toRow)
    {
        if (rows == null || rows.Count == 0) return false;
        if (fromRow < 0 || fromRow >= rows.Count) return false;
        if (colIndex < 0 || colIndex >= rows[fromRow].Count) return false;
        toRow = Math.Clamp(toRow, fromRow, rows.Count - 1);
        if (toRow <= fromRow) return false;

        var source = rows[fromRow][colIndex] ?? string.Empty;
        for (int r = fromRow + 1; r <= toRow; r++)
        {
            if (colIndex < rows[r].Count)
                rows[r][colIndex] = source;
        }
        return true;
    }

    /// <summary>
    /// Sort all rows by column <paramref name="colIndex"/>.
    /// Non-blank values sort with ordinal ignore-case; blanks always last (both Asc and Desc).
    /// </summary>
    public static bool TrySortByColumn(IList<IList<string>> rows, int colIndex, bool ascending)
    {
        if (rows == null || rows.Count == 0) return false;
        if (colIndex < 0 || colIndex >= rows[0].Count) return false;

        var indexed = rows.Select((row, i) => (row, i)).ToList();
        indexed.Sort((a, b) =>
        {
            var av = colIndex < a.row.Count ? a.row[colIndex] : string.Empty;
            var bv = colIndex < b.row.Count ? b.row[colIndex] : string.Empty;
            var aBlank = string.IsNullOrEmpty(av);
            var bBlank = string.IsNullOrEmpty(bv);
            if (aBlank && bBlank) return a.i.CompareTo(b.i);
            if (aBlank) return 1;
            if (bBlank) return -1;

            var cmp = string.Compare(av, bv, StringComparison.OrdinalIgnoreCase);
            if (cmp == 0) return a.i.CompareTo(b.i);
            return ascending ? cmp : -cmp;
        });

        for (int i = 0; i < indexed.Count; i++)
            rows[i] = indexed[i].row;

        return true;
    }

    /// <summary>Shift filter column keys after moving a column left (−1) or right (+1).</summary>
    public static Dictionary<int, T> ShiftFiltersAfterColumnMove<T>(
        IReadOnlyDictionary<int, T> filters, int colIndex, int delta)
    {
        var result = new Dictionary<int, T>();
        var target = colIndex + delta;
        foreach (var (col, value) in filters)
        {
            int next;
            if (col == colIndex)
                next = target;
            else if (delta < 0 && col >= target && col < colIndex)
                next = col + 1;
            else if (delta > 0 && col > colIndex && col <= target)
                next = col - 1;
            else
                next = col;
            result[next] = value;
        }
        return result;
    }

    /// <summary>
    /// Fill right: copy the value at (row, fromCol) into every cell from fromCol+1 through toCol inclusive.
    /// </summary>
    public static bool TryFillRight(IList<IList<string>> rows, int rowIndex, int fromCol, int toCol)
    {
        if (rows == null || rows.Count == 0) return false;
        if (rowIndex < 0 || rowIndex >= rows.Count) return false;
        var colCount = rows[rowIndex].Count;
        if (fromCol < 0 || fromCol >= colCount) return false;
        toCol = Math.Clamp(toCol, fromCol, colCount - 1);
        if (toCol <= fromCol) return false;

        var source = rows[rowIndex][fromCol] ?? string.Empty;
        for (int c = fromCol + 1; c <= toCol; c++)
            rows[rowIndex][c] = source;
        return true;
    }

    /// <summary>
    /// Replace all occurrences of <paramref name="find"/> in cell values (case-insensitive substring).
    /// Returns the number of cells changed.
    /// </summary>
    public static int TryReplaceAll(
        IList<IList<string>> rows, string find, string replace,
        StringComparison comparison = StringComparison.OrdinalIgnoreCase)
    {
        if (rows == null || string.IsNullOrEmpty(find)) return 0;
        replace ??= string.Empty;
        var changed = 0;
        foreach (var row in rows)
        {
            for (int c = 0; c < row.Count; c++)
            {
                var value = row[c] ?? string.Empty;
                if (value.Length == 0) continue;
                if (value.IndexOf(find, comparison) < 0) continue;

                // Case-insensitive replace via ordinal scan
                var next = ReplaceIgnoreCase(value, find, replace, comparison);
                if (next == value) continue;
                row[c] = next;
                changed++;
            }
        }
        return changed;
    }

    private static string ReplaceIgnoreCase(
        string source, string find, string replace, StringComparison comparison)
    {
        if (comparison == StringComparison.Ordinal)
            return source.Replace(find, replace, StringComparison.Ordinal);

        var sb = new System.Text.StringBuilder();
        var start = 0;
        while (start < source.Length)
        {
            var idx = source.IndexOf(find, start, comparison);
            if (idx < 0)
            {
                sb.Append(source, start, source.Length - start);
                break;
            }
            sb.Append(source, start, idx - start);
            sb.Append(replace);
            start = idx + find.Length;
        }
        return sb.ToString();
    }

    /// <summary>
    /// Count / Sum / Average over values that parse as doubles (invariant culture).
    /// Non-numeric values are ignored for Sum/Avg; Count is the number of numeric cells.
    /// </summary>
    public static SpreadsheetSelectionStats ComputeNumericStats(IEnumerable<string?> values)
    {
        var count = 0;
        double sum = 0;
        if (values != null)
        {
            foreach (var raw in values)
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                if (!double.TryParse(raw.Trim(), System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var n) &&
                    !double.TryParse(raw.Trim(), System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.CurrentCulture, out n))
                    continue;
                count++;
                sum += n;
            }
        }

        return count == 0
            ? new SpreadsheetSelectionStats(0, null, null)
            : new SpreadsheetSelectionStats(count, sum, sum / count);
    }
}

/// <summary>Aggregate stats for selected numeric cells.</summary>
public readonly record struct SpreadsheetSelectionStats(int Count, double? Sum, double? Average);
