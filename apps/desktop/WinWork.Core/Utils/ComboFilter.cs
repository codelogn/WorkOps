namespace WinWork.Core.Utils;

/// <summary>
/// Pure match rule for type-to-filter combo boxes: an item's display text is
/// kept when the (trimmed) query is empty, or when the item text contains the
/// query, case-insensitively.
/// </summary>
public static class ComboFilter
{
    public static bool Matches(string? itemText, string? query)
    {
        var q = query?.Trim();
        if (string.IsNullOrEmpty(q))
            return true;

        if (string.IsNullOrEmpty(itemText))
            return false;

        return itemText.Contains(q, StringComparison.OrdinalIgnoreCase);
    }
}
