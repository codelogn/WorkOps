namespace WinWork.Core.PeerSync;

/// <summary>
/// The Windows Firewall rules LAN sharing needs, so another device (such as a Mac) can find and reach this PC:
/// inbound TCP on the LAN port and inbound UDP 5353 (mDNS), for this WorkOps executable only and only on
/// Private networks. Windows' own first-run prompt allows only the profile ticked at the time, so a PC that
/// was on a Public network then (or whose prompt was dismissed) silently blocks other devices.
/// The command runs elevated (one UAC prompt) only when the user presses the button for it.
/// </summary>
public static class WindowsFirewallRules
{
    public const string TcpRuleName = "WorkOps LAN sync (HTTPS)";
    public const string MdnsRuleName = "WorkOps LAN sync (mDNS)";

    /// <summary>Arguments for <c>cmd.exe</c>: replace both rules (delete, then add) in one elevated run.</summary>
    public static string CommandLine(string executablePath, int port)
    {
        if (port is < 1024 or > 65535) throw new ArgumentOutOfRangeException(nameof(port), "Choose a port from 1024 to 65535.");
        // A full Windows path (C:\… or \\server\…), checked by hand so it also holds when tests run elsewhere.
        var full = executablePath is { Length: > 3 } p &&
            ((char.IsAsciiLetter(p[0]) && p[1] == ':' && p[2] == '\\') || p.StartsWith(@"\\", StringComparison.Ordinal));
        if (string.IsNullOrWhiteSpace(executablePath) || !full ||
            executablePath.IndexOfAny(['"', '&', '|', '<', '>', '^', '%', '\r', '\n']) >= 0)
            throw new ArgumentException("WorkOps's own path can't be used in a firewall rule.", nameof(executablePath));
        string Rule(string name, string protocol, int localPort) =>
            $"netsh advfirewall firewall delete rule name=\"{name}\" >nul 2>&1 & " +
            $"netsh advfirewall firewall add rule name=\"{name}\" dir=in action=allow protocol={protocol} " +
            $"localport={localPort} profile=private program=\"{executablePath}\" enable=yes";
        return "/c " + Rule(TcpRuleName, "TCP", port) + " & " + Rule(MdnsRuleName, "UDP", 5353);
    }
}
