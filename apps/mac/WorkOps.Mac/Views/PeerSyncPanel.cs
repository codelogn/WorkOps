using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using WinWork.Core.PeerSync;
using WorkOps.Mac.Sync;

namespace WorkOps.Mac.Views;

/// <summary>
/// Settings → LAN sync: test the connection, pair, sync. The same three steps and words as the Windows app;
/// <see cref="LanSyncModel"/> decides what is possible and this only draws it.
/// </summary>
public sealed class PeerSyncPanel : StackPanel
{
    private static readonly IBrush Good = Brush.Parse("#64DC78");
    private static readonly IBrush Bad = Brush.Parse("#FF8278");
    private readonly MacPeerSync _sync;
    private readonly LanSyncModel _model;
    private readonly CancellationTokenSource _closed = new();
    private bool _drawing, _filled;
    private HelpWindow? _help;
    private IReadOnlyList<DiscoveredPeer>? _drawnFound;
    private IReadOnlyList<PeerDevice>? _drawnDevices;

    private readonly TextBlock _headline = new() { FontSize = 16, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap, Name = "LanHeadline" };
    private readonly CheckBox _share = new() { Content = LanSyncText.Share, Name = "ShareOnLan" };
    private readonly TextBlock _own = Ui.Text("", 13), _shareStatus = Ui.Text("", 13);
    private readonly ListBox _found = new() { MaxHeight = 170, IsVisible = false, Name = "DiscoveredDevices" };
    private readonly TextBox _address = new() { Watermark = "192.168.1.20", Name = "PeerAddress", MinWidth = 240 };
    private readonly TextBlock _testStatus = Ui.Text("", 14), _pairHint = Ui.Text("", 13), _pairStatus = Ui.Text("", 14);
    private readonly TextBlock _code = new() { FontSize = 40, FontWeight = FontWeight.Bold, FontFamily = new FontFamily("Menlo, Consolas, monospace"), Name = "PairingCode" };
    private readonly StackPanel _devices = new() { Spacing = 6 };
    private readonly TextBlock _counts = Ui.Text("", 13), _syncStatus = Ui.Text("", 14), _lastSync = Ui.Text("", 13), _moreStatus = Ui.Text("", 13);
    private readonly TextBox _name = new() { Name = "DeviceName", MinWidth = 200 };
    private readonly TextBox _port = new() { Name = "LanPort", Width = 90 };
    private readonly CheckBox _sharePasswords = new() { Content = "Let paired devices copy saved server passwords", Name = "SharePasswords" };
    private readonly CheckBox _troubleshoot = new() { Content = "Troubleshooting mode (record LAN sync steps)", Name = "Troubleshooting" };
    private readonly Button _find, _cancelTest, _test, _pair, _unpair, _match, _cancelPair, _syncNow, _review, _apply, _copyPasswords;

