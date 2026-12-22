using System.Text;
using WinWork.Models;

namespace WorkOps.Mac.Platform;

/// <summary>A shell a terminal session runs on the Mac.</summary>
public enum MacShell { Default, Zsh, Bash, Fish, Pwsh }

/// <summary>One session to start in the Mac terminal app.</summary>
public sealed record MacTerminalSession(string Title, MacShell Shell = MacShell.Default, string? Directory = null,
    string? Command = null, MacSshTarget? Ssh = null);

/// <summary>
/// An SSH destination. Key auth uses <see cref="KeyPath"/>. When <see cref="CredentialKey"/> names a password or
/// key passphrase saved in the Keychain, ssh reads it through the WorkOps askpass helper; otherwise ssh prompts.
/// </summary>
public sealed record MacSshTarget(string Host, int Port, string User, string? KeyPath, string? CredentialKey = null);

/// <summary>
/// Opens terminal sessions in Terminal.app (or another terminal app chosen in Settings) by writing a
/// one-shot <c>.command</c> script and handing it to <c>open -a</c>. No Apple Events / Automation
/// permission is needed and nothing runs through a shell string built by WorkOps except the
/// user's own command, which is quoted as a single argument.
/// </summary>
public sealed class MacTerminalLauncher(IMacProcess process, string? scriptDirectory = null)
{
    public const string DefaultTerminalApp = "Terminal";
    public string ScriptDirectory { get; } = scriptDirectory ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Caches", "WorkOps", "Launch");

    /// <summary>Maps Windows shell names stored on shared items to the closest Mac shell.</summary>
    public static MacShell MapShell(string? stored) => (stored ?? "").Trim().ToLowerInvariant() switch
    {
        "zsh" => MacShell.Zsh,
        "bash" or "git bash" or "gitbash" or "wsl" => MacShell.Bash,
        "fish" => MacShell.Fish,
        "pwsh" or "powershell" or "powershell 7" => MacShell.Pwsh,
        _ => MacShell.Default // CMD, empty and unknown values use the user's login shell.
    };
    public static MacShell MapShell(LocalShell shell) => shell switch
    {
        LocalShell.Wsl => MacShell.Bash,
        LocalShell.PowerShell or LocalShell.Pwsh => MacShell.Pwsh,
        _ => MacShell.Default
    };

    /// <summary>POSIX single-quote quoting: the result is always one shell word.</summary>
    public static string Quote(string value) => "'" + value.Replace("'", "'\\''") + "'";

    /// <summary>Common install locations for shells that do not ship with macOS.</summary>
    public static string ShellPath(MacShell shell, Func<string, bool>? exists = null)
    {
        exists ??= File.Exists;
        string[] candidates = shell switch
        {
            MacShell.Zsh => ["/bin/zsh"],
            MacShell.Bash => ["/opt/homebrew/bin/bash", "/usr/local/bin/bash", "/bin/bash"],
            MacShell.Fish => ["/opt/homebrew/bin/fish", "/usr/local/bin/fish"],
            MacShell.Pwsh => ["/usr/local/bin/pwsh", "/opt/homebrew/bin/pwsh", "/usr/local/microsoft/powershell/7/pwsh"],
            _ => []
        };
        var found = candidates.FirstOrDefault(exists);
        if (found != null) return found;
        if (shell is MacShell.Fish or MacShell.Pwsh)
            throw new FileNotFoundException($"{(shell == MacShell.Fish ? "fish" : "PowerShell (pwsh)")} is not installed on this Mac.");
        return "\"${SHELL:-/bin/zsh}\"";
    }

    public const string AskpassName = "workops-askpass";
    public string AskpassPath => Path.Combine(ScriptDirectory, AskpassName);

