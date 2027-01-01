using System.Runtime.InteropServices;
using Microsoft.Extensions.DependencyInjection;
using WinWork.Core.Interfaces;
using WinWork.Core.PeerSync;
using WinWork.Core.Services;

namespace WinWork.Core.FileSharing;

/// <summary>
/// File sharing for one WorkOps, used by the Windows and Mac apps alike: sending to a device, the shelf and the shared
/// folder. Works over the LAN sync pairing, whichever of the two roles this device has, and follows it when it changes.
/// Off until somebody turns it on, on each device.
/// </summary>
public sealed class FileShareService : IDisposable
{
    public const string EnabledKey = "PeerSync.Files.Enabled";
    public const string ReceiveFolderKey = "PeerSync.Files.ReceiveFolder";
    public const string FolderEnabledKey = "PeerSync.Files.FolderEnabled";
    public const string FolderPathKey = "PeerSync.Files.FolderPath";
    public const string ChatSoundsKey = "PeerSync.Chat.Sounds", ChatNotificationsKey = "PeerSync.Chat.Notifications", ChatOpensKey = "PeerSync.Chat.Opens";
    private static readonly TimeSpan LookEvery = TimeSpan.FromMinutes(1);
    private readonly FileSharePaths _paths;
    private readonly PeerSyncManager _manager;
    private readonly PeerSyncClient _client;
    private readonly PeerSyncHost _host;
    private readonly IStorageConfiguration _config;
    private readonly ISecretStorage _secrets;
    private readonly IServiceScopeFactory _scopes;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly SemaphoreSlim _wake = new(0);
    private readonly CancellationTokenSource _closed = new();
    private FileLink? _link;
    private (string Url, string Fingerprint, string Id)? _linkedTo;
    private FilePeer? _lastHost;
    private IReadOnlyList<FilePeer> _lastOthers = [];
    private SharedFolder? _folder;
    private DateTime _lastLook, _lastPrune, _lastSearch;
    private Task? _loop;
    private int _disposed;

    public FileShareService(FileSharePaths paths, PeerSyncManager manager, PeerSyncClient client, PeerSyncHost host,
        IStorageConfiguration config, ISecretStorage secrets, IServiceScopeFactory scopes)
    {
        _paths = paths; _manager = manager; _client = client; _host = host; _config = config; _secrets = secrets; _scopes = scopes;
        Engine = new(paths);
        // Without its history the chat can't work, but files still can.
        try { Chat = new(Engine); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ChatProblem = ex.Message; PeerSyncLog.Error("chat", "Starting the chat", ex); }
        Hub = new(Engine, chat: Chat);
        if (Chat != null) Chat.Changed += Raise;
        Alerts = new(Engine, Chat);
        host.MapFiles = app => FileRoutes.Map(app, Hub, ctx => host.DeviceFor(ctx.Request.Headers["X-WorkOps-Api-Key"].ToString()));
        Engine.Changed += Raise; Hub.Changed += Raise;
        manager.DevicesChanged += Wake; manager.Pairing.Changed += Wake; client.StatusChanged += Wake;
    }

    public FileEngine Engine { get; }
    /// <summary>The chat between the computers; null when its history can't be opened, and then <see cref="ChatProblem"/> says why.</summary>
    public ChatEngine? Chat { get; }
    public string? ChatProblem { get; }
    /// <summary>The notifications and sounds of the chat, and of files that arrive without it.</summary>
    public ChatAlerts Alerts { get; }
    internal FileHub Hub { get; }
    /// <summary>Raised (on any thread, often) when what a page shows has changed.</summary>
    public event Action? Changed;
    public bool Enabled { get; private set; }
    public bool FolderEnabled { get; private set; }
    public string FolderPath { get; private set; } = "";
    public string? FolderProblem { get; private set; }
    private void Raise() => Changed?.Invoke();
    private void Wake() { if (_disposed == 0 && _wake.CurrentCount == 0) _wake.Release(); }

    // ---- Lifetime -------------------------------------------------------------------------------------

    /// <summary>Reads the settings and starts following the pairing. Call before LAN sync starts sharing.</summary>
    public async Task StartAsync()
    {
        using (var scope = _scopes.CreateScope())
        {
            var settings = scope.ServiceProvider.GetRequiredService<ISettingsService>();
            Enabled = await settings.GetSettingAsync<bool>(EnabledKey) ?? false;
            FolderEnabled = await settings.GetSettingAsync<bool>(FolderEnabledKey) ?? false;
            Alerts.Sounds = await settings.GetSettingAsync<bool>(ChatSoundsKey) ?? true; Alerts.Notifications = await settings.GetSettingAsync<bool>(ChatNotificationsKey) ?? true;
            Alerts.Opens = await settings.GetSettingAsync<bool>(ChatOpensKey) ?? true;
            FolderPath = await settings.GetSettingAsync(FolderPathKey) is { Length: > 0 } folder ? folder : _paths.Folder;
            if (await settings.GetSettingAsync(ReceiveFolderKey) is { Length: > 0 } receive)
                try { Engine.ReceiveFolder = receive; } catch (ArgumentException) { } // Falls back to Downloads.
        }
        _loop ??= Task.Run(LoopAsync);
    }

