using System.Text;
using WinWork.Core.Interfaces;
using WinWork.Models;

namespace WinWork.Core.Services;

/// <summary>
/// Builds and starts an SSH session inside a ConPTY session.
/// </summary>
public class SshSessionLauncher
{
    private readonly ISecretStorage _secrets;
    private readonly ITerminalDependencyService _deps;

    public SshSessionLauncher(ISecretStorage secrets, ITerminalDependencyService deps)
    {
        _secrets = secrets;
        _deps = deps;
    }

    public async Task<ConPtySessionService> LaunchAsync(SshProfileConfig ssh, string profileId, int linkId,
        int cols = 120, int rows = 30)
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

        // Credential injection — watch stdout for prompts and inject the stored credential
        if (ssh.CredentialKey != null)
        {
            var credKey = $"WinWork:terminal:{linkId}:{profileId}:{(ssh.AuthType == SshAuthType.OpenSSHKey ? "passphrase" : "password")}";
            var secret = await _secrets.RetrieveAsync(credKey);
            if (!string.IsNullOrEmpty(secret) && session.OutputStream != null && session.InputStream != null)
            {
                _ = InjectCredentialAsync(session, secret);
            }
        }

        return session;
    }

    private static async Task InjectCredentialAsync(ConPtySessionService session, string secret)
    {
        // Read output looking for a passphrase/password prompt, then inject the secret
        try
        {
            var buf = new byte[4096];
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var sb = new StringBuilder();
            while (!cts.Token.IsCancellationRequested && session.OutputStream != null)
            {
                int n = await session.OutputStream.ReadAsync(buf, 0, buf.Length, cts.Token);
                if (n <= 0) break;
                sb.Append(Encoding.UTF8.GetString(buf, 0, n));
                var text = sb.ToString().ToLowerInvariant();
                if (text.Contains("passphrase") || text.Contains("password:") || text.Contains("password for"))
                {
                    if (session.InputStream != null)
                    {
                        var bytes = Encoding.UTF8.GetBytes(secret + "\r");
                        await session.InputStream.WriteAsync(bytes, 0, bytes.Length, cts.Token);
                        await session.InputStream.FlushAsync(cts.Token);
                    }
                    return;
                }
            }
        }
        catch { /* Prompt injection is best-effort */ }
    }
}
