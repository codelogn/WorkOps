using WinWork.Models;

namespace WinWork.Core.Tests.Models;

public class SpreadsheetMatrixOpsTests
{
    private static List<IList<string>> Grid(params string[][] rows) =>
        rows.Select(r => (IList<string>)r.ToList()).ToList();

    private static string[][] Snapshot(IList<IList<string>> rows) =>
        rows.Select(r => r.ToArray()).ToArray();

    [Fact]
    public void TryMoveRow_UpAndDown_SwapsRows()
    {
        var rows = Grid(
            new[] { "A1", "B1" },
            new[] { "A2", "B2" },
            new[] { "A3", "B3" });

        Assert.True(SpreadsheetMatrixOps.TryMoveRow(rows, 1, -1));
        Assert.Equal(new[] { "A2", "B2" }, rows[0]);
        Assert.Equal(new[] { "A1", "B1" }, rows[1]);

        Assert.True(SpreadsheetMatrixOps.TryMoveRow(rows, 0, 1));
        Assert.Equal(new[] { "A1", "B1" }, rows[0]);
        Assert.Equal(new[] { "A2", "B2" }, rows[1]);
    }

    [Fact]
    public void TryMoveRow_AtEdge_ReturnsFalse()
    {
        var rows = Grid(new[] { "A" }, new[] { "B" });
        Assert.False(SpreadsheetMatrixOps.TryMoveRow(rows, 0, -1));
        Assert.False(SpreadsheetMatrixOps.TryMoveRow(rows, 1, 1));
        Assert.Equal(new[] { "A" }, rows[0]);
    }

    [Fact]
    public void TryMoveColumn_LeftAndRight_SwapsColumns()
    {
        var rows = Grid(
            new[] { "A1", "B1", "C1" },
            new[] { "A2", "B2", "C2" });

        Assert.True(SpreadsheetMatrixOps.TryMoveColumn(rows, 1, 1));
        Assert.Equal(new[] { "A1", "C1", "B1" }, rows[0]);
        Assert.Equal(new[] { "A2", "C2", "B2" }, rows[1]);

        Assert.True(SpreadsheetMatrixOps.TryMoveColumn(rows, 2, -1));
        Assert.Equal(new[] { "A1", "B1", "C1" }, rows[0]);
    }

    [Fact]
    public void TryClearRowAndColumn_EmptiesCells()
    {
        var rows = Grid(
            new[] { "A1", "B1" },
            new[] { "A2", "B2" });

        Assert.True(SpreadsheetMatrixOps.TryClearRow(rows, 0));
        Assert.Equal(new[] { "", "" }, rows[0]);
        Assert.Equal(new[] { "A2", "B2" }, rows[1]);

        Assert.True(SpreadsheetMatrixOps.TryClearColumn(rows, 1));
        Assert.Equal("", rows[1][1]);
        Assert.Equal("A2", rows[1][0]);
    }

    [Fact]
    public void TryDuplicateRow_InsertsCopyBelow()
    {
        var rows = Grid(
            new[] { "A1", "B1" },
            new[] { "A2", "B2" });

        var newIdx = SpreadsheetMatrixOps.TryDuplicateRow(rows, 0);
        Assert.Equal(1, newIdx);
        Assert.Equal(3, rows.Count);
        Assert.Equal(new[] { "A1", "B1" }, rows[0]);
        Assert.Equal(new[] { "A1", "B1" }, rows[1]);
        Assert.Equal(new[] { "A2", "B2" }, rows[2]);

        // Mutating the copy must not affect the original
        rows[1][0] = "CHANGED";
        Assert.Equal("A1", rows[0][0]);
    }

    [Fact]
    public void TryFillDown_CopiesSourceThroughRange()
    {
        var rows = Grid(
            new[] { "X", "" },
            new[] { "Y", "" },
            new[] { "Z", "" });

        Assert.True(SpreadsheetMatrixOps.TryFillDown(rows, 0, 0, 2));
        Assert.Equal("X", rows[0][0]);
        Assert.Equal("X", rows[1][0]);
        Assert.Equal("X", rows[2][0]);
    }

    [Fact]
    public void TryFillDown_SameRow_ReturnsFalse()
    {
        var rows = Grid(new[] { "A" }, new[] { "B" });
        Assert.False(SpreadsheetMatrixOps.TryFillDown(rows, 0, 0, 0));
    }

