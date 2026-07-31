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
            Log($"Edition: {GetBuildMetadata("AppEdition")}");
            // Packaged state drives several behaviour branches (startup-at-login, WebView2
            // bootstrap, install-manifest checks), and AppData is the path most likely to be
            // redirected under MSIX - log both so a packaged install is diagnosable from the log
            // alone.
            Log($"Packaged (MSIX): {WinWork.Core.Utils.PackagedAppHelper.IsPackaged}");
            Log($"AppData resolves to: {Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)}");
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

    /// <summary>
    /// Logs bundled asset presence and first-run hints at startup (before DI is available).
    /// </summary>
    public static IReadOnlyList<string> LogInstallManifest(string? databasePath = null)
    {
        var missing = new List<string>();
        var baseDir = AppDomain.CurrentDomain.BaseDirectory;

        Log("=== Install manifest ===");
        Log($"Install folder: {baseDir}");

        CheckBundledAsset(baseDir, Path.Combine("wwwroot", "whiteboard-app", "dist", "index.html"), "Whiteboard UI", missing);
        CheckBundledAsset(baseDir, Path.Combine("wwwroot", "workflow-designer", "dist", "index.html"), "Workflow designer UI", missing);

        // The WebView2 bootstrapper is only shipped with the portable build. Packaged (MSIX)
        // installs deliberately omit it — an MSIX must not carry and self-elevate a separate
        // installer — so its absence there is correct, not an incomplete install.
        if (!WinWork.Core.Utils.PackagedAppHelper.IsPackaged)
            CheckBundledAsset(baseDir, "MicrosoftEdgeWebview2Setup.exe", "WebView2 bootstrapper", missing);
        else
            Log("WebView2 bootstrapper: not applicable (packaged install)");

        if (!string.IsNullOrEmpty(databasePath))
            Log($"Database: {(File.Exists(databasePath) ? databasePath : "not yet created (first run)")}");
        else
            Log("Database: path not yet resolved");

        if (missing.Count == 0)
            Log("Bundled assets: all present");
        else
            Log($"Bundled assets missing: {string.Join(", ", missing)}");

        return missing;
    }

    private static void CheckBundledAsset(string baseDir, string relativePath, string label, List<string> missing)
    {
        var fullPath = Path.Combine(baseDir, relativePath);
        var ok = File.Exists(fullPath);
        Log($"{label}: {(ok ? "OK" : "MISSING")} ({fullPath})");
        if (!ok)
            missing.Add(label);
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
