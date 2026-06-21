using System.Windows;
using System.Windows.Controls;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;
using WinWork.Models;
using WinWork.UI.Utils;

namespace WinWork.UI.Views;

public partial class ServerEditorWindow : Window
{
    private readonly int _linkId;
    private readonly ISecretStorage? _secrets;
    private readonly ServerConfig _config;

    public ServerConfig? ResultConfig { get; private set; }

    public ServerEditorWindow(ServerConfig config, int linkId)
    {
        InitializeComponent();
        _linkId = linkId;
        _secrets = TryGetSecretStorage();
        _config = config;

        try
        {
            WindowStylingHelper.ApplyModernChrome(this);
            WindowStylingHelper.ApplyConsistentStyling(this, TryGetSettingsService());
        }
        catch { }

        LoadConfig();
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

    private void TitleBar_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.ChangedButton == System.Windows.Input.MouseButton.Left) DragMove();
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
    private void Cancel_Click(object sender, RoutedEventArgs e) => Close();

    private void LoadConfig()
    {
        OsCombo.SelectedIndex = (int)_config.OS;
        HostBox.Text = _config.Host;
        PortBox.Text = _config.Port.ToString();
        UsernameBox.Text = _config.Username;
        AuthTypeCombo.SelectedIndex = (int)_config.AuthType;
        KeyPathBox.Text = _config.KeyPath ?? string.Empty;

        UpdateOsUI();
        UpdateAuthUI();
        RefreshCredentialStatus();
    }

    private void OsCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (HostBox == null) return; // fires once during InitializeComponent before fields exist

        // Switch the port between SSH/RDP defaults only if it still holds the other default
        var switchingToWindows = OsCombo.SelectedIndex == (int)ServerOS.Windows;
        if (switchingToWindows && PortBox.Text.Trim() == "22")
            PortBox.Text = "3389";
        else if (!switchingToWindows && PortBox.Text.Trim() == "3389")
            PortBox.Text = "22";

        UpdateOsUI();
    }

    private void UpdateOsUI()
    {
        if (LinuxPanel == null || WindowsPanel == null) return;
        var isWindows = OsCombo.SelectedIndex == (int)ServerOS.Windows;
        LinuxPanel.Visibility = isWindows ? Visibility.Collapsed : Visibility.Visible;
        WindowsPanel.Visibility = isWindows ? Visibility.Visible : Visibility.Collapsed;
    }

    private void AuthTypeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateAuthUI();

    private void UpdateAuthUI()
    {
        if (KeyFilePanel == null || LinuxPasswordPanel == null) return;
        var isKeyAuth = AuthTypeCombo.SelectedIndex == (int)SshAuthType.OpenSSHKey;
        KeyFilePanel.Visibility = isKeyAuth ? Visibility.Visible : Visibility.Collapsed;
        LinuxPasswordPanel.Visibility = isKeyAuth ? Visibility.Collapsed : Visibility.Visible;
    }

    private void RefreshCredentialStatus()
    {
        var status = _config.CredentialKey != null ? "● Stored" : "Not set";
        PassphraseStatusText.Text = status;
        LinuxPasswordStatusText.Text = status;
        WindowsPasswordStatusText.Text = status;
    }

    private void BrowseKeyFile_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Select SSH key file",
            Filter = "All Files (*.*)|*.*",
            InitialDirectory = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ssh")
        };
        if (dialog.ShowDialog() == true)
            KeyPathBox.Text = dialog.FileName;
    }

    private void SetPassphrase_Click(object sender, RoutedEventArgs e) => ShowCredentialDialog(isPassphrase: true);
    private void SetLinuxPassword_Click(object sender, RoutedEventArgs e) => ShowCredentialDialog(isPassphrase: false);
    private void SetWindowsPassword_Click(object sender, RoutedEventArgs e) => ShowCredentialDialog(isPassphrase: false);

    private void ShowCredentialDialog(bool isPassphrase)
    {
        if (_secrets == null)
        {
            MessageBox.Show("Credential storage not available.", "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var credKey = $"WinWork:server:{_linkId}:{(isPassphrase ? "passphrase" : "password")}";
        var dlg = new CredentialInputDialog(isPassphrase ? "Enter Passphrase" : "Enter Password",
            UsernameBox.Text) { Owner = this };
        if (dlg.ShowDialog() == true && !string.IsNullOrEmpty(dlg.Secret))
        {
            _secrets.StoreAsync(credKey, dlg.Secret).GetAwaiter().GetResult();
            _config.CredentialKey = credKey;
            RefreshCredentialStatus();
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        _config.OS = (ServerOS)OsCombo.SelectedIndex;
        _config.Host = HostBox.Text.Trim();
        _config.Port = int.TryParse(PortBox.Text, out var p) ? p : (_config.OS == ServerOS.Windows ? 3389 : 22);
        _config.Username = UsernameBox.Text.Trim();
        _config.AuthType = (SshAuthType)AuthTypeCombo.SelectedIndex;
        _config.KeyPath = string.IsNullOrWhiteSpace(KeyPathBox.Text) ? null : KeyPathBox.Text.Trim();

        ResultConfig = _config;
        DialogResult = true;
        Close();
    }
}
