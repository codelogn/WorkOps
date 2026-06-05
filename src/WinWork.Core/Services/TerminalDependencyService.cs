using WinWork.Core.Interfaces;
using WinWork.Models;

namespace WinWork.Core.Services;

public class TerminalDependencyService : ITerminalDependencyService
{
    public async Task<string?> FindSshExeAsync()
    {
        // Check PATH first
        var fromPath = await FindOnPathAsync("ssh.exe");
        if (fromPath != null) return fromPath;

        // Known OpenSSH install locations
        var candidates = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "OpenSSH", "ssh.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "OpenSSH", "ssh.exe")
        };
        return candidates.FirstOrDefault(File.Exists);
    }

    public Task<string?> FindShellAsync(string shell)
    {
        var exe = shell.ToLowerInvariant() switch
        {
            "powershell" => "powershell.exe",
            "cmd" => "cmd.exe",
            "pwsh" => "pwsh.exe",
            "wsl" => "wsl.exe",
            _ => shell
        };
        var result = FindOnPathSync(exe) ?? (File.Exists(exe) ? exe : null);
        return Task.FromResult(result);
    }

    public async Task<List<TerminalDependencyWarning>> CheckProfilesAsync(TerminalsConfig config)
    {
        var warnings = new List<TerminalDependencyWarning>();
        bool hasSsh = config.Profiles.Any(p => p.Mode == TerminalProfileMode.SSH);
        bool hasPwsh = config.Profiles.Any(p => p.Mode == TerminalProfileMode.Local && p.Local?.Shell == LocalShell.Pwsh);
        bool hasWsl = config.Profiles.Any(p => p.Mode == TerminalProfileMode.Local && p.Local?.Shell == LocalShell.Wsl);

        if (hasSsh && await FindSshExeAsync() == null)
            warnings.Add(new TerminalDependencyWarning { Message = "⚠ Windows OpenSSH (ssh.exe) not found. SSH profiles will fail to connect. Enable via Windows Optional Features." });

        if (hasPwsh && await FindShellAsync("pwsh") == null)
            warnings.Add(new TerminalDependencyWarning { Message = "⚠ PowerShell 7 (pwsh.exe) not found. That profile will fail to launch." });

        if (hasWsl && await FindShellAsync("wsl") == null)
            warnings.Add(new TerminalDependencyWarning { Message = "⚠ WSL not found on this machine. That profile will not launch." });

        foreach (var p in config.Profiles.Where(p => p.Mode == TerminalProfileMode.SSH))
        {
            if (string.IsNullOrWhiteSpace(p.Ssh?.Host) || string.IsNullOrWhiteSpace(p.Ssh?.Username))
            {
                warnings.Add(new TerminalDependencyWarning { Message = "⚠ One or more SSH profiles are missing a host or username." });
                break;
            }
        }

        foreach (var p in config.Profiles)
        {
            var needsAuth = p.Mode == TerminalProfileMode.SSH &&
                            p.Ssh?.AuthType is SshAuthType.OpenSSHKey or SshAuthType.Password;
            if (needsAuth && p.CredentialKey == null)
            {
                warnings.Add(new TerminalDependencyWarning { Message = "⚠ Auth configured but no credential stored yet. Open Configure to set it." });
                break;
            }
        }

        return warnings;
    }

    private static Task<string?> FindOnPathAsync(string exe) =>
        Task.FromResult(FindOnPathSync(exe));

    private static string? FindOnPathSync(string exe)
    {
        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var dir in pathEnv.Split(Path.PathSeparator))
        {
            var full = Path.Combine(dir.Trim(), exe);
            if (File.Exists(full)) return full;
        }
        return null;
    }
}
