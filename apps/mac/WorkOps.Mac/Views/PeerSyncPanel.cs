using Avalonia.Controls;
using Avalonia.Threading;
using WinWork.Core.PeerSync;
using WorkOps.Mac.Sync;

namespace WorkOps.Mac.Views;

/// <summary>Uses the same controls/material as Settings; secrets are transient, never saved by the view.</summary>
public sealed class PeerSyncPanel : StackPanel
{
    private readonly CancellationTokenSource _closed = new();
    private readonly CheckBox _share = new() { Content = "Share on local network", Name = "ShareOnLan" };
    private readonly CheckBox _sharePasswords = new() { Content = "Let paired devices copy saved server passwords", Name = "SharePasswords" };
    private readonly CheckBox _copyPasswords = new() { Content = "Also copy saved server passwords into my Keychain (encrypted)", Name = "CopyPasswordsOnPair" };
    // _state is the live sharing/pairing line, refreshed every 2 seconds; _status keeps the result of the last action
    // (a search, a check, a pairing error) so the refresh doesn't wipe it out before it can be read.
    private readonly TextBlock _state = Ui.Text("Loading LAN status…", 12, Ui.Muted);
    private readonly TextBlock _status = Ui.Text("", 12, Ui.Muted);
    private readonly TextBox _hostKey = new() { IsReadOnly = true, IsVisible = false, Name = "OneTimeHostKey" };
    private readonly TextBox _pairKey = new() { Watermark = "API key from the other device", PasswordChar = '●', Name = "PairKey" };
    private readonly ListBox _peers = new() { MinHeight = 80, MaxHeight = 150, Name = "DiscoveredDevices" };
    private readonly TextBox _address = new() { Watermark = "Or type its address, such as 192.168.1.20", Name = "PeerAddress", MinWidth = 260 };
    private readonly CheckBox _troubleshoot = new() { Content = "Troubleshooting mode (record LAN sync steps)", Name = "Troubleshooting" };
    private readonly TextBlock _identity = Ui.Text("Select a device to see its certificate fingerprint.", 12, Ui.Muted);
    private readonly DispatcherTimer _refresh = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly DispatcherTimer _keyExpiry = new() { Interval = TimeSpan.FromSeconds(60) };
    private readonly MacPeerSync _sync;
    private readonly Button _copyKey = new() { Content = "Copy key", IsVisible = false, Name = "CopyHostKey" };
    private HelpWindow? _help;
    private bool _updating;
    private bool _busy;
    public PeerSyncPanel(MacPeerSync sync)
    {
        _sync = sync; Spacing = 12;
        async Task Run(Func<Task> action)
        {
            if (_busy || _closed.IsCancellationRequested) return;
            _busy = true; IsEnabled = false;
            try { await action(); }
            catch (OperationCanceledException) when (_closed.IsCancellationRequested) { }
            catch (Exception ex) { _status.Text = ex.Message; }
            finally { _busy = false; IsEnabled = true; }
        }
        void ShowKey(string? key)
        {
            _hostKey.Text = key; _hostKey.IsVisible = _copyKey.IsVisible = key != null;
            _keyExpiry.Stop(); if (key != null) _keyExpiry.Start();
        }
        _keyExpiry.Tick += (_, _) => ShowKey(null);
        _copyKey.Click += (_, _) => _ = Run(async () =>
        {
            if (string.IsNullOrEmpty(_hostKey.Text) || TopLevel.GetTopLevel(this)?.Clipboard is not { } board) return;
            await board.SetTextAsync(_hostKey.Text);
            _status.Text = "API key copied. Save it in a password manager; WorkOps can't show it again.";
        });
        var help = Ui.Button("How to set up LAN sync", () =>
        {
            if (_help is { } open) { open.Show(HelpTopics.LanSync); open.Activate(); return; }
            _help = new HelpWindow(HelpTopics.LanSync);
            if (TopLevel.GetTopLevel(this) is Window owner) _help.Background = owner.Background;
            _help.Closed += (_, _) => _help = null;
            _help.Show(); // No owner: it stays usable beside Settings.
        });
        help.Name = "SyncHelp";
        _share.IsCheckedChanged += (_, _) =>
        {
            if (_updating) return;
            _ = Run(async () =>
            {
                try { ShowKey(await sync.ShareAsync(_share.IsChecked == true)); }
                finally { await RefreshAsync(); }
            });
        };
        _sharePasswords.IsCheckedChanged += (_, _) =>
        {
            if (_updating) return;
            _ = Run(async () =>
            {
                await sync.SetSharePasswordsAsync(_sharePasswords.IsChecked == true);
                _status.Text = _sharePasswords.IsChecked == true
                    ? "Paired devices can now copy saved server passwords, encrypted with the pairing key."
                    : "Saved server passwords stay on this device.";
            });
        };
        async Task CopyPasswordsAsync()
        {
            _status.Text = "Copying saved server passwords…";
            var result = await sync.CopyPasswordsAsync(_closed.Token);
            _status.Text = result.Copied == 0 && result.Missing == 0
                ? "No saved server passwords to copy."
                : $"Copied {result.Copied} saved password(s) into your Keychain." +
                  (result.Missing > 0 ? $" {result.Missing} item(s) have no password saved on the other device." : "");
        }
        _peers.SelectionChanged += (_, _) =>
            _identity.Text = (_peers.SelectedItem as ListBoxItem)?.Tag is DiscoveredPeer peer
                ? peer.Hello.CertFingerprint : "Select a device to see its certificate fingerprint.";
        var regenerate = Ui.Button("Regenerate API key", () => _ = Run(async () => ShowKey(await sync.RegenerateAsync())));
        var dismiss = Ui.Button("Hide key", () => ShowKey(null));
        var find = Ui.Button("Find devices", () => _ = Run(async () =>
        {
            _status.Text = "Searching the local network…";
            var peers = await sync.FindAsync(_closed.Token);
            _peers.ItemsSource = peers.Select(p => new ListBoxItem
            { Content = $"{p.Hello.InstanceName} — {p.BaseUrl}", Tag = p }).ToArray();
            _status.Text = peers.Count == 0 ? NotFoundHelp : "Select a device below and compare its fingerprint.";
        }));
        var check = Ui.Button("Check address", () => _ = Run(async () =>
        {
            _status.Text = "Checking " + (_address.Text ?? "").Trim() + "…";
            var result = await sync.CheckAddressAsync(_address.Text ?? "", _closed.Token);
            _status.Text = result.Message;
            if (result.Peer is not { } found) return;
            var items = (_peers.ItemsSource as IEnumerable<ListBoxItem> ?? [])
                .Where(i => (i.Tag as DiscoveredPeer)?.BaseUrl != found.BaseUrl).ToList();
            var item = new ListBoxItem { Content = $"{found.Hello.InstanceName} — {found.BaseUrl}", Tag = found };
            items.Insert(0, item);
            _peers.ItemsSource = items.ToArray();
            _peers.SelectedItem = item;
        }));
        var pair = Ui.Button("Pair with key", () => _ = Run(async () =>
        {
            if ((_peers.SelectedItem as ListBoxItem)?.Tag is not DiscoveredPeer peer)
                throw new InvalidOperationException("Select a discovered device first.");
            var key = _pairKey.Text ?? ""; _pairKey.Clear();
            _status.Text = "Testing the key and pairing with " + peer.Hello.InstanceName + "…";
            try { await sync.PairAsync(peer, key, _closed.Token); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _status.Text = PeerPairingClient.Explain(ex, new Uri(peer.BaseUrl).Authority) +
                    (PeerSyncLog.Enabled ? " Details are in the troubleshooting log." : "");
                return;
            }
            _status.Text = $"Paired with {peer.Hello.InstanceName}. Sync runs every 30 seconds, or press Sync now.";
            await RefreshAsync();
            if (_copyPasswords.IsChecked == true) await CopyPasswordsAsync();
        }));
        _troubleshoot.IsCheckedChanged += (_, _) =>
        {
            if (_updating) return;
            _ = Run(async () =>
            {
                await sync.SetTroubleshootingAsync(_troubleshoot.IsChecked == true);
                _status.Text = _troubleshoot.IsChecked == true
                    ? "Troubleshooting mode is on. Try Find devices, Check address or Pair again, then press Copy log."
                    : "Troubleshooting mode is off. The log stays until you clear it.";
            });
        };
        var copyLog = Ui.Button("Copy log", () => _ = Run(async () =>
        {
            if (TopLevel.GetTopLevel(this)?.Clipboard is not { } board) return;
            await board.SetTextAsync(PeerSyncLog.Text());
            _status.Text = $"Copied {PeerSyncLog.Lines().Count} log line(s). API keys and passwords are left out.";
        }));
        var showLog = Ui.Button("Show log file", () => _ = Run(async () =>
        {
            var path = PeerSyncLog.FilePath ?? PeerSyncLog.DefaultFilePath();
            if (!File.Exists(path)) { _status.Text = "No log file yet. Turn on troubleshooting mode first."; return; }
            using var open = System.Diagnostics.Process.Start("/usr/bin/open", ["-R", path]);
            if (open != null) await open.WaitForExitAsync();
        }));
        var clearLog = Ui.Button("Clear log", () => { PeerSyncLog.Clear(); _status.Text = "The troubleshooting log is cleared."; });
        var copy = Ui.Button("Copy server passwords", () => _ = Run(CopyPasswordsAsync));
        var unpair = Ui.Button("Unpair", () => _ = Run(async () => { await sync.UnpairAsync(); await RefreshAsync(); }));
        var now = Ui.Button("Sync now", () => _ = Run(async () => { await sync.SyncNowAsync(); await RefreshAsync(); }));
        var conflicts = Ui.Button("Review conflicts", () => _ = Run(async () =>
        {
            if (TopLevel.GetTopLevel(this) is not Window owner) return;
            var window = new SyncConflictWindow(sync) { Background = owner.Background };
            window.Show(owner);
            await window.Run(window.RefreshAsync);
        }));
        var content = Ui.Stack(Ui.Text("LAN sync", 20),
            Ui.Text("Keeps this Mac in step with other Macs and Windows PCs on the same network. One device shares and creates an API key. " +
                "You paste that key once on each other device. No server or account is needed, and changes here apply at once.", 13, Ui.Muted),
            help, _state, _status,
            Ui.Rule(), Ui.Text("Share from this Mac", 17),
            Ui.Text("Step 1. Do this only on the one device that shares. If macOS asks about the local network or incoming connections, choose Allow.", 13, Ui.Muted),
            _share, _addresses,
            Ui.Text("Step 2. Copy the API key and save it in a password manager. It shows for 60 seconds. If you miss it, regenerate it. " +
                "A new key stops the old one, so paired devices must pair again. Turning sharing off and on also creates a new key.", 13, Ui.Muted),
            _hostKey, Actions(_copyKey, regenerate, dismiss),
            Ui.Text("Step 3. On each other device, open its sync settings, find this Mac, compare the fingerprint above and paste the key.", 13, Ui.Muted),
            _sharePasswords,
            Ui.Text("Optional, off by default. A paired Mac can then copy the passwords of Server and Terminal items, encrypted with the pairing key.", 12, Ui.Muted),
            Ui.Rule(), Ui.Text("Pair this Mac with a device that shares", 17),
            Ui.Text("Step 1. Leave sharing off on this Mac. Find the device that shares and select it. If macOS asks about the local network, choose Allow.", 13, Ui.Muted),
            find, _peers, Actions(_address, check),
            Ui.Text("Step 2. Compare this fingerprint with the one in the sharing device's sync settings. Every character must match. If it doesn't, don't pair.", 13, Ui.Muted),
            _identity,
            Ui.Text("Step 3. Paste the API key that the sharing device created, then pair. No restart is needed.", 13, Ui.Muted),
            _pairKey, _copyPasswords, Actions(pair, unpair, now, conflicts, copy),
            Ui.Text("While paired, this Mac syncs every 30 seconds. Unpair stops that and keeps your items. A library that was paired once can't be paired with a different device later.", 12, Ui.Muted),
            Ui.Text("Copied passwords are stored in your Mac Keychain. SSH items then sign in without asking; RDP items put the password on the clipboard for Windows App.", 12, Ui.Muted),
            Ui.Rule(), _troubleshoot,
            Ui.Text("Records each step of finding, checking and pairing devices, the LAN host's requests and sync results. API keys and passwords are never written.", 12, Ui.Muted),
            Actions(copyLog, showLog, clearLog));
        content.Spacing = 8;
        Children.Add(content);
        // The 2-second refresh must not go through Run: Run turns the whole panel off while it works, which takes
        // the keyboard focus away from the box being typed in (the API key, the address).
        _refresh.Tick += async (_, _) => await RefreshQuietlyAsync();
        AttachedToVisualTree += (_, _) => { _ = Run(RefreshAsync); _refresh.Start(); };
        DetachedFromVisualTree += (_, _) =>
        {
            _refresh.Stop(); _keyExpiry.Stop(); ShowKey(null); _pairKey.Clear();
        };
    }
    private readonly TextBlock _addresses = Ui.Text("", 12, Ui.Muted);

