using System.Diagnostics;

namespace WinWork.Core.Services;

/// <summary>
/// Launches RDP (mstsc.exe) sessions with auto-login by briefly registering a
/// TERMSRV/&lt;host&gt; credential via cmdkey.exe and removing it once the RDP window closes.
/// </summary>
public static class RdpLauncher
{
    public static string BuildCmdKeyAddArgs(string host, string username, string password)
        => $"/generic:TERMSRV/{Quote(host)} /user:{Quote(username)} /pass:{Quote(password)}";

    public static string BuildCmdKeyDeleteArgs(string host)
        => $"/delete:TERMSRV/{Quote(host)}";

    public static string BuildMstscArgs(string host, int port)
        => $"/v:{Quote($"{host}:{port}")}";

    private static string Quote(string value) => $"\"{value.Replace("\"", "\\\"")}\"";

    /// <summary>
    /// Launches mstsc.exe for the given host/port. If a password is supplied, registers a
    /// temporary TERMSRV credential first so the connection signs in automatically, then
    /// removes that credential once the RDP window is closed. With no password, mstsc.exe
    /// just launches normally and Windows prompts for credentials as usual.
    /// </summary>
    public static async Task LaunchAsync(string host, int port, string username, string? password)
    {
        if (string.IsNullOrWhiteSpace(host)) return;

        var autoLogin = !string.IsNullOrEmpty(password);
        if (autoLogin)
            await RunAndWaitAsync("cmdkey.exe", BuildCmdKeyAddArgs(host, username, password!));

        var mstsc = Process.Start(new ProcessStartInfo
        {
            FileName = "mstsc.exe",
            Arguments = BuildMstscArgs(host, port),
            UseShellExecute = false
        });

        if (autoLogin && mstsc != null)
        {
            _ = Task.Run(async () =>
            {
                try { await mstsc.WaitForExitAsync(); }
                catch { /* best-effort cleanup */ }
                try { await RunAndWaitAsync("cmdkey.exe", BuildCmdKeyDeleteArgs(host)); }
                catch { /* best-effort cleanup */ }
            });
        }
    }

    private static async Task RunAndWaitAsync(string fileName, string arguments)
    {
        using var process = Process.Start(new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            UseShellExecute = false,
            CreateNoWindow = true
        });
        if (process != null)
            await process.WaitForExitAsync();
    }
}
