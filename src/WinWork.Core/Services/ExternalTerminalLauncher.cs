using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using WinWork.Models;

namespace WinWork.Core.Services;

/// <summary>
/// Launches terminal sessions as external windows.
/// When Windows Terminal (wt.exe) is available, multiple profiles from the same
/// workspace are opened as tabs in a single wt window. Without wt, each profile
/// falls back to its own native console window.
/// </summary>
public static class ExternalTerminalLauncher
{
    // ── Public API ─────────────────────────────────────────────────────────

    /// <summary>
    /// Opens all profiles from a workspace. Uses Windows Terminal tabs when available;
    /// falls back to separate windows per profile otherwise.
    /// </summary>
    public static void LaunchWorkspace(IEnumerable<TerminalProfile> profiles, string? folderOverride)
    {
        var list = profiles.ToList();
        if (list.Count == 0) return;

        var wt = FindWindowsTerminal();
        if (wt != null)
        {
            LaunchInWindowsTerminal(wt, list, folderOverride);
            return;
        }

        // Fallback: no Windows Terminal — open each profile in its own window.
        // Group by shell so same-type profiles at least hit the same executable.
        foreach (var profile in list)
            LaunchProfile(profile, folderOverride);
    }

    /// <summary>Opens a single profile as its own window (used by the picker "Open New Terminal").</summary>
    public static void LaunchProfile(TerminalProfile profile, string? folderOverride)
    {
        var wt = FindWindowsTerminal();
        if (wt != null)
        {
            LaunchInWindowsTerminal(wt, new List<TerminalProfile> { profile }, folderOverride);
            return;
        }

        if (profile.Mode == TerminalProfileMode.SSH && profile.Ssh != null)
            LaunchSshWindow(profile.Ssh);
        else
            LaunchLocalWindow(profile.Local ?? new LocalProfileConfig(), folderOverride);
    }

    /// <summary>Opens a single local shell in its own native console window (no wt fallback).</summary>
    public static void LaunchLocal(LocalProfileConfig local, string? folderOverride)
    {
        var wt = FindWindowsTerminal();
        if (wt != null)
        {
            var profile = new TerminalProfile
            {
                Mode = TerminalProfileMode.Local,
                Local = local
            };
            LaunchInWindowsTerminal(wt, new List<TerminalProfile> { profile }, folderOverride);
            return;
        }
        LaunchLocalWindow(local, folderOverride);
    }

    // ── Windows Terminal ────────────────────────────────────────────────────

    private static void LaunchInWindowsTerminal(string wtExe, List<TerminalProfile> profiles, string? folderOverride)
    {
        // wt syntax: wt [first-tab-args] ; new-tab [second-tab-args] ; new-tab ...
        var args = new StringBuilder();
        for (int i = 0; i < profiles.Count; i++)
        {
            if (i > 0) args.Append(" ; new-tab ");
            args.Append(BuildWtTabArg(profiles[i], folderOverride));
        }

        var psi = new ProcessStartInfo
        {
            FileName = wtExe,
            Arguments = args.ToString(),
            UseShellExecute = false,
            WindowStyle = ProcessWindowStyle.Normal
        };
        StripHostRuntimeVars(psi);
        StartForeground(psi);
    }

    private static string BuildWtTabArg(TerminalProfile profile, string? folderOverride)
    {
        var sb = new StringBuilder();

        if (profile.Mode == TerminalProfileMode.SSH && profile.Ssh != null)
        {
            var ssh = profile.Ssh;
            sb.Append("ssh ");
            if (ssh.AuthType == SshAuthType.OpenSSHKey && !string.IsNullOrWhiteSpace(ssh.KeyPath))
                sb.Append($"-i \"{ssh.KeyPath.TrimEnd('\\', '/')}\" ");
            sb.Append($"-p {ssh.Port} {ssh.Username}@{ssh.Host}");
        }
        else
        {
            var local = profile.Local ?? new LocalProfileConfig();
            var workDir = !string.IsNullOrWhiteSpace(folderOverride) ? folderOverride : local.StartupDirectory;

            // Bug fix: strip trailing backslash before embedding in quotes.
            // "C:\dir\" would be parsed as escaped-quote, leaving the path unterminated.
            if (!string.IsNullOrWhiteSpace(workDir) && Directory.Exists(workDir))
                sb.Append($"-d \"{workDir.TrimEnd('\\', '/')}\" ");

            var exe = local.Shell switch
            {
                LocalShell.Cmd => "cmd",
                LocalShell.Pwsh => "pwsh",
                LocalShell.Wsl => "wsl",
                _ => "powershell"
            };
            sb.Append(exe);

            if (!string.IsNullOrWhiteSpace(local.StartupCommand))
            {
                // Bug fix: startup commands with double-quotes break wt.exe's `;`-separated
                // multi-tab argument parsing because wt tracks quote parity across the whole
                // command line. Use -EncodedCommand (base64) for PowerShell shells to bypass
                // all quoting issues. For cmd, wrap in a quoted block with inner quotes escaped.
                switch (local.Shell)
                {
                    case LocalShell.Cmd:
                        var cmdEscaped = local.StartupCommand.Replace("\"", "\\\"");
                        sb.Append($" /K \"{cmdEscaped}\"");
                        break;
                    case LocalShell.Wsl:
                        var wslEscaped = local.StartupCommand.Replace("\"", "\\\"");
                        sb.Append($" -e bash -lic \"{wslEscaped}\"");
                        break;
                    default: // powershell + pwsh: use -EncodedCommand to avoid all quoting issues
                        var encoded = Convert.ToBase64String(
                            System.Text.Encoding.Unicode.GetBytes(local.StartupCommand));
                        sb.Append($" -NoExit -EncodedCommand {encoded}");
                        break;
                }
            }
        }

        return sb.ToString();
    }

