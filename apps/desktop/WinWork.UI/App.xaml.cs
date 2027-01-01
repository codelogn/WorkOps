using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.EntityFrameworkCore;
using WinWork.Data;
using WinWork.Core;
using WinWork.Core.Errors;
using WinWork.Core.Interfaces;
using WinWork.Core.Remote;
using WinWork.UI.Services;
using WinWork.UI.ViewModels;
using WinWork.Core.Services;
using System.Runtime.InteropServices;
using WinWork.UI.Utils;
using WinWork.UI.Help;
using System.IO;
using Microsoft.Toolkit.Uwp.Notifications;
using WinWork.UI.Notifications;

namespace WinWork.UI;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : Application
{
    private IHost? _host;
    private System.Windows.Threading.DispatcherTimer? _lanReminder;
    private WinWork.Core.Services.WindowsChatAlerts? _chatAlerts;
    private System.Threading.Mutex? _singleInstanceMutex;
    private static bool _toastRegistrationAttempted;
    private WinWork.UI.Views.EdgeDockWindow? _edgeDockWindow;
    private readonly Dictionary<int, WinWork.UI.Views.WhiteboardWindow> _openWhiteboards = new();
    private readonly Dictionary<int, WinWork.UI.Views.SpreadsheetWindow> _openSpreadsheets = new();
    private WinWork.UI.Views.ToolDockWindow? _toolDockWindow;
    private WinWork.UI.Views.TaskbarSearchBar? _desktopSearchBar;
    private WinWork.UI.Views.TerminalWorkspaceWidgetWindow? _desktopTerminalWorkspaceWidget;
    private WinWork.UI.Views.WidgetControlBar? _widgetControlBar;
    private WinWork.UI.Views.RecentItemsWidgetWindow? _recentItemsWidget;

    private WinWork.UI.Views.QuickNoteWindow? _quickNoteWindow;
    private (System.Windows.Input.Key Key, System.Windows.Input.ModifierKeys Modifiers)? _quickNotesHotkey;

    public void ShowQuickNotes()
    {
        Dispatcher.Invoke(() =>
        {
            if (Services == null) return;
            if (_quickNoteWindow == null)
            {
                _quickNoteWindow = new WinWork.UI.Views.QuickNoteWindow(
                    Services.GetRequiredService<QuickNoteService>(),
                    Services.GetRequiredService<ISettingsService>());
                _quickNoteWindow.Closed += (_, _) => _quickNoteWindow = null;
            }
            _quickNoteWindow.Show();
            _quickNoteWindow.Activate();
        });
    }
    private PendingUpgradeNotification? _pendingUpgradeNotification;

    // Currently registered configurable hotkeys, so re-applying from Settings can
    // unregister the old gestures before registering the new ones.
    private (System.Windows.Input.Key Key, System.Windows.Input.ModifierKeys Modifiers)? _searchHotkey;
    private (System.Windows.Input.Key Key, System.Windows.Input.ModifierKeys Modifiers)? _controlBarHotkey;

    private sealed class PendingUpgradeNotification
    {
        public string Title { get; init; } = "";
        public string Message { get; init; } = "";
    }

    // Exposed so Settings UI can apply display mode changes live.
    internal WinWork.UI.Views.TaskbarSearchBar?              ActiveSearchBar         => _desktopSearchBar;
    internal WinWork.UI.Views.TerminalWorkspaceWidgetWindow? ActiveTerminalWidget     => _desktopTerminalWorkspaceWidget;
    internal WinWork.UI.Views.EdgeDockWindow?                ActiveEdgeDock           => _edgeDockWindow;
    internal WinWork.UI.Views.WidgetControlBar?              ActiveWidgetControlBar   => _widgetControlBar;

