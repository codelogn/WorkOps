using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace WinWork.UI.Utils;

/// <summary>
/// Writes a per-session startup/install/upgrade log before the DI host is available.
/// </summary>
public static class StartupSessionLogger
{
    private static readonly object _lock = new();
    private static string? _sessionLogPath;
    private static string? _latestLogPath;

    public static string LogDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WinWork", "logs", "startup");

    public static string? SessionLogPath => _sessionLogPath;

    public static string LatestLogPath =>
        _latestLogPath ?? Path.Combine(LogDirectory, "latest.log");

    public static void BeginSession()
    {
        lock (_lock)
        {
            Directory.CreateDirectory(LogDirectory);
            var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            _sessionLogPath = Path.Combine(LogDirectory, $"session_{stamp}.log");
            _latestLogPath = Path.Combine(LogDirectory, "latest.log");

            Log("=== WinWork startup session ===");
            Log($"Timestamp (UTC): {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss}Z");
            Log($"Exe: {Environment.ProcessPath ?? AppDomain.CurrentDomain.BaseDirectory}");
            Log($"Version: {GetAppVersion()}");
            Log($"Commit: {GetBuildMetadata("GitCommitHash")}");
            Log($"BuildDate: {GetBuildMetadata("BuildDate")}");
            try
            {
                var exePath = Environment.ProcessPath;
                if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath))
                {
                    using var sha = SHA256.Create();
                    var hash = sha.ComputeHash(File.ReadAllBytes(exePath));
                    Log($"Exe SHA256: {Convert.ToHexString(hash)}");
                }
            }
            catch (Exception ex)
            {
                Log($"Exe hash failed: {ex.Message}");
            }
        }
    }

    public static void Log(string message)
    {
        lock (_lock)
        {
            if (string.IsNullOrEmpty(_sessionLogPath))
                BeginSession();

            var line = $"[{DateTime.UtcNow:yyyy-MM-dd HH:mm:ssZ}] {message}";
            try
            {
                File.AppendAllText(_sessionLogPath!, line + Environment.NewLine, Encoding.UTF8);
                File.AppendAllText(_latestLogPath!, line + Environment.NewLine, Encoding.UTF8);
            }
            catch
            {
                // Best-effort
            }
        }
    }

    public static void LogException(Exception ex, string context)
    {
        Log($"ERROR [{context}]: {ex}");
    }

    private static string GetAppVersion()
    {
        return Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "unknown";
    }

    private static string GetBuildMetadata(string name)
    {
        try
        {
            var attr = Assembly.GetExecutingAssembly()
                .GetCustomAttributes<AssemblyMetadataAttribute>()
                .FirstOrDefault(a => a.Key == name);
            return attr?.Value ?? "unknown";
        }
        catch
        {
            return "unknown";
        }
    }
}
