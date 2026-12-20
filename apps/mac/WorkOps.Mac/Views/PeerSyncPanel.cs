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
    private readonly TextBlock _status = Ui.Text("Loading LAN status…", 12, Ui.Muted);
    private readonly TextBox _hostKey = new() { IsReadOnly = true, IsVisible = false, Name = "OneTimeHostKey" };
    private readonly TextBox _pairKey = new() { Watermark = "API key from the other device", PasswordChar = '●', Name = "PairKey" };
    private readonly ListBox _peers = new() { MinHeight = 80, MaxHeight = 150, Name = "DiscoveredDevices" };
    private readonly TextBlock _identity = Ui.Text("Select a device to see its certificate fingerprint.", 12, Ui.Muted);
    private readonly DispatcherTimer _refresh = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly DispatcherTimer _keyExpiry = new() { Interval = TimeSpan.FromSeconds(60) };
    private readonly MacPeerSync _sync;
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
            _hostKey.Text = key; _hostKey.IsVisible = key != null;
            _keyExpiry.Stop(); if (key != null) _keyExpiry.Start();
        }
        _keyExpiry.Tick += (_, _) => ShowKey(null);
        _share.IsCheckedChanged += (_, _) =>
        {
            if (_updating) return;
            _ = Run(async () =>
            {
                try { ShowKey(await sync.ShareAsync(_share.IsChecked == true)); }
                finally { await RefreshAsync(); }
            });
        };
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
            _status.Text = peers.Count == 0 ? "No devices found. Enable sharing on the other device; check firewall/LAN access." : "Select a device and verify its fingerprint.";
        }));
        var pair = Ui.Button("Pair with key", () => _ = Run(async () =>
        {
            if ((_peers.SelectedItem as ListBoxItem)?.Tag is not DiscoveredPeer peer)
                throw new InvalidOperationException("Select a discovered device first.");
            var key = _pairKey.Text ?? ""; _pairKey.Clear();
            await sync.PairAsync(peer, key, _closed.Token);
            await RefreshAsync();
        }));
        var unpair = Ui.Button("Unpair", () => _ = Run(async () => { await sync.UnpairAsync(); await RefreshAsync(); }));
        var now = Ui.Button("Sync now", () => _ = Run(async () => { await sync.SyncNowAsync(); await RefreshAsync(); }));
        var conflicts = Ui.Button("Review conflicts", () => _ = Run(async () =>
        {
            if (TopLevel.GetTopLevel(this) is not Window owner) return;
            var window = new SyncConflictWindow(sync) { Background = owner.Background };
            window.Show(owner);
            await window.Run(window.RefreshAsync);
        }));
        var content = Ui.Stack(Ui.Text("Local network sync", 17),
            Ui.Text("LAN changes apply immediately; no Save settings needed.", 12, Ui.Muted), _status,
            Ui.Text("Choose one Mac or Windows device to share. Pair other devices to it for bidirectional sync. No cloud account needed.", 12, Ui.Muted),
            _share, Ui.Text("New keys appear once, for 60 seconds. Save it securely; regeneration disconnects existing clients until re-paired.", 12, Ui.Muted),
            _hostKey, Actions(regenerate, dismiss), Ui.Rule(), find, _peers,
            Ui.Text("Verify this fingerprint in the sharing device’s Settings before entering its API key. Discovery alone is not trusted.", 12, Ui.Muted),
            _identity, _pairKey, Actions(pair, unpair, now, conflicts),
            Ui.Text("Automatic sync runs every 30 seconds while paired. Unpair keeps local data and host history; a different host needs a separate database.", 12, Ui.Muted));
        content.Spacing = 8;
        Children.Add(content);
        _refresh.Tick += async (_, _) => { if (!_busy) await Run(RefreshAsync); };
        AttachedToVisualTree += (_, _) => { _ = Run(RefreshAsync); _refresh.Start(); };
        DetachedFromVisualTree += (_, _) =>
        {
            _refresh.Stop(); _keyExpiry.Stop(); _hostKey.Clear(); _pairKey.Clear();
        };
    }
    public void Close() { _closed.Cancel(); _refresh.Stop(); _keyExpiry.Stop(); _hostKey.Clear(); _pairKey.Clear(); }
    private static Control Actions(params Control[] controls)
    {
        var panel = new WrapPanel { Orientation = Avalonia.Layout.Orientation.Horizontal };
        foreach (var control in controls) { control.Margin = new Avalonia.Thickness(0, 0, 8, 8); panel.Children.Add(control); }
        return panel;
    }
    private async Task RefreshAsync()
    {
        var info = await _sync.GetInfoAsync();
        _updating = true; _share.IsChecked = info.Enabled; _updating = false;
        _share.IsEnabled = !_sync.IsPaired;
        _status.Text = $"Sharing: {(info.Running ? "on" : "off")} · {_sync.Status}" +
            (info.Error == null ? "" : " · " + info.Error) +
            (_sync.LastSync is { } last ? $"\nLast sync: {last.ToLocalTime():g}" : "\nLast sync: never") +
            (_sync.PairedUrl == null ? "" : "\nPaired to: " + _sync.PairedUrl) +
            (info.Fingerprint.Length == 0 ? "" : "\nThis device fingerprint: " + info.Fingerprint);
    }
}
