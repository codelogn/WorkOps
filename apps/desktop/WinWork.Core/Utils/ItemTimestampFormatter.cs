using System.Globalization;

namespace WinWork.Core.Utils;

/// <summary>Formats stored UTC timestamps for display in the current machine's local time.</summary>
public static class ItemTimestampFormatter
{
    public static string Format(DateTime value)
    {
        if (value == DateTime.MinValue) return string.Empty;
        // SQLite materializes UTC values without a Kind. Never interpret them as local.
        var utc = value.Kind == DateTimeKind.Unspecified
            ? DateTime.SpecifyKind(value, DateTimeKind.Utc)
            : value;
        return utc.ToLocalTime().ToString("MMM d, yyyy h:mm tt", CultureInfo.InvariantCulture);
    }
}
