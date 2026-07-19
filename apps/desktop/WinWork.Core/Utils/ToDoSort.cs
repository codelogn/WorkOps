namespace WinWork.Core.Utils;

/// <summary>
/// Pure column-sort toggle logic for the ToDo list headers: clicking the
/// currently-sorted column flips direction; clicking a different column
/// selects it ascending.
/// </summary>
public static class ToDoSort
{
    public static (string Column, bool Ascending) NextState(
        string? currentColumn, bool currentAscending, string clickedColumn)
    {
        if (!string.Equals(currentColumn, clickedColumn, StringComparison.Ordinal))
            return (clickedColumn, true);

        return (clickedColumn, !currentAscending);
    }
}
