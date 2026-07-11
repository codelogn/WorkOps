using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WinWork.Models;

/// <summary>
/// A single non-empty cell stored sparsely on a sheet.
/// </summary>
public class SpreadsheetCell
{
    [JsonPropertyName("r")]
    public int R { get; set; }

    [JsonPropertyName("c")]
    public int C { get; set; }

    [JsonPropertyName("value")]
    public string Value { get; set; } = string.Empty;
}

/// <summary>
/// One sheet tab within a spreadsheet.
/// </summary>
public class SpreadsheetSheet
{
    public const int DefaultColumnCount = 26;
    public const int DefaultRowCount = 50;

    [JsonPropertyName("id")]
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    [JsonPropertyName("name")]
    public string Name { get; set; } = "Sheet1";

    /// <summary>Sparse list of non-empty cells (row/col are 0-based).</summary>
    [JsonPropertyName("cells")]
    public List<SpreadsheetCell> Cells { get; set; } = new();

    [JsonPropertyName("columnCount")]
    public int ColumnCount { get; set; } = DefaultColumnCount;

    [JsonPropertyName("rowCount")]
    public int RowCount { get; set; } = DefaultRowCount;
}

/// <summary>
/// Full spreadsheet configuration stored as JSON on the Link entity.
/// Cells are sparse — only non-empty values are persisted.
/// </summary>
public class SpreadsheetConfig
{
    private static readonly JsonSerializerOptions _opts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    [JsonPropertyName("sheets")]
    public List<SpreadsheetSheet> Sheets { get; set; } = new();

    [JsonPropertyName("activeSheetId")]
    public string? ActiveSheetId { get; set; }

    public string ToJson()
    {
        CompactEmptyCells();
        return JsonSerializer.Serialize(this, _opts);
    }

