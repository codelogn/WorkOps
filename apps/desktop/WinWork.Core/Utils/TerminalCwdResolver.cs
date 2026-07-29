namespace WinWork.Core.Utils;

/// <summary>
/// Picks the working directory for a "new tab, same directory" request.
///
/// ConPTY never reports a child's working directory, so callers assemble it from several
/// sources of varying reliability and pass them here in priority order: the shell process's own
/// Win32 current directory (read from its PEB — tracks `cd` in cmd.exe and WSL, but rarely in
/// PowerShell/pwsh, which keep their own location stack), an OSC 7/9;9 shell-integration report
/// (opt-in, covers PowerShell when enabled), and finally the profile's configured startup
/// directory.
/// </summary>
public static class TerminalCwdResolver
{
    public static string? Resolve(string? processCwd, string? oscReportedCwd, string? profileStartupDirectory)
    {
        if (IsUsableDirectory(processCwd)) return processCwd;
        if (IsUsableDirectory(oscReportedCwd)) return oscReportedCwd;
        if (IsUsableDirectory(profileStartupDirectory)) return profileStartupDirectory;
        return null;
    }

    /// <summary>
    /// A minimal sanity check — a rooted, not-obviously-empty path. Existence is deliberately not
    /// checked here: that requires touching the filesystem, which callers can do with
    /// <c>Directory.Exists</c> before use if they want the extra safety.
    /// </summary>
    public static bool IsUsableDirectory(string? path) =>
        !string.IsNullOrWhiteSpace(path) && System.IO.Path.IsPathRooted(path);
}
