using System;
using System.Collections.Generic;
using System.Linq;
using ClosedXML.Excel;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using WinWork.Models;

namespace WinWork.UI.Services;

/// <summary>
/// Spreadsheet file export (XLSX via ClosedXML, PDF via QuestPDF).
/// </summary>
public static class SpreadsheetFileExport
{
    static SpreadsheetFileExport()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public static void ExportXlsx(SpreadsheetConfig config, string path)
    {
        if (config == null) throw new ArgumentNullException(nameof(config));
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Path required", nameof(path));

        using var workbook = new XLWorkbook();
        var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var sheet in config.Sheets)
        {
            var name = MakeUniqueSheetName(sheet.Name ?? "Sheet", usedNames);
            usedNames.Add(name);
            var ws = workbook.Worksheets.Add(name);

            var rows = Math.Max(sheet.RowCount, 1);
            var cols = Math.Max(sheet.ColumnCount, 1);
            foreach (var cell in sheet.Cells ?? Enumerable.Empty<SpreadsheetCell>())
            {
                if (cell == null || string.IsNullOrEmpty(cell.Value)) continue;
                if (cell.R < 0 || cell.C < 0) continue;
                ws.Cell(cell.R + 1, cell.C + 1).Value = cell.Value;
                if (cell.R + 1 > rows) rows = cell.R + 1;
                if (cell.C + 1 > cols) cols = cell.C + 1;
            }

            // Ensure at least a blank used range so empty sheets still exist
            if (!sheet.Cells.Any(c => !string.IsNullOrEmpty(c.Value)))
                ws.Cell(1, 1).Value = string.Empty;
        }

        // ClosedXML requires at least one worksheet
        if (workbook.Worksheets.Count == 0)
            workbook.Worksheets.Add("Sheet1");

        workbook.SaveAs(path);
    }

    public static void ExportPdf(SpreadsheetConfig config, string path, bool allSheets)
    {
        if (config == null) throw new ArgumentNullException(nameof(config));
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Path required", nameof(path));

        var sheets = allSheets
            ? config.Sheets.ToList()
            : config.Sheets.Where(s => s.Id == config.ActiveSheetId).DefaultIfEmpty(config.Sheets.FirstOrDefault()).Where(s => s != null).Cast<SpreadsheetSheet>().ToList();

        if (sheets.Count == 0)
            sheets.Add(SpreadsheetConfig.CreateDefaultSheet("Sheet1"));

        Document.Create(container =>
        {
            foreach (var sheet in sheets)
            {
                container.Page(page =>
                {
                    page.Margin(30);
                    page.Size(PageSizes.Letter.Landscape());
                    page.DefaultTextStyle(x => x.FontSize(9).FontColor(Colors.Grey.Darken3));

                    page.Header().Text(sheet.Name ?? "Sheet")
                        .SemiBold().FontSize(14).FontColor(Colors.Blue.Darken2);

                    page.Content().Element(c => ComposeSheetTable(c, sheet));

                    page.Footer().AlignRight().Text(txt =>
                    {
                        txt.Span("Page ");
                        txt.CurrentPageNumber();
                        txt.Span(" / ");
                        txt.TotalPages();
                    });
                });
            }
        }).GeneratePdf(path);
    }

    private static void ComposeSheetTable(IContainer container, SpreadsheetSheet sheet)
    {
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

        // Cap PDF size for practicality
        rows = Math.Min(rows, 200);
        cols = Math.Min(cols, 26);
        if (rows == 0) rows = 1;
        if (cols == 0) cols = 1;

        container.Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                for (int c = 0; c < cols; c++)
                    columns.RelativeColumn();
            });

            table.Header(header =>
            {
                for (int c = 0; c < cols; c++)
                {
                    header.Cell().Border(0.5f).BorderColor(Colors.Grey.Lighten1)
                        .Background(Colors.Grey.Lighten3)
                        .Padding(3)
                        .Text(SpreadsheetConfig.ColumnLetter(c)).SemiBold();
                }
            });

            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    map.TryGetValue((r, c), out var value);
                    table.Cell().Border(0.5f).BorderColor(Colors.Grey.Lighten2)
                        .Padding(3)
                        .Text(value ?? string.Empty);
                }
            }
        });
    }

    private static string MakeUniqueSheetName(string name, HashSet<string> used)
    {
        var cleaned = string.Join("", (name ?? "Sheet").Where(ch =>
            ch != ':' && ch != '\\' && ch != '/' && ch != '?' && ch != '*' && ch != '[' && ch != ']'));
        if (string.IsNullOrWhiteSpace(cleaned))
            cleaned = "Sheet";
        if (cleaned.Length > 31)
            cleaned = cleaned[..31];

        if (!used.Contains(cleaned))
            return cleaned;

        for (int i = 2; i < 1000; i++)
        {
            var suffix = $" ({i})";
            var baseLen = Math.Min(cleaned.Length, 31 - suffix.Length);
            var candidate = cleaned[..baseLen] + suffix;
            if (!used.Contains(candidate))
                return candidate;
        }

        return Guid.NewGuid().ToString("N")[..8];
    }
}
