using System.Text;
using Avalonia.Threading;

namespace WorkOps.Mac.Platform;

/// <summary>
/// Error log for bug reports: every unhandled exception (UI thread, background threads, unobserved tasks)
/// is written with its full stack trace to ~/Library/Logs/WorkOps/errors.log (Console.app shows it under
/// Log Reports). UI-thread exceptions are logged and handled so one failing click no longer quits WorkOps;
/// a crash elsewhere is still recorded before the process ends. Never logs request bodies or settings values.
/// </summary>
public static class MacErrorLog
{
    public const long MaxFileBytes = 1024 * 1024;
    private static readonly object Sync = new();
    private static int _installed;

    public static string FilePath { get; private set; } = DefaultFilePath();

    public static string DefaultFilePath() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Logs", "WorkOps", "errors.log");

    /// <summary>Hooks the process-wide handlers once. Call first thing in Main.</summary>
    public static void Install(string? filePath = null)
    {
        if (filePath != null) FilePath = filePath;
        if (Interlocked.Exchange(ref _installed, 1) == 1) return;
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Write($"Unhandled exception (terminating: {e.IsTerminating})", e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Write("Unobserved task exception", e.Exception);
            e.SetObserved();
        };
    }

    /// <summary>Hooks the Avalonia UI thread once it exists: log, then keep WorkOps running.</summary>
    public static void InstallUiHandler()
    {
        Dispatcher.UIThread.UnhandledException += (_, e) =>
        {
            Write("Unhandled UI exception (WorkOps kept running)", e.Exception);
            e.Handled = true;
        };
    }

    /// <summary>Runs a callback that macOS calls directly (menus, Dock clicks): an exception is logged, not fatal.</summary>
    public static void Guard(string what, Action action)
    {
        try { action(); }
        catch (Exception ex) { Write(what + " failed", ex); }
    }

    public static void Write(string what, Exception? ex) => Write(what, ex, DateTimeOffset.Now);

    public static void Write(string what, Exception? ex, DateTimeOffset at)
    {
        try
        {
            var text = Format(what, ex, at);
            lock (Sync)
            {
                var dir = Path.GetDirectoryName(FilePath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                var file = new FileInfo(FilePath);
                if (file.Exists && file.Length > MaxFileBytes) File.Move(FilePath, FilePath + ".old", overwrite: true);
                File.AppendAllText(FilePath, text, Encoding.UTF8);
            }
        }
        catch (Exception) { /* The error log must never cause an error of its own. */ }
    }

    /// <summary>One entry: time, version, what failed, then the exception with inner exceptions and stack traces.</summary>
    public static string Format(string what, Exception? ex, DateTimeOffset at)
    {
        var version = typeof(MacErrorLog).Assembly.GetName().Version;
        return $"=== {at:yyyy-MM-dd HH:mm:ss.fff zzz} · WorkOps {version} · {Environment.OSVersion} · {what}{Environment.NewLine}" +
            $"{ex?.ToString() ?? "(no exception object)"}{Environment.NewLine}{Environment.NewLine}";
    }
}
