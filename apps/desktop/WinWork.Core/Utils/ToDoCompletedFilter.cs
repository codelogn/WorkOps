namespace WinWork.Core.Utils;

/// <summary>
/// Pure row-visibility logic for the ToDo List grid's Hide Completed / Recent Completed
/// toggles. Recent-completed-only takes precedence over hide-completed: when active, only
/// Completed rows updated within the recent window are shown, regardless of hideCompleted.
/// </summary>
public static class ToDoCompletedFilter
{
    public static bool IsVisible(
        string? status, DateTime updatedAt, bool hideCompleted, bool recentCompletedOnly,
        DateTime now, int recentDays = 7)
    {
        var isCompleted = status == "Completed";

        if (recentCompletedOnly)
            return isCompleted && updatedAt >= now.AddDays(-recentDays);

        if (hideCompleted && isCompleted)
            return false;

        return true;
    }
}
