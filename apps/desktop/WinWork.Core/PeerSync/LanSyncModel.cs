namespace WinWork.Core.PeerSync;

public enum LanSyncJob { None, Load, Share, Find, Test, Pair, Sync, Change }

/// <summary>
/// What the LAN sync page shows and does, shared by the Windows and Mac apps so both behave the same.
/// The pages only draw it: they redraw on <see cref="Changed"/>, which can come from any thread.
/// </summary>
public sealed class LanSyncModel : IDisposable
{
    private readonly PeerSyncManager _manager;
    private readonly PeerSyncClient _client;
    private readonly CancellationTokenSource _closed = new();
    private readonly object _gate = new();
    private CancellationTokenSource? _job;
    private TaskCompletionSource? _codesMatch;
    private bool _disposed;
    /// <summary>Tests replace this: they reach a device over loopback, which the address check refuses.</summary>
    internal Func<string, CancellationToken, Task<PeerConnectionTest>> Tester;

    public LanSyncModel(PeerSyncManager manager, PeerSyncClient client)
    {
        _manager = manager; _client = client; Tester = client.TestAsync;
        client.StatusChanged += Raise;
        manager.Pairing.Changed += OnOutsideChange; // A device was allowed or removed.
        manager.DevicesChanged += OnOutsideChange;
        manager.ChangesReceived += OnOutsideChange; // A paired device sent items: the counts changed.
    }

    public event Action? Changed;

    public PeerHostInfo Info { get; private set; } = new(false, false, 47820, "", "", "", null);
    public IReadOnlyList<PeerDevice> Devices { get; private set; } = [];
    public IReadOnlyList<DiscoveredPeer> Found { get; private set; } = [];
    public PeerLibraryCounts? Counts { get; private set; }
    public int Conflicts { get; private set; }
    /// <summary>The device the last successful test reached; the one Pair would pair with.</summary>
    public DiscoveredPeer? Tested { get; private set; }
    /// <summary>Null before any test, then whether the last one worked.</summary>
    public bool? TestOk { get; private set; }
    public string ShareStatus { get; private set; } = "";
    public string TestStatus { get; private set; } = "";
    public string PairStatus { get; private set; } = "";
    /// <summary>The six digits to compare while pairing.</summary>
    public string? Code { get; private set; }
    public bool CodeConfirmed { get; private set; }
    public LanSyncJob Job { get; private set; } = LanSyncJob.Load;

    public bool IsPaired => _client.IsPaired;
    public string? PairedName => _client.PairedName;
    public string? PairedUrl => _client.PairedUrl;
    /// <summary>This device keeps its data on a remote backend, which is a different feature (Remote API).</summary>
    public bool UsesServer => _client.UsesServer;
    public bool Idle => Job == LanSyncJob.None;
    public bool CanShare => Idle && (Info.Enabled || !IsPaired && !UsesServer);
    public bool CanTest => Idle;
    public bool CanCancel => Job is LanSyncJob.Find or LanSyncJob.Test or LanSyncJob.Pair;
    public bool CanPair => Idle && !IsPaired && !UsesServer && Devices.Count == 0 && Tested != null;
    public bool CanConfirmCode => Code != null && !CodeConfirmed;
    public bool CanSync => Idle && IsPaired;
    public bool CanReview => Idle && IsPaired && Conflicts > 0;

    public string Headline => UsesServer ? "This device uses a remote backend"
        : LanSyncText.Headline(IsPaired, PairedName, Info, Devices.Count);
    public bool Healthy => !UsesServer && (IsPaired || Info.Running);
    public string PairLabel => LanSyncText.PairButton(Tested?.Hello.InstanceName);
    public string PairHint =>
        IsPaired ? ""
        : UsesServer ? "To use LAN sync instead, switch to Local Only under Remote API and restart WorkOps."
        : Devices.Count > 0 ? "Nothing to do here: the other devices pair with this one from their own LAN sync page."
        : Info.Running && Tested == null ? "This device is ready. On the other device, open Settings → LAN sync, test the connection to this one and press Pair. A question then appears here."
        : LanSyncText.PairHint(false, Tested != null, Tested?.Hello.InstanceName) +
          (Tested != null && Info.Enabled ? $" This device then stops sharing, because {Tested.Hello.InstanceName} shares for both." : "");
    public string SyncText => IsPaired ? _client.Status : Info.Running ? LanSyncText.HostSync : LanSyncText.PairFirst;
    public string LastSyncText => !IsPaired ? "" : _client.LastSync is { } last ? $"Last sync: {LanSyncText.Ago(last, DateTime.UtcNow)} ({last.ToLocalTime():g})" : "Not synced yet";
    /// <summary>One paired device on the sharing side.</summary>
    public static string Describe(PeerDevice device) => $"{device.Name} ({PeerSyncClient.Platform(device.Platform)}) · " +
        (device.LastSyncUtc is { } last ? "last sync " + LanSyncText.Ago(last, DateTime.UtcNow) : "not synced yet");
    /// <summary>Addresses another device can type to reach this one.</summary>
    public string AddressText => PeerDiscoveryService.LocalAddresses() is { Count: > 0 } mine
        ? "This device: " + string.Join(" or ", mine.Select(a => $"{a}:{Info.Port}")) : "This device has no local network address.";

    private void Raise() { if (!_disposed) Changed?.Invoke(); }
    private void OnOutsideChange() => _ = Task.Run(RefreshAsync);