    public PeerSyncPanel(MacPeerSync sync)
    {
        _sync = sync; _model = sync.CreateModel(); Spacing = 12; Margin = new Thickness(0, 0, 16, 0);
        Button Act(string label, Func<Task> action, bool primary = false) => Ui.Button(label, () => _ = Run(action), primary);
        _find = Act(LanSyncText.Find, _model.FindAsync);
        _cancelTest = Ui.Button("Cancel", _model.Cancel);
        _test = Act(LanSyncText.Test, () => _model.TestAsync(_address.Text ?? ""));
        _pair = Act("Pair", _model.PairAsync, primary: true);
        _unpair = Act("Unpair", async () =>
        {
            if (await AskAsync("Unpair?", $"Unpair from {_model.PairedName ?? "the other device"}? Your items stay on both devices.", "Unpair")) await _model.UnpairAsync();
        });
        _match = Ui.Button(LanSyncText.CodesMatch, _model.ConfirmCode, true);
        _cancelPair = Ui.Button("Cancel", _model.Cancel);
        _syncNow = Act(LanSyncText.SyncNow, _model.SyncAsync, primary: true);
        _review = Act(LanSyncText.ReviewConflicts, async () =>
        {
            if (TopLevel.GetTopLevel(this) is not Window owner) return;
            var window = new SyncConflictWindow(sync) { Background = owner.Background };
            window.Closed += (_, _) => _ = RefreshQuietlyAsync();
            window.Show(owner);
            await window.Run(window.RefreshAsync);
        });
        _apply = Act("Apply", () => _model.SetSharingAsync(_model.Info.Enabled, _port.Text ?? "", _name.Text ?? ""));
        _copyPasswords = Act("Copy server passwords", async () =>
        {
            Say(_moreStatus, "Copying saved server passwords…");
            var result = await sync.CopyPasswordsAsync(_closed.Token);
            Say(_moreStatus, result.Copied == 0 && result.Missing == 0 ? "No saved server passwords to copy."
                : $"Copied {result.Copied} saved password(s) into your Keychain." +
                  (result.Missing > 0 ? $" {result.Missing} item(s) have no password saved on the other device." : ""));
        });
        var copyLog = Act("Copy log", async () =>
        {
            if (TopLevel.GetTopLevel(this)?.Clipboard is not { } board) return;
            await board.SetTextAsync(PeerSyncLog.Text());
            Say(_moreStatus, $"Copied {PeerSyncLog.Lines().Count} log line(s).");
        });
        var showLog = Act("Show log file", async () =>
        {
            var path = PeerSyncLog.FilePath ?? PeerSyncLog.DefaultFilePath();
            if (!File.Exists(path)) { Say(_moreStatus, "No log file yet. Turn on troubleshooting mode first."); return; }
            using var open = System.Diagnostics.Process.Start("/usr/bin/open", ["-R", path]);
            if (open != null) await open.WaitForExitAsync();
        });
        var clearLog = Ui.Button("Clear log", () => { PeerSyncLog.Clear(); Say(_moreStatus, "The log is cleared."); });

        Children.Add(Ui.Text(LanSyncText.Title, 17));
        Children.Add(Ui.Text(LanSyncText.Intro, 13, Ui.Muted));
        var help = Ui.Button(LanSyncText.Help, () =>
        {
            if (_help != null) { _help.Activate(); return; }
            _help = new HelpWindow(HelpTopics.LanSync);
            _help.Closed += (_, _) => _help = null;
            if (TopLevel.GetTopLevel(this) is Window owner) _help.Show(owner); else _help.Show();
        });
        help.Name = "SyncHelp"; help.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
        Children.Add(help);
        Children.Add(_headline);
        Children.Add(Card(LanSyncText.Step1, _share, Ui.Text(LanSyncText.ShareHint, 13, Ui.Muted), _own, _shareStatus,
            Row(_find, _cancelTest), _found, Ui.Text(LanSyncText.AddressLabel, 13, Ui.Muted), Row(_address, _test), _testStatus));
        Children.Add(Card(LanSyncText.Step2, _pairHint, Row(_pair, _unpair), _code, Row(_match, _cancelPair), _pairStatus, _devices));
        Children.Add(Card(LanSyncText.Step3, Ui.Text(LanSyncText.SyncScope, 13, Ui.Muted), _counts, Row(_syncNow, _review), _syncStatus, _lastSync));
        var more = Ui.Stack(Ui.Text("This device's name and port:", 13, Ui.Muted), Row(_name, _port, _apply),
            _copyPasswords, Ui.Text("Copies the passwords of Server and Terminal items from the paired device into your Keychain. Turn on password sharing there first.", 13, Ui.Muted),
            _sharePasswords, Ui.Text("Off by default. Lets paired devices copy the passwords saved on this Mac, encrypted.", 13, Ui.Muted),
            _troubleshoot, Ui.Text("Writes each connection, pairing and sync step to a log, never keys or passwords.", 13, Ui.Muted),
            Row(copyLog, showLog, clearLog), _moreStatus);
        more.Spacing = 8;
        Children.Add(new Expander { Header = "More options and troubleshooting", Content = more });

        _share.IsCheckedChanged += (_, _) =>
        {
            if (!_drawing) _ = Run(() => _model.SetSharingAsync(_share.IsChecked == true, _port.Text ?? "", _name.Text ?? ""));
        };
        _address.TextChanged += (_, _) => { if (!_drawing) _model.ForgetTest(); };
        _address.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; _ = Run(() => _model.TestAsync(_address.Text ?? "")); } };
        _found.SelectionChanged += (_, _) =>
        {
            if (_drawing || (_found.SelectedItem as ListBoxItem)?.Tag is not DiscoveredPeer peer) return;
            _address.Text = new Uri(peer.BaseUrl).Authority;
            _ = Run(() => _model.TestAsync(_address.Text));
        };
        _sharePasswords.IsCheckedChanged += (_, _) => { if (!_drawing) _ = Run(() => sync.SetSharePasswordsAsync(_sharePasswords.IsChecked == true)); };
        _troubleshoot.IsCheckedChanged += (_, _) =>
        {
            if (_drawing) return;
            var on = _troubleshoot.IsChecked == true;
            _ = Run(async () => { await sync.SetTroubleshootingAsync(on); Say(_moreStatus, on ? "On. Try the step that failed again, then press Copy log." : "Off. The log stays until you clear it."); });
        };
        _model.Changed += () => Dispatcher.UIThread.Post(Draw);
        Draw();
        _ = Run(async () =>
        {
            await _model.LoadAsync();
            var passwords = await sync.GetSharePasswordsAsync();
            _drawing = true; _sharePasswords.IsChecked = passwords; _drawing = false;
        });
    }

    private async Task Run(Func<Task> action)
    {
        try { await action(); }
        catch (OperationCanceledException) when (_closed.IsCancellationRequested) { }
        catch (Exception ex) { PeerSyncLog.Error("ui", "LAN sync page", ex); Say(_moreStatus, ex.Message, Bad); Say(_testStatus, ex.Message, Bad); }
    }

    private async Task<bool> AskAsync(string title, string message, string confirm) =>
        TopLevel.GetTopLevel(this) is Window owner && await new ConfirmWindow(title, message, confirm, windowTitle: LanSyncText.Title).ShowDialog<bool>(owner);

    private static Control Row(params Control[] controls)
    {
        var panel = new WrapPanel { Orientation = Avalonia.Layout.Orientation.Horizontal };
        foreach (var control in controls) { control.Margin = new Thickness(0, 0, 8, 4); panel.Children.Add(control); }
        return panel;
    }

    private static Border Card(string title, params Control[] controls)
    {
        var inside = new StackPanel { Spacing = 8 };
        inside.Children.Add(new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeight.SemiBold });
        inside.Children.AddRange(controls);
        return new() { Child = inside, CornerRadius = new CornerRadius(10), Padding = new Thickness(16), BorderThickness = new Thickness(1),
            BorderBrush = Brush.Parse("#33FFFFFF"), Background = Brush.Parse("#14FFFFFF") };
    }

    private static void Say(TextBlock line, string text, IBrush? color = null)
    {
        line.Text = text; line.Foreground = color ?? Ui.Muted; line.IsVisible = text.Length > 0;
    }

    /// <summary>Reads the status again without disabling anything, so typing isn't interrupted.</summary>
    public async Task RefreshQuietlyAsync()
    {
        if (_closed.IsCancellationRequested) return;
        await Task.Run(_model.RefreshAsync);
        Draw();
    }

    public void Close() { if (_closed.IsCancellationRequested) return; _closed.Cancel(); _model.Dispose(); }

    private void Draw()
    {
        if (_closed.IsCancellationRequested) return;
        _drawing = true;
        try
        {
            var m = _model;
            if (!_filled && m.Job != LanSyncJob.Load)
            {
                _filled = true; _name.Text = m.Info.InstanceName; _port.Text = m.Info.Port.ToString();
                if (m.PairedUrl != null && string.IsNullOrEmpty(_address.Text)) _address.Text = new Uri(m.PairedUrl).Authority;
            }
            _headline.Text = "● " + (m.Job == LanSyncJob.Load ? "Checking…" : m.Headline);
            _headline.Foreground = m.Healthy ? Good : Ui.Muted;

            _share.IsChecked = m.Info.Enabled; _share.IsEnabled = m.CanShare;
            Say(_own, m.Info.Running ? m.AddressText : "", Brushes.White);
            Say(_shareStatus, m.ShareStatus, m.ShareStatus.StartsWith("Not changed", StringComparison.Ordinal) ? Bad : null);
            _find.IsEnabled = _test.IsEnabled = _found.IsEnabled = m.CanTest;
            _address.IsReadOnly = !m.CanTest; // Not disabled: that would take the focus out of the box.
            _cancelTest.IsVisible = m.Job is LanSyncJob.Find or LanSyncJob.Test;
            if (!ReferenceEquals(_drawnFound, m.Found))
            {
                _drawnFound = m.Found; _found.IsVisible = m.Found.Count > 0;
                _found.ItemsSource = m.Found.Select(p => new ListBoxItem
                { Tag = p, Content = $"{p.Hello.InstanceName}   {PeerSyncClient.Platform(p.Hello.Platform)}   {new Uri(p.BaseUrl).Authority}" }).ToArray();
            }
            Say(_testStatus, m.TestStatus + (m.TestOk == false || m.TestStatus == LanSyncText.NothingFound ? "\n" + MacPermissionHelp : ""),
                m.TestOk == true ? Good : m.TestOk == false ? Bad : null);

            Say(_pairHint, m.PairHint);
            _pair.Content = m.PairLabel; _pair.IsEnabled = m.CanPair;
            _pair.IsVisible = !m.IsPaired && m.Devices.Count == 0 && m.Job != LanSyncJob.Pair;
            _unpair.IsVisible = m.IsPaired; _unpair.IsEnabled = m.Idle;
            _code.Text = m.Code; _code.IsVisible = m.Code != null;
            _match.IsVisible = m.CanConfirmCode; _cancelPair.IsVisible = m.Job == LanSyncJob.Pair;
            Say(_pairStatus, m.PairStatus, m.IsPaired ? Good : Brushes.White);
            if (!ReferenceEquals(_drawnDevices, m.Devices))
            {
                _drawnDevices = m.Devices; _devices.Children.Clear();
                foreach (var device in m.Devices)
                    _devices.Children.Add(Row(Ui.Text(LanSyncModel.Describe(device)),
                        Ui.Button("Remove", () => _ = Run(async () =>
                        {
                            if (await AskAsync("Remove this device?", $"Stop {device.Name} from syncing with this Mac? Items stay on both.", "Remove")) await m.RemoveDeviceAsync(device);
                        }))));
            }

            Say(_counts, m.Counts == null ? "" : "On this device: " + m.Counts);
            _syncNow.IsVisible = m.IsPaired || !m.Info.Running; _syncNow.IsEnabled = m.CanSync;
            _syncNow.Content = m.Job == LanSyncJob.Sync ? "Syncing…" : LanSyncText.SyncNow;
            _review.IsVisible = m.Conflicts > 0; _review.IsEnabled = m.CanReview; _review.Content = $"{LanSyncText.ReviewConflicts} ({m.Conflicts})";
            Say(_syncStatus, m.SyncText, m.SyncText.StartsWith("Sync failed", StringComparison.Ordinal) || m.SyncText.StartsWith("Sync finished with", StringComparison.Ordinal) ? Bad
                : m.SyncText.StartsWith("Up to date", StringComparison.Ordinal) ? Good : null);
            Say(_lastSync, m.LastSyncText);
            _name.IsEnabled = _port.IsEnabled = _apply.IsEnabled = m.CanShare;
            _copyPasswords.IsEnabled = m.CanSync; _sharePasswords.IsEnabled = !m.IsPaired;
            _troubleshoot.IsChecked = PeerSyncLog.Enabled;
        }
        finally { _drawing = false; }
    }

    /// <summary>What usually stops a Mac from reaching another device, shown when a search or test fails.</summary>
    public const string MacPermissionHelp =
        "On this Mac, allow WorkOps in System Settings → Privacy & Security → Local Network. On a Windows PC, open More options " +
        "in its LAN sync page and press “Allow WorkOps through Windows Firewall”; its network must be set to Private.";
}
