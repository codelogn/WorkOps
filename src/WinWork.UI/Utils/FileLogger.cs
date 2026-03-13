using System;
using System.IO;
using System.Diagnostics;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using WinWork.Core.Services;

namespace WinWork.UI.Utils
{
    public static class FileLogger
    {
        // Mutable configuration (defaults will be used until InitializeAsync is called)
        private static string _logsDirectory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs", "debug");
        private static LogLevel _minimumLevel = LogLevel.Information;
        private static int _retentionDays = 3;

        private static bool _fallbackApplied = false;

    private static string LogFileName => $"debug_{DateTime.Now:yyyyMMdd}.log";
        private static string LogFilePath => Path.Combine(_logsDirectory, LogFileName);
        private static readonly object LockObject = new object();

        private static bool _initialized = false;

        // Keep a light-weight static ctor that ensures defaults exist in case logging is used before initialization
        static FileLogger()
        {
            try
            {
                EnsureLogDirectoryExists();
            }
            catch { }
        }

        public static void LogException(Exception ex, string location, LogLevel level = LogLevel.Error)
        {
            try
            {
                var where = string.IsNullOrWhiteSpace(location) ? "(unknown)" : location;
                Log($"EXCEPTION at {where}: {ex}", level);
            }
            catch
            {
                // Best-effort only
            }
        }

        public static void LogException(string location, Exception ex, LogLevel level = LogLevel.Error)
        {
            LogException(ex, location, level);
        }

        /// <summary>
        /// Initialize FileLogger from settings (optional). This should be called early during app startup.
        /// Supported settings (keys): "LogsDirectory" (string), "LogLevel" (string, e.g. Information), "LogRetentionDays" (int)
        /// </summary>
        public static async Task InitializeAsync(ISettingsService settingsService)
        {
            if (settingsService == null) return;

            try
            {
                try
                {
                    var dir = await settingsService.GetSettingAsync("LogsDirectory");
                    if (!string.IsNullOrWhiteSpace(dir))
                        _logsDirectory = dir!;

                    var retention = await settingsService.GetSettingAsync<int>("LogRetentionDays") ?? _retentionDays;
                    _retentionDays = Math.Max(1, retention);

                    var levelStr = await settingsService.GetSettingAsync("LogLevel");
                    if (!string.IsNullOrWhiteSpace(levelStr) && Enum.TryParse<LogLevel>(levelStr, true, out var parsed))
                        _minimumLevel = parsed;
                }
                catch (Exception ex)
                {
                    // If reading settings fails, surface to Windows Event Log and continue with defaults
                    TryWriteEventLog($"FileLogger initialization: failed to read settings: {ex}");
                }

                // Ensure directory and cleanup using configured values
                EnsureLogDirectoryExists();
                CleanupOldLogs();
                _initialized = true;
            }
            catch (Exception ex)
            {
                TryWriteEventLog($"FileLogger.InitializeAsync failed: {ex}");
            }
        }

        public static void Log(string message, LogLevel level = LogLevel.Information)
        {
            try
            {
                if (level < _minimumLevel) return;

                lock (LockObject)
                {
                    EnsureLogDirectoryExists();
                    var timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");
                    var logEntry = $"[{timestamp}] [{level}] {message}";
                    try
                    {
                        File.AppendAllText(LogFilePath, logEntry + Environment.NewLine);
                    }
                    catch (Exception ex)
                    {
                        // If writing to file fails, try falling back to a user-writable location once.
                        if (!_fallbackApplied)
                        {
                            try
                            {
                                _logsDirectory = GetFallbackLogsDirectory();
                                _fallbackApplied = true;
                                EnsureLogDirectoryExists();
                                File.AppendAllText(LogFilePath, logEntry + Environment.NewLine);
                                return;
                            }
                            catch
                            {
                                // continue to EventLog fallback
                            }
                        }

                        // If writing to file fails, surface the error to Windows Event Log so administrators can see it
                        TryWriteEventLog($"FileLogger write failed: {ex}\nAttempted path: {LogFilePath}");
                    }
                }
            }
            catch
            {
                // Swallow top-level errors to avoid crashing the app
            }
        }