    /// <summary>
    /// SSH_ASKPASS helper. It answers ssh's first password or passphrase prompt from the Keychain item that
    /// WORKOPS_CREDENTIAL_KEY names (the secret never appears in a command line, script or the terminal), and
    /// asks in the terminal for anything else, such as a new host key or a retry after a wrong password.
    /// </summary>
    public const string AskpassScript = """
        #!/bin/sh
        # WorkOps: answers ssh's password prompt from your Keychain once, then asks in the terminal.
        case "$1" in
          *assword*|*assphrase*)
            if [ -n "$WORKOPS_CREDENTIAL_KEY" ] && [ -n "$WORKOPS_ASKPASS_FLAG" ] && [ ! -e "$WORKOPS_ASKPASS_FLAG" ]; then
              : > "$WORKOPS_ASKPASS_FLAG"
              if /usr/bin/security find-generic-password -s WorkOps -a "$WORKOPS_CREDENTIAL_KEY" -w 2>/dev/null; then exit 0; fi
            fi
            printf '%s' "$1" > /dev/tty
            stty -echo < /dev/tty
            IFS= read -r answer < /dev/tty
            stty echo < /dev/tty
            printf '\n' > /dev/tty
            ;;
          *)
            printf '%s' "$1" > /dev/tty
            IFS= read -r answer < /dev/tty
            ;;
        esac
        printf '%s\n' "$answer"

        """;

    /// <summary>The script body Terminal runs. Pure, so it can be tested without a Mac.</summary>
    public static string BuildScript(MacTerminalSession session, Func<string, bool>? exists = null, string? askpassPath = null)
    {
        var script = new StringBuilder("#!/bin/zsh\n");
        script.Append("rm -f -- \"$0\"\n"); // One-shot: the script deletes itself as soon as it starts.
        script.Append("printf '\\033]0;%s\\007' ").Append(Quote(session.Title)).Append('\n');
        if (!string.IsNullOrWhiteSpace(session.Directory))
            script.Append("cd -- ").Append(Quote(session.Directory)).Append(" || exit 1\n");
        if (session.Ssh is { } ssh)
        {
            if (string.IsNullOrWhiteSpace(ssh.Host) || ssh.Host.StartsWith('-'))
                throw new ArgumentException("Enter a valid server host name.");
            var args = new List<string> { "ssh" };
            if (ssh.Port is > 0 and not 22) { args.Add("-p"); args.Add(ssh.Port.ToString()); }
            if (!string.IsNullOrWhiteSpace(ssh.KeyPath)) { args.Add("-i"); args.Add(Quote(ExpandHome(ssh.KeyPath))); }
            if (!string.IsNullOrWhiteSpace(session.Command)) args.Add("-t");
            args.Add("--");
            args.Add(Quote(string.IsNullOrWhiteSpace(ssh.User) ? ssh.Host : ssh.User + "@" + ssh.Host));
            if (!string.IsNullOrWhiteSpace(session.Command))
                args.Add(Quote(session.Command + "; exec \"${SHELL:-/bin/sh}\" -l"));
            if (!string.IsNullOrWhiteSpace(ssh.CredentialKey) && askpassPath != null)
            {
                // Saved password: ssh asks the helper instead of the user. The flag file makes the helper answer
                // from the Keychain only once, so a wrong saved password falls back to typing it.
                script.Append("export SSH_ASKPASS=").Append(Quote(askpassPath)).Append(" SSH_ASKPASS_REQUIRE=force")
                    .Append(" WORKOPS_CREDENTIAL_KEY=").Append(Quote(ssh.CredentialKey)).Append('\n');
                script.Append("export WORKOPS_ASKPASS_FLAG=\"${TMPDIR:-/tmp}/workops-askpass-$$\"\n");
                script.Append(string.Join(' ', args)).Append('\n');
                script.Append("status=$?; rm -f -- \"$WORKOPS_ASKPASS_FLAG\"; exit $status\n");
                return script.ToString();
            }
            script.Append("exec ").Append(string.Join(' ', args)).Append('\n');
            return script.ToString();
        }
        var shell = ShellPath(session.Shell, exists);
        var command = session.Command?.Trim();
        if (string.IsNullOrEmpty(command)) { script.Append("exec ").Append(shell).Append(" -l\n"); return script.ToString(); }
        script.Append(session.Shell switch
        {
            MacShell.Pwsh => $"exec {shell} -NoLogo -NoExit -Command {Quote(command)}\n",
            MacShell.Fish => $"exec {shell} -l -C {Quote(command)}\n",
            _ => $"exec {shell} -l -c {Quote(command + "; exec " + shell + " -l")}\n"
        });
        return script.ToString();
    }