    [Fact]
    public void TrySortByColumn_Ascending_BlanksLast()
    {
        var rows = Grid(
            new[] { "banana" },
            new[] { "" },
            new[] { "Apple" },
            new[] { "cherry" });

        Assert.True(SpreadsheetMatrixOps.TrySortByColumn(rows, 0, ascending: true));
        Assert.Equal(new[] { "Apple", "banana", "cherry", "" }, rows.Select(r => r[0]).ToArray());
    }

    [Fact]
    public void TrySortByColumn_Descending_BlanksLast()
    {
        var rows = Grid(
            new[] { "banana" },
            new[] { "" },
            new[] { "Apple" },
            new[] { "cherry" });

        Assert.True(SpreadsheetMatrixOps.TrySortByColumn(rows, 0, ascending: false));
        Assert.Equal(new[] { "cherry", "banana", "Apple", "" }, rows.Select(r => r[0]).ToArray());
    }

    [Fact]
    public void ShiftFiltersAfterColumnMove_UpdatesKeys()
    {
        var filters = new Dictionary<int, string>
        {
            [0] = "A",
            [1] = "B",
            [2] = "C"
        };

        // Move col 0 right → becomes 1; old 1 shifts left to 0
        var moved = SpreadsheetMatrixOps.ShiftFiltersAfterColumnMove(filters, 0, 1);
        Assert.Equal("A", moved[1]);
        Assert.Equal("B", moved[0]);
        Assert.Equal("C", moved[2]);
    }

    [Fact]
    public void TryMoveColumn_PreservesSnapshotIndependence()
    {
        var rows = Grid(new[] { "1", "2" }, new[] { "3", "4" });
        var before = Snapshot(rows);
        Assert.True(SpreadsheetMatrixOps.TryMoveColumn(rows, 0, 1));
        Assert.Equal(new[] { "1", "2" }, before[0]);
        Assert.Equal(new[] { "2", "1" }, rows[0]);
    }

    [Fact]
    public void TryFillRight_CopiesSourceThroughRange()
    {
        var rows = Grid(
            new[] { "X", "", "" },
            new[] { "Y", "Z", "" });

        Assert.True(SpreadsheetMatrixOps.TryFillRight(rows, 0, 0, 2));
        Assert.Equal(new[] { "X", "X", "X" }, rows[0]);
        Assert.Equal(new[] { "Y", "Z", "" }, rows[1]);
    }

    [Fact]
    public void TryFillRight_SameCol_ReturnsFalse()
    {
        var rows = Grid(new[] { "A", "B" });
        Assert.False(SpreadsheetMatrixOps.TryFillRight(rows, 0, 0, 0));
    }

    [Fact]
    public void TryReplaceAll_ReplacesCaseInsensitiveSubstrings()
    {
        var rows = Grid(
            new[] { "Hello World", "hello" },
            new[] { "OTHER", "Say Hello!" });

        var changed = SpreadsheetMatrixOps.TryReplaceAll(rows, "hello", "Hi");
        Assert.Equal(3, changed);
        Assert.Equal("Hi World", rows[0][0]);
        Assert.Equal("Hi", rows[0][1]);
        Assert.Equal("Say Hi!", rows[1][1]);
        Assert.Equal("OTHER", rows[1][0]);
    }

    [Fact]
    public void TryReplaceAll_EmptyFind_ReturnsZero()
    {
        var rows = Grid(new[] { "A" });
        Assert.Equal(0, SpreadsheetMatrixOps.TryReplaceAll(rows, "", "x"));
        Assert.Equal("A", rows[0][0]);
    }

    [Fact]
    public void ComputeNumericStats_IgnoresNonNumeric()
    {
        var stats = SpreadsheetMatrixOps.ComputeNumericStats(new[] { "10", "x", "20.5", "", "3" });
        Assert.Equal(3, stats.Count);
        Assert.Equal(33.5, stats.Sum);
        Assert.Equal(33.5 / 3, stats.Average);
    }

    [Fact]
    public void ComputeNumericStats_Empty_ReturnsZeros()
    {
        var stats = SpreadsheetMatrixOps.ComputeNumericStats(new[] { "a", "" });
        Assert.Equal(0, stats.Count);
        Assert.Null(stats.Sum);
        Assert.Null(stats.Average);
    }
}
