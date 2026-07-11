using WinWork.Models;

namespace WinWork.Core.Tests.Models;

/// <summary>
/// Tests for SpreadsheetConfig JSON serialization, sparse cells, and defaults.
/// </summary>
public class SpreadsheetConfigTests
{
    // ── CreateDefault ────────────────────────────────────────────────────────

    [Fact]
    public void CreateDefault_HasSheet1WithEmptySparseGrid()
    {
        var config = SpreadsheetConfig.CreateDefault();

        Assert.Single(config.Sheets);
        Assert.Equal("Sheet1", config.Sheets[0].Name);
        Assert.Equal(SpreadsheetSheet.DefaultColumnCount, config.Sheets[0].ColumnCount);
        Assert.Equal(SpreadsheetSheet.DefaultRowCount, config.Sheets[0].RowCount);
        Assert.Empty(config.Sheets[0].Cells);
        Assert.Equal(config.Sheets[0].Id, config.ActiveSheetId);
    }

    // ── ToJson / FromJson round-trip ─────────────────────────────────────────

    [Fact]
    public void RoundTrip_PreservesSparseCells()
    {
        var original = SpreadsheetConfig.CreateDefault();
        original.Sheets[0].Cells.Add(new SpreadsheetCell { R = 0, C = 0, Value = "Hello" });
        original.Sheets[0].Cells.Add(new SpreadsheetCell { R = 2, C = 5, Value = "42" });

        var restored = SpreadsheetConfig.FromJson(original.ToJson());

        Assert.NotNull(restored);
        Assert.Single(restored!.Sheets);
        Assert.Equal(2, restored.Sheets[0].Cells.Count);
        Assert.Equal("Hello", restored.Sheets[0].Cells.First(c => c.R == 0 && c.C == 0).Value);
        Assert.Equal("42", restored.Sheets[0].Cells.First(c => c.R == 2 && c.C == 5).Value);
    }

    [Fact]
    public void RoundTrip_PreservesMultipleSheetsAndActiveId()
    {
        var original = SpreadsheetConfig.CreateDefault();
        var sheet2 = SpreadsheetConfig.CreateDefaultSheet("Sheet2");
        sheet2.Cells.Add(new SpreadsheetCell { R = 1, C = 1, Value = "B2" });
        original.Sheets.Add(sheet2);
        original.ActiveSheetId = sheet2.Id;

        var restored = SpreadsheetConfig.FromJson(original.ToJson());

        Assert.NotNull(restored);
        Assert.Equal(2, restored!.Sheets.Count);
        Assert.Equal(sheet2.Id, restored.ActiveSheetId);
        Assert.Equal("Sheet2", restored.Sheets[1].Name);
        Assert.Equal("B2", restored.Sheets[1].Cells[0].Value);
    }

    [Fact]
    public void ToJson_DropsEmptyCellValues()
    {
        var config = SpreadsheetConfig.CreateDefault();
        config.Sheets[0].Cells.Add(new SpreadsheetCell { R = 0, C = 0, Value = "Keep" });
        config.Sheets[0].Cells.Add(new SpreadsheetCell { R = 0, C = 1, Value = "" });
        config.Sheets[0].Cells.Add(new SpreadsheetCell { R = 0, C = 2, Value = null! });

        var json = config.ToJson();
        var restored = SpreadsheetConfig.FromJson(json);

        Assert.NotNull(restored);
        Assert.Single(restored!.Sheets[0].Cells);
        Assert.Equal("Keep", restored.Sheets[0].Cells[0].Value);
    }

    // ── FromJson edge cases ──────────────────────────────────────────────────

    [Fact]
    public void FromJson_Null_ReturnsNull()
    {
        Assert.Null(SpreadsheetConfig.FromJson(null));
    }

    [Fact]
    public void FromJson_Empty_ReturnsNull()
    {
        Assert.Null(SpreadsheetConfig.FromJson(""));
        Assert.Null(SpreadsheetConfig.FromJson("   "));
    }

    [Fact]
    public void FromJson_MalformedJson_ReturnsNull()
    {
        Assert.Null(SpreadsheetConfig.FromJson("{not valid json"));
    }