        public static void Clear()
        {
            lock (LockObject)
            {
                try
                {
                    if (File.Exists(LogFilePath))
                    {
                        File.Delete(LogFilePath);
                    }
                }
                catch (Exception ex)
                {
                    TryWriteEventLog($"FileLogger.Clear failed: {ex}");
                }
            }
        }

        private static void EnsureLogDirectoryExists()
        {
            try
            {
                if (!Directory.Exists(_logsDirectory))
                {
                    Directory.CreateDirectory(_logsDirectory);
                }
            }
            catch (Exception ex)
            {
                // If base directory isn't writable (common for portable apps placed under protected paths),
                // fall back to a user-writable location.
                try
                {
                    if (!_fallbackApplied)
                    {
                        _logsDirectory = GetFallbackLogsDirectory();
                        _fallbackApplied = true;
                        Directory.CreateDirectory(_logsDirectory);
                        return;
                    }
                }
                catch
                {
                    // ignore and fall through to EventLog best-effort
                }

                // Surface directory creation errors to Event Log (best-effort)
                TryWriteEventLog($"Failed to create logs directory '{_logsDirectory}': {ex}");
            }
        }

        private static string GetFallbackLogsDirectory()
        {
            var baseDir = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Path.Combine(baseDir, "WinWork", "logs", "debug");
        }

        /// <summary>
        /// Public entry point for periodic log cleanup (called from background maintenance loop).
        /// </summary>
        public static void CleanupOldLogFiles() => CleanupOldLogs();

        private static void CleanupOldLogs()
        {
            try
            {
                if (!Directory.Exists(_logsDirectory))
                    return;

                var cutoffDate = DateTime.Now.Date.AddDays(-_retentionDays);
                var logFiles = Directory.GetFiles(_logsDirectory, "debug_*.log");

                foreach (var logFile in logFiles)
                {
                    try
                    {
                        // Parse date from filename (debug_yyyyMMdd.log) instead of relying
                        // on filesystem CreationTime which can be unreliable on Windows
                        // (NTFS tunneling, file copies during publish, etc.)
                        var fileName = Path.GetFileNameWithoutExtension(logFile);
                        var datePart = fileName.Replace("debug_", "");
                        if (DateTime.TryParseExact(datePart, "yyyyMMdd",
                            System.Globalization.CultureInfo.InvariantCulture,
                            System.Globalization.DateTimeStyles.None, out var fileDate))
                        {
                            if (fileDate < cutoffDate)
                            {
                                File.Delete(logFile);
                            }
                        }
                        else
                        {
                            // Fallback for files that don't match the naming pattern:
                            // use LastWriteTime instead of CreationTime
                            var fileInfo = new FileInfo(logFile);
                            if (fileInfo.LastWriteTime < cutoffDate)
                            {
                                File.Delete(logFile);
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        TryWriteEventLog($"FileLogger cleanup: failed to delete '{logFile}': {ex}");
                    }
                }
            }
            catch (Exception ex)
            {
                TryWriteEventLog($"FileLogger cleanup failed: {ex}");
            }
        }

        public static string GetLogFilePath()
        {
            try
            {
                EnsureLogDirectoryExists();
            }
            catch { }
            return LogFilePath;
        }

        public static string GetLogsDirectory()
        {
            return _logsDirectory;
        }

        private static void TryWriteEventLog(string message)
        {
            try
            {
                const string source = "WinWork";
                const string logName = "Application";

                // Creating an event source requires admin rights on first creation; do best-effort and swallow exceptions
                try
                {
                    if (!EventLog.SourceExists(source))
                    {
                        EventLog.CreateEventSource(source, logName);
                    }
                }
                catch { }

                try
                {
                    EventLog.WriteEntry(source, message, EventLogEntryType.Error);
                }
                catch
                {
                    // Final fallback: nothing we can do.
                }
            }
            catch
            {
                // Ignore any errors - the intent is best-effort surface to EventLog only
            }
        }
    }
}
