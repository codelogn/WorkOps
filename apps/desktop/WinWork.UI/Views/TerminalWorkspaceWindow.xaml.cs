using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Extensions.DependencyInjection;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;
using WinWork.Data.Repositories;
using WinWork.Models;
using WinWork.UI.Controls;

namespace WinWork.UI.Views;

public partial class TerminalWorkspaceWindow : Window
{
    private readonly TerminalsConfig _config;
    private readonly string _workspaceName;
    private readonly string? _startupDirectoryOverride;
    private readonly List<ConPtySessionService> _sessions = new();
    private readonly ISecretStorage? _secrets;
    private readonly ITerminalDependencyService? _deps;

    public TerminalWorkspaceWindow(TerminalsConfig config, string workspaceName, string? startupDirectoryOverride = null)
    {
        _config = config;
        _workspaceName = workspaceName;
        _startupDirectoryOverride = startupDirectoryOverride;
        _secrets = TryGetService<ISecretStorage>();
        _deps = TryGetService<ITerminalDependencyService>();

        InitializeComponent();
        Title = $"WinWork Terminal: {workspaceName}";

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
                SetDot(header, connected: false);
                ShowReconnect(content, visible: true);
            };
            terminal.AttachSession(session, credentialSecret);
        }
        catch (Exception ex)
        {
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
            var exe = local.Shell switch
            {
                LocalShell.Cmd => "cmd.exe",
                LocalShell.Pwsh => "pwsh.exe",
                LocalShell.Wsl => "wsl.exe",
                _ => "powershell.exe"
            };
            var workDir = _startupDirectoryOverride ?? local.StartupDirectory;
            var cmdLine = string.IsNullOrWhiteSpace(local.StartupCommand)
                ? $"\"{exe}\""
                : $"\"{exe}\" -NoExit -Command \"{local.StartupCommand.Replace("\"", "\\\"")}\"";

            var session = new ConPtySessionService();
            session.Start(cmdLine, workDir);
            return (session, null);
        }
    }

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

    private void OnClosed(object? sender, EventArgs e)
    {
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
