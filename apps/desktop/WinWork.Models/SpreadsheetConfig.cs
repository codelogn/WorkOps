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
}
