using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;
using WinWork.Models;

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
        var grid = new Grid { Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x1E, 0x2E)), Tag = profile };

        var textBox = new RichTextBox
        {
            Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x1E, 0x2E)),
            Foreground = Brushes.LightGray,
            FontFamily = new FontFamily("Consolas, Courier New"),
            FontSize = 13,
            IsReadOnly = true,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            Tag = "output",
            BorderThickness = new Thickness(0)
        };

        var inputBox = new TextBox
        {
            Background = new SolidColorBrush(Color.FromRgb(0x2A, 0x2A, 0x3E)),
            Foreground = Brushes.White,
            CaretBrush = Brushes.White,
            FontFamily = new FontFamily("Consolas, Courier New"),
            FontSize = 13,
            BorderThickness = new Thickness(0, 1, 0, 0),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x44, 0xFF, 0xFF, 0xFF)),
            Padding = new Thickness(8, 6, 8, 6),
            Tag = "input"
        };

        var reconnectBtn = new Button
        {
            Content = "⟳ Reconnect",
            Visibility = Visibility.Collapsed,
            Tag = profile,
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

        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        Grid.SetRow(textBox, 0);
        Grid.SetRow(inputBox, 1);

        grid.Children.Add(textBox);
        grid.Children.Add(inputBox);
        grid.Children.Add(reconnectBtn);
        Grid.SetRow(reconnectBtn, 0);

        inputBox.KeyDown += (s, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Enter)
            {
                var session = (ConPtySessionService?)grid.Tag;
                if (session?.InputStream != null)
                {
                    var text = inputBox.Text + "\r\n";
                    inputBox.Clear();
                    _ = Task.Run(async () =>
                    {
                        var bytes = Encoding.UTF8.GetBytes(text);
                        await session.InputStream.WriteAsync(bytes);
                        await session.InputStream.FlushAsync();
                    });
                }
                e.Handled = true;
            }
        };

        return grid;
    }

    private async Task StartSessionAsync(TerminalProfile profile, Grid content, StackPanel header)
    {
        try
        {
            var session = await CreateSessionAsync(profile);
            _sessions.Add(session);
            content.Tag = session;
            SetDot(header, connected: true);
            await ReadOutputLoopAsync(session, content, header);
        }
        catch (Exception ex)
        {
            AppendText(content, $"\r\n[Error starting session: {ex.Message}]\r\n", Brushes.IndianRed);
            SetDot(header, connected: false);
            ShowReconnect(content, visible: true);
        }
    }

    private async Task ReconnectAsync(TerminalProfile profile, Grid content, StackPanel header)
    {
        ShowReconnect(content, visible: false);
        ClearOutput(content);
        await StartSessionAsync(profile, content, header);
    }

    private async Task<ConPtySessionService> CreateSessionAsync(TerminalProfile profile)
    {
        if (profile.Mode == TerminalProfileMode.SSH)
        {
            if (_secrets == null || _deps == null)
                throw new InvalidOperationException("Secret storage or dependency service not available.");
            var launcher = new SshSessionLauncher(_secrets, _deps);
            return await launcher.LaunchAsync(profile.Ssh!, profile.Id, 0);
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
            return session;
        }
    }

    private async Task ReadOutputLoopAsync(ConPtySessionService session, Grid content, StackPanel header)
    {
        var buf = new byte[8192];
        try
        {
            while (session.IsRunning && session.OutputStream != null)
            {
                int n = await session.OutputStream.ReadAsync(buf);
                if (n <= 0) break;
                var text = Encoding.UTF8.GetString(buf, 0, n);
                Dispatcher.Invoke(() => AppendText(content, text, Brushes.LightGray));
            }
        }
        catch { }
        Dispatcher.Invoke(() => { SetDot(header, connected: false); ShowReconnect(content, visible: true); });
    }

    private static void AppendText(Grid content, string text, Brush brush)
    {
        if (content.Children.OfType<RichTextBox>().FirstOrDefault() is not RichTextBox rtb) return;
        var para = rtb.Document.Blocks.LastBlock as Paragraph ?? new Paragraph();
        if (rtb.Document.Blocks.LastBlock == null) rtb.Document.Blocks.Add(para);
        para.Inlines.Add(new Run(text) { Foreground = brush });
        rtb.ScrollToEnd();
    }

    private static void ClearOutput(Grid content)
    {
        if (content.Children.OfType<RichTextBox>().FirstOrDefault() is RichTextBox rtb)
            rtb.Document.Blocks.Clear();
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
        foreach (var s in _sessions)
        {
            try { s.Dispose(); } catch { }
        }
        _sessions.Clear();
    }
}