    public static SpreadsheetConfig? FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;
        try
        {
            var config = JsonSerializer.Deserialize<SpreadsheetConfig>(json, _opts);
            if (config == null)
                return null;

            // Ensure at least one sheet after deserialize
            if (config.Sheets.Count == 0)
                config.Sheets.Add(CreateDefaultSheet("Sheet1"));

            if (string.IsNullOrWhiteSpace(config.ActiveSheetId) ||
                config.Sheets.All(s => s.Id != config.ActiveSheetId))
            {
                config.ActiveSheetId = config.Sheets[0].Id;
            }

            foreach (var sheet in config.Sheets)
            {
                if (sheet.ColumnCount < 1)
                    sheet.ColumnCount = SpreadsheetSheet.DefaultColumnCount;
                if (sheet.RowCount < 1)
                    sheet.RowCount = SpreadsheetSheet.DefaultRowCount;
                sheet.Cells ??= new List<SpreadsheetCell>();
            }

            return config;
        }
        catch
        {
            return null;
        }
    }

    public static SpreadsheetConfig CreateDefault()
    {
        var sheet = CreateDefaultSheet("Sheet1");
        return new SpreadsheetConfig
        {
            Sheets = new List<SpreadsheetSheet> { sheet },
            ActiveSheetId = sheet.Id
        };
    }

    public static SpreadsheetSheet CreateDefaultSheet(string name) => new()
    {
        Id = Guid.NewGuid().ToString("N"),
        Name = name,
        ColumnCount = SpreadsheetSheet.DefaultColumnCount,
        RowCount = SpreadsheetSheet.DefaultRowCount,
        Cells = new List<SpreadsheetCell>()
    };

    /// <summary>
    /// Drop null/empty cell values so storage stays sparse (whitespace-only values are kept).
    /// </summary>
    public void CompactEmptyCells()
    {
        foreach (var sheet in Sheets)
        {
            sheet.Cells = sheet.Cells
                .Where(c => !string.IsNullOrEmpty(c.Value))
                .ToList();
        }
    }

    /// <summary>
    /// Extract all non-empty cell values into one newline-separated string for the search index.
    /// Returns null when the workbook contains no searchable text.
    /// </summary>
    public string? GetSearchText()
    {
        var parts = new List<string>();
        foreach (var sheet in Sheets)
        {
            foreach (var cell in sheet.Cells)
            {
                if (!string.IsNullOrWhiteSpace(cell.Value))
                    parts.Add(cell.Value.Trim());
            }
        }

        return parts.Count > 0 ? string.Join("\n", parts) : null;
    }

    /// <summary>
    /// Find the first cell whose value contains <paramref name="query"/> (case-insensitive).
    /// Prefers the active sheet, then remaining sheets; within a sheet scans by row then column.
    /// </summary>
    public SpreadsheetCellMatch? FindFirstMatch(string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
            return null;

        var term = query.Trim();
        foreach (var sheet in OrderedSheetsForSearch())
        {
            foreach (var cell in sheet.Cells.OrderBy(c => c.R).ThenBy(c => c.C))
            {
                if (string.IsNullOrEmpty(cell.Value))
                    continue;
                if (!cell.Value.Contains(term, StringComparison.OrdinalIgnoreCase))
                    continue;

                return new SpreadsheetCellMatch
                {
                    SheetId = sheet.Id,
                    SheetName = sheet.Name,
                    Row = cell.R,
                    Col = cell.C,
                    Value = cell.Value,
                    Snippet = BuildSnippet(cell.Value, term)
                };
            }
        }

        return null;
    }

    /// <summary>
    /// Find all cells matching <paramref name="query"/> across sheets (active sheet first).
    /// Used by in-window Find Next/Prev.
    /// </summary>
    public IReadOnlyList<SpreadsheetCellMatch> FindAllMatches(string? query)
    {
        var results = new List<SpreadsheetCellMatch>();
        if (string.IsNullOrWhiteSpace(query))
            return results;

        var term = query.Trim();
        foreach (var sheet in OrderedSheetsForSearch())
        {
            foreach (var cell in sheet.Cells.OrderBy(c => c.R).ThenBy(c => c.C))
            {
                if (string.IsNullOrEmpty(cell.Value))
                    continue;
                if (!cell.Value.Contains(term, StringComparison.OrdinalIgnoreCase))
                    continue;

                results.Add(new SpreadsheetCellMatch
                {
                    SheetId = sheet.Id,
                    SheetName = sheet.Name,
                    Row = cell.R,
                    Col = cell.C,
                    Value = cell.Value,
                    Snippet = BuildSnippet(cell.Value, term)
                });
            }
        }

        return results;
    }

    /// <summary>Excel-style column letters (0 → A, 25 → Z, 26 → AA).</summary>
    public static string ColumnLetter(int index)
    {
        if (index < 0) return "?";
        var n = index;
        var result = string.Empty;
        do
        {
            result = (char)('A' + (n % 26)) + result;
            n = n / 26 - 1;
        } while (n >= 0);
        return result;
    }

    private IEnumerable<SpreadsheetSheet> OrderedSheetsForSearch()
    {
        var active = Sheets.FirstOrDefault(s => s.Id == ActiveSheetId);
        if (active == null)
            return Sheets;

        return new[] { active }.Concat(Sheets.Where(s => s.Id != active.Id));
    }

    private static string BuildSnippet(string value, string term)
    {
        const int maxLen = 80;
        if (value.Length <= maxLen)
            return value;

        var idx = value.IndexOf(term, StringComparison.OrdinalIgnoreCase);
        if (idx < 0)
            return value.Length <= maxLen ? value : value[..(maxLen - 1)] + "…";

        var start = Math.Max(0, idx - 20);
        var len = Math.Min(maxLen, value.Length - start);
        var snippet = value.Substring(start, len);
        if (start > 0) snippet = "…" + snippet;
        if (start + len < value.Length) snippet += "…";
        return snippet;
    }
}

/// <summary>
/// A cell match from spreadsheet search (global or in-window Find).
/// </summary>
public sealed class SpreadsheetCellMatch
{
    public string SheetId { get; init; } = string.Empty;
    public string SheetName { get; init; } = string.Empty;
    public int Row { get; init; }
    public int Col { get; init; }
    public string Value { get; init; } = string.Empty;
    public string Snippet { get; init; } = string.Empty;

    public string FormatSubtitle() =>
        $"{SheetName}!{SpreadsheetConfig.ColumnLetter(Col)}{Row + 1}: {Snippet}";

    public SpreadsheetOpenContext ToOpenContext() => new()
    {
        SheetId = SheetId,
        Row = Row,
        Col = Col
    };
}

/// <summary>
/// Optional navigation target when opening a spreadsheet from search.
/// </summary>
public sealed class SpreadsheetOpenContext
{
    public string? SheetId { get; init; }
    public int Row { get; init; }
    public int Col { get; init; }
}
