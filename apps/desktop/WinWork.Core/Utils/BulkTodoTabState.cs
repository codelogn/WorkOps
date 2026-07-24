namespace WinWork.Core.Utils;

/// <summary>
/// Pure serialization / reconciliation logic for the set of open parent tabs in
/// the Bulk Todo window. Tabs are persisted as a CSV of parent link ids; on load
/// the persisted ids are reconciled against the links that still exist.
/// </summary>
public static class BulkTodoTabState
{
    /// <summary>Serializes parent ids to a CSV string, preserving order.</summary>
    public static string Format(IEnumerable<int> ids)
    {
        if (ids == null) return string.Empty;
        return string.Join(",", ids);
    }

    /// <summary>
    /// Parses a CSV string into an ordered, de-duplicated list of ids. Blank,
    /// whitespace, and non-numeric entries are ignored.
    /// </summary>
    public static IReadOnlyList<int> Parse(string? csv)
    {
        var result = new List<int>();
        if (string.IsNullOrWhiteSpace(csv))
            return result;

        var seen = new HashSet<int>();
        foreach (var part in csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (int.TryParse(part, out var id) && seen.Add(id))
                result.Add(id);
        }
        return result;
    }

    /// <summary>
    /// Keeps only persisted ids that still exist, preserving the persisted order
    /// and dropping duplicates.
    /// </summary>
    public static IReadOnlyList<int> Reconcile(IEnumerable<int> persisted, ISet<int> existing)
    {
        var result = new List<int>();
        if (persisted == null || existing == null)
            return result;

        var seen = new HashSet<int>();
        foreach (var id in persisted)
        {
            if (existing.Contains(id) && seen.Add(id))
                result.Add(id);
        }
        return result;
    }
}
