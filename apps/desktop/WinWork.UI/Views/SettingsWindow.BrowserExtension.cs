using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using WinWork.Core.BrowserBridge;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;

namespace WinWork.UI.Views
{
    /// <summary>Settings → Advanced → Browser Extension (Browser Bridge local API + pairing).</summary>
    public partial class SettingsWindow
    {
        private const string BrowserExtensionTag = "BrowserExtension";

        /// <summary>Folder shipped beside the exe (see WinWork.UI.csproj).</summary>
        private static string BundledExtensionFolder =>
            Path.Combine(AppContext.BaseDirectory, "BrowserExtension");

        /// <summary>
        /// User-visible copy Chrome loads via "Load unpacked". Documents (not AppData) because
        /// MSIX virtualises AppData writes, which would hide the folder from Chrome.
        /// </summary>
        private static string InstalledExtensionFolder =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "WorkOps", "BrowserExtension");

        private async Task LoadBrowserExtensionSettingsAsync()
        {
            AddSectionHeader("Browser Extension");
            AddDescription("Save the page you're on to WorkOps and search your links from Chrome or Edge. "
                + "The extension talks to WorkOps through a small local API that only accepts connections from this PC.");

            var settings = (Application.Current.MainWindow as MainWindow)?.ViewModel?.SettingsService
                           ?? TryGetService<ISettingsService>();
            var bridge = TryGetService<IBrowserBridgeService>();
            if (settings == null || bridge == null)
            {
                AddDescription("Browser Bridge is unavailable (settings or service not registered).");
                return;
            }

            var enabled = await BrowserBridgeSettings.IsEnabledAsync(settings);
            var port = BrowserBridgeSettings.ParsePort(await settings.GetSettingAsync(BrowserBridgeSettings.PortKey));
            var key = await BrowserBridgeSettings.EnsureApiKeyAsync(settings);

            var status = bridge.IsRunning
                ? $"🟢 Running on http://127.0.0.1:{bridge.Port}"
                : enabled ? $"🔴 Not running — {bridge.LastError ?? "failed to start"}" : "⚪ Disabled";
            SettingsContentPanel.Children.Add(new TextBlock
            {
                Text = status,
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap,
                Foreground = GetForegroundBrush(),
                Margin = new Thickness(0, 0, 0, 12)
            });

            AddCheckBox("Enable Browser Bridge", enabled, async isChecked =>
            {
                await settings.SetSettingAsync(BrowserBridgeSettings.EnabledKey, isChecked.ToString().ToLowerInvariant());
                await BrowserBridgeSettings.ApplyAsync(settings, bridge);
                LoadSettingsContent(BrowserExtensionTag);
            });

            AddNumericSetting("Port:", port);

            // ── Pairing key ──────────────────────────────────────────────
            SettingsContentPanel.Children.Add(new TextBlock
            {
                Text = "Pairing key (paste into the extension's options):",
                Foreground = GetForegroundBrush(),
                FontSize = 14,
                Margin = new Thickness(0, 0, 0, 4)
            });
            var keyRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 16) };
            var keyBox = new TextBox
            {
                Text = key,
                IsReadOnly = true,
                Width = 320,
                Padding = new Thickness(6, 4, 6, 4),
                FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                Background = GetBackgroundBrush(),
                Foreground = GetForegroundBrush(),
                BorderBrush = GetControlBorderBrush()
            };
            var copyButton = new Button { Content = "📋 Copy", Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(12, 4, 12, 4) };
            copyButton.Click += (_, _) =>
            {
                try { Clipboard.SetText(keyBox.Text); copyButton.Content = "✓ Copied"; }
                catch { copyButton.Content = "Copy failed"; }
            };
            keyRow.Children.Add(keyBox);
            keyRow.Children.Add(copyButton);
            SettingsContentPanel.Children.Add(keyRow);

            AddButton("💾 Save & Restart Bridge", async () =>
            {
                var portText = GetTextBoxValue("Port:");
                var newPort = BrowserBridgeSettings.ParsePort(portText);
                if (newPort.ToString() != portText?.Trim())
                    MessageBox.Show($"Port must be between 1024 and 65535. Using {newPort}.", "Browser Extension",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                await settings.SetSettingAsync(BrowserBridgeSettings.PortKey, newPort.ToString());
                await BrowserBridgeSettings.ApplyAsync(settings, bridge);
                LoadSettingsContent(BrowserExtensionTag);
            });

            AddButton("🔑 Generate New Pairing Key", async () =>
            {
                var answer = MessageBox.Show(
                    "The extension will stop working until you paste the new key into its options. Continue?",
                    "New pairing key", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (answer != MessageBoxResult.Yes) return;
                await BrowserBridgeSettings.RegenerateApiKeyAsync(settings);
                await BrowserBridgeSettings.ApplyAsync(settings, bridge);
                LoadSettingsContent(BrowserExtensionTag);
            });

            AddSeparator();

            // ── Install steps ────────────────────────────────────────────
            AddSectionHeader("Install in Chrome / Edge");
            AddDescription("1. Click \"Open Extension Folder\" below (WorkOps copies the extension to Documents\\WorkOps\\BrowserExtension).\n"
                + "2. In Chrome open chrome://extensions (Edge: edge://extensions) and turn on Developer mode.\n"
                + "3. Click \"Load unpacked\" and choose that folder.\n"
                + "4. Open the extension's options, paste the pairing key, and click Test connection.\n"
                + "Shortcuts: Alt+Shift+W saves the current page, Alt+Shift+F opens search.\n"
                + "After a WorkOps update, click Open Extension Folder again, then the reload icon on the extension card.");

            AddButton("📂 Open Extension Folder", () =>
            {
                try
                {
                    var target = CopyBundledExtension();
                    Process.Start(new ProcessStartInfo("explorer.exe", $"\"{target}\"") { UseShellExecute = true });
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Could not prepare the extension folder: {ex.Message}", "Browser Extension",
                        MessageBoxButton.OK, MessageBoxImage.Error);
                }
            });
        }

        /// <summary>Copies the bundled extension to the user-visible folder, overwriting old files.</summary>
        private static string CopyBundledExtension()
        {
            var source = BundledExtensionFolder;
            if (!Directory.Exists(source))
                throw new DirectoryNotFoundException($"The extension files were not found next to WorkOps ({source}).");

            var target = InstalledExtensionFolder;
            foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(source, file);
                var destination = Path.Combine(target, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.Copy(file, destination, overwrite: true);
            }
            return target;
        }
    }
}