    /// <summary>Shown when Find devices comes back empty: what usually stops a Mac from seeing a Windows PC.</summary>
    public const string NotFoundHelp =
        "No devices found. Check that the other device has Share on local network turned on. On a Windows PC, press " +
        "\"Allow WorkOps through Windows Firewall\" on its Sync Setup page and set its network to Private. On this Mac, " +
        "allow WorkOps in System Settings → Privacy & Security → Local Network. Or type the PC's address below; " +
        "its Sync Setup page shows it.";

    public void Close() { _closed.Cancel(); _refresh.Stop(); _keyExpiry.Stop(); _hostKey.Clear(); _pairKey.Clear(); }
    private static Control Actions(params Control[] controls)
    {
        var panel = new WrapPanel { Orientation = Avalonia.Layout.Orientation.Horizontal };
        foreach (var control in controls) { control.Margin = new Avalonia.Thickness(0, 0, 8, 8); panel.Children.Add(control); }
        return panel;
    }
    private bool _refreshing;

    /// <summary>
    /// The periodic refresh: updates the status lines and switches without disabling the panel, so typing in its
    /// boxes isn't interrupted. Skipped while an action runs or another refresh is still going.
    /// </summary>
    public async Task RefreshQuietlyAsync()
    {
        if (_busy || _refreshing || _closed.IsCancellationRequested) return;
        _refreshing = true;
        try { await RefreshAsync(); }
        catch (OperationCanceledException) when (_closed.IsCancellationRequested) { }
        catch (Exception ex) { _state.Text = ex.Message; }
        finally { _refreshing = false; }
    }

    private async Task RefreshAsync()
    {
        var info = await _sync.GetInfoAsync();
        var sharePasswords = await _sync.GetSharePasswordsAsync();
        _updating = true; _share.IsChecked = info.Enabled; _sharePasswords.IsChecked = sharePasswords;
        _troubleshoot.IsChecked = PeerSyncLog.Enabled; _updating = false;
        _sharePasswords.IsEnabled = !_sync.IsPaired;
        var mine = PeerDiscoveryService.LocalAddresses();
        _addresses.Text = mine.Count == 0 ? "" : "This Mac's address: " + string.Join(", ", mine.Select(a => $"{a}:{info.Port}"));
        _share.IsEnabled = !_sync.IsPaired;
        _state.Text = $"Sharing: {(info.Running ? "on" : "off")} · {_sync.Status}" +
            (info.Error == null ? "" : " · " + info.Error) +
            (_sync.LastSync is { } last ? $"\nLast sync: {last.ToLocalTime():g}" : "\nLast sync: never") +
            (_sync.PairedUrl == null ? "" : "\nPaired to: " + _sync.PairedUrl) +
            (info.Fingerprint.Length == 0 ? "" : "\nThis device fingerprint: " + info.Fingerprint);
    }
}
