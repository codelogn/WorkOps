namespace WinWork.Core.Utils;

/// <summary>
/// Pure helper for normalizing ToDo status strings.
/// Handles corrupted values that were stored as ComboBoxItem type-names
/// (e.g. "System.Windows.Controls.ComboBoxItem: Not Started").
/// </summary>
public static class ToDoStatus
{
    public static readonly string[] ValidStatuses =
    [
        "Not Started",
        "In Progress",
        "On Hold",
        "Completed",
    ];

    /// <summary>
    /// Returns a canonical status string. If <paramref name="raw"/> is corrupted
    /// (prefixed with the WPF type name) it is stripped first, then mapped to the
    /// nearest valid status. Returns "Not Started" when nothing matches.
    /// </summary>
    public static string Normalize(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return "Not Started";

        var value = raw.Trim();

        // Strip the WPF ComboBoxItem type-name prefix that gets saved when
        // SelectedValuePath is missing: "System.Windows.Controls.ComboBoxItem: Foo"
        const string comboBoxPrefix = "System.Windows.Controls.ComboBoxItem:";
        if (value.StartsWith(comboBoxPrefix, StringComparison.OrdinalIgnoreCase))
            value = value[comboBoxPrefix.Length..].Trim();

        // Exact match (case-insensitive)
        foreach (var status in ValidStatuses)
        {
            if (string.Equals(value, status, StringComparison.OrdinalIgnoreCase))
                return status;
        }

        // Partial / starts-with match for resilience
        foreach (var status in ValidStatuses)
        {
            if (status.StartsWith(value, StringComparison.OrdinalIgnoreCase) ||
                value.StartsWith(status, StringComparison.OrdinalIgnoreCase))
                return status;
        }

        return "Not Started";
    }

    /// <summary>
    /// Returns true when <paramref name="raw"/> is already a valid canonical status.
    /// </summary>
    public static bool IsValid(string? raw) =>
        raw != null && ValidStatuses.Contains(raw, StringComparer.OrdinalIgnoreCase);
}