    [Fact]
    public void FromJson_EmptySheets_CreatesDefaultSheet()
    {
        var restored = SpreadsheetConfig.FromJson("{\"sheets\":[]}");
        Assert.NotNull(restored);
        Assert.Single(restored!.Sheets);
        Assert.Equal("Sheet1", restored.Sheets[0].Name);
        Assert.Equal(restored.Sheets[0].Id, restored.ActiveSheetId);
    }

    [Fact]
    public void FromJson_UnknownFields_IgnoredGracefully()
    {
        var restored = SpreadsheetConfig.FromJson(
            "{\"sheets\":[{\"id\":\"abc\",\"name\":\"Data\",\"cells\":[],\"futureField\":1}],\"activeSheetId\":\"abc\"}");
        Assert.NotNull(restored);
        Assert.Equal("Data", restored!.Sheets[0].Name);
        Assert.Equal("abc", restored.ActiveSheetId);
    }

    [Fact]
    public void FromJson_InvalidActiveSheetId_FallsBackToFirst()
    {
        var restored = SpreadsheetConfig.FromJson(
            "{\"sheets\":[{\"id\":\"s1\",\"name\":\"A\",\"cells\":[]}],\"activeSheetId\":\"missing\"}");
        Assert.NotNull(restored);
        Assert.Equal("s1", restored!.ActiveSheetId);
    }

    [Fact]
    public void FromJson_NullActiveSheetId_FallsBackToFirst()
    {
        var restored = SpreadsheetConfig.FromJson(
            "{\"sheets\":[{\"id\":\"s1\",\"name\":\"A\",\"cells\":[]}]}");
        Assert.NotNull(restored);
        Assert.Equal("s1", restored!.ActiveSheetId);
    }

    [Fact]
    public void FromJson_InvalidColumnOrRowCount_ResetsToDefaults()
    {
        var restored = SpreadsheetConfig.FromJson(
            "{\"sheets\":[{\"id\":\"s1\",\"name\":\"A\",\"cells\":[],\"columnCount\":0,\"rowCount\":-3}],\"activeSheetId\":\"s1\"}");
        Assert.NotNull(restored);
        Assert.Equal(SpreadsheetSheet.DefaultColumnCount, restored!.Sheets[0].ColumnCount);
        Assert.Equal(SpreadsheetSheet.DefaultRowCount, restored.Sheets[0].RowCount);
    }

    [Fact]
    public void FromJson_NullCells_BecomesEmptyList()
    {
        var restored = SpreadsheetConfig.FromJson(
            "{\"sheets\":[{\"id\":\"s1\",\"name\":\"A\",\"cells\":null}],\"activeSheetId\":\"s1\"}");
        Assert.NotNull(restored);
        Assert.NotNull(restored!.Sheets[0].Cells);
        Assert.Empty(restored.Sheets[0].Cells);
    }

    // ── CompactEmptyCells / CreateDefaultSheet ───────────────────────────────

    [Fact]
    public void CompactEmptyCells_RemovesEmptyKeepsNonEmpty()
    {
        var config = SpreadsheetConfig.CreateDefault();
        config.Sheets[0].Cells.Add(new SpreadsheetCell { R = 0, C = 0, Value = "A" });
        config.Sheets[0].Cells.Add(new SpreadsheetCell { R = 0, C = 1, Value = "" });
        config.Sheets[0].Cells.Add(new SpreadsheetCell { R = 0, C = 2, Value = " " });

        config.CompactEmptyCells();

        Assert.Equal(2, config.Sheets[0].Cells.Count);
        Assert.Contains(config.Sheets[0].Cells, c => c.Value == "A");
        Assert.Contains(config.Sheets[0].Cells, c => c.Value == " ");
    }

    [Fact]
    public void CreateDefaultSheet_SetsNameAndGridDefaults()
    {
        var sheet = SpreadsheetConfig.CreateDefaultSheet("Budget");

        Assert.Equal("Budget", sheet.Name);
        Assert.False(string.IsNullOrWhiteSpace(sheet.Id));
        Assert.Equal(SpreadsheetSheet.DefaultColumnCount, sheet.ColumnCount);
        Assert.Equal(SpreadsheetSheet.DefaultRowCount, sheet.RowCount);
        Assert.Empty(sheet.Cells);
    }