    private async Task LoopAsync()
    {
        while (!_closed.IsCancellationRequested)
        {
            try { await FollowAsync(); }
            catch (Exception ex) when (ex is not OperationCanceledException) { PeerSyncLog.Error("files", "File sharing", ex); }
            try { await _wake.WaitAsync(TimeSpan.FromSeconds(4), _closed.Token); } catch (OperationCanceledException) { return; }
        }
    }

    /// <summary>Takes the role the LAN sync pairing gives this device now: hub, paired device, or neither.</summary>
    internal async Task FollowAsync()
    {
        await _gate.WaitAsync(_closed.Token);
        try
        {
            OpenFolder();
            if (Enabled && _host.IsRunning)
            {
                await UnlinkAsync();
                var info = await _manager.GetInfoAsync();
                Hub.Me = new(info.InstanceId, info.InstanceName, RuntimeInformation.RuntimeIdentifier, true);
                Hub.SetDevices(await _manager.GetDevicesAsync());
                Hub.Folder = _folder; Hub.Enabled = true; Hub.Tick();
                Engine.ForgetPeers(Hub.Knows); Chat?.ForgetPeers(Hub.Knows);
            }
            else
            {
                Hub.Enabled = false; Hub.Folder = null;
                if (Enabled && _client.IsPaired) await LinkAsync(); else await UnlinkAsync();
            }
            await LookAfterAsync();
        }
        finally { _gate.Release(); }
    }

    private async Task LinkAsync()
    {
        var to = (_config.ApiBaseUrl ?? "", _config.PeerFingerprint ?? "", _config.PeerInstanceId ?? "");
        if (_link == null || _linkedTo != to)
        {
            await UnlinkAsync();
            if (_lastHost?.Id != to.Item3) (_lastHost, _lastOthers) = ReadLastSeen(to.Item3);
            if (await _secrets.RetrieveAsync(PeerSyncManager.CredentialKey(to.Item3)) is not { Length: > 0 } key) return;
            var link = new FileLink(Engine, new(to.Item1, to.Item2, key, _client.PairedName ?? "the paired device"), (await _manager.GetInfoAsync()).InstanceName, Chat);
            link.Changed += Raise; link.Lost += LookForMoved;
            _link = link; _linkedTo = to; link.Start();
        }
        _link.SetFolder(_folder);
        if (_link.Snapshot is { } snapshot)
        {
            var news = _lastHost?.Id != snapshot.Host.Id || _lastHost.Name != snapshot.Host.Name || !_lastOthers.Select(o => (o.Id, o.Name)).SequenceEqual(snapshot.Others.Select(o => (o.Id, o.Name)));
            _lastHost = snapshot.Host; _lastOthers = snapshot.Others;
            if (news) WriteLastSeen(new(snapshot.Host, snapshot.Others));
            bool Known(string id) => id == snapshot.Host.Id || snapshot.Others.Any(o => o.Id == id);
            Engine.ForgetPeers(Known); Chat?.ForgetPeers(Known);
        }
    }

    // Who else is paired is only known from the sharing device. Kept, so people can write to them after a restart while it is off.
    private sealed record LastSeen(FilePeer Host, IReadOnlyList<FilePeer> Others);
    private string LastSeenFile => Path.Combine(_paths.Data, "devices.json");

