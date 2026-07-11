using System;
using System.Collections.Generic;
using System.Linq;

namespace WinWork.Models;

/// <summary>
/// Parse/normalize comma-separated Folder Path open targets (Explorer + shells).
/// </summary>
public static class FolderOpenTargetsHelper
{
    public const string Explorer = "Explorer";
    public const string PowerShell = "PowerShell";
    public const string GitBash = "Git Bash";
    public const string Cmd = "CMD";

    /// <summary>Canonical order used when normalizing.</summary>
    public static readonly IReadOnlyList<string> KnownTargets = new[]
    {
        Explorer,
        PowerShell,
        GitBash,
        Cmd
    };

    private static readonly Dictionary<string, string> CanonicalByKey =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["explorer"] = Explorer,
            ["powershell"] = PowerShell,
            ["git bash"] = GitBash,
            ["gitbash"] = GitBash,
            ["cmd"] = Cmd,
            ["command prompt"] = Cmd
        };

    /// <summary>
    /// Parse a stored CSV into an ordered distinct list of known canonical tokens.
    /// Null/empty/whitespace yields an empty list (caller treats as Explorer-only default).
    /// </summary>
    public static IReadOnlyList<string> Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return Array.Empty<string>();

        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var part in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!TryCanonicalize(part, out var canonical))
                continue;
            if (!seen.Add(canonical))
                continue;
            result.Add(canonical);
        }

        // Stable order matching KnownTargets
        return KnownTargets.Where(t => seen.Contains(t)).ToList();
    }

    /// <summary>
    /// Normalize selected targets to a canonical CSV. Empty selection becomes <c>Explorer</c>
    /// so Folder Path clicks never become no-ops.
    /// </summary>
    public static string Normalize(IEnumerable<string>? targets)
    {
        var parsed = Parse(targets == null ? null : string.Join(",", targets));
        if (parsed.Count == 0)
            return Explorer;
        return string.Join(",", parsed);
    }

    /// <summary>
    /// Targets to open on click. Null/empty stored value → Explorer only.
    /// </summary>
    public static IReadOnlyList<string> ResolveForOpen(string? value)
    {
        var parsed = Parse(value);
        return parsed.Count == 0 ? new[] { Explorer } : parsed;
    }

    public static bool TryCanonicalize(string? raw, out string canonical)
    {
        canonical = Explorer;
        if (string.IsNullOrWhiteSpace(raw))
            return false;

        var key = raw.Trim();
        if (CanonicalByKey.TryGetValue(key, out var mapped))
        {
            canonical = mapped;
            return true;
        }

        return false;
    }
}
