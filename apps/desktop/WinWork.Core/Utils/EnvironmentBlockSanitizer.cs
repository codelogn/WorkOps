namespace WinWork.Core.Utils;

/// <summary>
/// Pure filtering for a Windows environment block (a list of "NAME=VALUE" entries).
///
/// When WinWork is a self-contained single-file app that spawns a child .NET process
/// (e.g. pwsh.exe), inherited DOTNET_* variables can point the child at WinWork's bundle
/// runtime and break its DLL init (0xC0000142). This strips those entries. Everything
/// else — including the special "=C:"-style drive variables — is preserved verbatim and
/// in order, so the resulting block stays valid for the OS loader.
/// </summary>
public static class EnvironmentBlockSanitizer
{
    /// <summary>
    /// Returns the entries with DOTNET_* variables removed, and whether any were removed.
    /// Order is preserved. A null input yields an empty result.
    /// </summary>
    public static (IReadOnlyList<string> Kept, bool RemovedAny) StripDotnetVars(IEnumerable<string>? entries)
    {
        var kept = new List<string>();
        var removedAny = false;

        if (entries == null)
            return (kept, false);

        foreach (var entry in entries)
        {
            if (entry != null && entry.StartsWith("DOTNET_", StringComparison.OrdinalIgnoreCase))
            {
                removedAny = true;
                continue;
            }
            if (entry != null)
                kept.Add(entry);
        }

        return (kept, removedAny);
    }
}