    private (FilePeer? Host, IReadOnlyList<FilePeer> Others) ReadLastSeen(string hostId)
    {
        try
        {
            if (File.Exists(LastSeenFile) && System.Text.Json.JsonSerializer.Deserialize<LastSeen>(File.ReadAllText(LastSeenFile)) is { Host: { } host, Others: { } others } && host.Id == hostId) return (host, others);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { PeerSyncLog.Error("files", "Reading the last seen devices", ex); }
        return (null, []);
    }

    private void WriteLastSeen(LastSeen seen)
    {
        try { PrivateFolders.WriteAll(LastSeenFile, System.Text.Json.JsonSerializer.Serialize(seen)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { PeerSyncLog.Error("files", "Saving the last seen devices", ex); }
    }

    private async Task UnlinkAsync()
    {
        if (_link is not { } link) return;
        _link = null; _linkedTo = null;
        link.Changed -= Raise; link.Lost -= LookForMoved;
        await link.DisposeAsync();
        Raise();
    }

    /// <summary>A router may have given the sharing device a new address. Searching is slow, so at most every five minutes.</summary>
    private void LookForMoved()
    {
        if (_link?.State != FileLinkState.Unreachable || DateTime.UtcNow - _lastSearch < TimeSpan.FromMinutes(5)) return;
        _lastSearch = DateTime.UtcNow;
        _ = Task.Run(async () =>
        {
            try { if (await _client.FollowMovedPeerAsync()) Wake(); }
            catch (Exception ex) { PeerSyncLog.Error("files", "Looking for the paired device", ex); }
        });
    }

    private void OpenFolder()
    {
        var want = Enabled && FolderEnabled ? FolderPath : null;
        if (_folder != null && _folder.Root != (want == null ? null : Path.TrimEndingDirectorySeparator(Path.GetFullPath(want)))) CloseFolder();
        if (want == null || _folder != null) { if (want == null) FolderProblem = null; return; }
        try { _folder = SharedFolder.Open(want, _paths.Data, create: false); FolderProblem = null; _lastLook = _lastPrune = default; Raise(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        { if (FolderProblem != ex.Message) { FolderProblem = ex.Message; Raise(); } }
    }

    private void CloseFolder()
    {
        if (_folder is not { } folder) return;
        _folder = null;
        Hub.Folder = null; _link?.SetFolder(null);
        folder.Dispose();
    }

    private async Task LookAfterAsync()
    {
        if (_folder is not { } folder) return;
        if (DateTime.UtcNow - _lastLook > LookEvery)
        {
            _lastLook = DateTime.UtcNow;
            // Some drives don't report changes, so look now and then anyway. Never waits: the first look reads every file.
            _ = Task.Run(async () =>
            {
                try { await folder.ScanAsync(); if (FolderProblem != null) { FolderProblem = null; Raise(); } }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { if (FolderProblem != ex.Message) { FolderProblem = ex.Message; Raise(); } }
                catch (ObjectDisposedException) { }
            });
        }
        if (DateTime.UtcNow - _lastPrune > TimeSpan.FromHours(12))
        {
            _lastPrune = DateTime.UtcNow;
            await Task.Run(() =>
            {
                try { folder.PruneTrash(DateTime.Today); Engine.Partials.Prune(DateTime.UtcNow); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { PeerSyncLog.Error("folder", "Emptying the trash", ex); }
            });
        }
    }

    // ---- Settings -------------------------------------------------------------------------------------

    private async Task SaveAsync(string key, string value)
    {
        using var scope = _scopes.CreateScope();
        if (!await scope.ServiceProvider.GetRequiredService<ISettingsService>().SetSettingAsync(key, value)) throw new IOException("The setting could not be saved.");
    }

    /// <summary>Sounds and notifications of the whole chat, and whether it opens by itself, on this computer only.</summary>
    public async Task SetChatSoundsAsync(bool on) { await SaveAsync(ChatSoundsKey, on ? "true" : "false"); Alerts.Sounds = on; Raise(); }
    public async Task SetChatNotificationsAsync(bool on) { await SaveAsync(ChatNotificationsKey, on ? "true" : "false"); Alerts.Notifications = on; Raise(); }
    public async Task SetChatOpensAsync(bool on) { await SaveAsync(ChatOpensKey, on ? "true" : "false"); Alerts.Opens = on; Raise(); }

    /// <summary>Lets paired devices send files here, and this one send to them.</summary>
    public async Task SetEnabledAsync(bool enabled)
    {
        await SaveAsync(EnabledKey, enabled ? "true" : "false");
        Enabled = enabled; await FollowAsync(); Raise();
    }

    public async Task SetReceiveFolderAsync(string folder)
    {
        FileEngine.CheckFolder(folder);
        Directory.CreateDirectory(folder);
        await SaveAsync(ReceiveFolderKey, folder);
        Engine.ReceiveFolder = folder; Raise();
    }

    /// <summary>Turns the shared folder on or off here, and says which folder it is. Files never leave the disk by this.</summary>
    public async Task SetFolderAsync(bool enabled, string? path = null)
    {
        path = string.IsNullOrWhiteSpace(path) ? FolderPath : path;
        if (enabled) await Task.Run(() => SharedFolder.Open(path, _paths.Data, create: true).Dispose()); // Says what is wrong before anything is saved.
        await SaveAsync(FolderPathKey, path);
        await SaveAsync(FolderEnabledKey, enabled ? "true" : "false");
        FolderPath = path; FolderEnabled = enabled; FolderProblem = null;
        await FollowAsync(); Raise();
    }

    // ---- What a page does -----------------------------------------------------------------------------

    /// <summary>The devices files can go to. A device that is off is listed too: files wait for it.</summary>
    public IReadOnlyList<FilePeer> Peers()
    {
        if (!Enabled) return [];
        if (_host.IsRunning) return Hub.Peers();
        if (!_client.IsPaired) return [];
        // A sharing device without the chat can't pass messages on either.
        if (_link?.Snapshot is { } now) return now.Chat != null ? [now.Host, .. now.Others] : [now.Host with { Chat = false }, .. now.Others.Select(o => o with { Chat = false })];
        return [(_lastHost ?? new(_config.PeerInstanceId!, _client.PairedName ?? "The paired device", "", false)) with { Online = false },
            .. _lastOthers.Select(o => o with { Online = false })];
    }

    /// <summary>Sends files to one device. They show in the chat with it too.</summary>
    public Task<int> SendAsync(IEnumerable<string> paths, FilePeer to) =>
        !Enabled ? throw new InvalidOperationException(FileShareText.TurnOnFirst)
        : Chat is { } chat ? chat.SendFilesAsync(to.Id, paths.ToArray(), [to]) : Engine.SendAsync(paths, to);

    /// <summary>The computers a conversation goes to now. A message to all, or to a group, leaves blocked ones out.</summary>
    public IReadOnlyList<FilePeer> PeersOf(string conversation)
    {
        if (conversation == ChatEngine.Everyone) return Peers().Where(p => Chat?.IsBlocked(p.Id) != true).ToArray();
        return Chat?.Group(conversation) is { } group ? Chat.Reached(group, Peers()) : Peers().Where(p => p.Id == conversation).ToArray();
    }
    /// <summary>What the chat's words depend on: who is connected, and through whom.</summary>
    public ChatAround ChatAround()
    {
        var paired = !_host.IsRunning && _client.IsPaired;
        return new(Peers(), paired ? _link?.Snapshot?.Host.Name ?? _client.PairedName : null, paired ? _config.PeerInstanceId : null, Chat?.GivenNames() ?? new Dictionary<string, string>(), id => Chat?.IsBlocked(id) == true);
    }

    /// <summary>What other devices have on their shelves, as far as they are on.</summary>
    public IReadOnlyList<ShelfEntry> OthersShelves() => !Enabled ? [] : _host.IsRunning ? Hub.OthersShelves() : _link?.Snapshot?.Shelf ?? [];

    public Task TakeAsync(ShelfEntry entry)
    {
        if (Chat?.IsBlocked(entry.OwnerId) == true) throw new InvalidOperationException($"You blocked {entry.OwnerName}. Unblock it in {ChatText.Title} first.");
        if (_host.IsRunning) { Hub.Take(entry); return Task.CompletedTask; }
        return _link is { } link ? link.TakeAsync(entry.Id) : throw new InvalidOperationException(FileShareText.NotConnected);
    }

    public void AnswerHeldDeletes(bool delete) => _link?.AnswerHeldDeletes(delete);
    /// <summary>Looks at the shared folder now instead of within a minute.</summary>
    public void CheckFolderNow() { _lastLook = default; _link?.WakeFolder(); Wake(); }
    public string? FolderTrash => _folder?.TrashFolder;

    public string StatusText => FileShareText.Status(Enabled, _host.IsRunning, _client.IsPaired, Peers(), _link?.State, _client.PairedName);
    public FolderReport? LastFolderReport => _link?.LastFolder;
    public string FolderText => FileShareText.Folder(Enabled && FolderEnabled, FolderProblem ?? _link?.FolderProblem, _host.IsRunning, _client.PairedName,
        _link?.Snapshot is { } snapshot ? snapshot.Folder != null : null, _link?.FolderProgress, _link?.LastFolder);

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _manager.DevicesChanged -= Wake; _manager.Pairing.Changed -= Wake; _client.StatusChanged -= Wake;
        _closed.Cancel();
        // Off the UI thread, so a window's own work is never waited for while the app exits.
        Task.Run(async () => { if (_loop != null) await _loop.ConfigureAwait(false); if (_link != null) await _link.DisposeAsync().ConfigureAwait(false); }).Wait(TimeSpan.FromSeconds(5));
        Alerts.Dispose(); Hub.Dispose(); _folder?.Dispose(); Chat?.Dispose(); Engine.Dispose();
    }
}