    /// <summary>Reads everything again. Never disturbs a running job.</summary>
    public async Task RefreshAsync()
    {
        if (_disposed) return;
        try
        {
            Info = await _manager.GetInfoAsync();
            Devices = await _manager.GetDevicesAsync();
            Counts = await _client.CountAsync();
            Conflicts = await _client.CountConflictsAsync();
        }
        catch (Exception ex) when (_disposed || ex is ObjectDisposedException) { return; }
        catch (Exception ex) { ShareStatus = "Could not read the LAN sync status: " + ex.Message; }
        Raise();
    }

    public async Task LoadAsync() { await Task.Run(RefreshAsync); if (Job == LanSyncJob.Load) { Job = LanSyncJob.None; Raise(); } }

    /// <summary>Runs one job at a time off the UI thread; a second press while busy does nothing.</summary>
    private async Task RunAsync(LanSyncJob job, Func<CancellationToken, Task> work)
    {
        CancellationTokenSource cts;
        lock (_gate)
        {
            if (_disposed || Job != LanSyncJob.None) return;
            Job = job; _job = cts = CancellationTokenSource.CreateLinkedTokenSource(_closed.Token);
        }
        Raise();
        try { await Task.Run(() => work(cts.Token)); }
        finally
        {
            lock (_gate) { _job = null; Job = LanSyncJob.None; }
            cts.Dispose();
            await Task.Run(RefreshAsync);
        }
    }

    public void Cancel() { lock (_gate) _job?.Cancel(); }

    public Task SetSharingAsync(bool enabled, string port, string name) => RunAsync(LanSyncJob.Share, async _ =>
    {
        try
        {
            if (!int.TryParse(port.Trim(), out var number)) throw new ArgumentException("Choose a port from 1024 to 65535.");
            ShareStatus = enabled ? "Turning on sharing…" : "Turning off sharing…"; Raise();
            await _manager.SetEnabledAsync(enabled, number, name);
            ShareStatus = "";
        }
        catch (Exception ex) { ShareStatus = "Not changed: " + ex.Message.Split(" (Parameter")[0]; }
    });

    public Task FindAsync() => RunAsync(LanSyncJob.Find, async ct =>
    {
        TestStatus = "Looking for WorkOps on this network…"; TestOk = null; Found = []; Raise();
        try
        {
            Found = await _client.FindAsync(ct);
            TestStatus = Found.Count == 0 ? LanSyncText.NothingFound
                : Found.Count == 1 ? "Found 1 device. Pick it to test the connection." : $"Found {Found.Count} devices. Pick one to test the connection.";
        }
        catch (OperationCanceledException) { TestStatus = "Search cancelled."; }
        catch (Exception ex) { PeerSyncLog.Error("find", "Search", ex); TestStatus = "Search failed: " + ex.Message; TestOk = false; }
    });

    public Task TestAsync(string address) => RunAsync(LanSyncJob.Test, async ct =>
    {
        Tested = null; TestOk = null; PairStatus = ""; TestStatus = $"Testing {address.Trim()}…"; Raise();
        try
        {
            var result = await Tester(address, ct);
            TestOk = result.Ok; TestStatus = result.Message;
            Tested = result.Ok ? result.Peer : null;
        }
        catch (OperationCanceledException) { TestStatus = "Test cancelled."; }
        catch (Exception ex) { PeerSyncLog.Error("test", "Test connection", ex); TestOk = false; TestStatus = "Test failed: " + ex.Message; }
    });

    /// <summary>The address was edited: the last test says nothing about the new one.</summary>
    public void ForgetTest()
    {
        if (!Idle || Tested == null && TestOk == null) return;
        Tested = null; TestOk = null; TestStatus = ""; Raise();
    }

    public Task PairAsync()
    {
        if (!CanPair || Tested is not { } peer) return Task.CompletedTask;
        return RunAsync(LanSyncJob.Pair, async ct =>
        {
            var match = _codesMatch = new(TaskCreationOptions.RunContinuationsAsynchronously);
            CodeConfirmed = false;
            try
            {
                await PeerPairingFlow.RunAsync(_manager, _client, peer, code => { Code = code; Raise(); },
                    status => { PairStatus = status; Raise(); }, match.Task, ct);
            }
            catch (Exception ex) { PairStatus = PeerPairingFlow.Explain(ex, peer); }
            finally { Code = null; CodeConfirmed = false; _codesMatch = null; }
        });
    }

    /// <summary>The person here says both screens show the same digits.</summary>
    public void ConfirmCode()
    {
        if (!CanConfirmCode) return;
        CodeConfirmed = true; _codesMatch?.TrySetResult(); Raise();
    }

    public Task UnpairAsync() => RunAsync(LanSyncJob.Change, async _ =>
    {
        try { await _client.UnpairAsync(); Tested = null; TestOk = null; TestStatus = ""; PairStatus = "Unpaired. Your items stay on both devices."; }
        catch (Exception ex) { PairStatus = "Could not unpair: " + ex.Message; }
    });

    public Task RemoveDeviceAsync(PeerDevice device) => RunAsync(LanSyncJob.Change, async _ =>
    {
        try { await _manager.RemoveDeviceAsync(device.Id); PairStatus = $"{device.Name} can no longer sync with this device."; }
        catch (Exception ex) { PairStatus = $"Could not remove {device.Name}: {ex.Message}"; }
    });

    public Task SyncAsync() => !IsPaired ? Task.CompletedTask : RunAsync(LanSyncJob.Sync, _ => _client.SyncNowAsync());

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _client.StatusChanged -= Raise; _manager.Pairing.Changed -= OnOutsideChange; _manager.ChangesReceived -= OnOutsideChange; _manager.DevicesChanged -= OnOutsideChange;
        _closed.Cancel(); // Leaving the page while pairing takes the question off the other screen too.
    }
}
