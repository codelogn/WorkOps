using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Extensions.DependencyInjection;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;
using WinWork.Core.Utils;
using WinWork.Data.Repositories;
using WinWork.Models;
using WinWork.UI.Utils;

namespace WinWork.UI.Views;

public class ServerLinkOption
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public override string ToString() => Name;
}

public class ProfileViewModel : INotifyPropertyChanged
{
    private readonly ISecretStorage? _secrets;
    private readonly int _linkId;

    public event PropertyChangedEventHandler? PropertyChanged;

    private string _name = "New Profile";
    private string _modeString = "Local";
    private string _shellString = "powershell";
    private string? _startupDirectory;
    private string? _startupCommand;
    private string _sshHost = string.Empty;
    private string _sshPort = "22";
    private string _sshUsername = string.Empty;
    private string _authTypeString = "OpenSSH Key";
    private string? _sshKeyPath;
    private ServerLinkOption? _selectedServer;

    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string? CredentialKey { get; set; }
    public ObservableCollection<ServerLinkOption> AvailableServers { get; } = new();

    public string DisplayName => string.IsNullOrWhiteSpace(_name) ? "New Profile" : _name;

    public string Name
    {
        get => _name;
        set { _name = value; OnPropertyChanged(); OnPropertyChanged(nameof(DisplayName)); }
    }

