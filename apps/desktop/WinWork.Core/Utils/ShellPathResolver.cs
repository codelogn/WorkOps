using WinWork.Models;

namespace WinWork.Core.Utils;

/// <summary>
/// Resolves a <see cref="LocalShell"/> to a concrete, launchable executable path.
///
/// Why this exists: launching a bare name like "pwsh.exe" via CreateProcess relies on
/// PATH search, which on many machines resolves to the Microsoft Store *App Execution
/// Alias* stub under "...\WindowsApps\pwsh.exe" (a zero-byte reparse point). Launching
/// that stub with a custom environment block fails with 0xC0000142 (STATUS_DLL_INIT_FAILED).
/// Resolving to the real install path (and skipping WindowsApps aliases) avoids this,
/// and falling back to Windows PowerShell keeps terminals working when PowerShell 7 is
/// not installed.
///
/// The logic is kept pure (environment values and file-existence are injected) so it can
/// be unit tested without touching the real machine.
/// </summary>
public static class ShellPathResolver
{
    /// <summary>True when a path lives under a WindowsApps folder (an App Execution Alias stub).</summary>
    public static bool IsAppExecutionAlias(string? path) =>
        !string.IsNullOrEmpty(path) &&
        path.Replace('/', '\\').Contains("\\WindowsApps\\", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Ordered list of candidate full paths for a shell, built from environment folders.
    /// <paramref name="getEnv"/> resolves an environment variable (e.g. "ProgramFiles").
    /// </summary>
    public static IReadOnlyList<string> CandidatePaths(LocalShell shell, Func<string, string?> getEnv)
    {
        var list = new List<string>();
        string? programFiles = getEnv("ProgramFiles");
        string? programFilesX86 = getEnv("ProgramFiles(x86)");
        string? localAppData = getEnv("LOCALAPPDATA");
        string? systemRoot = getEnv("SystemRoot") ?? getEnv("windir");
        string? comSpec = getEnv("ComSpec");

        void Add(string? root, params string[] parts)
        {
            if (string.IsNullOrWhiteSpace(root)) return;
            list.Add(Path.Combine(new[] { root }.Concat(parts).ToArray()));
        }

        switch (shell)
        {
            case LocalShell.Pwsh:
                Add(programFiles, "PowerShell", "7", "pwsh.exe");
                Add(programFilesX86, "PowerShell", "7", "pwsh.exe");
                Add(localAppData, "Microsoft", "PowerShell", "7", "pwsh.exe");
                break;

            case LocalShell.Cmd:
                if (!string.IsNullOrWhiteSpace(comSpec)) list.Add(comSpec);
                Add(systemRoot, "System32", "cmd.exe");
                break;

            case LocalShell.Wsl:
                Add(systemRoot, "System32", "wsl.exe");
                break;

            default: // PowerShell (Windows PowerShell 5.x)
                Add(systemRoot, "System32", "WindowsPowerShell", "v1.0", "powershell.exe");
                Add(systemRoot, "SysWOW64", "WindowsPowerShell", "v1.0", "powershell.exe");
                break;
        }

        return list;
    }

    /// <summary>First candidate that exists (per <paramref name="exists"/>) and is not an alias stub.</summary>
    public static string? PickExisting(IEnumerable<string> candidates, Func<string, bool> exists)
    {
        foreach (var candidate in candidates)
        {
            if (!IsAppExecutionAlias(candidate) && exists(candidate))
                return candidate;
        }
        return null;
    }

    /// <summary>
    /// Resolves a shell to a launchable path, avoiding WindowsApps alias stubs. Pwsh falls
    /// back to Windows PowerShell when PowerShell 7 is not installed. Returns the resolved
    /// full path, or the bare fallback exe name if nothing concrete is found.
    /// </summary>
    public static string Resolve(LocalShell shell, Func<string, string?> getEnv, Func<string, bool> exists)
    {
        string? Pick(LocalShell s) => PickExisting(CandidatePaths(s, getEnv), exists);

        return shell switch
        {
            LocalShell.Cmd => Pick(LocalShell.Cmd) ?? "cmd.exe",
            LocalShell.Wsl => Pick(LocalShell.Wsl) ?? "wsl.exe",
            LocalShell.Pwsh => Pick(LocalShell.Pwsh) ?? Pick(LocalShell.PowerShell) ?? "powershell.exe",
            _ => Pick(LocalShell.PowerShell) ?? "powershell.exe",
        };
    }
}
