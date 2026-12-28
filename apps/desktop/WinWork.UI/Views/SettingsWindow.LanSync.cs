using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using WinWork.Core.PeerSync;

namespace WinWork.UI.Views;

/// <summary>
/// Settings → LAN sync: test the connection, pair, sync. <see cref="LanSyncModel"/> decides what is possible;
/// this only draws it. The remote backend has its own page (Remote API).
/// </summary>
public partial class SettingsWindow
{
    private void LoadLanSyncSettings()
    {
        AddSectionHeader(LanSyncText.Title);
        AddDescription(LanSyncText.Intro);
        AddButton("❔ " + LanSyncText.Help, () => WinWork.UI.Help.HelpLauncher.Show("sync-lan"));
        var manager = TryGetService<PeerSyncManager>();
        var client = TryGetService<PeerSyncClient>();
        if (manager == null || client == null) { AddDescription("LAN sync is unavailable in this session. Restart WorkOps."); return; }

        var model = new LanSyncModel(manager, client);
        var drawing = false;
        Panel target = SettingsContentPanel;

        // ---- Small builders -------------------------------------------------------------------------
        T Put<T>(T element) where T : UIElement { target.Children.Add(element); return element; }
        TextBlock Line(string text = "", double size = 14, bool soft = false) => new()
        {
            Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8),
            Foreground = soft ? GetSecondaryForegroundBrush() : GetForegroundBrush()
        };
        TextBlock Live(TextBlock line) { AutomationProperties.SetLiveSetting(line, AutomationLiveSetting.Polite); return line; }
        Button Act(string label, Func<Task> action, bool primary = false)
        {
            var button = new Button
            {
                Content = label, Style = (Style)FindResource(primary ? "SuccessButtonStyle" : "ModernButtonStyle"), FontSize = 14,
                Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(0, 0, 8, 8)
            };
            button.IsEnabledChanged += (_, _) => button.Opacity = button.IsEnabled ? 1 : 0.45; // The button styles look the same when disabled.
            button.Click += async (_, _) =>
            {
                try { await action(); }
                catch (Exception ex) { PeerSyncLog.Error("ui", label, ex); MessageBox.Show(this, ex.Message, LanSyncText.Title, MessageBoxButton.OK, MessageBoxImage.Warning); }
            };
            return button;
        }
        WrapPanel Row(params UIElement[] items) { var row = new WrapPanel(); foreach (var item in items) row.Children.Add(item); return row; }
        TextBox Box(string label, double width)
        {
            var box = new TextBox
            {
                FontSize = 14, Padding = new Thickness(8), Width = width, Margin = new Thickness(0, 0, 8, 8),
                Background = GetControlBackgroundBrush(), Foreground = GetForegroundBrush(), CaretBrush = GetForegroundBrush(),
                BorderBrush = GetControlBorderBrush()
            };
            AutomationProperties.SetName(box, label);
            return box;
        }
        CheckBox Check(string label) => new() { Content = label, Foreground = GetForegroundBrush(), FontSize = 14, Margin = new Thickness(0, 4, 0, 6) };
        // Each step is a card, so the three parts read as one path from top to bottom.
        StackPanel Card(string title)
        {
            var inside = new StackPanel();
            inside.Children.Add(new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = GetForegroundBrush(), Margin = new Thickness(0, 0, 0, 10) });
            SettingsContentPanel.Children.Add(new Border
            {
                Child = inside, CornerRadius = new CornerRadius(8), Padding = new Thickness(16), Margin = new Thickness(0, 0, 0, 12),
                BorderThickness = new Thickness(1), BorderBrush = GetControlBorderBrush(), Background = GetControlBackgroundBrush()
            });
            return inside;
        }
        void Say(TextBlock line, string text, Brush? color = null)
        {
            line.Text = text; line.Foreground = color ?? GetSecondaryForegroundBrush();
            line.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        }
        Brush good = new SolidColorBrush(_isLightTheme ? Color.FromRgb(20, 120, 50) : Color.FromRgb(100, 220, 120));
        Brush bad = new SolidColorBrush(_isLightTheme ? Color.FromRgb(180, 30, 30) : Color.FromRgb(255, 130, 120));

        // ---- Status ---------------------------------------------------------------------------------
        var headline = Live(new TextBlock { FontSize = 16, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 12) });
        SettingsContentPanel.Children.Add(headline);

        // ---- 1. Test --------------------------------------------------------------------------------
        target = Card(LanSyncText.Step1);
        var share = Put(Check(LanSyncText.Share));
        Put(Line(LanSyncText.ShareHint, 13, soft: true));
        var own = Put(Line("", 13));
        var shareStatus = Put(Live(Line("", 13)));
        var find = Act(LanSyncText.Find, model.FindAsync);
        var cancelTest = Act("Cancel", () => { model.Cancel(); return Task.CompletedTask; });
        Put(Row(find, cancelTest));
        var found = Put(new ListBox
        {
            MaxHeight = 180, Background = GetControlBackgroundBrush(), Foreground = GetForegroundBrush(),
            BorderBrush = GetControlBorderBrush(), Margin = new Thickness(0, 0, 0, 10), Visibility = Visibility.Collapsed
        });
        AutomationProperties.SetName(found, "Devices found");
        Put(Line(LanSyncText.AddressLabel, 13, soft: true));
        var address = Box(LanSyncText.AddressLabel, 260);
        var test = Act(LanSyncText.Test, () => model.TestAsync(address.Text));
        Put(Row(address, test));
        var testStatus = Put(Live(Line("", 14)));

        // ---- 2. Pair --------------------------------------------------------------------------------
        target = Card(LanSyncText.Step2);
        var pairHint = Put(Line("", 13, soft: true));
        var pair = Act("Pair", model.PairAsync, primary: true);
        var unpair = Act("Unpair", async () =>
        {
            if (MessageBox.Show(this, $"Unpair from {model.PairedName ?? "the other device"}? Your items stay on both devices.", LanSyncText.Title,
                    MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes) await model.UnpairAsync();
        });
        Put(Row(pair, unpair));
        var code = Put(new TextBlock
        {
            FontSize = 40, FontWeight = FontWeights.Bold, FontFamily = new FontFamily("Consolas"), Foreground = GetForegroundBrush(),
            Margin = new Thickness(0, 4, 0, 8)
        });
        AutomationProperties.SetName(code, "Pairing code");
        var match = Act(LanSyncText.CodesMatch, () => { model.ConfirmCode(); return Task.CompletedTask; }, primary: true);
        var cancelPair = Act("Cancel", () => { model.Cancel(); return Task.CompletedTask; });
        Put(Row(match, cancelPair));
        var pairStatus = Put(Live(Line("", 14)));
        var devices = Put(new StackPanel());

        // ---- 3. Sync --------------------------------------------------------------------------------
        target = Card(LanSyncText.Step3);
        Put(Line(LanSyncText.SyncScope, 13, soft: true));
        var counts = Put(Line("", 13));
        var sync = Act(LanSyncText.SyncNow, model.SyncAsync, primary: true);
        var review = Act(LanSyncText.ReviewConflicts, async () =>
        {
            await client.WithServiceAsync(async service =>
            {
                new SyncConflictWindow(service, await service.GetPendingConflictsAsync()) { Owner = this }.ShowDialog();
                return true;
            });
            await model.RefreshAsync();
        });
        Put(Row(sync, review));
        var syncStatus = Put(Live(Line("", 14)));
        var lastSync = Put(Line("", 13, soft: true));

        // ---- More options ---------------------------------------------------------------------------
        var more = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        SettingsContentPanel.Children.Add(new Expander { Header = "More options and troubleshooting", Foreground = GetForegroundBrush(), FontSize = 14, Content = more });
        target = more;
        Put(Line("This device's name and port:", 13, soft: true));
        var name = Box("This device's name", 220);
        var port = Box("Port", 90);
        var apply = Act("Apply", () => model.SetSharingAsync(model.Info.Enabled, port.Text, name.Text));
        Put(Row(name, port, apply));
        var firewallStatus = Live(Line("", 13));
        Put(Act("Allow WorkOps through Windows Firewall", async () =>
        {
            Say(firewallStatus, "Waiting for the administrator prompt…");
            var number = model.Info.Port;
            Say(firewallStatus, await Task.Run(() => AllowThroughFirewall(number)));
        })).HorizontalAlignment = HorizontalAlignment.Left;
        Put(Line("Press this if the other device can't connect to this PC. It allows WorkOps on Private networks only.", 13, soft: true));
        Put(firewallStatus);
        var passwords = Put(Check("Let paired devices copy saved server passwords"));
        Put(Line("Off by default. A paired Mac can then copy the passwords of Server and Terminal items into its Keychain, encrypted.", 13, soft: true));
        passwords.Click += async (_, _) =>
        {
            var on = passwords.IsChecked == true;
            try { await manager.SetShareServerPasswordsAsync(on); }
            catch (Exception ex) { passwords.IsChecked = !on; MessageBox.Show(this, ex.Message, LanSyncText.Title, MessageBoxButton.OK, MessageBoxImage.Warning); }
        };
        var log = Put(Check("Troubleshooting mode (record LAN sync steps)"));
        log.IsChecked = PeerSyncLog.Enabled;
        Put(Line("Writes each connection, pairing and sync step to a log, never keys or passwords.", 13, soft: true));
        var logStatus = Live(Line("", 13));
        log.Click += async (_, _) =>
        {
            var on = log.IsChecked == true;
            try { await manager.SetTroubleshootingAsync(on); Say(logStatus, on ? "On. Try the step that failed again, then press Copy log." : "Off. The log stays until you clear it."); }
            catch (Exception ex) { log.IsChecked = !on; Say(logStatus, ex.Message, bad); }
        };
        Put(Row(Act("Copy log", () =>
            {
                try { Clipboard.SetText(PeerSyncLog.Text()); Say(logStatus, $"Copied {PeerSyncLog.Lines().Count} log line(s)."); }
                catch (Exception) { Say(logStatus, "The clipboard is busy. Use Open log file instead.", bad); }
                return Task.CompletedTask;
            }),
            Act("Open log file", () =>
            {
                var path = PeerSyncLog.FilePath ?? PeerSyncLog.DefaultFilePath();
                if (System.IO.File.Exists(path)) OpenFileWithDefaultApp(path); else Say(logStatus, "No log file yet. Turn on troubleshooting mode first.");
                return Task.CompletedTask;
            }),
            Act("Clear log", () => { PeerSyncLog.Clear(); Say(logStatus, "The log is cleared."); return Task.CompletedTask; })));
        Put(logStatus);

        // ---- Behaviour ------------------------------------------------------------------------------
        share.Click += async (_, _) => await model.SetSharingAsync(share.IsChecked == true, port.Text, name.Text);
        address.TextChanged += (_, _) => { if (!drawing) model.ForgetTest(); };
        address.KeyDown += async (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) { e.Handled = true; await model.TestAsync(address.Text); } };
        found.SelectionChanged += async (_, _) =>
        {
            if (drawing || (found.SelectedItem as ListBoxItem)?.Tag is not DiscoveredPeer peer) return;
            address.Text = new Uri(peer.BaseUrl).Authority;
            await model.TestAsync(address.Text);
        };
        IReadOnlyList<DiscoveredPeer>? drawnFound = null;
        IReadOnlyList<PeerDevice>? drawnDevices = null;
        var filled = false;
        void Show(UIElement element, bool visible) => element.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;

        void Draw()
        {
            drawing = true;
            try
            {
                if (!filled && model.Job != LanSyncJob.Load)
                {
                    filled = true; name.Text = model.Info.InstanceName; port.Text = model.Info.Port.ToString();
                    if (model.PairedUrl != null) address.Text = new Uri(model.PairedUrl).Authority;
                }
                headline.Text = "● " + (model.Job == LanSyncJob.Load ? "Checking…" : model.Headline);
                headline.Foreground = model.Healthy ? good : GetSecondaryForegroundBrush();

                share.IsChecked = model.Info.Enabled; share.IsEnabled = model.CanShare;
                Say(own, model.Info.Running ? model.AddressText : "");
                Say(shareStatus, model.ShareStatus, model.ShareStatus.StartsWith("Not changed", StringComparison.Ordinal) ? bad : null);
                find.IsEnabled = test.IsEnabled = found.IsEnabled = address.IsEnabled = model.CanTest;
                Show(cancelTest, model.Job is LanSyncJob.Find or LanSyncJob.Test);
                if (!ReferenceEquals(drawnFound, model.Found))
                {
                    drawnFound = model.Found; found.Items.Clear();
                    foreach (var peer in model.Found)
                        found.Items.Add(new ListBoxItem
                        {
                            Tag = peer, Foreground = GetForegroundBrush(), Padding = new Thickness(8),
                            Content = $"{peer.Hello.InstanceName}   {PeerSyncClient.Platform(peer.Hello.Platform)}   {new Uri(peer.BaseUrl).Authority}"
                        });
                    Show(found, model.Found.Count > 0);
                }
                Say(testStatus, model.TestStatus, model.TestOk == true ? good : model.TestOk == false ? bad : null);

                Say(pairHint, model.PairHint);
                pair.Content = model.PairLabel; pair.IsEnabled = model.CanPair; Show(pair, !model.IsPaired && model.Devices.Count == 0 && model.Job != LanSyncJob.Pair);
                Show(unpair, model.IsPaired); unpair.IsEnabled = model.Idle;
                code.Text = model.Code ?? ""; Show(code, model.Code != null);
                Show(match, model.CanConfirmCode); Show(cancelPair, model.Job == LanSyncJob.Pair);
                Say(pairStatus, model.PairStatus, model.IsPaired ? good : GetForegroundBrush());
                if (!ReferenceEquals(drawnDevices, model.Devices))
                {
                    drawnDevices = model.Devices; devices.Children.Clear();
                    foreach (var device in model.Devices)
                    {
                        var remove = Act("Remove", async () =>
                        {
                            if (MessageBox.Show(this, $"Stop {device.Name} from syncing with this device? Items stay on both.", LanSyncText.Title,
                                    MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes) await model.RemoveDeviceAsync(device);
                        });
                        AutomationProperties.SetName(remove, "Remove " + device.Name);
                        var text = Line(LanSyncModel.Describe(device));
                        text.VerticalAlignment = VerticalAlignment.Center; text.Margin = new Thickness(0, 0, 12, 8);
                        devices.Children.Add(Row(text, remove));
                    }
                }

                Say(counts, model.Counts == null ? "" : "On this device: " + model.Counts);
                Show(sync, model.IsPaired || !model.Info.Running); sync.IsEnabled = model.CanSync;
                sync.Content = model.Job == LanSyncJob.Sync ? "Syncing…" : LanSyncText.SyncNow;
                Show(review, model.Conflicts > 0); review.IsEnabled = model.CanReview; review.Content = $"{LanSyncText.ReviewConflicts} ({model.Conflicts})";
                Say(syncStatus, model.SyncText, model.SyncText.StartsWith("Sync failed", StringComparison.Ordinal) || model.SyncText.StartsWith("Sync finished with", StringComparison.Ordinal) ? bad
                    : model.SyncText.StartsWith("Up to date", StringComparison.Ordinal) ? good : null);
                Say(lastSync, model.LastSyncText);
                apply.IsEnabled = name.IsEnabled = port.IsEnabled = model.CanShare;
            }
            finally { drawing = false; }
        }

        var closed = false;
        model.Changed += () => Dispatcher.BeginInvoke(() => { if (!closed) Draw(); });
        _leaveLanSyncPage = () => { closed = true; model.Dispose(); };
        Draw();
        _ = LoadAsync();
        async Task LoadAsync()
        {
            await model.LoadAsync();
            try { passwords.IsChecked = await manager.GetShareServerPasswordsAsync(); } catch (Exception) { passwords.IsEnabled = false; }
        }
    }

    /// <summary>Asks Windows (administrator prompt) to let other devices reach WorkOps on Private networks.</summary>
    private static string AllowThroughFirewall(int port)
    {
        try
        {
            var exe = Environment.ProcessPath ?? throw new InvalidOperationException("WorkOps's path is unknown.");
            using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", WindowsFirewallRules.CommandLine(exe, port))
                { UseShellExecute = true, Verb = "runas", WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden });
            process?.WaitForExit(15000);
            var done = process is { HasExited: true, ExitCode: 0 };
            PeerSyncLog.Write("firewall", done ? $"Rules set for port {port}." : "The firewall command did not finish successfully.");
            return done ? "Windows Firewall now allows WorkOps on Private networks. In Windows Settings → Network & internet, this network must be set to Private."
                : "Windows Firewall was not changed.";
        }
        catch (System.ComponentModel.Win32Exception) { return "Windows Firewall was not changed (the administrator prompt was cancelled)."; }
        catch (Exception ex) { PeerSyncLog.Error("firewall", "Changing firewall rules", ex); return "Windows Firewall was not changed: " + ex.Message; }
    }
}