    // Windows API declarations for single instance functionality
    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    
    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);
    
    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern IntPtr FindWindow(string lpClassName, string lpWindowName);
    
    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);
    
    [DllImport("user32.dll")]
    private static extern uint RegisterWindowMessage(string lpString);
    
    // Custom message for bringing app to front
    private static readonly uint WM_WINWORK_SHOW = RegisterWindowMessage("WM_WINWORK_SHOW_MAIN_WINDOW");

    /// <summary>
    /// Expose IServiceProvider from the Host so other parts of the app can resolve services.
    /// </summary>
    public IServiceProvider? Services => _host?.Services;

    // Removed AllocConsole import for production GUI-only build

    /// <summary>
    /// Register global exception handlers to catch and log all unhandled exceptions
    /// </summary>
    private void RegisterGlobalExceptionHandlers()
    {
        // WPF UI thread unhandled exceptions
        DispatcherUnhandledException += (sender, args) =>
        {
            try
            {
                FileLogger.LogException(args.Exception, "Unhandled UI Dispatcher Exception");
                args.Handled = true; // Prevent crash, allow app to continue
            }
            catch
            {
                // Last resort: try Windows Event Log
                try
                {
                    System.Diagnostics.EventLog.WriteEntry("WinWork",
                        $"Critical UI exception: {args.Exception?.Message}",
                        System.Diagnostics.EventLogEntryType.Error);
                }
                catch { }
            }
        };

        // Non-UI thread unhandled exceptions
        AppDomain.CurrentDomain.UnhandledException += (sender, args) =>
        {
            try
            {
                var exception = args.ExceptionObject as Exception;
                FileLogger.LogException(exception ?? new Exception("Unknown unhandled exception"),
                    $"Unhandled AppDomain Exception (IsTerminating: {args.IsTerminating})");
            }
            catch
            {
                try
                {
                    System.Diagnostics.EventLog.WriteEntry("WinWork",
                        $"Critical AppDomain exception",
                        System.Diagnostics.EventLogEntryType.Error);
                }
                catch { }
            }
        };

        // Task unobserved exceptions
        TaskScheduler.UnobservedTaskException += (sender, args) =>
        {
            try
            {
                FileLogger.LogException(args.Exception, "Unobserved Task Exception");
                args.SetObserved(); // Prevent app termination
            }
            catch
            {
                try
                {
                    System.Diagnostics.EventLog.WriteEntry("WinWork",
                        $"Critical Task exception: {args.Exception?.GetBaseException()?.Message}",
                        System.Diagnostics.EventLogEntryType.Error);
                }
                catch { }
            }
        };
    }

    private void InitializeToastNotifications()
    {
        if (_toastRegistrationAttempted)
        {
            return;
        }

        try
        {
            DesktopNotificationManagerCompat.RegisterAumidAndComServer<ToastNotificationActivator>(ToastService.AppUserModelId);
            DesktopNotificationManagerCompat.RegisterActivator<ToastNotificationActivator>();
        }
        catch (Exception ex)
        {
        }
        finally
        {
            _toastRegistrationAttempted = true;
        }
    }

    private static BackupGateChoice PromptBackupGateDialog()
    {
        var result = MessageBox.Show(
            "WorkOps is upgrading your database.\n\nCreate a backup before continuing?",
            "Database Upgrade",
            MessageBoxButton.YesNoCancel,
            MessageBoxImage.Question);

        return result switch
        {
            MessageBoxResult.Yes => BackupGateChoice.BackupAndContinue,
            MessageBoxResult.No => BackupGateChoice.ContinueWithoutBackup,
            _ => BackupGateChoice.Cancel
        };
    }

    private static bool PromptContinueAfterBackupFailed(bool autoBackupAttempted)
    {
        var intro = autoBackupAttempted
            ? "WorkOps could not create an automatic backup before upgrading your database."
            : "WorkOps could not create the backup you requested before upgrading your database.";

        var result = MessageBox.Show(
            $"{intro}\n\nContinuing without a backup may risk data loss if the upgrade fails.\n\nContinue anyway?",
            "Backup Failed",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (result == MessageBoxResult.Yes)
        {
            StartupSessionLogger.Log(WinWorkError.DatabaseBackupFailed.FormatForLog(
                "User chose to continue upgrade without backup after backup failure"));
            return true;
        }

        StartupSessionLogger.Log(WinWorkError.DatabaseBackupFailed.FormatForLog(
            "User cancelled database upgrade after backup failure"));
        return false;
    }

    private static async Task RecordBackupSuccessAsync(ISettingsService settingsService, string backupPath)
    {
        try
        {
            await settingsService.SetSettingAsync("LastBackupUtc", DateTime.UtcNow.ToString("o"));
        }
        catch
        {
            // Best-effort
        }
    }

    private async Task<bool> InitializeDatabaseWithUpgradeAsync(IServiceScope scope)
    {
        var upgradeService = scope.ServiceProvider.GetRequiredService<IStartupUpgradeService>();
        var settingsService = scope.ServiceProvider.GetRequiredService<ISettingsService>();
        var dbContext = scope.ServiceProvider.GetRequiredService<WinWorkDbContext>();
        var dbPath = DatabaseConfiguration.GetDatabasePath();

        var preflight = await upgradeService.RunPreflightAsync(dbContext, settingsService);
        StartupSessionLogger.Log(
            $"Preflight: {preflight.PreviousVersion ?? "none"} -> {preflight.CurrentVersion}, " +
            $"schemaWork={preflight.NeedsSchemaWork}, integrity={preflight.IntegrityMessage}");

        if (preflight.DatabaseExists && !preflight.IntegrityOk)
        {
            ShowErrorDialog(
                WinWorkError.DatabaseIntegrity,
                $"Integrity check: {preflight.IntegrityMessage}\n\nDatabase: {dbPath}\n\n" +
                "Try restoring from a backup in Documents\\WinWork\\Backups.");
            Shutdown(1);
            return false;
        }

        string? backupPath = null;
        var backupChoice = BackupGateChoice.ContinueWithoutBackup;

        if (preflight.NeedsSchemaWork)
        {
            var autoBackup = await settingsService.GetSettingAsync<bool>("Upgrade.AutoBackupBeforeMigration") ?? true;
            var backupFolder = await settingsService.GetSettingAsync("BackupFolder");

            if (autoBackup)
            {
                backupPath = await BackupHelper.CreateBackupAsync(
                    string.IsNullOrWhiteSpace(backupFolder) ? null : backupFolder);
                StartupSessionLogger.Log(backupPath != null
                    ? $"Pre-migration auto-backup: {backupPath}"
                    : "Pre-migration auto-backup failed");

                if (backupPath != null)
                {
                    await RecordBackupSuccessAsync(settingsService, backupPath);
                    backupChoice = BackupGateChoice.BackupAndContinue;
                }
                else if (!PromptContinueAfterBackupFailed(autoBackupAttempted: true))
                {
                    Shutdown(0);
                    return false;
                }
                else
                {
                    backupChoice = BackupGateChoice.ContinueWithoutBackup;
                }
            }
            else
            {
                backupChoice = PromptBackupGateDialog();
                if (backupChoice == BackupGateChoice.Cancel)
                {
                    StartupSessionLogger.Log("User cancelled database upgrade");
                    Shutdown(0);
                    return false;
                }

                if (backupChoice == BackupGateChoice.BackupAndContinue)
                {
                    backupPath = await BackupHelper.CreateBackupAsync(
                        string.IsNullOrWhiteSpace(backupFolder) ? null : backupFolder);
                    StartupSessionLogger.Log(backupPath != null
                        ? $"Pre-migration backup: {backupPath}"
                        : "Pre-migration backup failed");

                    if (backupPath != null)
                    {
                        await RecordBackupSuccessAsync(settingsService, backupPath);
                    }
                    else if (!PromptContinueAfterBackupFailed(autoBackupAttempted: false))
                    {
                        Shutdown(0);
                        return false;
                    }
                    else
                    {
                        backupChoice = BackupGateChoice.ContinueWithoutBackup;
                    }
                }
            }
        }

        var upgradeResult = await upgradeService.ApplyUpgradeAsync(
            dbContext, settingsService, backupChoice, backupPath);

        StartupSessionLogger.Log(
            $"Upgrade: success={upgradeResult.Success}, backup={upgradeResult.BackupPath ?? backupPath ?? "none"}, " +
            $"dbInit={upgradeResult.DatabaseInitPath} ({upgradeResult.DatabaseInitElapsedMs}ms)");

        if (upgradeResult.Cancelled)
        {
            Shutdown(0);
            return false;
        }

        if (!upgradeResult.Success)
        {
            if (upgradeResult.SchemaUpdateResult?.HasFailures == true)
            {
                var failedSteps = upgradeResult.SchemaUpdateResult.Steps
                    .Where(s => !s.Success && !s.Skipped)
                    .ToList();

                foreach (var failed in failedSteps)
                    StartupSessionLogger.Log($"Schema failure [{failed.StepName}]: {failed.ErrorMessage}");

                var detail = string.Join("\n", failedSteps.Select(f => $"- {f.StepName}: {f.ErrorMessage}"));
                var backupHint = !string.IsNullOrEmpty(upgradeResult.BackupPath ?? backupPath)
                    ? $"\n\nBackup: {upgradeResult.BackupPath ?? backupPath}"
                    : "";

                ShowErrorDialog(
                    WinWorkError.DatabaseSchema,
                    $"Failed steps:\n{detail}{backupHint}\n\n" +
                    "Try restoring from a backup in Documents\\WinWork\\Backups, then contact support with " +
                    "Settings → Help → System Info & Logs.");
                Shutdown(1);
                return false;
            }

            throw new ApplicationException(upgradeResult.ErrorMessage ?? "Database upgrade failed");
        }

        if (preflight.IsVersionUpgrade)
        {
            StartupSessionLogger.Log($"Version upgrade: {preflight.PreviousVersion} -> {preflight.CurrentVersion}");

            var effectiveBackup = upgradeResult.BackupPath ?? backupPath;
            var message = $"WorkOps updated from {preflight.PreviousVersion} to {preflight.CurrentVersion}.";
            if (!string.IsNullOrEmpty(effectiveBackup))
                message += $"\nBackup: {effectiveBackup}";
            message += "\nView details in Settings → Help → System Info & Logs.";
            _pendingUpgradeNotification = new PendingUpgradeNotification
            {
                Title = "WorkOps upgraded",
                Message = message
            };
        }

        return true;
    }

    private void ShowPendingUpgradeNotification()
    {
        if (_pendingUpgradeNotification == null)
            return;

        try
        {
            var toastService = _host?.Services.GetService<IToastService>();
            toastService?.ShowReminder(_pendingUpgradeNotification.Title, _pendingUpgradeNotification.Message);
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, "Failed to show upgrade notification");
        }
        finally
        {
            _pendingUpgradeNotification = null;
        }
    }

    /// <summary>
    /// Check if WebView2 Runtime is installed and install it automatically if missing
    /// </summary>
    private async System.Threading.Tasks.Task EnsureWebView2RuntimeInstalled()
    {
        try
        {
            // Try to get the WebView2 Runtime version
            string? version = Microsoft.Web.WebView2.Core.CoreWebView2Environment.GetAvailableBrowserVersionString();
            
            if (!string.IsNullOrEmpty(version))
            {
                FileLogger.Log($"WebView2 Runtime detected: {version}");
                StartupSessionLogger.Log($"WebView2: already installed ({version})");
                return; // Already installed
            }
        }
        catch
        {
            // Exception means WebView2 Runtime is not installed
        }

        // WebView2 Runtime not found - install it
        FileLogger.Log("WebView2 Runtime not detected. Installing...");
        StartupSessionLogger.Log("WebView2: not detected, attempting install");

        try
        {
            // Look for the bootstrapper in the same directory as the executable
            string appDir = AppDomain.CurrentDomain.BaseDirectory;
            string bootstrapperPath = Path.Combine(appDir, "MicrosoftEdgeWebview2Setup.exe");

            // Packaged (MSIX) installs deliberately don't bundle the bootstrapper, so there is
            // nothing to run here — point the user at the official download instead of reporting
            // a missing file as though the install were broken.
            if (WinWork.Core.Utils.PackagedAppHelper.IsPackaged)
            {
                FileLogger.Log("WebView2 Runtime not detected in a packaged install; prompting the user to install it manually.");
                StartupSessionLogger.Log("WebView2: not detected (packaged install, no bundled bootstrapper)");
                ShowWebView2ManualInstallPrompt();
                return;
            }

            if (!File.Exists(bootstrapperPath))
            {
                FileLogger.Log($"WebView2 installer not found at: {bootstrapperPath}", Microsoft.Extensions.Logging.LogLevel.Error);
                ShowErrorDialog(
                    WinWorkError.WebView2InstallerMissing,
                    $"Expected installer at:\n{bootstrapperPath}\n\n" +
                    "Please download and install Microsoft Edge WebView2 Runtime from:\n" +
                    "https://go.microsoft.com/fwlink/p/?LinkId=2124703");
                return;
            }

            // Show a simple progress window
            var progressWindow = new Window
            {
                Title = "Installing WebView2 Runtime",
                Width = 450,
                Height = 150,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                ResizeMode = ResizeMode.NoResize,
                WindowStyle = WindowStyle.ToolWindow,
                ShowInTaskbar = false,
                Topmost = true,
                Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(30, 30, 30))
            };

            var grid = new System.Windows.Controls.Grid { Margin = new Thickness(20) };
            var stack = new System.Windows.Controls.StackPanel { VerticalAlignment = VerticalAlignment.Center };
            
            var titleText = new System.Windows.Controls.TextBlock
            {
                Text = "Installing Microsoft Edge WebView2 Runtime",
                Foreground = System.Windows.Media.Brushes.White,
                FontSize = 14,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 0, 0, 15),
                TextWrapping = TextWrapping.Wrap
            };
            
            var statusText = new System.Windows.Controls.TextBlock
            {
                Text = "This is required for the App Designer. Please wait...",
                Foreground = System.Windows.Media.Brushes.LightGray,
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap
            };

            stack.Children.Add(titleText);
            stack.Children.Add(statusText);
            grid.Children.Add(stack);
            progressWindow.Content = grid;

            progressWindow.Show();

            // Launch the installer and wait for it to complete. Deliberately not elevated
            // (no Verb="runas"): the Evergreen bootstrapper falls back to a non-elevated,
            // per-user install when it isn't run elevated, which avoids an unexpected UAC
            // prompt — friction a Microsoft Store submission shouldn't introduce.
            var processStartInfo = new System.Diagnostics.ProcessStartInfo
            {
                FileName = bootstrapperPath,
                Arguments = "/silent /install", // Silent installation
                UseShellExecute = true
            };

            using (var process = System.Diagnostics.Process.Start(processStartInfo))
            {
                if (process != null)
                {
                    await process.WaitForExitAsync();
                    
                    if (process.ExitCode == 0)
                    {
                        FileLogger.Log("WebView2 Runtime installed successfully");
                        StartupSessionLogger.Log("WebView2: install succeeded (exit 0)");
                    }
                    else
                    {
                        FileLogger.Log($"WebView2 installer exited with code: {process.ExitCode}", Microsoft.Extensions.Logging.LogLevel.Error);
                        StartupSessionLogger.Log($"WebView2: install failed (exit {process.ExitCode})");
                    }
                }
            }

            progressWindow.Close();

            // Verify installation
            try
            {
                string? installedVersion = Microsoft.Web.WebView2.Core.CoreWebView2Environment.GetAvailableBrowserVersionString();
                if (!string.IsNullOrEmpty(installedVersion))
                {
                    FileLogger.Log($"WebView2 Runtime verified after installation: {installedVersion}");
                    StartupSessionLogger.Log($"WebView2: verified {installedVersion}");
                }
            }
            catch (Exception verifyEx)
            {
                FileLogger.Log($"Failed to verify WebView2 installation: {verifyEx.Message}", Microsoft.Extensions.Logging.LogLevel.Error);
            }
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, "Failed to install WebView2 Runtime");
            StartupSessionLogger.LogException(ex, "WebView2 install");

            ShowErrorDialog(
                WinWorkError.WebView2InstallFailed,
                $"Error: {ex.Message}\n\n" +
                "Please install it manually from:\n" +
                "https://go.microsoft.com/fwlink/p/?LinkId=2124703\n\n" +
                "The App Designer will not work without it.",
                ex.ToString());
        }
    }

    /// <summary>
    /// Non-blocking prompt for packaged installs, where there is no bundled installer to run.
    /// Deliberately framed as "one feature needs an extra component", not as an error — the rest
    /// of the app works fine without WebView2.
    /// </summary>
    private static void ShowWebView2ManualInstallPrompt()
    {
        try
        {
            var result = MessageBox.Show(
                "The Whiteboard, App Designer, and Slideshow features need the Microsoft Edge " +
                "WebView2 Runtime, which isn't installed on this PC.\n\n" +
                "Everything else in WorkOps works without it.\n\n" +
                "Open the WebView2 download page now?",
                "Optional component missing",
                MessageBoxButton.YesNo,
                MessageBoxImage.Information);

            if (result == MessageBoxResult.Yes)
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                    "https://developer.microsoft.com/microsoft-edge/webview2/")
                { UseShellExecute = true });
            }
        }
        catch (Exception ex)
        {
            FileLogger.Log($"Failed to show the WebView2 manual-install prompt: {ex.Message}");
        }
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        try
        {
            StartupSessionLogger.BeginSession();

            // Register global exception handlers early
            RegisterGlobalExceptionHandlers();

            // Must run before any WebView2 control loads: points WebView2 at a writable user-data
            // folder instead of the (read-only, once packaged) install directory.
            SharedWebView2Environment.Configure();

            // Check and install WebView2 Runtime if needed (required for App Designer)
            await EnsureWebView2RuntimeInstalled();

            var missingAssets = StartupSessionLogger.LogInstallManifest(DatabaseConfiguration.GetDatabasePath());

            // Self-heal any missing data/log/backup folders (e.g. one deleted by hand, or a
            // genuinely fresh profile), then log every known location's status so "where is my
            // data" is answerable from this log alone - the same table is also shown live in
            // Settings -> Help & Troubleshooting -> System Info & Logs.
            AppDataLocations.EnsureFoldersExist();
            StartupSessionLogger.Log("=== Data & log locations ===");
            foreach (var location in AppDataLocations.GetAll())
            {
                var status = location.Exists ? "OK" : (location.Optional ? "not configured" : "MISSING");
                StartupSessionLogger.Log($"{location.Category} - {location.Label}: {status} ({location.Path})");
            }

            if (missingAssets.Count > 0)
            {
                // Remediation differs by install type: a portable user can re-extract the zip, but
                // a packaged (MSIX/Store) user has no publish folder to fix and should reinstall.
                var remedy = WinWork.Core.Utils.PackagedAppHelper.IsPackaged
                    ? "Try reinstalling WorkOps from the Microsoft Store."
                    : "Re-extract the release zip or re-run run_and_publish.ps1.";

                ShowErrorDialog(
                    WinWorkError.IncompleteInstall,
                    "Some WorkOps components are missing from the install folder:\n\n" +
                    string.Join("\n", missingAssets.Select(a => $"• {a}")) +
                    "\n\nWhiteboard and App Designer require the full publish folder (including wwwroot\\). " +
                    remedy);
            }

            // Single instance check - prevent multiple WinWork instances
            bool isNewInstance;
            _singleInstanceMutex = new System.Threading.Mutex(true, "WinWork_SingleInstance_Mutex", out isNewInstance);
            
            // Check for --open-terminal-picker before single-instance handling
            string? terminalPickerFolder = null;
            if (e.Args != null)
            {
                for (int i = 0; i < e.Args.Length - 1; i++)
                {
                    if (e.Args[i] == "--open-terminal-picker")
                    {
                        terminalPickerFolder = e.Args[i + 1];
                        break;
                    }
                }
            }

            if (!isNewInstance)
            {
                // Another instance is already running
                if (terminalPickerFolder != null)
                {
                    // Send picker request via named pipe to the running instance
                    try
                    {
                        using var pipe = new System.IO.Pipes.NamedPipeClientStream(".", "WinWork.TerminalPicker",
                            System.IO.Pipes.PipeDirection.Out, System.IO.Pipes.PipeOptions.None);
                        pipe.Connect(2000);
                        using var writer = new System.IO.StreamWriter(pipe);
                        writer.WriteLine(terminalPickerFolder);
                        writer.Flush();
                    }
                    catch { }
                }
                else
                {
                    // Send custom message to existing instance to show main window
                    try
                    {
                        PostMessage(new IntPtr(0xFFFF), WM_WINWORK_SHOW, IntPtr.Zero, IntPtr.Zero);
                        var processes = System.Diagnostics.Process.GetProcessesByName("WinWork.UI");
                        foreach (var process in processes)
                        {
                            if (process.Id != System.Diagnostics.Process.GetCurrentProcess().Id)
                            {
                                if (process.MainWindowHandle != IntPtr.Zero)
                                {
                                    ShowWindow(process.MainWindowHandle, 9);
                                    SetForegroundWindow(process.MainWindowHandle);
                                }
                            }
                        }
                    }
                    catch { }
                }

                Shutdown(0);
                return;
            }

            // This IS the first instance — start named pipe server for terminal picker IPC
            _ = Task.Run(() => RunTerminalPickerPipeServerAsync());

            InitializeToastNotifications();

            // Check if launched at Windows startup
            bool isStartupLaunch = e.Args != null && e.Args.Contains("--startup");

            // Track soft-fail fallback state
            bool fellBackToLocal = false;
            string fallbackReason = "";
            var originalStorageMode = StorageConfiguration.GetStartupStorageMode();

            // Create and configure host — with automatic fallback to LocalOnly on failure
            try
            {
                _host = CreateHost();
            }
            catch (Exception hostEx)
            {
                // Log to file for diagnostics
                try
                {
                    var errorPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "WinWork_Startup_Error.txt");
                    File.WriteAllText(errorPath, $"WinWork Startup Error - {DateTime.Now}\n{hostEx}");
                }
                catch { }

                if (originalStorageMode != StorageMode.LocalOnly)
                {
                    // Soft-fail: automatically fall back to LocalOnly SQLite
                    try
                    {
                        StorageConfiguration.ResetToLocalOnly();
                        _host = CreateHost(); // Now builds in LocalOnly mode
                        fellBackToLocal = true;
                        fallbackReason = $"Could not start in {originalStorageMode} mode: {hostEx.GetBaseException().Message}";
                    }
                    catch (Exception fallbackEx)
                    {
                        ShowErrorDialog(WinWorkError.StartupFallbackFailed,
                            "Failed to start even in Local-Only fallback mode.",
                            $"Original error:\n{hostEx}\n\nFallback error:\n{fallbackEx}");
                        Shutdown(1);
                        return;
                    }
                }
                else
                {
                    ShowErrorDialog(WinWorkError.StartupHostFailed,
                        $"Failed to initialize application services: {hostEx.GetBaseException().Message}",
                        hostEx.ToString());
                    Shutdown(1);
                    return;
                }
            }

            // Start the host — with fallback
            try
            {
                await _host.StartAsync();
            }
            catch (Exception startEx)
            {
                if (!fellBackToLocal && originalStorageMode != StorageMode.LocalOnly)
                {
                    try
                    {
                        _host.Dispose();
                        StorageConfiguration.ResetToLocalOnly();
                        _host = CreateHost();
                        await _host.StartAsync();
                        fellBackToLocal = true;
                        fallbackReason = $"Host startup failed in {originalStorageMode} mode: {startEx.GetBaseException().Message}";
                    }
                    catch (Exception fallbackEx)
                    {
                        ShowErrorDialog(WinWorkError.StartupFallbackFailed,
                            "Failed to start even in Local-Only fallback mode.",
                            $"Original error:\n{startEx}\n\nFallback error:\n{fallbackEx}");
                        Shutdown(1);
                        return;
                    }
                }
                else
                {
                    ShowErrorDialog(WinWorkError.StartupHostFailed,
                        $"Application host failed to start: {startEx.GetBaseException().Message}",
                        startEx.ToString());
                    Shutdown(1);
                    return;
                }
            }

            // Initialize FileLogger with user settings (if available) and write a diagnostic startup entry
            try
            {
                var settingsService = _host.Services.GetService<WinWork.Core.Services.ISettingsService>();
                if (settingsService != null)
                {
                    await WinWork.UI.Utils.FileLogger.InitializeAsync(settingsService);

                    // Initialize centralized dropdown/popup background brush from saved setting
                    try
                    {
                        var dropdownBg = await settingsService.GetDropdownBackgroundColorAsync();
                        WindowStylingHelper.TrySetDropdownBackgroundBrushFromHex(dropdownBg);
                    }
                    catch { }
                }

                // Load feature-gate state (edition + developer-mode overrides) before any window
                // that needs to hide a gated entry point (e.g. MainWindow's Apps button) is shown.
                try
                {
                    var featureGate = _host.Services.GetService<WinWork.Core.Interfaces.IFeatureGateService>();
                    if (featureGate != null)
                        await featureGate.InitializeAsync();
                }
                catch (Exception ex)
                {
                    FileLogger.Log($"FeatureGateService initialization failed: {ex.Message}");
                }

                FileLogger.Log($"STARTUP: isStartupLaunch={isStartupLaunch}, BaseDir={AppDomain.CurrentDomain.BaseDirectory}, LogsDir={FileLogger.GetLogsDirectory()}, LogFile={FileLogger.GetLogFilePath()}");
            }
            catch (Exception ex)
            {
                // If FileLogger initialization fails, attempt to write to EventLog
                try { System.Diagnostics.EventLog.WriteEntry("WinWork", $"FileLogger startup error: {ex}", System.Diagnostics.EventLogEntryType.Error); } catch { }
            }

            // Initialize database / remote API before showing UI
            var currentStorageMode = fellBackToLocal ? StorageMode.LocalOnly : StorageConfiguration.GetStartupStorageMode();
            using (var scope = _host.Services.CreateScope())
            {
                try
                {
                    // Get database path for error reporting
                    var dbPath = DatabaseConfiguration.GetDatabasePath();

                    // Create a minimal non-modal setup window to inform the user that work is in progress
                    Window? setupWindow = new Window
                    {
                        Title = "Setting up application...",
                        Width = 420,
                        Height = 120,
                        WindowStartupLocation = WindowStartupLocation.CenterScreen,
                        ResizeMode = ResizeMode.NoResize,
                        WindowStyle = WindowStyle.ToolWindow,
                        ShowInTaskbar = false,
                        Topmost = true,
                        Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(30, 30, 30))
                    };

                    var grid = new System.Windows.Controls.Grid { Margin = new Thickness(12) };
                    var setupText = new System.Windows.Controls.TextBlock
                    {
                        Text = currentStorageMode switch
                        {
                            StorageMode.RemoteOnly => "Connecting to remote server...",
                            StorageMode.LocalWithSync => "Initializing database & sync...",
                            _ => "Initializing database...",
                        },
                        Foreground = System.Windows.Media.Brushes.White,
                        FontSize = 14,
                        VerticalAlignment = VerticalAlignment.Center,
                        TextWrapping = TextWrapping.Wrap
                    };
                    grid.Children.Add(setupText);
                    setupWindow.Content = grid;

                    try
                    {
                        setupWindow.Show();
                    }
                    catch
                    {
                        // If the UI cannot show the setup window for any reason, continue silently
                        setupWindow = null;
                    }

                    try
                    {
                        // Always initialize local SQLite (used as primary in local mode, cache in remote mode)
                        if (!await InitializeDatabaseWithUpgradeAsync(scope))
                            return;

                        // In remote/sync modes, also verify API connectivity and authenticate
                        if (currentStorageMode is StorageMode.RemoteOnly or StorageMode.LocalWithSync)
                        {
                            if (setupText != null)
                            {
                                try { setupText.Text = "Authenticating with remote server..."; } catch { }
                            }

                            var apiClient = scope.ServiceProvider.GetRequiredService<IRemoteApiClient>();
                            var storageConfig2 = scope.ServiceProvider.GetRequiredService<IStorageConfiguration>();

                            // Auto-login if credentials are stored
                            var config = StorageConfiguration.GetStartupConfig();
                            if (!config.UsePeerSync && !string.IsNullOrEmpty(config.ApiUsername) && !string.IsNullOrEmpty(config.ApiPassword))
                            {
                                try
                                {
                                    var loginResult = await apiClient.LoginAsync(config.ApiUsername, config.ApiPassword);
                                    if (!loginResult)
                                    {
                                        if (currentStorageMode == StorageMode.RemoteOnly)
                                        {
                                            FileLogger.Log("STARTUP: Remote API login failed in RemoteOnly mode. Will fall back to Local-Only.");
                                            fellBackToLocal = true;
                                            fallbackReason = "Remote API authentication failed — server rejected credentials or is unreachable.";
                                        }
                                        else
                                        {
                                            FileLogger.Log("STARTUP: Remote API login failed. Falling back to cached local data.");
                                        }
                                    }
                                    else
                                    {
                                        FileLogger.Log("STARTUP: Remote API login successful.");
                                    }
                                }
                                catch (Exception loginEx)
                                {
                                    if (currentStorageMode == StorageMode.RemoteOnly)
                                    {
                                        FileLogger.Log($"STARTUP: Remote API connection failed: {loginEx.Message}. Will fall back to Local-Only.");
                                        fellBackToLocal = true;
                                        fallbackReason = $"Remote API is unreachable: {loginEx.GetBaseException().Message}";
                                    }
                                    else
                                    {
                                        FileLogger.Log($"STARTUP: Remote API login error (non-fatal in sync mode): {loginEx.Message}");
                                    }
                                }
                            }
                            else
                            {
                                if (currentStorageMode == StorageMode.RemoteOnly)
                                {
                                    FileLogger.Log("STARTUP: No credentials stored for RemoteOnly mode. Will fall back to Local-Only.");
                                    fellBackToLocal = true;
                                    fallbackReason = "No API credentials configured for Remote mode.";
                                }
                                else
                                {
                                    FileLogger.Log("STARTUP: Remote mode configured but no credentials stored. User will need to log in via Settings.");
                                }
                            }
                        }

                        if (setupWindow != null && setupText != null)
                        {
                            try
                            {
                                setupText.Text = "Setup complete";
                                // show message briefly so user can see completion
                                await Task.Delay(700);
                            }
                            catch { }
                        }
                    }
                    catch (Exception dbEx)
                    {
                        if (currentStorageMode == StorageMode.RemoteOnly)
                        {
                            // In pure remote mode, DB init failure triggers fallback to local
                            FileLogger.Log($"STARTUP WARNING: Initialization failed in RemoteOnly mode: {dbEx.Message}. Will fall back to Local-Only.");
                            fellBackToLocal = true;
                            if (string.IsNullOrEmpty(fallbackReason))
                                fallbackReason = $"Database/API initialization failed: {dbEx.GetBaseException().Message}";
                        }
                        else
                        {
                            // In local mode, DB failure is fatal
                            try { setupWindow?.Close(); } catch { }

                            ShowErrorDialog(
                                WinWorkError.DatabaseInit,
                                $"Failed to initialize database at {dbPath}. The application will now exit.",
                                $"Error details:\n{dbEx.Message}\n\nStack trace:\n{dbEx.StackTrace}");
                            Shutdown(1);
                            return;
                        }
                    }

                    // Close the setup window now that initialization has finished
                    try { setupWindow?.Close(); } catch { }
                }
                catch (Exception scopeEx)
                {
                    if (originalStorageMode != StorageMode.LocalOnly && !fellBackToLocal)
                    {
                        FileLogger.Log($"STARTUP: Service configuration failed: {scopeEx.Message}. Will fall back to Local-Only.");
                        fellBackToLocal = true;
                        fallbackReason = $"Service configuration failed: {scopeEx.GetBaseException().Message}";
                    }
                    else
                    {
                        ShowErrorDialog(
                            WinWorkError.StartupServiceConfig,
                            "Failed to configure application services. The application will now exit.",
                            $"Error details:\n{scopeEx.Message}\n\nStack trace:\n{scopeEx.StackTrace}");
                        Shutdown(1);
                        return;
                    }
                }
            }

            // If remote mode failed during initialization, rebuild host in LocalOnly mode
            if (fellBackToLocal && originalStorageMode != StorageMode.LocalOnly)
            {
                try
                {
                    FileLogger.Log("STARTUP: Rebuilding host in Local-Only mode after remote failure...");
                    await _host.StopAsync();
                    _host.Dispose();
                    StorageConfiguration.ResetToLocalOnly();
                    _host = CreateHost();
                    await _host.StartAsync();

                    // Re-initialize FileLogger with new host
                    try
                    {
                        var newSettings = _host.Services.GetService<WinWork.Core.Services.ISettingsService>();
                        if (newSettings != null)
                            await WinWork.UI.Utils.FileLogger.InitializeAsync(newSettings);
                    }
                    catch { }

                    // Initialize local database with new host
                    using (var localScope = _host.Services.CreateScope())
                    {
                        if (!await InitializeDatabaseWithUpgradeAsync(localScope))
                            return;
                    }

                    FileLogger.Log("STARTUP: Successfully rebuilt in Local-Only mode.");
                }
                catch (Exception rebuildEx)
                {
                    ShowErrorDialog(WinWorkError.StartupFallbackFailed,
                        "Failed to fall back to Local-Only mode.",
                        $"Fallback reason: {fallbackReason}\n\nRebuild error:\n{rebuildEx}");
                    Shutdown(1);
                    return;
                }
            }

            // Show main window after database is ready (check startup setting if launched with --startup)
            var mainWindow = _host.Services.GetRequiredService<MainWindow>();
            bool shouldShowMainWindow = true;
            
            if (isStartupLaunch)
            {
                // When launched with --startup, check if "Start with Windows" setting is enabled
                // Only start in tray-only mode if the setting is actually enabled
                try
                {
                    var settingsService = _host.Services.GetService<WinWork.Core.Services.ISettingsService>();
                    if (settingsService != null)
                    {
                        bool startWithWindowsEnabled = await settingsService.GetStartWithWindowsAsync();
                        shouldShowMainWindow = !startWithWindowsEnabled;  // Hide window only if setting is enabled
                    }
                }
                catch
                {
                    // If settings can't be read, default to showing main window
                    shouldShowMainWindow = true;
                }
            }
            
            if (shouldShowMainWindow)
            {
                mainWindow.Show();
            }
            else
            {
                // Even if we don't show the window, we need to initialize it for hotkey registration
                // Show and immediately hide to create the window handle
                mainWindow.Show();
                mainWindow.Hide();
            }

            // Explorer context-menu registration is intentionally disabled for Store submissions.

            // If launched with --open-terminal-picker, open the picker window
            if (terminalPickerFolder != null)
            {
                try
                {
                    await OpenTerminalPickerAsync(terminalPickerFolder);
                }
                catch (Exception ex) { FileLogger.Log($"Terminal picker launch error: {ex.Message}"); }
            }

            // Show fallback notification if we had to switch to local mode
            if (fellBackToLocal)
            {
                mainWindow.Dispatcher.InvokeAsync(() =>
                {
                    MessageBox.Show(mainWindow,
                        $"WorkOps could not connect in {originalStorageMode} mode and has started in Local-Only mode using SQLite.\n\n" +
                        $"Reason: {fallbackReason}\n\n" +
                        "You can switch back to Remote mode in Settings once the server is available.",
                        "WorkOps — Started in Local-Only Mode",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                });
            }

            // Check if edge dock should be shown
            try
            {
                var edgeDockSettingsService = _host.Services.GetService<WinWork.Core.Services.ISettingsService>();
                if (edgeDockSettingsService != null)
                {
                    bool edgeDockEnabled = await edgeDockSettingsService.GetSettingAsync<bool>("EdgeDockEnabled") ?? false;
                    FileLogger.Log($"STARTUP: EdgeDockEnabled={edgeDockEnabled}, isStartupLaunch={isStartupLaunch}");
                    if (edgeDockEnabled)
                    {
                        if (isStartupLaunch)
                        {
                            // During Windows startup, delay edge dock initialization to ensure
                            // the desktop shell is fully loaded and the window can render properly
                            _ = Task.Run(async () =>
                            {
                                await Task.Delay(3000);
                                Dispatcher.Invoke(() =>
                                {
                                    try
                                    {
                                        ShowEdgeDock();
                                        FileLogger.Log("STARTUP: Edge dock shown after startup delay");
                                    }
                                    catch (Exception ex)
                                    {
                                        FileLogger.Log($"STARTUP: Failed to show edge dock after delay: {ex.Message}");
                                    }
                                });
                            });
                        }
                        else
                        {
                            ShowEdgeDock();
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                FileLogger.Log($"Failed to check edge dock setting: {ex.Message}");
            }

            try
            {
                var widgetSettingsService = _host.Services.GetService<WinWork.Core.Services.ISettingsService>();
                if (widgetSettingsService != null)
                {
                    bool widgetControlBarEnabled = await widgetSettingsService.GetWidgetControlBarEnabledAsync();

                    bool desktopSearchWidgetEnabled = await widgetSettingsService.GetDesktopSearchWidgetEnabledAsync();
                    if (desktopSearchWidgetEnabled)
                    {
                        ShowDesktopSearchWidget();
                    }

                    bool desktopTerminalWidgetEnabled = await widgetSettingsService.GetDesktopTerminalWidgetEnabledAsync();
                    if (desktopTerminalWidgetEnabled)
                    {
                        ShowDesktopTerminalWorkspaceWidget();
                    }

                    if (widgetControlBarEnabled)
                    {
                        ShowWidgetControlBar();
                    }

                    bool browserBodySearchEnabled = await widgetSettingsService.GetBrowserBodySearchEnabledAsync();
                    if (browserBodySearchEnabled)
                    {
                        var svc = Services?.GetService(typeof(WinWork.UI.Services.IBrowserTabService))
                            as WinWork.UI.Services.BrowserTabService;
                        if (svc != null)
                            svc.BodySearchEnabled = true;
                    }
                }
            }
            catch (Exception ex)
            {
                FileLogger.Log($"Failed to check desktop widget settings: {ex.Message}");
            }

            // Set up custom notification handler for ToastService to use NotificationOverlayWindow

            try
            {
                var toastService = _host.Services.GetService<WinWork.Core.Interfaces.IToastService>();
                var settingsService = _host.Services.GetService<WinWork.Core.Services.ISettingsService>();
                if (toastService != null && settingsService != null)
                {
                    toastService.SetCustomNotificationHandler((title, message) =>
                    {
                        Application.Current?.Dispatcher.Invoke(() =>
                        {
                            try
                            {
                                var overlay = new WinWork.UI.Views.NotificationOverlayWindow(settingsService, title, message, DateTime.Now.AddMinutes(5));
                                overlay.Owner = Application.Current.MainWindow;
                                overlay.Show();
                            }
                            catch (Exception ex)
                            {
                                FileLogger.LogException(ex, "Failed to show custom notification overlay");
                            }
                        });
                    });
                    FileLogger.Log("Custom notification handler registered successfully");
                    ShowPendingUpgradeNotification();
                }
            }
            catch (Exception ex)
            {
                FileLogger.LogException(ex, "Failed to register custom notification handler");
            }

            // Wire up sync conflict detection to show conflict resolution UI
            try
            {
                var syncService = _host.Services.GetService<ISyncService>();
                if (syncService != null)
                {
                    syncService.ConflictDetected += (sender, args) =>
                    {
                        Application.Current?.Dispatcher.InvokeAsync(async () =>
                        {
                            try
                            {
                                // Show a toast notification about the conflict
                                var toastSvc = _host.Services.GetService<IToastService>();
                                toastSvc?.ShowReminder(
                                    "⚠️ Sync Conflict Detected",
                                    $"A conflict was found for {args.Conflict.EntityType}. Open Settings → Sync & Conflicts to resolve.");
                                FileLogger.Log($"Sync conflict detected for {args.Conflict.EntityType} (local ID: {args.Conflict.LocalId})");
                            }
                            catch (Exception ex2)
                            {
                                FileLogger.LogException(ex2, "Failed to handle sync conflict notification");
                            }
                        });
                    };

                    syncService.SyncCompleted += (sender, args) =>
                    {
                        if (args.Result.ConflictCount > 0)
                        {
                            Application.Current?.Dispatcher.InvokeAsync(async () =>
                            {
                                try
                                {
                                    var result = System.Windows.MessageBox.Show(
                                        $"Sync completed with {args.Result.ConflictCount} conflict(s).\n\n" +
                                        "Would you like to resolve them now?",
                                        "Sync Conflicts",
                                        MessageBoxButton.YesNo,
                                        MessageBoxImage.Warning);

                                    if (result == MessageBoxResult.Yes)
                                    {
                                        var conflicts = await syncService.GetPendingConflictsAsync();
                                        var conflictWindow = new WinWork.UI.Views.SyncConflictWindow(syncService, conflicts)
                                        {
                                            Owner = Application.Current.MainWindow
                                        };
                                        conflictWindow.ShowDialog();
                                    }
                                }
                                catch (Exception ex2)
                                {
                                    FileLogger.LogException(ex2, "Failed to show sync conflict resolution window");
                                }
                            });
                        }
                    };

                    FileLogger.Log("Sync conflict event handlers registered successfully");

                    // Auto-trigger an initial sync on startup if in LocalWithSync mode
                    // LAN sync runs only when someone presses Sync now.
                    if (currentStorageMode == StorageMode.LocalWithSync && _host.Services.GetService<IStorageConfiguration>()?.UsePeerSync != true)
                    {
                        _ = Task.Run(async () =>
                        {
                            try
                            {
                                await Task.Delay(3000); // Wait 3 seconds for app to fully initialize
                                FileLogger.Log("STARTUP: Triggering initial sync...");
                                var result = await syncService.SyncAsync();
                                FileLogger.Log($"STARTUP: Initial sync result — Success={result.Success}, Pushed={result.PushedCount}, Pulled={result.PulledCount}, Errors={result.ErrorCount}, Error={result.Error ?? "null"}");
                            }
                            catch (Exception syncEx)
                            {
                                FileLogger.LogException(syncEx, "STARTUP: Initial sync failed");
                            }
                        });

                        // Start auto-sync timer if enabled
                        var storageConfig3 = _host.Services.GetService<IStorageConfiguration>();
                        if (storageConfig3?.AutoSyncEnabled == true)
                        {
                            syncService.StartAutoSync(storageConfig3.AutoSyncIntervalSeconds);
                            FileLogger.Log($"STARTUP: Auto-sync started with interval {storageConfig3.AutoSyncIntervalSeconds}s");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                FileLogger.LogException(ex, "Failed to register sync conflict handlers");
            }

            // Load the application's bundled icon (winwork-logo.ico) for tray services
            System.Drawing.Icon trayIcon = System.Drawing.SystemIcons.Application;
            try
            {
                // The icon is included in the WinWork.UI project as a Resource (winwork-logo.ico)
                // Use Pack URI to read it from application resources
                var uri = new System.Uri("pack://application:,,,/winwork-logo.ico", System.UriKind.Absolute);
                var info = Application.GetResourceStream(uri);
                if (info != null)
                {
                    using (var s = info.Stream)
                    {
                        trayIcon = new System.Drawing.Icon(s);
                    }
                }
            }
            catch
            {
                // fallback to default icon on any failure
                trayIcon = System.Drawing.SystemIcons.Application;
            }

            // Initialize UnifiedTrayService for combined menu with global search support
            try
            {
                // Provide actions for opening manager windows
                Action openHotNavsMgr = () =>
                {
                    try
                    {
                        Application.Current?.Dispatcher.Invoke(() =>
                        {
                            try
                            {
                                var win = _host.Services.GetRequiredService<WinWork.UI.Views.HotNavsWindow>();
                                win.Show();
                            }
                            catch (Exception ex)
                            {
                                ShowErrorDialog("HotNavs Manager Error", "Failed to open HotNavs manager.", ex.ToString());
                            }
                        });
                    }
                    catch { }
                };

                Action openHotclicksManager = () =>
                {
                    try
                    {
                        Application.Current?.Dispatcher.Invoke(() =>
                        {
                            try
                            {
                                var mainWin = _host.Services.GetRequiredService<MainWindow>();
                                
                                // Get the services needed to create HotclicksWindow
                                if (mainWin.DataContext is MainWindowViewModel mainVm)
                                {
                                    var linkService = mainVm.LinkService;
                                    var opener = mainVm.LinkOpenerService;

                                    var vm = new WinWork.UI.ViewModels.HotclicksViewModel(linkService, opener);
                                    var hotclicksWin = new WinWork.UI.Views.HotclicksWindow(vm);
                                    hotclicksWin.Show();
                                }
                                else
                                {
                                    // Fallback to opening main window if ViewModel is not available
                                    if (mainWin.IsVisible)
                                    {
                                        mainWin.Activate();
                                        mainWin.Focus();
                                    }
                                    else
                                    {
                                        mainWin.Show();
                                    }
                                }
                            }
                            catch (Exception ex)
                            {
                                ShowErrorDialog("Hotclicks Manager Error", "Failed to open Hotclicks manager.", ex.ToString());
                            }
                        });
                    }
                    catch { }
                };

                Action openMainWindow = () =>
                {
                    try
                    {
                        Application.Current?.Dispatcher.Invoke(() =>
                        {
                            try
                            {
                                var mainWin = _host.Services.GetRequiredService<MainWindow>();
                                if (mainWin.IsVisible)
                                {
                                    mainWin.Activate();
                                    mainWin.Focus();
                                }
                                else
                                {
                                    mainWin.Show();
                                }
                            }
                            catch (Exception ex)
                            {
                                ShowErrorDialog("Main Window Error", "Failed to open main window.", ex.ToString());
                            }
                        });
                    }
                    catch { }
                };

                Action openSettings = () =>
                {
                    try
                    {
                        Application.Current?.Dispatcher.Invoke(() =>
                        {
                            try
                            {
                                var settingsWindow = new WinWork.UI.Views.SettingsWindow();
                                settingsWindow.Show();
                            }
                            catch (Exception ex)
                            {
                                ShowErrorDialog("Settings Error", "Failed to open settings window.", ex.ToString());
                            }
                        });
                    }
                    catch { }
                };

                Action openGlobalSearch = () =>
                {
                    try
                    {
                        Application.Current?.Dispatcher.Invoke(() =>
                        {
                            try
                            {
                                var globalSearchWindow = _host.Services.GetRequiredService<WinWork.UI.Views.GlobalSearchWindow>();
                                globalSearchWindow.ShowSearchWindow();
                            }
                            catch (Exception ex)
                            {
                                ShowErrorDialog("Global Search Error", "Failed to open global search.", ex.ToString());
                            }
                        });
                    }
                    catch { }
                };

                Action openTools = () =>
                {
                    try
                    {
                        Application.Current?.Dispatcher.Invoke(() =>
                        {
                            try
                            {
                                ShowToolDock();
                            }
                            catch (Exception ex)
                            {
                                ShowErrorDialog("Tools Dock Error", "Failed to open tools dock.", ex.ToString());
                            }
                        });
                    }
                    catch { }
                };

                Action openTodaysLog = () =>
                {
                    try
                    {
                        var logFilePath = FileLogger.GetLogFilePath();
                        if (File.Exists(logFilePath))
                        {
                            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(logFilePath) { UseShellExecute = true });
                        }
                        else
                        {
                            System.Windows.MessageBox.Show($"Today's log file not found:\n{logFilePath}\n\nThe log file will be created when the first message is logged.", "Debug Log", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
                        }
                    }
                    catch (Exception ex)
                    {
                        System.Windows.MessageBox.Show($"Failed to open today's log file:\n{ex.Message}", "Error", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
                    }
                };

                Action openLogsDirectory = () =>
                {
                    try
                    {
                        var logsDir = FileLogger.GetLogsDirectory();
                        if (Directory.Exists(logsDir))
                        {
                            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(logsDir) { UseShellExecute = true });
                        }
                        else
                        {
                            System.Windows.MessageBox.Show($"Logs directory not found:\n{logsDir}", "Debug Logs", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
                        }
                    }
                    catch (Exception ex)
                    {
                        System.Windows.MessageBox.Show($"Failed to open logs directory:\n{ex.Message}", "Error", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
                    }
                };

                // Use HotNavsTrayService with global search support
                WinWork.Core.Services.HotNavsTrayService? hotNavsTray = null;
                try
                {
                    FileLogger.Log("Initializing system tray service...");
                    hotNavsTray = _host.Services.GetRequiredService<WinWork.Core.Services.HotNavsTrayService>();
                    // Bar visibility/toggling is exposed to the tray via ITrayBarToggleService
                    // (registered in AddWinWorkUI), so no delegates are needed here.
                    await hotNavsTray.InitializeAsync(trayIcon, openHotNavsMgr, openHotclicksManager, openMainWindow, openGlobalSearch, openTools, openSettings, openTodaysLog, openLogsDirectory, ShowQuickNotes,
                        WinWork.UI.Views.FileShareWindow.IsAvailable ? () => Dispatcher.BeginInvoke(WinWork.UI.Views.FileShareWindow.Open) : null,
                        // A lambda, not the method itself: Open has an optional parameter, and BeginInvoke would call it without any and throw.
                        WinWork.UI.Views.FileShareWindow.IsAvailable ? () => Dispatcher.BeginInvoke(() => WinWork.UI.Views.ComputerChatWindow.Open()) : null);
                    FileLogger.Log("SUCCESS: System tray service initialized successfully");
                }
                catch (Exception trayEx)
                {
                    FileLogger.Log($"ERROR: System tray initialization failed: {trayEx.Message}\\nStack trace: {trayEx.StackTrace}", Microsoft.Extensions.Logging.LogLevel.Error);
                    if (trayEx.InnerException != null)
                    {
                        FileLogger.Log($"Inner exception: {trayEx.InnerException.Message}\\nInner stack trace: {trayEx.InnerException.StackTrace}", Microsoft.Extensions.Logging.LogLevel.Error);
                    }
                    // Try to continue without tray
                }
                    
                    // Initialize global hotkey service for search functionality
                    try
                    {
                        FileLogger.Log("Initializing global hotkey service...");
                        var globalHotkeyService = _host.Services.GetService<WinWork.UI.Services.IGlobalHotkeyService>();
                        if (globalHotkeyService != null)
                        {
                            // Register the configurable hotkeys (search, control bar) from settings
                            var hotkeyError = await ApplyGlobalHotkeysFromSettingsAsync();
                            if (hotkeyError == null)
                                FileLogger.Log("Global hotkey service initialized successfully (hotkeys registered from settings)");
                            else
                                FileLogger.Log($"WARNING: Global hotkey registration issue: {hotkeyError}", Microsoft.Extensions.Logging.LogLevel.Warning);
                        }
                        else
                        {
                            FileLogger.Log("WARNING: Global hotkey service is null - service may not be registered in DI container", Microsoft.Extensions.Logging.LogLevel.Warning);
                        }
                    }
                    catch (Exception ex)
                    {
                        FileLogger.Log($"ERROR: Failed to initialize global hotkey service: {ex.Message}\nStack trace: {ex.StackTrace}", Microsoft.Extensions.Logging.LogLevel.Error);
                    }
                    
                    // Setup Notes window opening handler
                    try
                    {
                        FileLogger.Log("Setting up Notes window handler...");
                        var linkOpenerService = _host.Services.GetService<WinWork.Core.Services.ILinkOpenerService>();
                        if (linkOpenerService != null)
                        {
                            linkOpenerService.NotesOpenRequested += OnNotesOpenRequested;
                            linkOpenerService.WebViewOpenRequested += OnWebViewOpenRequested;
                            linkOpenerService.SlideshowOpenRequested += OnSlideshowOpenRequested;
                            linkOpenerService.StickyNoteOpenRequested += OnStickyNoteOpenRequested;
                            linkOpenerService.TerminalsOpenRequested += OnTerminalsOpenRequested;
                            linkOpenerService.ServerSshOpenRequested += OnServerSshOpenRequested;
                            linkOpenerService.WhiteboardOpenRequested += OnWhiteboardOpenRequested;
                            linkOpenerService.SpreadsheetOpenRequested += OnSpreadsheetOpenRequested;
                            FileLogger.Log("Notes, WebView, Slideshow, StickyNote, Terminals, Server, Whiteboard, and Spreadsheet window handlers setup successfully");
                        }

                        // Wire up rule engine screen flash handler
                        var ruleEngine = _host.Services.GetService<WinWork.Core.Interfaces.ILinkRuleEngine>();
                        if (ruleEngine != null)
                        {
                            ruleEngine.ScreenFlashRequested += OnScreenFlashRequested;
                            FileLogger.Log("Rule engine screen flash handler setup successfully");
                        }
                        else
                        {
                            FileLogger.Log("WARNING: LinkOpenerService is null - Notes functionality may not work", Microsoft.Extensions.Logging.LogLevel.Warning);
                        }
                    }
                    catch (Exception ex)
                    {
                        FileLogger.Log($"ERROR: Failed to setup Notes window handler: {ex.Message}\nStack trace: {ex.StackTrace}", Microsoft.Extensions.Logging.LogLevel.Error);
                    }

                    // Reopen any Sticky Notes the user pinned — pinning is itself the opt-in
                    // signal, so this runs on every launch (not just Windows-startup launches),
                    // unlike the IsWinStartEnabled-gated block below.
                    try
                    {
                        var linkServiceForPins = _host.Services.GetService<WinWork.Core.Interfaces.ILinkService>();
                        if (linkServiceForPins != null)
                        {
                            var pinnedNotes = await linkServiceForPins.GetPinnedStickyNotesAsync();
                            FileLogger.Log($"STARTUP: Found {pinnedNotes.Count} pinned sticky note(s) to reopen");

                            foreach (var link in pinnedNotes)
                            {
                                try
                                {
                                    await linkServiceForPins.OpenLinkAsync(link.Id);
                                    FileLogger.Log($"STARTUP: Reopened pinned sticky note '{link.Name}'");
                                    await Task.Delay(200);
                                }
                                catch (Exception linkEx)
                                {
                                    FileLogger.Log($"STARTUP ERROR: Failed to reopen pinned sticky note '{link.Name}': {linkEx.Message}");
                                }
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        FileLogger.Log($"STARTUP ERROR: Failed to reopen pinned sticky notes: {ex.Message}");
                    }

                    // Open startup-enabled links if launched at Windows startup
                    if (isStartupLaunch)
                    {
                        try
                        {
                            var linkService = _host.Services.GetService<WinWork.Core.Interfaces.ILinkService>();
                            if (linkService != null)
                            {
                                var startupLinks = await linkService.GetStartupEnabledLinksAsync();
                                FileLogger.Log($"STARTUP: Found {startupLinks.Count()} startup-enabled links to open");
                                
                                // Group links by type for better timing control
                                var applicationLinks = startupLinks.Where(l => l.Type == WinWork.Models.LinkType.Application).ToList();
                                var webLinks = startupLinks.Where(l => l.Type == WinWork.Models.LinkType.WebUrl).ToList();
                                var otherLinks = startupLinks.Where(l => l.Type != WinWork.Models.LinkType.Application && l.Type != WinWork.Models.LinkType.WebUrl).ToList();
                                
                                // Open applications first (they tend to be faster to start)
                                foreach (var link in applicationLinks)
                                {
                                    try
                                    {
                                        await linkService.OpenLinkAsync(link.Id);
                                        FileLogger.Log($"STARTUP: Opened startup-enabled application '{link.Name}' ({link.Type}) - URL: {link.Url}");
                                        // Small delay between applications to prevent resource conflicts
                                        await Task.Delay(500);
                                    }
                                    catch (Exception linkEx)
                                    {
                                        FileLogger.Log($"STARTUP ERROR: Failed to open startup application '{link.Name}': {linkEx.Message}");
                                    }
                                }
                                
                                // Add longer delay before opening web links to ensure applications have initialized
                                if (webLinks.Any())
                                {
                                    await Task.Delay(1500);
                                }
                                
                                // Open web links with delays between them to prevent browser conflicts
                                foreach (var link in webLinks)
                                {
                                    try
                                    {
                                        await linkService.OpenLinkAsync(link.Id);
                                        FileLogger.Log($"STARTUP: Opened startup-enabled web link '{link.Name}' ({link.Type}) - URL: {link.Url}");
                                        // Delay between web links to allow browser to process each one
                                        await Task.Delay(800);
                                    }
                                    catch (Exception linkEx)
                                    {
                                        FileLogger.Log($"STARTUP ERROR: Failed to open startup web link '{link.Name}': {linkEx.Message}");
                                    }
                                }
                                
                                // Open other types of links last
                                foreach (var link in otherLinks)
                                {
                                    try
                                    {
                                        await linkService.OpenLinkAsync(link.Id);
                                        FileLogger.Log($"STARTUP: Opened startup-enabled link '{link.Name}' ({link.Type}) - URL: {link.Url}");
                                        await Task.Delay(300);
                                    }
                                    catch (Exception linkEx)
                                    {
                                        FileLogger.Log($"STARTUP ERROR: Failed to open startup link '{link.Name}': {linkEx.Message}");
                                    }
                                }
                            }
                        }
                        catch (Exception startupEx)
                        {
                            FileLogger.Log($"STARTUP ERROR: Failed to process startup links: {startupEx.Message}");
                        }
                    }
                    
                    // Show notification if started at Windows startup
                    if (isStartupLaunch)
                    {
                        // Give a small delay to ensure tray is fully initialized
                        await Task.Delay(1000);
                        try
                        {
                            // Show a brief notification that WinWork is running in tray
                            System.Windows.Forms.NotifyIcon? tray = typeof(WinWork.Core.Services.HotNavsTrayService)
                                .GetField("_notifyIcon", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?
                                .GetValue(hotNavsTray) as System.Windows.Forms.NotifyIcon;
                            tray?.ShowBalloonTip(3000, "WorkOps", "Started and running in system tray", System.Windows.Forms.ToolTipIcon.Info);
                        }
                        catch { }
                    }
            }
            catch { }

            // Auto-start MCP server if enabled
            try
            {
                FileLogger.Log("Checking MCP server auto-start configuration...");
                var settingsService = _host.Services.GetService<WinWork.Core.Services.ISettingsService>();
                var mcpService = _host.Services.GetService<WinWork.Core.Interfaces.IMcpServerService>();
                
                if (settingsService == null)
                {
                    FileLogger.Log("WARNING: SettingsService is null - MCP server cannot be configured", Microsoft.Extensions.Logging.LogLevel.Warning);
                }
                else if (mcpService == null)
                {
                    FileLogger.Log("WARNING: McpServerService is null - MCP server cannot start", Microsoft.Extensions.Logging.LogLevel.Warning);
                }
                else
                {
                    var mcpEnabled = await settingsService.GetSettingAsync<bool>("McpServerEnabled") ?? false;
                    FileLogger.Log($"MCP server enabled setting: {mcpEnabled}");
                    
                    if (mcpEnabled)
                    {
                        var host = await settingsService.GetSettingAsync("McpServerHost") ?? "127.0.0.1";
                        var port = await settingsService.GetSettingAsync<int>("McpServerPort") ?? 5837;
                        var apiKey = await settingsService.GetSettingAsync("McpServerApiKey") ?? "";
                        var useHttps = await settingsService.GetSettingAsync<bool>("McpServerUseHttps") ?? false;
                        var certPath = await settingsService.GetSettingAsync("McpServerCertPath");
                        var certPassword = await settingsService.GetSettingAsync("McpServerCertPassword");
                        
                        if (!string.IsNullOrWhiteSpace(apiKey))
                        {
                            FileLogger.Log($"Starting MCP server on {(useHttps ? "https" : "http")}://{host}:{port}/mcp...");
                            await mcpService.StartAsync(host, port, apiKey, useHttps, certPath, certPassword);
                            FileLogger.Log($"SUCCESS: MCP Server auto-started on {(useHttps ? "https" : "http")}://{host}:{port}/mcp");
                        }
                        else
                        {
                            FileLogger.Log("WARNING: MCP server enabled but API key is missing - server not started", Microsoft.Extensions.Logging.LogLevel.Warning);
                        }
                    }
                    else
                    {
                        FileLogger.Log("MCP server auto-start is disabled in settings");
                    }
                }
            }
            catch (Exception mcpEx)
            {
                FileLogger.Log($"ERROR: MCP Server auto-start failed: {mcpEx.Message}\nStack trace: {mcpEx.StackTrace}", Microsoft.Extensions.Logging.LogLevel.Error);
                if (mcpEx.InnerException != null)
                {
                    FileLogger.Log($"Inner exception: {mcpEx.InnerException.Message}\nInner stack trace: {mcpEx.InnerException.StackTrace}", Microsoft.Extensions.Logging.LogLevel.Error);
                }
            }

            // Start the Browser Bridge (local API used by the WorkOps browser extension)
            try
            {
                var bridgeSettings = _host.Services.GetService<WinWork.Core.Services.ISettingsService>();
                var bridge = _host.Services.GetService<WinWork.Core.Interfaces.IBrowserBridgeService>();
                if (bridgeSettings != null && bridge != null)
                {
                    var running = await WinWork.Core.BrowserBridge.BrowserBridgeSettings.ApplyAsync(bridgeSettings, bridge);
                    FileLogger.Log(running
                        ? $"SUCCESS: Browser Bridge listening on http://127.0.0.1:{bridge.Port}"
                        : $"Browser Bridge not started: {bridge.LastError ?? "disabled in settings"}");
                }
            }
            catch (Exception bridgeEx)
            {
                FileLogger.Log($"ERROR: Browser Bridge start failed: {bridgeEx.Message}", Microsoft.Extensions.Logging.LogLevel.Error);
            }

            try
            {
                var peer = _host.Services.GetService<WinWork.Core.PeerSync.PeerSyncManager>();
                var lanClient = _host.Services.GetService<WinWork.Core.PeerSync.PeerSyncClient>();
                if (peer != null && lanClient != null)
                {
                    // Items that arrive over the network show up in the open lists, and a device asking to pair gets a question.
                    var changes = _host.Services.GetService<WinWork.Core.Services.IDataChangeNotifier>();
                    void Reload() => changes?.NotifyLinkChanged(0, WinWork.Core.Services.DataChangeKind.Updated);
                    peer.ChangesReceived += Reload;
                    lanClient.DataChanged += Reload;
                    WinWork.UI.Views.LanPairingWindow.Listen(peer);
                    await lanClient.LoadAsync();
                    // Created before sharing starts, so the LAN host answers file requests too. Pro only, like LAN sync itself.
                    if (_host.Services.GetService<WinWork.Core.Interfaces.IFeatureGateService>()?.IsEnabled(WinWork.Core.Services.FeatureFlags.RemoteApiSync) ?? true)
                    {
                        try
                        {
                            var files = _host.Services.GetRequiredService<WinWork.Core.FileSharing.FileShareService>();
                            _chatAlerts = new WinWork.Core.Services.WindowsChatAlerts(_host.Services.GetRequiredService<IToastService>());
                            _chatAlerts.Pressed += conversation => Dispatcher.BeginInvoke(() => WinWork.UI.Views.ComputerChatWindow.Open(conversation));
                            _chatAlerts.Opened += conversation => Dispatcher.BeginInvoke(() => WinWork.UI.Views.ComputerChatWindow.Appear(conversation));
                            _chatAlerts.WaitingChanged += count => Dispatcher.BeginInvoke(() =>
                            {
                                _host.Services.GetService<WinWork.Core.Services.HotNavsTrayService>()?.ShowChatWaiting(count);
                                WinWork.UI.Utils.TaskbarSignal.Show(count);
                            });
                            files.Alerts.Output = _chatAlerts;
                            await files.StartAsync();
                        }
                        catch (Exception ex) { FileLogger.Log($"File sharing start failed: {ex.Message}", Microsoft.Extensions.Logging.LogLevel.Error); }
                    }
                    // Sync is on demand: after a few days without one, say so (at most once a day).
                    async void Remind()
                    {
                        try { if (await lanClient.TakeReminderAsync(DateTime.UtcNow) is { } text) _host.Services.GetService<IToastService>()?.ShowReminder("LAN sync", text); }
                        catch (Exception ex) { FileLogger.Log($"LAN sync reminder failed: {ex.Message}"); }
                    }
                    _lanReminder = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromHours(1) };
                    _lanReminder.Tick += (_, _) => Remind();
                    _lanReminder.Start();
                    Remind();
                    await peer.RestoreAsync();
                }
            }
            catch (Exception ex) { FileLogger.Log($"LAN peer host start failed: {ex.Message}", Microsoft.Extensions.Logging.LogLevel.Error); }

            // Start ReminderService for ToDo and other reminder notifications
            try
            {
                FileLogger.Log("Starting ReminderService for ToDo and reminder notifications...");
                var reminderService = _host.Services.GetService<WinWork.Core.Services.ReminderService>();
                if (reminderService != null)
                {
                    reminderService.Start();
                    FileLogger.Log("SUCCESS: ReminderService started successfully - will check for reminders every 30 seconds");
                }
                else
                {
                    FileLogger.Log("ERROR: ReminderService is null - service may not be registered in DI container. ToDo reminders will not work!", Microsoft.Extensions.Logging.LogLevel.Error);
                }
            }
            catch (Exception reminderEx)
            {
                FileLogger.Log($"ERROR: ReminderService start failed: {reminderEx.Message}\nStack trace: {reminderEx.StackTrace}", Microsoft.Extensions.Logging.LogLevel.Error);
                if (reminderEx.InnerException != null)
                {
                    FileLogger.Log($"Inner exception: {reminderEx.InnerException.Message}\nInner stack trace: {reminderEx.InnerException.StackTrace}", Microsoft.Extensions.Logging.LogLevel.Error);
                }
            }

            // Start CronSchedulerService for scheduled terminal commands
            try
            {
                FileLogger.Log("Starting CronSchedulerService for scheduled terminal commands...");
                var cronSchedulerService = _host.Services.GetService<WinWork.Core.Services.CronSchedulerService>();
                if (cronSchedulerService != null)
                {
                    // Wire up FileLogger to CronSchedulerService
                    cronSchedulerService.SetLogger(msg => FileLogger.Log(msg));
                    cronSchedulerService.Start();
                    FileLogger.Log("SUCCESS: CronSchedulerService started successfully - will check cron schedules every 60 seconds");
                }
                else
                {
                    FileLogger.Log("ERROR: CronSchedulerService is null - service may not be registered in DI container. Cron scheduling will not work!", Microsoft.Extensions.Logging.LogLevel.Error);
                }
            }
            catch (Exception cronEx)
            {
                FileLogger.Log($"ERROR: CronSchedulerService start failed: {cronEx.Message}\nStack trace: {cronEx.StackTrace}", Microsoft.Extensions.Logging.LogLevel.Error);
                if (cronEx.InnerException != null)
                {
                    FileLogger.Log($"Inner exception: {cronEx.InnerException.Message}\nInner stack trace: {cronEx.InnerException.StackTrace}", Microsoft.Extensions.Logging.LogLevel.Error);
                }
            }

            // Start App Cron Scheduler for scheduled app executions
            try
            {
                FileLogger.Log("Starting App Cron Scheduler for scheduled app executions...");
                var appCronScheduler = _host.Services.GetService<WinWork.Core.Interfaces.ICronSchedulerService>();
                if (appCronScheduler != null)
                {
                    await appCronScheduler.StartSchedulerAsync();
                    FileLogger.Log("SUCCESS: App Cron Scheduler started successfully");
                }
                else
                {
                    FileLogger.Log("ERROR: App Cron Scheduler is null - service may not be registered in DI container.", Microsoft.Extensions.Logging.LogLevel.Error);
                }
            }
            catch (Exception appCronEx)
            {
                FileLogger.Log($"ERROR: App Cron Scheduler start failed: {appCronEx.Message}\nStack trace: {appCronEx.StackTrace}", Microsoft.Extensions.Logging.LogLevel.Error);
                if (appCronEx.InnerException != null)
                {
                    FileLogger.Log($"Inner exception: {appCronEx.InnerException.Message}\nInner stack trace: {appCronEx.InnerException.StackTrace}", Microsoft.Extensions.Logging.LogLevel.Error);
                }
            }

            // Execute startup triggers
            try
            {
                FileLogger.Log("Executing startup triggers...");
                var triggerService = _host.Services.GetService<WinWork.Core.Interfaces.IAppTriggerService>();
                var appService = _host.Services.GetService<WinWork.Core.Interfaces.IAppService>();
                
                if (triggerService != null && appService != null)
                {
                    var startupTriggers = await triggerService.GetStartupTriggersAsync();
                    foreach (var trigger in startupTriggers)
                    {
                        try
                        {
                            FileLogger.Log($"Executing startup app: {trigger.AppId}");
                            _ = Task.Run(async () => await appService.ExecuteAppAsync(trigger.AppId));
                        }
                        catch (Exception triggerEx)
                        {
                            FileLogger.Log($"ERROR: Failed to execute startup trigger {trigger.Id}: {triggerEx.Message}", Microsoft.Extensions.Logging.LogLevel.Error);
                        }
                    }
                    FileLogger.Log($"SUCCESS: Executed {startupTriggers.Count} startup triggers");
                }
            }
            catch (Exception startupEx)
            {
                FileLogger.Log($"ERROR: Startup trigger execution failed: {startupEx.Message}\nStack trace: {startupEx.StackTrace}", Microsoft.Extensions.Logging.LogLevel.Error);
            }

            // Register app hotkey triggers
            try
            {
                FileLogger.Log("Registering app hotkey triggers...");
                var appHotkeyService = _host.Services.GetService<WinWork.Core.Services.AppHotkeyService>();
                if (appHotkeyService != null)
                {
                    await appHotkeyService.RegisterAppHotkeysAsync();
                    FileLogger.Log("SUCCESS: App hotkey triggers registered");
                }
            }
            catch (Exception hotkeyEx)
            {
                FileLogger.Log($"ERROR: App hotkey registration failed: {hotkeyEx.Message}\nStack trace: {hotkeyEx.StackTrace}", Microsoft.Extensions.Logging.LogLevel.Error);
            }

            // Start auto-backup background task
            _ = Task.Run(async () =>
            {
                try
                {
                    var settingsService = _host.Services.GetRequiredService<ISettingsService>();
                    while (true)
                    {
                        try
                        {
                            var enabled = await settingsService.GetSettingAsync<bool>("AutoBackup") ?? true;
                            if (enabled)
                            {
                                // BackupInterval stored as hours (default 24)
                                var intervalHours = await settingsService.GetSettingAsync<int>("AutoBackupInterval") ?? 24;
                                // LastBackupUtc stored as ISO string
                                var lastBackupStr = await settingsService.GetSettingAsync("LastBackupUtc");
                                DateTime? lastBackup = null;
                                if (!string.IsNullOrWhiteSpace(lastBackupStr) && DateTime.TryParse(lastBackupStr, out var parsed))
                                    lastBackup = parsed.ToUniversalTime();

                                var due = false;
                                if (!lastBackup.HasValue) due = true;
                                else due = (DateTime.UtcNow - lastBackup.Value) > TimeSpan.FromHours(Math.Max(1, intervalHours));

                                if (due)
                                {
                                    // Perform backup and record last time if successful
                                    var backupResult = await WinWork.UI.Utils.BackupHelper.CreateBackupAsync();
                                    if (!string.IsNullOrWhiteSpace(backupResult))
                                    {
                                        try { await settingsService.SetSettingAsync("LastBackupUtc", DateTime.UtcNow.ToString("o")); } catch { }

                                        // Clean up old backups based on retention setting
                                        try
                                        {
                                            var retentionDays = await settingsService.GetSettingAsync<int>("BackupRetentionDays") ?? 30;
                                            var backupFolder = await settingsService.GetSettingAsync("BackupFolder");
                                            WinWork.UI.Utils.BackupHelper.CleanupOldBackups(retentionDays, backupFolder);
                                        }
                                        catch { }
                                    }
                                }
                            }
                        }
                        catch { }

                        // Periodic log cleanup (runs alongside backup check)
                        try
                        {
                            FileLogger.CleanupOldLogFiles();
                        }
                        catch { }

                        // Sleep a moderate amount before next check
                        await Task.Delay(TimeSpan.FromMinutes(30));
                    }
                }
                catch { }
            });

            base.OnStartup(e);
        }
        catch (Exception ex)
        {
            ShowErrorDialog(WinWorkError.StartupGeneric,
                $"Application startup failed: {ex.Message}", ex.ToString());
            Shutdown(1);
        }
    }

    protected override async void OnExit(ExitEventArgs e)
    {
        _chatAlerts?.Dispose();
        // Cleanup global hotkey service
        try
        {
            var globalHotkeyService = _host?.Services.GetService<WinWork.UI.Services.IGlobalHotkeyService>();
            if (globalHotkeyService is IDisposable disposable)
            {
                disposable.Dispose();
            }
        }
        catch { }

        try
        {
            // First, so transfers are put aside cleanly. Only if it ever ran.
            if (WinWork.UI.Views.FileShareWindow.IsAvailable) _host?.Services.GetService<WinWork.Core.FileSharing.FileShareService>()?.Dispose();
            var peer = _host?.Services.GetService<WinWork.Core.PeerSync.PeerSyncManager>();
            if (peer != null) await peer.StopAsync();
        }
        catch { }

        // Release the Browser Bridge port before the host is torn down
        try
        {
            var bridge = _host?.Services.GetService<WinWork.Core.Interfaces.IBrowserBridgeService>();
            if (bridge != null) await bridge.StopAsync();
        }
        catch { }
        
        if (_host != null)
        {
            await _host.StopAsync();
            _host.Dispose();
        }
        
        // Release single instance mutex
        _singleInstanceMutex?.ReleaseMutex();
        _singleInstanceMutex?.Dispose();
        
        base.OnExit(e);
    }

    private IHost CreateHost()
    {
        // Determine storage mode before building DI container
        var storageMode = StorageConfiguration.GetStartupStorageMode();
        var storageConfig = StorageConfiguration.GetStartupConfig();

        return Host.CreateDefaultBuilder()
            .ConfigureServices((context, services) =>
            {
                // Always register local database for SQLite (primary in Local/Sync, cache in Remote)
                services.AddWinWorkDatabase();
                
                switch (storageMode)
                {
                    case StorageMode.RemoteOnly:
                        // Remote repos override local repos (last-in wins)
                        services.AddWinWorkRemoteFull(storageConfig);
                        break;
                    
                    case StorageMode.LocalWithSync:
                        // Local repos are primary, plus register sync + API services
                        services.AddWinWorkCore();
                        services.AddWinWorkSync(storageConfig);
                        break;
                    
                    default: // LocalOnly
                        services.AddWinWorkCore();
                        // Register storage config so Settings UI can switch modes
                        services.AddSingleton<IStorageConfiguration, StorageConfiguration>();
                        break;
                }
                
                services.AddSingleton<WinWork.Core.PeerSync.PeerSyncStore>();
                services.AddSingleton<WinWork.Core.PeerSync.PeerSyncHost>();
                services.AddSingleton<WinWork.Core.PeerSync.PeerSyncManager>();
                services.AddSingleton<WinWork.Core.PeerSync.PeerDiscoveryService>();
                services.AddSingleton<WinWork.Core.PeerSync.PeerSyncClient>();
                services.AddSingleton(WinWork.Core.FileSharing.FileSharePaths.Default());
                services.AddSingleton<WinWork.Core.FileSharing.FileShareService>();

                // Configure UI services
                services.AddWinWorkUI();
                
                // Register main window and other windows
                services.AddSingleton(sp => new WinWork.Core.Services.WeatherService(
                    new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(20) },
                    sp.GetRequiredService<WinWork.Core.Services.ISettingsService>()));
                services.AddTransient<MainWindow>();
                services.AddTransient<MainWindowViewModel>();
                services.AddTransient<WinWork.UI.Views.HotNavsWindow>();
                services.AddTransient<WinWork.UI.Views.GlobalSearchWindow>();
                // GlobalSearchViewModel must be registered so GlobalSearchWindow's VM ctor is
                // selected by DI AND the desktop search widget (TaskbarSearchBar) can resolve it.
                // Without this, GetService<GlobalSearchViewModel>() returns null and the widget
                // silently refuses to show.
                services.AddTransient<WinWork.UI.ViewModels.GlobalSearchViewModel>();
                services.AddTransient<WinWork.UI.Views.ChatWindow>();
                services.AddTransient<WinWork.UI.ViewModels.ChatViewModel>();
                services.AddTransient<WinWork.UI.Views.NotificationsWindow>();
                services.AddTransient<WinWork.UI.ViewModels.NotificationsViewModel>();
                services.AddTransient<WinWork.UI.Views.ToDoWindow>();
                services.AddTransient<WinWork.UI.ViewModels.ToDoViewModel>();
                services.AddTransient<WinWork.UI.Views.BulkTodoWindow>();
                services.AddTransient<WinWork.UI.ViewModels.BulkTodoViewModel>();
                // SpreadsheetWindow/ViewModel require Link + config — constructed in OnSpreadsheetOpenRequested
                // NotesWindow is not registered in DI since it requires specific Link parameter
            })
            .Build();
    }

    /// <summary>
    /// Shows an error dialog with selectable/copyable details, optional WW-#### code, and log/help actions.
    /// </summary>
    public static void ShowErrorDialog(string title, string message, string details)
        => ShowErrorDialog(title, message, details, error: null);

    public static void ShowErrorDialog(WinWorkError error, string? messageOverride = null, string? details = null)
        => ShowErrorDialog(error.Name.Replace('_', ' '), messageOverride ?? error.DefaultMessage, details ?? error.LogHint ?? "", error);

    public static void ShowErrorDialog(string title, string message, string details, WinWorkError? error)
    {
        if (error != null)
            StartupSessionLogger.Log(error.FormatForLog(message));

        var errorWindow = new Window
        {
            Title = error != null ? $"Error {error.Code} - {title}" : $"Error - {title}",
            Width = 720,
            Height = 520,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            ResizeMode = ResizeMode.CanResize,
            ShowInTaskbar = false,
            Topmost = true,
            Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(45, 45, 48))
        };

        var grid = new System.Windows.Controls.Grid();
        grid.RowDefinitions.Add(new System.Windows.Controls.RowDefinition { Height = System.Windows.GridLength.Auto });
        grid.RowDefinitions.Add(new System.Windows.Controls.RowDefinition { Height = System.Windows.GridLength.Auto });
        grid.RowDefinitions.Add(new System.Windows.Controls.RowDefinition { Height = System.Windows.GridLength.Auto });
        grid.RowDefinitions.Add(new System.Windows.Controls.RowDefinition { Height = new System.Windows.GridLength(1, System.Windows.GridUnitType.Star) });
        grid.RowDefinitions.Add(new System.Windows.Controls.RowDefinition { Height = System.Windows.GridLength.Auto });

        // Error Icon and Message
        var headerPanel = new System.Windows.Controls.StackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            Margin = new Thickness(15, 15, 15, 10)
        };

        var errorIcon = new System.Windows.Controls.TextBlock
        {
            Text = "⚠️",
            FontSize = 24,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 10, 0)
        };
        headerPanel.Children.Add(errorIcon);

        var messageTextBlock = new System.Windows.Controls.TextBlock
        {
            Text = message,
            TextWrapping = TextWrapping.Wrap,
            Foreground = System.Windows.Media.Brushes.White,
            FontWeight = FontWeights.Bold,
            FontSize = 14,
            VerticalAlignment = VerticalAlignment.Center
        };
        headerPanel.Children.Add(messageTextBlock);

        System.Windows.Controls.Grid.SetRow(headerPanel, 0);
        grid.Children.Add(headerPanel);

        // Error code / name row
        if (error != null)
        {
            var codePanel = new System.Windows.Controls.StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                Margin = new Thickness(15, 0, 15, 8)
            };
            var codeLabel = new System.Windows.Controls.TextBlock
            {
                Text = error.FormatHeader(),
                Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(255, 200, 100)),
                FontFamily = new System.Windows.Media.FontFamily("Consolas, Courier New"),
                FontSize = 13,
                FontWeight = FontWeights.SemiBold
            };
            codePanel.Children.Add(codeLabel);
            System.Windows.Controls.Grid.SetRow(codePanel, 1);
            grid.Children.Add(codePanel);
        }

        // "Error Details" Label
        var detailsLabel = new System.Windows.Controls.TextBlock
        {
            Text = "Error Details (Click to select all, Ctrl+C to copy):",
            Foreground = System.Windows.Media.Brushes.LightGray,
            FontWeight = FontWeights.Medium,
            Margin = new Thickness(15, 5, 15, 5),
            FontSize = 12
        };
        System.Windows.Controls.Grid.SetRow(detailsLabel, 2);
        grid.Children.Add(detailsLabel);

        var detailsBody = error != null
            ? $"Code: {error.Code}\nName: {error.Name}\n\nError: {message}\n\nDetails:\n{details}"
            : $"Error: {message}\n\nDetails:\n{details}";

        // Details in scrollable, selectable textbox
        var detailsTextBox = new System.Windows.Controls.TextBox
        {
            Text = detailsBody,
            Margin = new Thickness(15, 5, 15, 10),
            IsReadOnly = true,
            VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Auto,
            TextWrapping = TextWrapping.Wrap,
            FontFamily = new System.Windows.Media.FontFamily("Consolas, Courier New"),
            FontSize = 11,
            Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(30, 30, 30)),
            Foreground = System.Windows.Media.Brushes.White,
            BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(100, 100, 100)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(8),
            AcceptsReturn = true,
            AcceptsTab = true
        };

        // Auto-select all text when clicked for easy copying
        detailsTextBox.GotFocus += (s, e) => detailsTextBox.SelectAll();
        detailsTextBox.MouseDoubleClick += (s, e) => detailsTextBox.SelectAll();

        System.Windows.Controls.Grid.SetRow(detailsTextBox, 3);
        grid.Children.Add(detailsTextBox);

        // Button panel
        var buttonPanel = new System.Windows.Controls.StackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(15, 10, 15, 15)
        };

        // Open debug logs
        var logsButton = new System.Windows.Controls.Button
        {
            Content = "📂 Open debug logs",
            Width = 150,
            Height = 32,
            Margin = new Thickness(0, 0, 10, 0),
            Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(60, 60, 60)),
            Foreground = System.Windows.Media.Brushes.White,
            BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(100, 100, 100)),
            BorderThickness = new Thickness(1),
            FontWeight = FontWeights.Medium,
            ToolTip = StartupSessionLogger.LatestLogPath
        };
        logsButton.Click += (s, e) =>
        {
            try
            {
                var logPath = StartupSessionLogger.LatestLogPath;
                var folder = StartupSessionLogger.LogDirectory;
                Directory.CreateDirectory(folder);
                if (File.Exists(logPath))
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = logPath,
                        UseShellExecute = true
                    });
                }
                else
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = folder,
                        UseShellExecute = true
                    });
                }
            }
            catch
            {
                logsButton.Content = "❌ Failed";
            }
        };
        buttonPanel.Children.Add(logsButton);

        // Learn more → Help
        if (error?.HelpTopicId != null)
        {
            var helpButton = new System.Windows.Controls.Button
            {
                Content = "📖 Learn more",
                Width = 120,
                Height = 32,
                Margin = new Thickness(0, 0, 10, 0),
                Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0, 100, 160)),
                Foreground = System.Windows.Media.Brushes.White,
                BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0, 80, 140)),
                BorderThickness = new Thickness(1),
                FontWeight = FontWeights.Medium
            };
            var helpTopicId = error.HelpTopicId;
            helpButton.Click += (s, e) =>
            {
                try { HelpLauncher.Show(helpTopicId); }
                catch { }
            };
            buttonPanel.Children.Add(helpButton);
        }

        // Copy button
        var copyButton = new System.Windows.Controls.Button
        {
            Content = "📋 Copy Error",
            Width = 100,
            Height = 32,
            Margin = new Thickness(0, 0, 10, 0),
            Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0, 122, 204)),
            Foreground = System.Windows.Media.Brushes.White,
            BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0, 100, 180)),
            BorderThickness = new Thickness(1),
            FontWeight = FontWeights.Medium
        };
        copyButton.Click += (s, e) =>
        {
            try
            {
                System.Windows.Clipboard.SetText(detailsTextBox.Text);
                copyButton.Content = "✅ Copied!";
                var timer = new System.Windows.Threading.DispatcherTimer();
                timer.Interval = TimeSpan.FromSeconds(2);
                timer.Tick += (sender, args) =>
                {
                    copyButton.Content = "📋 Copy Error";
                    timer.Stop();
                };
                timer.Start();
            }
            catch
            {
                copyButton.Content = "❌ Failed";
            }
        };
        buttonPanel.Children.Add(copyButton);

        // OK button
        var okButton = new System.Windows.Controls.Button
        {
            Content = "OK",
            Width = 80,
            Height = 32,
            IsDefault = true,
            Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(70, 70, 70)),
            Foreground = System.Windows.Media.Brushes.White,
            BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(100, 100, 100)),
            BorderThickness = new Thickness(1),
            FontWeight = FontWeights.Medium
        };
        okButton.Click += (s, e) => errorWindow.Close();
        buttonPanel.Children.Add(okButton);

        System.Windows.Controls.Grid.SetRow(buttonPanel, 4);
        grid.Children.Add(buttonPanel);

        errorWindow.Content = grid;
        errorWindow.ShowDialog();
    }
    
    /// <summary>
    /// Ensures the database has some seed data for testing and demo purposes
    /// </summary>
    private static async Task EnsureSeedDataAsync(WinWorkDbContext dbContext)
    {
        try
        {
            // Check if we already have data - if so, don't create seed data
            var existingCount = await dbContext.Links.CountAsync();
            // Debug: Found {existingCount} existing links
            
            if (existingCount > 0)
            {
                // Debug: Database already has data. Skipping seed data creation.
                return;
            }
            
            // Debug: "EnsureSeedDataAsync: Creating seed data..."

            // Create hierarchical seed data using Entity Framework with explicit relationships
            // Debug: "Creating hierarchical seed data using Entity Framework approach..."
            
            // Create root folders first
            var bookmarksFolder = new WinWork.Models.Link
            {
                Name = "📂 Bookmarks",
                Type = WinWork.Models.LinkType.Folder,
                ParentId = null,
                SortOrder = 1,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            var devToolsFolder = new WinWork.Models.Link
            {
                Name = "🔧 Development Tools",
                Type = WinWork.Models.LinkType.Folder,
                ParentId = null,
                SortOrder = 2,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            // Add folders and save to get IDs
            dbContext.Links.AddRange(bookmarksFolder, devToolsFolder);
            await dbContext.SaveChangesAsync();
            
            // Debug: $"Created folders - Bookmarks ID: {bookmarksFolder.Id}, DevTools ID: {devToolsFolder.Id}"
            
            // Now create child links with proper ParentId
            var googleLink = new WinWork.Models.Link
            {
                Name = "🌐 Google",
                Url = "https://www.google.com",
                Description = "Google Search Engine",
                Type = WinWork.Models.LinkType.WebUrl,
                ParentId = bookmarksFolder.Id,
                SortOrder = 1,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            var githubLink = new WinWork.Models.Link
            {
                Name = "🐙 GitHub", 
                Url = "https://github.com",
                Description = "GitHub - Code Repository",
                Type = WinWork.Models.LinkType.WebUrl,
                ParentId = devToolsFolder.Id,
                SortOrder = 1,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            var vstudioLink = new WinWork.Models.Link
            {
                Name = "💻 Visual Studio Code",
                Url = "https://code.visualstudio.com", 
                Description = "VS Code - Free Code Editor",
                Type = WinWork.Models.LinkType.WebUrl,
                ParentId = devToolsFolder.Id,
                SortOrder = 2,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            var stackOverflowLink = new WinWork.Models.Link
            {
                Name = "🤔 Stack Overflow",
                Url = "https://stackoverflow.com",
                Description = "Programming Q&A Community",
                Type = WinWork.Models.LinkType.WebUrl,
                ParentId = null,
                SortOrder = 3,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            // Add child links
            dbContext.Links.AddRange(googleLink, githubLink, vstudioLink, stackOverflowLink);
            await dbContext.SaveChangesAsync();
            
            // Debug: "Hierarchical seed data created with Entity Framework!"
            
            // Final verification using the folder objects
            var totalCount = await dbContext.Links.CountAsync();
            var bookmarkChildrenCount = await dbContext.Links.CountAsync(l => l.ParentId == bookmarksFolder.Id);
            var devToolChildrenCount = await dbContext.Links.CountAsync(l => l.ParentId == devToolsFolder.Id);
            var totalRootLinks = await dbContext.Links.CountAsync(l => l.ParentId == null);
            var totalChildLinks = await dbContext.Links.CountAsync(l => l.ParentId != null);
            
            // Debug: $"FINAL VERIFICATION:"
            // Debug: $"Total links: {totalCount}"
            Console.WriteLine($"Bookmarks folder (ID: {bookmarksFolder.Id}) has {bookmarkChildrenCount} children");
            // Debug: $"Total root links: {totalRootLinks}, Total child links: {totalChildLinks}"
            // Debug: $"Google ParentId: {googleLink.ParentId}, GitHub ParentId: {githubLink.ParentId}"
        }
        catch (Exception)
        {
            // Ignore seed data errors silently
        }
    }
    
    /// <summary>
    /// Handle Notes open request by creating and showing Notes window
    /// </summary>
    private void OnNotesOpenRequested(object? sender, WinWork.Core.Services.NotesOpenRequestEventArgs e)
    {
        try
        {
            Application.Current?.Dispatcher.Invoke(() =>
            {
                try
                {
                    if (_host?.Services != null)
                    {
                        var linkService = _host.Services.GetRequiredService<WinWork.Core.Interfaces.ILinkService>();
                        var notesWindow = new WinWork.UI.Views.NotesWindow(linkService, e.Link);
                        notesWindow.Show();
                    }
                }
                catch (Exception ex)
                {
                    ShowErrorDialog("Notes Window Error", "Failed to open notes window.", ex.ToString());
                }
            });
        }
        catch (Exception ex)
        {
            // Log error but don't crash
            System.Diagnostics.Debug.WriteLine($"Failed to handle Notes open request: {ex.Message}");
        }
    }

    /// <summary>
    /// Handle StickyNote open request by creating and showing StickyNote window
    /// </summary>
    private void OnStickyNoteOpenRequested(object? sender, WinWork.Core.Services.StickyNoteOpenRequestEventArgs e)
    {
        try
        {
            Application.Current?.Dispatcher.Invoke(() =>
            {
                try
                {
                    if (_host?.Services != null)
                    {
                        var linkService = _host.Services.GetRequiredService<WinWork.Core.Interfaces.ILinkService>();
                        var stickyNoteWindow = new WinWork.UI.Views.StickyNoteWindow(linkService, e.Link);
                        stickyNoteWindow.Show();
                    }
                }
                catch (Exception ex)
                {
                    ShowErrorDialog("Sticky Note Error", "Failed to open sticky note window.", ex.ToString());
                }
            });
        }
        catch (Exception ex)
        {
        }
    }
    
    /// <summary>
    /// Handle WebView open request by creating and showing WebView window
    /// </summary>
    private void OnWebViewOpenRequested(object? sender, WinWork.Core.Services.WebViewOpenRequestEventArgs e)
    {
        try
        {
            Application.Current?.Dispatcher.Invoke(() =>
            {
                try
                {
                    var url = e.Link.Url ?? "https://www.google.com";
                    var title = $"Web View - {e.Link.Name}";
                    var webViewWindow = new WinWork.UI.Views.WinWorkWebViewWindow(url, title);
                    webViewWindow.Show();
                }
                catch (Exception ex)
                {
                    ShowErrorDialog("WebView Window Error", 
                                  "Failed to open web view window.", 
                                  ex.ToString());
                }
            });
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(
                $"Failed to handle WebView open request: {ex.Message}");
        }
    }

    /// <summary>
    /// Handle Slideshow open request by creating and showing Slideshow window
    /// </summary>
    private void OnSlideshowOpenRequested(object? sender, WinWork.Core.Services.SlideshowOpenRequestEventArgs e)
    {
        try
        {
            Application.Current?.Dispatcher.Invoke(() =>
            {
                try
                {
                    var slideshowWindow = new WinWork.UI.Views.SlideshowWindow(e.Config, e.Link.Name ?? "Slideshow", e.Link.Id);
                    slideshowWindow.Show();
                }
                catch (Exception ex)
                {
                    ShowErrorDialog("Slideshow Window Error", 
                                  "Failed to open slideshow window.", 
                                  ex.ToString());
                }
            });
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(
                $"Failed to handle Slideshow open request: {ex.Message}");
        }
    }

    /// <summary>
    /// Handle Whiteboard open request by creating and showing Whiteboard window.
    /// Re-focuses the existing window if this board is already open.
    /// </summary>
    private void OnWhiteboardOpenRequested(object? sender, WinWork.Core.Services.WhiteboardOpenRequestEventArgs e)
    {
        try
        {
            Application.Current?.Dispatcher.Invoke(() =>
            {
                try
                {
                    if (_host?.Services != null)
                    {
                        // If a window for this board is already open, bring it to front
                        if (_openWhiteboards.TryGetValue(e.Link.Id, out var existing) && existing.IsLoaded)
                        {
                            existing.Activate();
                            return;
                        }

                        var linkService = _host.Services.GetRequiredService<WinWork.Core.Interfaces.ILinkService>();
                        var window = new WinWork.UI.Views.WhiteboardWindow(linkService, e.Link, e.Config);
                        _openWhiteboards[e.Link.Id] = window;
                        window.Closed += (_, _) => _openWhiteboards.Remove(e.Link.Id);
                        window.Show();
                    }
                }
                catch (Exception ex)
                {
                    ShowErrorDialog("Whiteboard Error", "Failed to open whiteboard window.", ex.ToString());
                }
            });
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to handle Whiteboard open request: {ex.Message}");
        }
    }

    /// <summary>
    /// Handle Spreadsheet open request by creating and showing Spreadsheet window.
    /// Re-focuses the existing window if this spreadsheet is already open.
    /// </summary>
    private void OnSpreadsheetOpenRequested(object? sender, WinWork.Core.Services.SpreadsheetOpenRequestEventArgs e)
    {
        try
        {
            Application.Current?.Dispatcher.Invoke(() =>
            {
                try
                {
                    if (_host?.Services != null)
                    {
                        var openContext = e.OpenContext;
                        if (openContext == null && !string.IsNullOrWhiteSpace(e.SearchQuery))
                        {
                            var match = e.Config.FindFirstMatch(e.SearchQuery);
                            if (match != null)
                                openContext = match.ToOpenContext();
                        }

                        if (_openSpreadsheets.TryGetValue(e.Link.Id, out var existing) && existing.IsLoaded)
                        {
                            existing.Activate();
                            if (openContext != null)
                                existing.NavigateToCell(openContext);
                            return;
                        }

                        var linkService = _host.Services.GetRequiredService<WinWork.Core.Interfaces.ILinkService>();
                        var window = new WinWork.UI.Views.SpreadsheetWindow(linkService, e.Link, e.Config);
                        _openSpreadsheets[e.Link.Id] = window;
                        window.Closed += (_, _) => _openSpreadsheets.Remove(e.Link.Id);
                        window.Show();
                        if (openContext != null)
                            window.NavigateToCell(openContext);
                    }
                }
                catch (Exception ex)
                {
                    ShowErrorDialog("Spreadsheet Error", "Failed to open spreadsheet window.", ex.ToString());
                }
            });
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to handle Spreadsheet open request: {ex.Message}");
        }
    }

    private async Task OpenTerminalPickerAsync(string folderPath)
    {
        if (_host == null) return;
        var linkService = _host.Services.GetService<WinWork.Core.Interfaces.ILinkService>();
        if (linkService == null) return;

        var allLinks = await linkService.GetAllLinksAsync();
        var terminalLinks = allLinks.Where(l => l.Type == WinWork.Models.LinkType.Terminals).ToList();

        Dispatcher.Invoke(() =>
        {
            var picker = new WinWork.UI.Views.TerminalPickerWindow(folderPath, terminalLinks);
            picker.Show();
        });
    }

    private async Task RunTerminalPickerPipeServerAsync()
    {
        while (true)
        {
            try
            {
                using var pipe = new System.IO.Pipes.NamedPipeServerStream("WinWork.TerminalPicker",
                    System.IO.Pipes.PipeDirection.In, 1,
                    System.IO.Pipes.PipeTransmissionMode.Byte,
                    System.IO.Pipes.PipeOptions.Asynchronous);
                await pipe.WaitForConnectionAsync();
                using var reader = new System.IO.StreamReader(pipe);
                var folder = await reader.ReadLineAsync();
                if (!string.IsNullOrWhiteSpace(folder))
                    await OpenTerminalPickerAsync(folder);
            }
            catch { await Task.Delay(1000); }
        }
    }

    private void OnTerminalsOpenRequested(object? sender, WinWork.Core.Services.TerminalsOpenRequestEventArgs e)
    {
        try
        {
            Application.Current?.Dispatcher.Invoke(() =>
            {
                try
                {
                    var config = e.Config ?? WinWork.Models.TerminalsConfig.CreateDefault();
                    var link = e.Link;
                    var window = new WinWork.UI.Views.TerminalWorkspaceWindow(
                        config, link.Name,
                        persistProfiles: updated => _ = SaveTerminalProfilesAsync(link, updated));
                    window.Show();
                }
                catch (Exception ex)
                {
                    ShowErrorDialog("Terminals Window Error", "Failed to open terminal.", ex.ToString());
                }
            });
        }
        catch (Exception ex)
        {
        }
    }

    /// <summary>Saves tab renames and reordering made inside an open terminal workspace.</summary>
    private async Task SaveTerminalProfilesAsync(WinWork.Models.Link link, WinWork.Models.TerminalsConfig config)
    {
        try
        {
            using var scope = Services!.CreateScope();
            var linkService = scope.ServiceProvider.GetService<WinWork.Core.Interfaces.ILinkService>();
            if (linkService == null) return;

            link.TerminalsConfigJson = config.ToJson();
            link.UpdatedAt = DateTime.UtcNow;
            await linkService.UpdateLinkAsync(link);
        }
        catch (Exception ex)
        {
            WinWork.UI.Utils.FileLogger.Log($"Failed to save terminal workspace profiles: {ex.Message}");
        }
    }

    private void OnServerSshOpenRequested(object? sender, WinWork.Core.Services.ServerSshOpenRequestEventArgs e)
    {
        try
        {
            Application.Current?.Dispatcher.Invoke(() =>
            {
                try
                {
                    var config = WinWork.Models.TerminalsConfig.CreateDefault();
                    config.Profiles.Add(e.Profile);
                    var window = new WinWork.UI.Views.TerminalWorkspaceWindow(config, e.Link.Name);
                    window.Show();
                }
                catch (Exception ex)
                {
                    ShowErrorDialog("Server Connection Error", "Failed to open server connection.", ex.ToString());
                }
            });
        }
        catch (Exception ex)
        {
        }
    }

    private void OnScreenFlashRequested(object? sender, WinWork.Core.Interfaces.ScreenFlashEventArgs e)
    {
        try
        {
            Application.Current?.Dispatcher.Invoke(() =>
            {
                try
                {
                    var flashColor = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(e.Color);
                    var overlay = new Window
                    {
                        WindowStyle = WindowStyle.None,
                        AllowsTransparency = true,
                        Background = new System.Windows.Media.SolidColorBrush(flashColor) { Opacity = 0.5 },
                        Topmost = true,
                        Left = 0,
                        Top = 0,
                        Width = SystemParameters.VirtualScreenWidth,
                        Height = SystemParameters.VirtualScreenHeight,
                        ShowInTaskbar = false,
                        IsHitTestVisible = false
                    };
                    overlay.Show();

                    var timer = new System.Windows.Threading.DispatcherTimer
                    {
                        Interval = TimeSpan.FromMilliseconds(e.DurationMs)
                    };
                    timer.Tick += (s, args) =>
                    {
                        timer.Stop();
                        overlay.Close();
                    };
                    timer.Start();
                }
                catch (Exception ex)
                {
                }
            });
        }
        catch (Exception ex)
        {
        }
    }

    #region Edge Dock

    /// <summary>
    /// Show the system-wide edge dock window.
    /// </summary>
    public void ShowEdgeDock()
    {
        Dispatcher.InvokeAsync(async () =>
        {
            try
            {
                if (_edgeDockWindow == null)
                {
                    _edgeDockWindow = new WinWork.UI.Views.EdgeDockWindow();
                }
                _edgeDockWindow.Show();
                _edgeDockWindow.RefreshData();
                var settingsSvc = Services?.GetService<WinWork.Core.Services.ISettingsService>();
                if (settingsSvc != null)
                {
                    var mode = await settingsSvc.GetWidgetModeAsync("EdgeDock");
                    WinWork.UI.Utils.WidgetDisplayMode.Apply(_edgeDockWindow, mode);
                }
            }
            catch (Exception ex)
            {
                FileLogger.LogException(ex, "App.ShowEdgeDock");
            }
        });
    }

    /// <summary>
    /// Hide the system-wide edge dock window.
    /// </summary>
    public void HideEdgeDock()
    {
        Dispatcher.Invoke(() =>
        {
            try { _edgeDockWindow?.Hide(); }
            catch (Exception ex) { FileLogger.LogException(ex, "App.HideEdgeDock"); }
        });
    }

    /// <summary>
    /// Show the desktop search widget.
    /// </summary>
    public void ShowDesktopSearchWidget()
    {
        Dispatcher.InvokeAsync(async () =>
        {
            try
            {
                if (_desktopSearchBar == null)
                {
                    var viewModel = Services?.GetService(typeof(WinWork.UI.ViewModels.GlobalSearchViewModel)) as WinWork.UI.ViewModels.GlobalSearchViewModel;
                    if (viewModel == null)
                    {
                        FileLogger.Log("Desktop search widget could not be created because GlobalSearchViewModel dependency is missing.");
                        return;
                    }
                    _desktopSearchBar = new WinWork.UI.Views.TaskbarSearchBar(viewModel);
                }
                _desktopSearchBar.Show();
                var settingsSvc = Services?.GetService<WinWork.Core.Services.ISettingsService>();
                if (settingsSvc != null)
                {
                    var mode = await settingsSvc.GetWidgetModeAsync("SearchBar");
                    WinWork.UI.Utils.WidgetDisplayMode.Apply(_desktopSearchBar, mode);
                }
            }
            catch (Exception ex)
            {
                FileLogger.LogException(ex, "App.ShowDesktopSearchWidget");
            }
        });
    }

    /// <summary>
    /// Hide the desktop search widget.
    /// </summary>
    public void HideDesktopSearchWidget()
    {
        Dispatcher.Invoke(() =>
        {
            try { _desktopSearchBar?.Hide(); }
            catch (Exception ex) { FileLogger.LogException(ex, "App.HideDesktopSearchWidget"); }
        });
    }

    private WinWork.UI.Views.WeatherWidgetWindow? _weatherWidget;

    public void ShowWeatherWidget()
    {
        Dispatcher.Invoke(() =>
        {
            if (_weatherWidget == null)
            {
                _weatherWidget = new WinWork.UI.Views.WeatherWidgetWindow(
                    Services.GetRequiredService<WinWork.Core.Services.WeatherService>(),
                    Services.GetRequiredService<WinWork.Core.Services.ISettingsService>());
                _weatherWidget.Closed += (_, _) => _weatherWidget = null;
            }
            _weatherWidget.Show();
            _weatherWidget.Activate();
        });
    }

    /// <summary>
    /// Show or hide the Recent Items desktop widget.
    /// </summary>
    public void ToggleRecentItemsWidget()
    {
        Dispatcher.Invoke(() =>
        {
            try
            {
                if (_recentItemsWidget == null)
                {
                    _recentItemsWidget = new WinWork.UI.Views.RecentItemsWidgetWindow();
                    _recentItemsWidget.Closed += (_, _) => _recentItemsWidget = null;
                }
                if (_recentItemsWidget.IsVisible)
                    _recentItemsWidget.Hide();
                else
                    _recentItemsWidget.Show();
            }
            catch (Exception ex) { FileLogger.LogException(ex, "App.ToggleRecentItemsWidget"); }
        });
    }

    /// <summary>Show the desktop terminal workspace widget.</summary>
    public void ShowDesktopTerminalWorkspaceWidget()
    {
        Dispatcher.InvokeAsync(async () =>
        {
            try
            {
                if (_desktopTerminalWorkspaceWidget == null)
                {
                    _desktopTerminalWorkspaceWidget = new WinWork.UI.Views.TerminalWorkspaceWidgetWindow();
                    // If the window is ever closed (not just hidden), drop the reference so the
                    // next show recreates it instead of throwing on a closed window.
                    _desktopTerminalWorkspaceWidget.Closed += (_, _) => _desktopTerminalWorkspaceWidget = null;
                }
                _desktopTerminalWorkspaceWidget.RefreshWorkspaces();
                _desktopTerminalWorkspaceWidget.Show();
                // Terminal widget should never be topmost — only the main bar needs to be on top
                WinWork.UI.Utils.WidgetDisplayMode.Apply(_desktopTerminalWorkspaceWidget, "Normal");
            }
            catch (Exception ex)
            {
                FileLogger.LogException(ex, "App.ShowDesktopTerminalWorkspaceWidget");
            }
        });
    }

    /// <summary>
    /// Hide the desktop terminal workspace widget.
    /// </summary>
    public void HideDesktopTerminalWorkspaceWidget()
    {
        Dispatcher.Invoke(() =>
        {
            try { _desktopTerminalWorkspaceWidget?.Hide(); }
            catch (Exception ex) { FileLogger.LogException(ex, "App.HideDesktopTerminalWorkspaceWidget"); }
        });
    }

    /// <summary>Raised after the widget control bar (Dock) is shown or hidden.</summary>
    public event EventHandler? WidgetControlBarVisibilityChanged;

    private void RaiseWidgetControlBarVisibilityChanged()
    {
        Dispatcher.BeginInvoke(() => WidgetControlBarVisibilityChanged?.Invoke(this, EventArgs.Empty));
    }

    /// <summary>
    /// Show the horizontal widget control bar.
    /// </summary>
    public void ShowWidgetControlBar()
    {
        Dispatcher.InvokeAsync(async () =>
        {
            try
            {
                if (_widgetControlBar == null)
                {
                    var vm = Services?.GetService<WinWork.UI.ViewModels.GlobalSearchViewModel>();
                    _widgetControlBar = new WinWork.UI.Views.WidgetControlBar(vm);
                }
                _widgetControlBar.Show();
                var settingsSvc = Services?.GetService<WinWork.Core.Services.ISettingsService>();
                if (settingsSvc != null)
                {
                    var mode = await settingsSvc.GetWidgetModeAsync("WidgetControlBar");
                    WinWork.UI.Utils.WidgetDisplayMode.Apply(_widgetControlBar, mode);
                }
                RaiseWidgetControlBarVisibilityChanged();
            }
            catch (Exception ex)
            {
                FileLogger.LogException(ex, "App.ShowWidgetControlBar");
            }
        });
    }

    /// <summary>
    /// Hide the horizontal widget control bar.
    /// </summary>
    public void HideWidgetControlBar()
    {
        Dispatcher.Invoke(() =>
        {
            try
            {
                _widgetControlBar?.Hide();
                RaiseWidgetControlBarVisibilityChanged();
            }
            catch (Exception ex) { FileLogger.LogException(ex, "App.HideWidgetControlBar"); }
        });
    }

    /// <summary>True when the widget control bar window exists and is visible.</summary>
    public bool IsWidgetControlBarVisible =>
        _widgetControlBar != null && _widgetControlBar.IsVisible;

    /// <summary>Show or hide the widget control bar and persist the enabled setting.</summary>
    public async Task SetWidgetControlBarVisibleAsync(bool visible)
    {
        var settingsSvc = Services?.GetService<ISettingsService>();
        if (settingsSvc != null)
            await settingsSvc.SetWidgetControlBarEnabledAsync(visible);

        if (visible)
            ShowWidgetControlBar();
        else
            HideWidgetControlBar();
    }

    /// <summary>Toggle widget control bar visibility from the main window or tray.</summary>
    public void ToggleWidgetControlBar()
    {
        _ = SetWidgetControlBarVisibleAsync(!IsWidgetControlBarVisible);
    }

    /// <summary>
    /// Read the configurable global hotkeys from settings, then (re)register them,
    /// unregistering any previously registered gestures first. Called at startup and
    /// from Settings → Interface → Global Hotkeys when the user applies new bindings.
    /// Returns null on success, otherwise a user-displayable error summary.
    /// </summary>
    public async Task<string?> ApplyGlobalHotkeysFromSettingsAsync()
    {
        var hotkeyService = _host?.Services.GetService<IGlobalHotkeyService>();
        var settingsService = Services?.GetService<ISettingsService>();
        if (hotkeyService == null || settingsService == null)
            return "Hotkey or settings service unavailable.";

        var searchGestureText = await settingsService.GetSettingAsync("Hotkey.GlobalSearch") ?? "Ctrl+Shift+W";
        var controlBarGestureText = await settingsService.GetSettingAsync("Hotkey.ToggleControlBar") ?? "Ctrl+Shift+B";

        var quickNotesGestureText = await settingsService.GetSettingAsync("Hotkey.QuickNotes") ?? "Ctrl+Alt+N";
        var errors = new List<string>();
        _quickNotesHotkey = RegisterConfigurableHotkey(
            hotkeyService, quickNotesGestureText, "Quick Notes", _quickNotesHotkey,
            ShowQuickNotes, errors);
        _searchHotkey = RegisterConfigurableHotkey(
            hotkeyService, searchGestureText, "global search", _searchHotkey,
            () => ShowGlobalSearch(), errors);
        _controlBarHotkey = RegisterConfigurableHotkey(
            hotkeyService, controlBarGestureText, "control bar toggle", _controlBarHotkey,
            ToggleWidgetControlBar, errors);

        return errors.Count == 0 ? null : string.Join(" ", errors);
    }

    private static (System.Windows.Input.Key, System.Windows.Input.ModifierKeys)? RegisterConfigurableHotkey(
        IGlobalHotkeyService hotkeyService, string gestureText, string label,
        (System.Windows.Input.Key Key, System.Windows.Input.ModifierKeys Modifiers)? current,
        Action callback, List<string> errors)
    {
        if (!WinWork.Core.Utils.HotkeyGestureParser.TryParse(gestureText, out var gesture)
            || !TryConvertGesture(gesture!, out var key, out var modifiers))
        {
            errors.Add($"'{gestureText}' is not a valid {label} hotkey (expected e.g. Ctrl+Shift+W).");
            return current;
        }

        if (current.HasValue && current.Value.Key == key && current.Value.Modifiers == modifiers)
            return current; // unchanged — keep the existing registration

        if (current.HasValue)
            hotkeyService.UnregisterHotkey(current.Value.Key, current.Value.Modifiers);

        if (!hotkeyService.RegisterHotkey(key, modifiers, callback))
        {
            errors.Add($"Could not register {label} hotkey '{gesture}' — it may already be in use by another application.");
            return null;
        }

        FileLogger.Log($"Registered {label} hotkey: {gesture}");
        return (key, modifiers);
    }

    private static bool TryConvertGesture(
        WinWork.Core.Utils.HotkeyGesture gesture,
        out System.Windows.Input.Key key, out System.Windows.Input.ModifierKeys modifiers)
    {
        modifiers = System.Windows.Input.ModifierKeys.None;
        if (gesture.Control) modifiers |= System.Windows.Input.ModifierKeys.Control;
        if (gesture.Shift) modifiers |= System.Windows.Input.ModifierKeys.Shift;
        if (gesture.Alt) modifiers |= System.Windows.Input.ModifierKeys.Alt;
        if (gesture.Windows) modifiers |= System.Windows.Input.ModifierKeys.Windows;
        return Enum.TryParse(gesture.Key, ignoreCase: true, out key);
    }

    /// <summary>
    /// Show the global search overlay, optionally seeded with an initial query.
    /// </summary>
    public void ShowGlobalSearch(string? initialQuery = null)
    {
        Dispatcher.Invoke(() =>
        {
            try
            {
                var win = Services?.GetService<WinWork.UI.Views.GlobalSearchWindow>();
                win?.ShowSearchWindow(initialQuery);
            }
            catch (Exception ex)
            {
                FileLogger.LogException(ex, "App.ShowGlobalSearch");
            }
        });
    }

    /// <summary>
    /// Show the tools dock window.
    /// </summary>
    public void ShowToolDock()
    {
        Dispatcher.Invoke(async () =>
        {
            if (_toolDockWindow == null)
            {
                _toolDockWindow = new WinWork.UI.Views.ToolDockWindow();
            }

            _toolDockWindow.Show();
            _toolDockWindow.Activate();
            await _toolDockWindow.RefreshDataAsync();
        });
    }

    /// <summary>
    /// Hide the tools dock window.
    /// </summary>
    public void HideToolDock()
    {
        Dispatcher.Invoke(() =>
        {
            _toolDockWindow?.Hide();
        });
    }

    #endregion
}

