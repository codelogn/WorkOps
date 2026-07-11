using WinWork.Models;

namespace WinWork.Core.Tests.Models;

public class SpreadsheetExportHelperTests
{
    [Fact]
    public void EscapeCsvField_QuotesWhenNeeded()
    {
        Assert.Equal("plain", SpreadsheetExportHelper.EscapeCsvField("plain"));
        Assert.Equal("\"a,b\"", SpreadsheetExportHelper.EscapeCsvField("a,b"));
        Assert.Equal("\"say \"\"hi\"\"\"", SpreadsheetExportHelper.EscapeCsvField("say \"hi\""));
        Assert.Equal("\"line1\nline2\"", SpreadsheetExportHelper.EscapeCsvField("line1\nline2"));
    }

    [Fact]
    public void ToCsv_ExportsRectangularGridWithSparseCells()
    {
        var sheet = SpreadsheetConfig.CreateDefaultSheet("Data");
        sheet.RowCount = 2;
        sheet.ColumnCount = 2;
        sheet.Cells.Add(new SpreadsheetCell { R = 0, C = 0, Value = "Hello" });
        sheet.Cells.Add(new SpreadsheetCell { R = 1, C = 1, Value = "a,b" });

        var csv = SpreadsheetExportHelper.ToCsv(sheet);

        Assert.Equal("Hello,\r\n,\"a,b\"", csv);
    }

    [Fact]
    public void ToCsv_PreservesMultilineQuotedFields()
    {
        var sheet = SpreadsheetConfig.CreateDefaultSheet("Data");
        sheet.RowCount = 1;
        sheet.ColumnCount = 1;
        sheet.Cells.Add(new SpreadsheetCell { R = 0, C = 0, Value = "line1\nline2" });

        var csv = SpreadsheetExportHelper.ToCsv(sheet);
        Assert.Equal("\"line1\nline2\"", csv);
    }

    [Fact]
    public void ToCsvAllSheets_PrefixesSheetNames()
    {
        var config = SpreadsheetConfig.CreateDefault();
        config.Sheets[0].Name = "One";
        config.Sheets[0].RowCount = 1;
        config.Sheets[0].ColumnCount = 1;
        config.Sheets[0].Cells.Add(new SpreadsheetCell { R = 0, C = 0, Value = "A" });

        var two = SpreadsheetConfig.CreateDefaultSheet("Two");
        two.RowCount = 1;
        two.ColumnCount = 1;
        two.Cells.Add(new SpreadsheetCell { R = 0, C = 0, Value = "B" });
        config.Sheets.Add(two);

        var csv = SpreadsheetExportHelper.ToCsvAllSheets(config);
        Assert.Contains("# One", csv);
        Assert.Contains("# Two", csv);
        Assert.Contains("A", csv);
        Assert.Contains("B", csv);
    }

    [Fact]
    public void ParseCsv_RoundTripsQuotedFields()
    {
        var rows = SpreadsheetExportHelper.ParseCsv("Hello,\"a,b\"\r\n\"say \"\"hi\"\"\",x");
        Assert.Equal(2, rows.Count);
        Assert.Equal(new[] { "Hello", "a,b" }, rows[0]);
        Assert.Equal(new[] { "say \"hi\"", "x" }, rows[1]);
    }

    [Fact]
    public void ParseTsv_SplitsTabsAndNewlines()
    {
        var rows = SpreadsheetExportHelper.ParseTsv("A\tB\nC\tD");
        Assert.Equal(2, rows.Count);
        Assert.Equal(new[] { "A", "B" }, rows[0]);
        Assert.Equal(new[] { "C", "D" }, rows[1]);
    }

    [Fact]
    public void ParseCsv_Empty_ReturnsEmptyList()
    {
        Assert.Empty(SpreadsheetExportHelper.ParseCsv(""));
        Assert.Empty(SpreadsheetExportHelper.ParseCsv(null!));
    }
}
