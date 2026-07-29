namespace WinWork.Core.Utils;

/// <summary>
/// Pure serialization / membership logic for the set of window "targets" that the
/// animated lighting effect is applied to. Targets are stored as a CSV of stable
/// keys (e.g. "DockBar,Main"); the UI maps each key to a window type.
/// </summary>
public static class LightingTargets
{
    /// <summary>Parses a CSV string into an ordered, de-duplicated list of keys.</summary>
    public static IReadOnlyList<string> Parse(string? csv)
    {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(csv))
            return result;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (seen.Add(part))
                result.Add(part);
        }
        return result;
    }

    /// <summary>Serializes keys to a CSV string, preserving order and dropping blanks/dupes.</summary>
    public static string Format(IEnumerable<string> keys)
    {
        if (keys == null) return string.Empty;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var ordered = new List<string>();
        foreach (var key in keys)
        {
            if (string.IsNullOrWhiteSpace(key)) continue;
            var trimmed = key.Trim();
            if (seen.Add(trimmed))
                ordered.Add(trimmed);
        }
        return string.Join(",", ordered);
    }

    /// <summary>True when <paramref name="key"/> is present in the CSV (case-insensitive).</summary>
    public static bool Contains(string? csv, string? key)
    {
        if (string.IsNullOrWhiteSpace(csv) || string.IsNullOrWhiteSpace(key))
            return false;

        foreach (var part in csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (string.Equals(part, key, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }
}