    // ── GetSearchText / FindFirstMatch ───────────────────────────────────────

    [Fact]
    public void GetSearchText_EmptyWorkbook_ReturnsNull()
    {
        var config = SpreadsheetConfig.CreateDefault();
        Assert.Null(config.GetSearchText());
    }

    [Fact]
    public void GetSearchText_JoinsNonEmptyCellValues()
    {
        var config = SpreadsheetConfig.CreateDefault();
        config.Sheets[0].Cells.Add(new SpreadsheetCell { R = 0, C = 0, Value = "Alpha" });
        config.Sheets[0].Cells.Add(new SpreadsheetCell { R = 1, C = 2, Value = "  Beta  " });
        config.Sheets[0].Cells.Add(new SpreadsheetCell { R = 2, C = 0, Value = "   " });

        Assert.Equal("Alpha\nBeta", config.GetSearchText());
    }

    [Fact]
    public void FindFirstMatch_NoMatch_ReturnsNull()
    {
        var config = SpreadsheetConfig.CreateDefault();
        config.Sheets[0].Cells.Add(new SpreadsheetCell { R = 0, C = 0, Value = "Hello" });

        Assert.Null(config.FindFirstMatch("xyz"));
        Assert.Null(config.FindFirstMatch(""));
        Assert.Null(config.FindFirstMatch(null));
    }

    [Fact]
    public void FindFirstMatch_PrefersActiveSheet()
    {
        var config = SpreadsheetConfig.CreateDefault();
        config.Sheets[0].Cells.Add(new SpreadsheetCell { R = 0, C = 0, Value = "shared" });

        var sheet2 = SpreadsheetConfig.CreateDefaultSheet("Sheet2");
        sheet2.Cells.Add(new SpreadsheetCell { R = 5, C = 3, Value = "shared elsewhere" });
        config.Sheets.Add(sheet2);
        config.ActiveSheetId = sheet2.Id;

        var match = config.FindFirstMatch("shared");

        Assert.NotNull(match);
        Assert.Equal(sheet2.Id, match!.SheetId);
        Assert.Equal("Sheet2", match.SheetName);
        Assert.Equal(5, match.Row);
        Assert.Equal(3, match.Col);
        Assert.Contains("Sheet2!D6", match.FormatSubtitle());
    }

    [Fact]
    public void FindFirstMatch_FallsBackToOtherSheets()
    {
        var config = SpreadsheetConfig.CreateDefault();
        var sheet2 = SpreadsheetConfig.CreateDefaultSheet("Data");
        sheet2.Cells.Add(new SpreadsheetCell { R = 1, C = 1, Value = "needle" });
        config.Sheets.Add(sheet2);
        // Active remains Sheet1 which has no match

        var match = config.FindFirstMatch("NEEDLE");

        Assert.NotNull(match);
        Assert.Equal(sheet2.Id, match!.SheetId);
        Assert.Equal(1, match.Row);
        Assert.Equal(1, match.Col);
    }

    [Fact]
    public void FindFirstMatch_ScansRowThenColOnActiveSheet()
    {
        var config = SpreadsheetConfig.CreateDefault();
        config.Sheets[0].Cells.Add(new SpreadsheetCell { R = 2, C = 0, Value = "hit" });
        config.Sheets[0].Cells.Add(new SpreadsheetCell { R = 0, C = 5, Value = "hit" });

        var match = config.FindFirstMatch("hit");

        Assert.NotNull(match);
        Assert.Equal(0, match!.Row);
        Assert.Equal(5, match.Col);
    }

    [Fact]
    public void ColumnLetter_ProducesExcelStyleLetters()
    {
        Assert.Equal("A", SpreadsheetConfig.ColumnLetter(0));
        Assert.Equal("Z", SpreadsheetConfig.ColumnLetter(25));
        Assert.Equal("AA", SpreadsheetConfig.ColumnLetter(26));
    }
}