    private static string ExpandHome(string path) => path.StartsWith("~/", StringComparison.Ordinal)
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), path[2..]) : path;

    /// <summary>Writes one script per session and opens them; each becomes a window or tab of the terminal app.</summary>
    public async Task<int> OpenAsync(IEnumerable<MacTerminalSession> sessions, string? terminalApp = null)
    {
        var list = sessions.ToList();
        if (list.Count == 0) throw new ArgumentException("This item has no terminal sessions to open.");
        var needsAskpass = list.Any(s => !string.IsNullOrWhiteSpace(s.Ssh?.CredentialKey));
        var scripts = list.Select(s => BuildScript(s, askpassPath: needsAskpass ? AskpassPath : null)).ToList(); // Validate everything before opening anything.
        Directory.CreateDirectory(ScriptDirectory);
        if (needsAskpass)
        {
            await File.WriteAllTextAsync(AskpassPath, AskpassScript);
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(AskpassPath, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        var app = string.IsNullOrWhiteSpace(terminalApp) ? DefaultTerminalApp : terminalApp.Trim();
        foreach (var script in scripts)
        {
            var path = Path.Combine(ScriptDirectory, "workops-" + Guid.NewGuid().ToString("N") + ".command");
            await File.WriteAllTextAsync(path, script);
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            var result = await process.RunAsync("/usr/bin/open", ["-a", app, path]);
            if (result.ExitCode != 0)
            {
                File.Delete(path);
                throw new IOException($"macOS could not open {app}. Check the terminal app name in Settings.");
            }
        }
        return scripts.Count;
    }

    /// <summary>
    /// Sessions for a Terminal Workspace item: local and SSH profiles in their saved order, capped like Windows.
    /// Server-linked profiles are resolved through <paramref name="servers"/>.
    /// </summary>
    public static IReadOnlyList<MacTerminalSession> SessionsFor(TerminalsConfig config, Func<int, ServerConfig?> servers)
    {
        var result = new List<MacTerminalSession>();
        foreach (var profile in config.Profiles.OrderBy(p => p.Order).Take(Math.Max(1, config.MaxAutoOpenTabs)))
        {
            switch (profile.Mode)
            {
                case TerminalProfileMode.Local:
                    result.Add(new(profile.Name, MapShell(profile.Local?.Shell ?? LocalShell.Cmd),
                        MacPathOrNull(profile.Local?.StartupDirectory), profile.Local?.StartupCommand ?? profile.StartupCommand));
                    break;
                case TerminalProfileMode.SSH when profile.Ssh is { } ssh:
                    result.Add(new(profile.Name, Command: profile.StartupCommand,
                        Ssh: new(ssh.Host, ssh.Port, ssh.Username, ssh.AuthType == SshAuthType.OpenSSHKey ? MacPathOrNull(ssh.KeyPath) : null,
                            ssh.CredentialKey ?? profile.CredentialKey)));
                    break;
                case TerminalProfileMode.ServerRef when profile.ServerLinkId is { } id && servers(id) is { OS: ServerOS.Linux } server:
                    result.Add(new(profile.Name, Command: profile.StartupCommand, Ssh: ForServer(server)));
                    break;
            }
        }
        return result;
    }

    public static MacSshTarget ForServer(ServerConfig server) => new(server.Host, server.Port, server.Username,
        server.AuthType == SshAuthType.OpenSSHKey ? MacPathOrNull(server.KeyPath) : null, server.CredentialKey);

    /// <summary>Windows paths (C:\…) are dropped on the Mac; ~ and absolute POSIX paths are kept.</summary>
    public static string? MacPathOrNull(string? path) =>
        !string.IsNullOrWhiteSpace(path) && (path.StartsWith('/') || path.StartsWith("~/", StringComparison.Ordinal)) ? path : null;

    /// <summary>rdp:// URL understood by Microsoft's Windows App (formerly Remote Desktop) on macOS.</summary>
    public static string RdpUrl(ServerConfig server)
    {
        if (string.IsNullOrWhiteSpace(server.Host)) throw new ArgumentException("Enter the server host name.");
        var address = Uri.EscapeDataString(server.Host.Trim());
        if (server.Port is > 0 and not 3389) address += ":" + server.Port;
        var url = "rdp://full%20address=s:" + address;
        if (!string.IsNullOrWhiteSpace(server.Username)) url += "&username=s:" + Uri.EscapeDataString(server.Username);
        return url;
    }
}