    private static string? FindWindowsTerminal()
    {
        // Check PATH first
        var fromPath = FindOnPath("wt.exe");
        if (fromPath != null) return fromPath;

        // MS Store install location
        var storeLocation = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Microsoft", "WindowsApps", "wt.exe");
        if (File.Exists(storeLocation)) return storeLocation;

        return null;
    }

    // ── Native window fallbacks (no Windows Terminal) ───────────────────────

    private static void LaunchLocalWindow(LocalProfileConfig local, string? folderOverride)
    {
        var exe = local.Shell switch
        {
            LocalShell.Cmd => "cmd.exe",
            LocalShell.Pwsh => "pwsh.exe",
            LocalShell.Wsl => "wsl.exe",
            _ => "powershell.exe"
        };

        var workDir = !string.IsNullOrWhiteSpace(folderOverride) ? folderOverride : local.StartupDirectory;

        var psi = new ProcessStartInfo
        {
            FileName = exe,
            UseShellExecute = false,
            CreateNoWindow = false,
            WindowStyle = ProcessWindowStyle.Normal
        };

        if (!string.IsNullOrWhiteSpace(workDir) && Directory.Exists(workDir))
            psi.WorkingDirectory = workDir.TrimEnd('\\', '/');

        if (!string.IsNullOrWhiteSpace(local.StartupCommand))
        {
            psi.Arguments = local.Shell switch
            {
                LocalShell.Cmd => $"/K {local.StartupCommand}",
                LocalShell.Wsl => $"-e bash -lic \"{local.StartupCommand}\"",
                _ => $"-NoExit -Command \"{local.StartupCommand.Replace("\"", "\\\"")}\""
            };
        }

        StripHostRuntimeVars(psi);
        StartForeground(psi);
    }

    private static void LaunchSshWindow(SshProfileConfig ssh)
    {
        var args = new StringBuilder();
        if (ssh.AuthType == SshAuthType.OpenSSHKey && !string.IsNullOrWhiteSpace(ssh.KeyPath))
            args.Append($"-i \"{ssh.KeyPath}\" ");
        args.Append($"-p {ssh.Port} {ssh.Username}@{ssh.Host}");

        var psi = new ProcessStartInfo
        {
            FileName = "ssh.exe",
            Arguments = args.ToString(),
            UseShellExecute = false,
            CreateNoWindow = false,
            WindowStyle = ProcessWindowStyle.Normal
        };

        StripHostRuntimeVars(psi);
        StartForeground(psi);
    }

    // ── Shared helpers ──────────────────────────────────────────────────────

    private static void StripHostRuntimeVars(ProcessStartInfo psi)
    {
        var toRemove = psi.Environment.Keys
            .Where(k => k.StartsWith("DOTNET_", StringComparison.OrdinalIgnoreCase))
            .ToList();
        foreach (var k in toRemove)
            psi.Environment.Remove(k);
    }

    private static string? FindOnPath(string exe)
    {
        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var dir in pathEnv.Split(Path.PathSeparator))
        {
            var full = Path.Combine(dir.Trim(), exe);
            if (File.Exists(full)) return full;
        }
        return null;
    }

    // ── Foreground handling ─────────────────────────────────────────────────

    private const int ASFW_ANY = -1;
    private const int SW_RESTORE = 9;
    private const int SW_SHOW = 5;

    [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(int dwProcessId);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);

    private static void StartForeground(ProcessStartInfo psi)
    {
        AllowSetForegroundWindow(ASFW_ANY);

        var process = Process.Start(psi);
        if (process == null) return;

        Task.Run(() =>
        {
            try
            {
                for (int i = 0; i < 60; i++)
                {
                    if (process.HasExited) return;
                    process.Refresh();
                    var h = process.MainWindowHandle;
                    if (h != IntPtr.Zero)
                    {
                        if (IsIconic(h)) ShowWindow(h, SW_RESTORE);
                        else ShowWindow(h, SW_SHOW);
                        SetForegroundWindow(h);
                        return;
                    }
                    Thread.Sleep(50);
                }
            }
            catch { /* best-effort */ }
        });
    }
}
