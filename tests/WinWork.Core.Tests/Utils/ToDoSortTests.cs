using WinWork.Core.Utils;
using Xunit;

namespace WinWork.Core.Tests.Utils;

public class ToDoSortTests
{
    [Fact]
    public void NextState_NoCurrentColumn_SelectsClickedColumnAscending()
    {
        var (column, ascending) = ToDoSort.NextState(currentColumn: null, currentAscending: false, clickedColumn: "Name");
        Assert.Equal("Name", column);
        Assert.True(ascending);
    }

    [Fact]
    public void NextState_SameColumnAscending_FlipsToDescending()
    {
        var (column, ascending) = ToDoSort.NextState(currentColumn: "Name", currentAscending: true, clickedColumn: "Name");
        Assert.Equal("Name", column);
        Assert.False(ascending);
    }

    [Fact]
    public void NextState_SameColumnDescending_FlipsToAscending()
    {
        var (column, ascending) = ToDoSort.NextState(currentColumn: "Name", currentAscending: false, clickedColumn: "Name");
        Assert.Equal("Name", column);
        Assert.True(ascending);
    }

    [Fact]
    public void NextState_DifferentColumn_SelectsNewColumnAscending()
    {
        var (column, ascending) = ToDoSort.NextState(currentColumn: "Name", currentAscending: false, clickedColumn: "Status");
        Assert.Equal("Status", column);
        Assert.True(ascending);
    }

    [Fact]
    public void NextState_DifferentColumn_IgnoresPreviousAscendingState()
    {
        var (column, ascending) = ToDoSort.NextState(currentColumn: "Name", currentAscending: true, clickedColumn: "Due");
        Assert.Equal("Due", column);
        Assert.True(ascending);
    }

    [Fact]
    public void NextState_IsCaseSensitive()
    {
        var (column, ascending) = ToDoSort.NextState(currentColumn: "Name", currentAscending: true, clickedColumn: "name");
        Assert.Equal("name", column);
        Assert.True(ascending);
    }
}
