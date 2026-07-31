using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Extensions.DependencyInjection;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;
using WinWork.Core.Utils;
using WinWork.Data.Repositories;
using WinWork.Models;
using WinWork.UI.Controls;
using WinWork.UI.Utils;
using WinWork.UI.ViewModels;

namespace WinWork.UI.Views;

public partial class TerminalWorkspaceWindow : Window
{
    private readonly TerminalsConfig _config;
    private readonly string _workspaceName;
    private readonly string? _startupDirectoryOverride;
    // Reserved for persisting tab renames/reordering back to the source link.
    private readonly Action<TerminalsConfig>? _persistProfiles;
    private readonly List<ConPtySessionService> _sessions = new();
    private readonly ISecretStorage? _secrets;
    private readonly ITerminalDependencyService? _deps;
    private readonly TerminalFindViewModel _find;

    public TerminalWorkspaceWindow(
        TerminalsConfig config,
        string workspaceName,
        string? startupDirectoryOverride = null,
        Action<TerminalsConfig>? persistProfiles = null)
    {
        _config = config;
        _workspaceName = workspaceName;
        _startupDirectoryOverride = startupDirectoryOverride;
        _persistProfiles = persistProfiles;
        _secrets = TryGetService<ISecretStorage>();
        _deps = TryGetService<ITerminalDependencyService>();

        InitializeComponent();
        Title = $"WinWork Terminal: {workspaceName}";

        _find = new TerminalFindViewModel(GetSearchTargets);
        _find.FocusRequested += OnFindFocusRequested;
        FindBar.DataContext = _find;

        Loaded += OnLoaded;
        Closed += OnClosed;
    }

    private static T? TryGetService<T>() where T : class
    {
        try
        {
            if (Application.Current is App app)
                return app.Services?.GetService(typeof(T)) as T;
        }
        catch { }
        return null;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        var profiles = _config.Profiles.OrderBy(p => p.Order).ToList();
        var toOpen = profiles.Take(_config.MaxAutoOpenTabs).ToList();
        foreach (var profile in toOpen)
            AddTab(profile);
    }

    private void AddTab(TerminalProfile profile)
    {
        var header = CreateTabHeader(profile);
        var content = CreateTabContent(profile, header);

        var tab = new TabItem
        {
            Header = header,
            Content = content,
            Background = new SolidColorBrush(Color.FromRgb(0x2A, 0x2A, 0x3E)),
            Foreground = Brushes.White
        };

        TabStrip.Items.Add(tab);
        _ = StartSessionAsync(profile, content, header);
    }

