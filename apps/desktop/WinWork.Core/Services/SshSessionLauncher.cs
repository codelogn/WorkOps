using System.Text;
using WinWork.Core.Interfaces;
using WinWork.Models;

namespace WinWork.Core.Services;

/// <summary>
/// Builds and starts an SSH session inside a ConPTY session. Credential auto-injection is
/// handled by the terminal control that attaches to the returned session (it owns the single
/// reader of the output stream), not by this launcher.
/// </summary>
public class SshSessionLauncher
{
    private readonly ITerminalDependencyService _deps;

    public SshSessionLauncher(ITerminalDependencyService deps)
    {
        _deps = deps;
    }

    public async Task<ConPtySessionService> LaunchAsync(SshProfileConfig ssh, int cols = 120, int rows = 30)
    {
        var sshExe = await _deps.FindSshExeAsync()
            ?? throw new InvalidOperationException("ssh.exe not found. Enable Windows OpenSSH via Optional Features.");

        var args = new StringBuilder();
        if (ssh.AuthType == SshAuthType.OpenSSHKey && !string.IsNullOrWhiteSpace(ssh.KeyPath))
            args.Append($"-i \"{ssh.KeyPath}\" ");
        args.Append($"-p {ssh.Port} ");
        args.Append($"{ssh.Username}@{ssh.Host}");

        var session = new ConPtySessionService();
        session.Start($"\"{sshExe}\" {args}", workingDirectory: null, cols: cols, rows: rows);
        return session;
    }
}
