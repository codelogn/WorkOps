using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace WinWork.Models;

/// <summary>
/// CSV (and related) export helpers for spreadsheet configs — pure / testable.
/// </summary>
public static class SpreadsheetExportHelper
{
    /// <summary>
    /// Export one sheet to UTF-8 CSV. Fields are quoted when they contain commas, quotes, or newlines.
    /// </summary>
    public static string ToCsv(SpreadsheetSheet sheet)
    {
        if (sheet == null) throw new ArgumentNullException(nameof(sheet));

        var rows = Math.Max(sheet.RowCount, 0);
        var cols = Math.Max(sheet.ColumnCount, 0);
        var map = new Dictionary<(int R, int C), string>();
        foreach (var cell in sheet.Cells ?? Enumerable.Empty<SpreadsheetCell>())
        {
            if (cell == null || string.IsNullOrEmpty(cell.Value)) continue;
            map[(cell.R, cell.C)] = cell.Value;
            if (cell.R + 1 > rows) rows = cell.R + 1;
            if (cell.C + 1 > cols) cols = cell.C + 1;
        }

        var sb = new StringBuilder();
        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < cols; c++)
            {
                if (c > 0) sb.Append(',');
                map.TryGetValue((r, c), out var value);
                sb.Append(EscapeCsvField(value ?? string.Empty));
            }
            if (r < rows - 1)
                sb.Append("\r\n");
        }

        return sb.ToString();
    }

    /// <summary>
    /// Export all sheets: each sheet preceded by a comment line <c># SheetName</c>, separated by a blank line.
    /// </summary>
    public static string ToCsvAllSheets(SpreadsheetConfig config)
    {
        if (config == null) throw new ArgumentNullException(nameof(config));
        var sb = new StringBuilder();
        for (int i = 0; i < config.Sheets.Count; i++)
        {
            var sheet = config.Sheets[i];
            sb.Append("# ").Append(sheet.Name ?? $"Sheet{i + 1}").Append("\r\n");
            sb.Append(ToCsv(sheet));
            if (i < config.Sheets.Count - 1)
                sb.Append("\r\n\r\n");
        }
        return sb.ToString();
    }

    public static string EscapeCsvField(string value)
    {
        value ??= string.Empty;
        var needsQuotes = value.Contains(',') || value.Contains('"') ||
                          value.Contains('\n') || value.Contains('\r');
        if (!needsQuotes)
            return value;

        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    /// <summary>Parse CSV text into a rectangular list of rows (quoted fields supported).</summary>
    public static List<List<string>> ParseCsv(string text) =>
        ParseDelimited(text, ',');

    /// <summary>Parse tab-separated (TSV / Excel clipboard) text into rows.</summary>
    public static List<List<string>> ParseTsv(string text) =>
        ParseDelimited(text, '\t');

    /// <summary>
    /// Parse delimited text. Newlines separate rows; <paramref name="delimiter"/> separates columns.
    /// Double-quoted fields may contain delimiters and newlines.
    /// </summary>
    public static List<List<string>> ParseDelimited(string text, char delimiter)
    {
        var result = new List<List<string>>();
        if (string.IsNullOrEmpty(text)) return result;

        var row = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;
        for (int i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (inQuotes)
            {
                if (ch == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"')
                    {
                        field.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    field.Append(ch);
                }
                continue;
            }

            if (ch == '"')
            {
                inQuotes = true;
                continue;
            }

            if (ch == delimiter)
            {
                row.Add(field.ToString());
                field.Clear();
                continue;
            }

            if (ch == '\r')
            {
                if (i + 1 < text.Length && text[i + 1] == '\n')
                    i++;
                row.Add(field.ToString());
                field.Clear();
                result.Add(row);
                row = new List<string>();
                continue;
            }

            if (ch == '\n')
            {
                row.Add(field.ToString());
                field.Clear();
                result.Add(row);
                row = new List<string>();
                continue;
            }

            field.Append(ch);
        }

        // Trailing field / row (including empty last line only if we have content)
        if (field.Length > 0 || row.Count > 0 || result.Count == 0 && text.Length > 0)
        {
            row.Add(field.ToString());
            result.Add(row);
        }

        // Drop a single trailing empty row produced by a final newline
        if (result.Count > 0 && result[^1].Count == 1 && result[^1][0].Length == 0 &&
            (text.EndsWith('\n') || text.EndsWith('\r')))
        {
            result.RemoveAt(result.Count - 1);
        }

        return result;
    }
}