    private StackPanel CreateTabHeader(TerminalProfile profile)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        var dot = new TextBlock { Text = "○", Foreground = Brushes.Gray, Margin = new Thickness(0, 0, 6, 0), Tag = "dot" };
        var label = new TextBlock { Text = profile.Name, Foreground = Brushes.White };
        panel.Children.Add(dot);
        panel.Children.Add(label);
        return panel;
    }

    private Grid CreateTabContent(TerminalProfile profile, StackPanel header)
    {
        var grid = new Grid { Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x1E, 0x2E)) };

        var terminal = new TerminalControl();
        terminal.ViewChanged += (_, _) => _find.Invalidate();

        var errorText = new TextBlock
        {
            Foreground = Brushes.IndianRed,
            FontSize = 13,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(16),
            VerticalAlignment = VerticalAlignment.Top,
            Visibility = Visibility.Collapsed
        };

        var reconnectBtn = new Button
        {
            Content = "⟳ Reconnect",
            Visibility = Visibility.Collapsed,
            Background = new SolidColorBrush(Color.FromRgb(0x2D, 0x7D, 0xD2)),
            Foreground = Brushes.White,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(16, 8, 16, 8),
            FontSize = 13,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = System.Windows.Input.Cursors.Hand
        };
        reconnectBtn.Click += (s, e2) => { _ = ReconnectAsync(profile, grid, header); };

        grid.Children.Add(terminal);
        grid.Children.Add(errorText);
        grid.Children.Add(reconnectBtn);

        return grid;
    }

    private async Task StartSessionAsync(TerminalProfile profile, Grid content, StackPanel header)
    {
        var terminal = content.Children.OfType<TerminalControl>().First();
        try
        {
            var (session, credentialSecret) = await CreateSessionAsync(profile);
            _sessions.Add(session);

            ShowError(content, null);
            ShowReconnect(content, visible: false);
            SetDot(header, connected: true);

            terminal.Disconnected += (_, _) =>
            {
                FileLogger.Log($"Terminal profile '{profile.Name}' disconnected from workspace '{_workspaceName}'.");
                SetDot(header, connected: false);
                ShowReconnect(content, visible: true);
            };
            terminal.AttachSession(session, credentialSecret);
        }
        catch (Exception ex)
        {
            FileLogger.LogException(ex, $"Terminal workspace start failed for profile '{profile.Name}' in workspace '{_workspaceName}'");
            ShowError(content, $"Error starting session: {ex.Message}");
            SetDot(header, connected: false);
            ShowReconnect(content, visible: true);
        }
    }

    private async Task ReconnectAsync(TerminalProfile profile, Grid content, StackPanel header)
    {
        ShowReconnect(content, visible: false);
        ShowError(content, null);
        await StartSessionAsync(profile, content, header);
    }

    private async Task<(ConPtySessionService Session, string? CredentialSecret)> CreateSessionAsync(TerminalProfile profile)
    {
        if (profile.Mode == TerminalProfileMode.ServerRef)
            profile = await ResolveServerRefAsync(profile);

        if (profile.Mode == TerminalProfileMode.SSH)
        {
            if (_deps == null)
                throw new InvalidOperationException("Terminal dependency service not available.");

            var launcher = new SshSessionLauncher(_deps);
            var session = await launcher.LaunchAsync(profile.Ssh!);

            string? secret = null;
            var credKey = profile.Ssh?.CredentialKey;
            if (credKey != null && _secrets != null)
                secret = await _secrets.RetrieveAsync(credKey);

            return (session, secret);
        }
        else
        {
            var local = profile.Local ?? new LocalProfileConfig();
            var effectiveLocal = new LocalProfileConfig
            {
                Shell = local.Shell,
                StartupDirectory = local.StartupDirectory,
                StartupCommand = local.StartupCommand ?? profile.StartupCommand
            };
            // Resolve to a concrete executable path, skipping the Microsoft Store
            // "App Execution Alias" stubs (…\WindowsApps\pwsh.exe) that fail with
            // 0xC0000142 when launched with a custom environment block. Falls back to
            // Windows PowerShell when PowerShell 7 isn't installed.
            var exe = ShellPathResolver.Resolve(
                effectiveLocal.Shell,
                Environment.GetEnvironmentVariable,
                System.IO.File.Exists);
            var workDir = _startupDirectoryOverride ?? effectiveLocal.StartupDirectory;
            var cmdLine = BuildLocalCommandLine(exe, effectiveLocal);
            var sanitizeDotnetEnvironment = ShouldSanitizeDotnetEnvironment(effectiveLocal.Shell);

            FileLogger.Log(
                $"Terminal workspace launching local profile '{profile.Name}' in workspace '{_workspaceName}'. Shell={effectiveLocal.Shell}, Exe={exe}, WorkingDirectory={workDir ?? "(null)"}, SanitizeDotnetEnvironment={sanitizeDotnetEnvironment}, CommandLine={cmdLine}");

            var session = new ConPtySessionService();
            session.Start(
                cmdLine,
                workDir,
                sanitizeDotnetEnvironment: sanitizeDotnetEnvironment,
                diagnosticLog: message => FileLogger.Log($"Terminal diagnostics: {message}"));
            FileLogger.Log($"Terminal workspace started local profile '{profile.Name}' with pid={session.ProcessId}.");
            return (session, null);
        }
    }

    private static string BuildLocalCommandLine(string exe, LocalProfileConfig local)
    {
        if (string.IsNullOrWhiteSpace(local.StartupCommand))
            return $"\"{exe}\"";

        return local.Shell switch
        {
            LocalShell.Cmd => $"\"{exe}\" /K {local.StartupCommand}",
            LocalShell.Wsl => $"\"{exe}\" -e bash -lic \"{local.StartupCommand.Replace("\"", "\\\"")}\"",
            _ => $"\"{exe}\" -NoExit -Command \"{local.StartupCommand.Replace("\"", "\\\"")}\""
        };
    }

    private static bool ShouldSanitizeDotnetEnvironment(LocalShell shell) =>
        shell == LocalShell.PowerShell || shell == LocalShell.Pwsh;

    private static async Task<TerminalProfile> ResolveServerRefAsync(TerminalProfile profile)
    {
        if (Application.Current is not App app || app.Services == null)
            throw new InvalidOperationException("Service provider not available.");

        using var scope = app.Services.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<ILinkRepository>();
        return await ServerProfileResolver.ResolveAsync(profile, repo);
    }

    private static void ShowError(Grid content, string? message)
    {
        if (content.Children.OfType<TextBlock>().FirstOrDefault() is not TextBlock tb) return;
        tb.Text = message ?? string.Empty;
        tb.Visibility = string.IsNullOrEmpty(message) ? Visibility.Collapsed : Visibility.Visible;
    }

    private static void SetDot(StackPanel header, bool connected)
    {
        if (header.Children.OfType<TextBlock>().FirstOrDefault(x => (string?)x.Tag == "dot") is TextBlock dot)
        {
            dot.Text = connected ? "●" : "○";
            dot.Foreground = connected ? Brushes.LimeGreen : Brushes.Gray;
        }
    }

    private static void ShowReconnect(Grid content, bool visible)
    {
        foreach (var btn in content.Children.OfType<Button>())
            btn.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
    }

    // ── Find bar (Ctrl+Shift+F) ──────────────────────────────────────────────

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.F &&
            (Keyboard.Modifiers & (System.Windows.Input.ModifierKeys.Control | System.Windows.Input.ModifierKeys.Shift)) == (System.Windows.Input.ModifierKeys.Control | System.Windows.Input.ModifierKeys.Shift))
        {
            _find.Open();
            e.Handled = true;
            return;
        }

        base.OnPreviewKeyDown(e);
    }

    private void FindTextBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            if ((Keyboard.Modifiers & System.Windows.Input.ModifierKeys.Shift) == System.Windows.Input.ModifierKeys.Shift)
                _find.FindPreviousCommand.Execute(null);
            else
                _find.FindNextCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            _find.Close();
            e.Handled = true;
        }
    }

    private void OnFindFocusRequested(object? sender, EventArgs e)
    {
        // The box has only just become visible, so defer focus until layout settles.
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, new Action(() =>
        {
            FindTextBox.Focus();
            FindTextBox.SelectAll();
        }));
    }

    private IReadOnlyList<TerminalSearchTarget> GetSearchTargets()
    {
        var targets = new List<TerminalSearchTarget>();
        foreach (var tab in TabStrip.Items.OfType<TabItem>())
        {
            if (tab.Content is not Grid grid) continue;
            if (grid.Children.OfType<TerminalControl>().FirstOrDefault() is not TerminalControl terminal) continue;

            string title = (tab.Header as StackPanel)?.Children.OfType<TextBlock>()
                .FirstOrDefault(t => (string?)t.Tag != "dot")?.Text ?? "Terminal";

            var captured = tab;
            targets.Add(new TerminalSearchTarget(title, terminal, () => TabStrip.SelectedItem = captured));
        }
        return targets;
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _find.Close();

        foreach (var tab in TabStrip.Items.OfType<TabItem>())
        {
            if (tab.Content is Grid grid)
                foreach (var terminal in grid.Children.OfType<TerminalControl>())
                    terminal.Detach();
        }

        foreach (var s in _sessions)
        {
            try { s.Dispose(); } catch { }
        }
        _sessions.Clear();
    }
}