    public string ModeString
    {
        get => _modeString;
        set
        {
            _modeString = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsLocalMode));
            OnPropertyChanged(nameof(IsSshMode));
            OnPropertyChanged(nameof(IsServerRefMode));
        }
    }

    public bool IsLocalMode => ModeString == "Local";
    public bool IsSshMode => ModeString == "SSH";
    public bool IsServerRefMode => ModeString == "Saved Server";

    public ServerLinkOption? SelectedServer
    {
        get => _selectedServer;
        set { _selectedServer = value; OnPropertyChanged(); }
    }

    public string ShellString
    {
        get => _shellString;
        set { _shellString = value; OnPropertyChanged(); }
    }

    public string? StartupDirectory
    {
        get => _startupDirectory;
        set { _startupDirectory = value; OnPropertyChanged(); }
    }

    public string? StartupCommand
    {
        get => _startupCommand;
        set { _startupCommand = value; OnPropertyChanged(); }
    }

    public string SshHost
    {
        get => _sshHost;
        set { _sshHost = value; OnPropertyChanged(); }
    }

    public string SshPort
    {
        get => _sshPort;
        set { _sshPort = value; OnPropertyChanged(); }
    }

    public string SshUsername
    {
        get => _sshUsername;
        set { _sshUsername = value; OnPropertyChanged(); }
    }

    public string AuthTypeString
    {
        get => _authTypeString;
        set { _authTypeString = value; OnPropertyChanged(); OnPropertyChanged(nameof(IsKeyAuth)); OnPropertyChanged(nameof(IsPasswordAuth)); }
    }

    public bool IsKeyAuth => AuthTypeString == "OpenSSH Key";
    public bool IsPasswordAuth => AuthTypeString == "Password";

    public string? SshKeyPath
    {
        get => _sshKeyPath;
        set { _sshKeyPath = value; OnPropertyChanged(); }
    }

    public string PassphraseStatus => CredentialKey != null ? "● Stored" : "Not set";
    public string PasswordStatus => CredentialKey != null ? "● Stored" : "Not set";

    // ── Appearance ───────────────────────────────────────────────────────────

    private string _appearanceScheme = TerminalColorSchemes.DefaultSchemeName;
    private string _appearanceBackground = TerminalColorSchemes.Default.Background;
    private string _appearanceForeground = TerminalColorSchemes.Default.Foreground;
    private string _appearanceFontFamily = TerminalAppearanceResolver.DefaultFontFamily;
    private double _appearanceFontSize = TerminalAppearanceResolver.DefaultFontSize;
    private double _appearanceLineHeight = TerminalAppearanceResolver.DefaultLineHeight;
    private string _appearanceCursorStyleString = nameof(TerminalCursorStyle.Block);
    private bool _appearanceCursorBlink = true;
    private double _appearanceOpacity = TerminalAppearanceResolver.DefaultOpacity;

    public ObservableCollection<string> SchemeOptions { get; } =
        new(TerminalColorSchemes.All.Select(s => s.Name));

    public ObservableCollection<string> FontFamilyOptions { get; } = new()
    {
        "Cascadia Mono", "Consolas", "Cascadia Code", "Courier New", "Lucida Console", "JetBrains Mono", "Fira Code"
    };

    public ObservableCollection<double> FontSizeOptions { get; } = new() { 10, 11, 12, 13, 14, 16, 18, 20, 24 };
    public ObservableCollection<double> LineHeightOptions { get; } = new() { 1.0, 1.1, 1.2, 1.4 };
    public ObservableCollection<string> CursorStyleOptions { get; } = new() { "Block", "Underline", "Bar" };

    public string AppearanceScheme
    {
        get => _appearanceScheme;
        set
        {
            _appearanceScheme = value;
            OnPropertyChanged();
            // Switching schemes resets colors to that scheme's own; a further custom pick below
            // can still override them individually afterward.
            if (TerminalColorSchemes.TryGet(value) is { } scheme)
            {
                AppearanceBackground = scheme.Background;
                AppearanceForeground = scheme.Foreground;
            }
        }
    }

    public string AppearanceBackground
    {
        get => _appearanceBackground;
        set { _appearanceBackground = value; OnPropertyChanged(); OnPropertyChanged(nameof(BackgroundSwatchBrush)); }
    }

    public string AppearanceForeground
    {
        get => _appearanceForeground;
        set { _appearanceForeground = value; OnPropertyChanged(); OnPropertyChanged(nameof(ForegroundSwatchBrush)); }
    }

    public string AppearanceFontFamily
    {
        get => _appearanceFontFamily;
        set { _appearanceFontFamily = value; OnPropertyChanged(); }
    }

    public double AppearanceFontSize
    {
        get => _appearanceFontSize;
        set { _appearanceFontSize = value; OnPropertyChanged(); }
    }

    public double AppearanceLineHeight
    {
        get => _appearanceLineHeight;
        set { _appearanceLineHeight = value; OnPropertyChanged(); }
    }

    public string AppearanceCursorStyleString
    {
        get => _appearanceCursorStyleString;
        set { _appearanceCursorStyleString = value; OnPropertyChanged(); }
    }

    public bool AppearanceCursorBlink
    {
        get => _appearanceCursorBlink;
        set { _appearanceCursorBlink = value; OnPropertyChanged(); }
    }

    public double AppearanceOpacity
    {
        get => _appearanceOpacity;
        set { _appearanceOpacity = value; OnPropertyChanged(); OnPropertyChanged(nameof(OpacityPercentLabel)); }
    }

    public string OpacityPercentLabel => $"{AppearanceOpacity * 100:0}%";

    public Brush BackgroundSwatchBrush => SwatchBrush(AppearanceBackground);
    public Brush ForegroundSwatchBrush => SwatchBrush(AppearanceForeground);

    private static Brush SwatchBrush(string hex)
    {
        try { return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); }
        catch { return Brushes.Gray; }
    }

    public ProfileViewModel(ISecretStorage? secrets, int linkId, IEnumerable<ServerLinkOption>? availableServers = null)
    {
        _secrets = secrets;
        _linkId = linkId;
        if (availableServers != null)
            foreach (var s in availableServers)
                AvailableServers.Add(s);
    }

    public void RefreshCredentialStatus()
    {
        OnPropertyChanged(nameof(PassphraseStatus));
        OnPropertyChanged(nameof(PasswordStatus));
    }

    public TerminalProfile ToModel(int order) => new()
    {
        Id = Id,
        Name = Name,
        Mode = IsLocalMode ? TerminalProfileMode.Local : IsSshMode ? TerminalProfileMode.SSH : TerminalProfileMode.ServerRef,
        Order = order,
        CredentialKey = CredentialKey,
        StartupCommand = StartupCommand,
        ServerLinkId = IsServerRefMode ? SelectedServer?.Id : null,
        Local = IsLocalMode ? new LocalProfileConfig
        {
            Shell = ShellString switch
            {
                "cmd" => LocalShell.Cmd,
                "pwsh" => LocalShell.Pwsh,
                "wsl" => LocalShell.Wsl,
                _ => LocalShell.PowerShell
            },
            StartupDirectory = StartupDirectory,
            StartupCommand = StartupCommand
        } : null,
        Ssh = IsSshMode ? new SshProfileConfig
        {
            Host = SshHost,
            Port = int.TryParse(SshPort, out var p) ? p : 22,
            Username = SshUsername,
            AuthType = IsKeyAuth ? SshAuthType.OpenSSHKey : SshAuthType.Password,
            KeyPath = SshKeyPath,
            CredentialKey = CredentialKey
        } : null,
        Appearance = new TerminalAppearanceConfig
        {
            Scheme = AppearanceScheme,
            Background = AppearanceBackground,
            Foreground = AppearanceForeground,
            FontFamily = AppearanceFontFamily,
            FontSize = AppearanceFontSize,
            LineHeight = AppearanceLineHeight,
            Opacity = AppearanceOpacity,
            CursorStyle = AppearanceCursorStyleString switch
            {
                "Underline" => TerminalCursorStyle.Underline,
                "Bar" => TerminalCursorStyle.Bar,
                _ => TerminalCursorStyle.Block,
            },
            CursorBlink = AppearanceCursorBlink,
        }
    };

    public static ProfileViewModel FromModel(
        TerminalProfile m, ISecretStorage? secrets, int linkId,
        IEnumerable<ServerLinkOption>? availableServers = null, TerminalAppearanceConfig? workspaceDefault = null)
    {
        var vm = new ProfileViewModel(secrets, linkId, availableServers)
        {
            Id = m.Id,
            Name = m.Name,
            ModeString = m.Mode switch
            {
                TerminalProfileMode.SSH => "SSH",
                TerminalProfileMode.ServerRef => "Saved Server",
                _ => "Local"
            },
            CredentialKey = m.CredentialKey ?? m.Ssh?.CredentialKey,
            StartupCommand = m.StartupCommand
        };
        if (m.Local != null)
        {
            vm.ShellString = m.Local.Shell switch
            {
                LocalShell.Cmd => "cmd",
                LocalShell.Pwsh => "pwsh",
                LocalShell.Wsl => "wsl",
                _ => "powershell"
            };
            vm.StartupDirectory = m.Local.StartupDirectory;
            vm.StartupCommand = m.Local.StartupCommand ?? m.StartupCommand;
        }
        if (m.Ssh != null)
        {
            vm.SshHost = m.Ssh.Host;
            vm.SshPort = m.Ssh.Port.ToString();
            vm.SshUsername = m.Ssh.Username;
            vm.AuthTypeString = m.Ssh.AuthType == SshAuthType.Password ? "Password" : "OpenSSH Key";
            vm.SshKeyPath = m.Ssh.KeyPath;
        }
        if (m.Mode == TerminalProfileMode.ServerRef && m.ServerLinkId.HasValue)
        {
            vm.SelectedServer = vm.AvailableServers.FirstOrDefault(s => s.Id == m.ServerLinkId.Value);
        }

        var resolved = TerminalAppearanceResolver.Resolve(m.Appearance, workspaceDefault);
        vm.AppearanceScheme = TerminalColorSchemes.TryGet(m.Appearance?.Scheme)?.Name
                            ?? TerminalColorSchemes.TryGet(workspaceDefault?.Scheme)?.Name
                            ?? TerminalColorSchemes.DefaultSchemeName;
        vm.AppearanceBackground = resolved.Background;
        vm.AppearanceForeground = resolved.Foreground;
        vm.AppearanceFontFamily = resolved.FontFamily;
        vm.AppearanceFontSize = resolved.FontSize;
        vm.AppearanceLineHeight = resolved.LineHeight;
        vm.AppearanceCursorStyleString = resolved.CursorStyle.ToString();
        vm.AppearanceCursorBlink = resolved.CursorBlink;
        vm.AppearanceOpacity = resolved.Opacity;

        return vm;
    }

    protected void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public class EditorViewModel : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    public ObservableCollection<ProfileViewModel> Profiles { get; } = new();
    private int _maxAutoOpenTabs = 10;
    public int MaxAutoOpenTabs
    {
        get => _maxAutoOpenTabs;
        set { _maxAutoOpenTabs = value; OnPropertyChanged(); }
    }
    protected void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public partial class TerminalsEditorWindow : Window
{
    private readonly ISecretStorage? _secrets;
    private readonly int _linkId;
    private readonly List<ServerLinkOption> _availableServers;
    private readonly TerminalAppearanceConfig? _defaultAppearance;
    private readonly EditorViewModel _vm = new();
    public TerminalsConfig? ResultConfig { get; private set; }

    public TerminalsEditorWindow(TerminalsConfig config, int linkId)
    {
        _linkId = linkId;
        _secrets = TryGetSecretStorage();
        _availableServers = LoadAvailableLinuxServers();
        InitializeComponent();

        try
        {
            WindowStylingHelper.ApplyModernChrome(this);
            WindowStylingHelper.ApplyConsistentStyling(this, TryGetSettingsService());
        }
        catch { }

        _defaultAppearance = config.DefaultAppearance;
        _vm.MaxAutoOpenTabs = config.MaxAutoOpenTabs;
        foreach (var p in config.Profiles.OrderBy(x => x.Order))
            _vm.Profiles.Add(ProfileViewModel.FromModel(p, _secrets, linkId, _availableServers, _defaultAppearance));

        DataContext = _vm;
        ProfilesPanel.ItemsSource = _vm.Profiles;
        MaxTabsBox.DataContext = _vm;
        TitleText.Text = "🖥️ Configure Terminal Workspace";
    }

    private static ISettingsService? TryGetSettingsService()
    {
        try
        {
            if (Application.Current is App app)
                return app.Services?.GetService(typeof(ISettingsService)) as ISettingsService;
        }
        catch { }
        return null;
    }

    private static ISecretStorage? TryGetSecretStorage()
    {
        try
        {
            if (Application.Current is App app)
                return app.Services?.GetService(typeof(ISecretStorage)) as ISecretStorage;
        }
        catch { }
        return null;
    }

    /// <summary>
    /// Loads vault Server items with OS=Linux so they can be picked as a "Saved Server" tab.
    /// Windows servers can't be a terminal tab (they open RDP instead), so they're excluded.
    /// </summary>
    private static List<ServerLinkOption> LoadAvailableLinuxServers()
    {
        var result = new List<ServerLinkOption>();
        try
        {
            if (Application.Current is not App app || app.Services == null) return result;
            using var scope = app.Services.CreateScope();
            var repo = scope.ServiceProvider.GetRequiredService<ILinkRepository>();
            var allLinks = repo.GetAllAsync().GetAwaiter().GetResult();
            foreach (var link in allLinks)
            {
                if (link.Type != LinkType.Server) continue;
                var serverConfig = ServerConfig.FromJson(link.ServerConfigJson);
                if (serverConfig == null || serverConfig.OS != ServerOS.Linux) continue;
                result.Add(new ServerLinkOption { Id = link.Id, Name = link.Name });
            }
            result.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        }
        catch { }
        return result;
    }

    private void TitleBar_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        else if (e.ButtonState == System.Windows.Input.MouseButtonState.Pressed)
            DragMove();
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
        => DialogResult = false;

    private void Cancel_Click(object sender, RoutedEventArgs e)
        => DialogResult = false;

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        ResultConfig = BuildConfig();
        DialogResult = true;
    }

    private TerminalsConfig BuildConfig()
    {
        var config = new TerminalsConfig
        {
            Version = 1,
            MaxAutoOpenTabs = _vm.MaxAutoOpenTabs,
            DefaultAppearance = _defaultAppearance
        };
        for (int i = 0; i < _vm.Profiles.Count; i++)
            config.Profiles.Add(_vm.Profiles[i].ToModel(i));
        return config;
    }

    private void AddProfile_Click(object sender, RoutedEventArgs e)
    {
        _vm.Profiles.Add(new ProfileViewModel(_secrets, _linkId, _availableServers));
    }

    private void RemoveProfile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is ProfileViewModel pvm)
        {
            if (_secrets != null && pvm.CredentialKey != null)
            {
                _ = _secrets.DeleteAsync($"WinWork:terminal:{_linkId}:{pvm.Id}:password");
                _ = _secrets.DeleteAsync($"WinWork:terminal:{_linkId}:{pvm.Id}:passphrase");
            }
            _vm.Profiles.Remove(pvm);
        }
    }

    private void MoveUp_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is ProfileViewModel pvm)
        {
            var idx = _vm.Profiles.IndexOf(pvm);
            if (idx > 0) _vm.Profiles.Move(idx, idx - 1);
        }
    }

    private void MoveDown_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is ProfileViewModel pvm)
        {
            var idx = _vm.Profiles.IndexOf(pvm);
            if (idx < _vm.Profiles.Count - 1) _vm.Profiles.Move(idx, idx + 1);
        }
    }

    private void BackgroundSwatch_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement el || el.Tag is not ProfileViewModel pvm) return;
        if (TryPickColor(pvm.AppearanceBackground, out var hex))
            pvm.AppearanceBackground = hex;
    }

    private void ForegroundSwatch_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement el || el.Tag is not ProfileViewModel pvm) return;
        if (TryPickColor(pvm.AppearanceForeground, out var hex))
            pvm.AppearanceForeground = hex;
    }

    private static bool TryPickColor(string currentHex, out string hex)
    {
        var dlg = new System.Windows.Forms.ColorDialog { FullOpen = true };
        try
        {
            var c = (Color)ColorConverter.ConvertFromString(currentHex);
            dlg.Color = System.Drawing.Color.FromArgb(c.R, c.G, c.B);
        }
        catch { }

        if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            hex = $"#{dlg.Color.R:X2}{dlg.Color.G:X2}{dlg.Color.B:X2}";
            return true;
        }

        hex = currentHex;
        return false;
    }

    private void BrowseDirectory_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is ProfileViewModel pvm)
        {
            using var dialog = new Microsoft.WindowsAPICodePack.Dialogs.CommonOpenFileDialog
            {
                Title = "Select startup directory",
                IsFolderPicker = true,
                InitialDirectory = pvm.StartupDirectory
            };
            if (dialog.ShowDialog() == Microsoft.WindowsAPICodePack.Dialogs.CommonFileDialogResult.Ok)
                pvm.StartupDirectory = dialog.FileName;
        }
    }

    private void BrowseKeyFile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is ProfileViewModel pvm)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Select SSH key file",
                Filter = "All Files (*.*)|*.*",
                InitialDirectory = System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ssh")
            };
            if (dialog.ShowDialog() == true)
                pvm.SshKeyPath = dialog.FileName;
        }
    }

    private void SetPassphrase_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is ProfileViewModel pvm)
            ShowCredentialDialog(pvm, isPassphrase: true);
    }

    private void SetPassword_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is ProfileViewModel pvm)
            ShowCredentialDialog(pvm, isPassphrase: false);
    }

    private void ShowCredentialDialog(ProfileViewModel pvm, bool isPassphrase)
    {
        if (_secrets == null)
        {
            MessageBox.Show("Credential storage not available.", "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var credKey = $"WinWork:terminal:{_linkId}:{pvm.Id}:{(isPassphrase ? "passphrase" : "password")}";
        var dlg = new CredentialInputDialog(isPassphrase ? "Enter Passphrase" : "Enter Password",
            pvm.SshUsername) { Owner = this };
        if (dlg.ShowDialog() == true && !string.IsNullOrEmpty(dlg.Secret))
        {
            _secrets.StoreAsync(credKey, dlg.Secret).GetAwaiter().GetResult();
            pvm.CredentialKey = credKey;
            pvm.RefreshCredentialStatus();
        }
    }
}
