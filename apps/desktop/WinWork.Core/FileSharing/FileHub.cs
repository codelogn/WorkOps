using WinWork.Core.PeerSync;

namespace WinWork.Core.FileSharing;

/// <summary>
/// File sharing on the device that shares its library. Paired devices only ever connect to this one, so everything
/// goes through here: they upload to it, fetch what it has for them, and hold a request open to hear about news at once.
/// A file from one paired device to another is kept here until the other one takes it.
/// Who is asking always comes from the device's own key, never from what a request says.
/// </summary>
public sealed class FileHub : IDisposable
{
    public static readonly TimeSpan OnlineFor = TimeSpan.FromSeconds(12);
    public static readonly TimeSpan KeepRelayed = TimeSpan.FromDays(7);
    private readonly FileEngine _engine;
    private readonly TimeProvider _clock;
    private readonly object _gate = new();
    private readonly Dictionary<string, Visitor> _visitors = new(StringComparer.Ordinal);
    private readonly List<ShelfWantFrom> _wanted = [];
    private readonly Dictionary<string, Relayed> _relayed = new(StringComparer.Ordinal);
    private readonly Dictionary<string, FileOffer> _passing = new(StringComparer.Ordinal); // Uploads meant for another device.
    private readonly string _relayFolder;
    private readonly PartialFiles _relayParts;
    private TaskCompletionSource _news = new(TaskCreationOptions.RunContinuationsAsynchronously);
    // Never starts at the same number twice, so a device can't mistake a restarted hub for one with no news.
    private long _revision = DateTime.UtcNow.Ticks;
    private IReadOnlyList<PeerDevice> _devices = [];
    private readonly ChatEngine? _chat;
    private DateTimeOffset _receiptsLooked;

    private sealed class Visitor { public DateTimeOffset Seen; public int Waiting; public IReadOnlyList<ShelfEntry> Shelf = []; public bool Online; public int Chat; }
    private sealed record ShelfWantFrom(string OwnerId, string EntryId, string ForId);
    private sealed record Relayed(FileOffer Offer, string Path, DateTimeOffset Since);

    /// <param name="chat">The chat, or null to answer like a WorkOps without one.</param>
    public FileHub(FileEngine engine, TimeProvider? clock = null, ChatEngine? chat = null)
    {
        _engine = engine; _clock = clock ?? TimeProvider.System; _chat = chat;
        _relayFolder = Path.Combine(engine.Paths.Data, "passing-on");
        _relayParts = new(Path.Combine(_relayFolder, "arriving"));
        engine.WorkAdded += News; engine.ShelfChanged += News;
        if (chat != null) chat.WorkAdded += News;
        LoadRelayed();
    }

    /// <summary>File sharing is switched on here.</summary>
    public bool Enabled { get => _enabled; set { if (_enabled == value) return; _enabled = value; if (value) _chat?.SetRole(null); News(); } }
    private volatile bool _enabled;
    /// <summary>This device, as the others see it.</summary>
    public FilePeer Me { get; set; } = new("", "", "", true);
    /// <summary>The shared folder on this device, when it is on.</summary>
    public SharedFolder? Folder
    {
        get => _folder;
        set
        {
            if (ReferenceEquals(_folder, value)) return;
            if (_folder != null) _folder.Changed -= News;
            _folder = value;
            if (value != null) value.Changed += News;
            News();
        }
    }
    private volatile SharedFolder? _folder;
    /// <summary>Raised (on any thread) when a device came, went or changed its shelf.</summary>
    public event Action? Changed;

    /// <summary>The devices allowed to connect. A removed device loses what was waiting for it.</summary>
    public void SetDevices(IReadOnlyList<PeerDevice> devices)
    {
        List<Relayed> lost;
        lock (_gate)
        {
            if (_devices.Select(d => (d.Id, d.Name)).SequenceEqual(devices.Select(d => (d.Id, d.Name)))) { _devices = devices; return; }
            _devices = devices;
            foreach (var id in _visitors.Keys.Where(id => !Knows(id)).ToArray()) _visitors.Remove(id);
            lost = _relayed.Values.Where(r => !Knows(r.Offer.ToId)).ToList();
        }
        foreach (var relay in lost) { Forget(relay.Offer.Id); _chat?.NoteRelayed(relay.Offer, "That computer is no longer paired."); }
        _chat?.DropPassing(Knows);
        News();
    }

    public bool Knows(string id) { lock (_gate) return _devices.Any(d => d.Id == id); }

    /// <summary>The devices files can go to from here.</summary>
    public IReadOnlyList<FilePeer> Peers() { lock (_gate) return _devices.Select(Describe).ToArray(); }
    private FilePeer Describe(PeerDevice device) => new(device.Id, device.Name, device.Platform, IsOnline(device.Id),
        _visitors.TryGetValue(device.Id, out var v) ? v.Chat >= 1 : null, v?.Chat ?? 0);
    private bool IsOnline(string id) => _visitors.TryGetValue(id, out var v) && (v.Waiting > 0 || _clock.GetUtcNow() - v.Seen < OnlineFor);

    /// <summary>What the other devices have on their shelves.</summary>
    public IReadOnlyList<ShelfEntry> OthersShelves() { lock (_gate) return ShelvesExcept(null); }
    private ShelfEntry[] ShelvesExcept(string? id) => _devices.Where(d => d.Id != id && IsOnline(d.Id))
        .SelectMany(d => _visitors[d.Id].Shelf.Select(s => s with { OwnerId = d.Id, OwnerName = d.Name })).ToArray();

    /// <summary>The person here wants something from another device's shelf.</summary>
    public void Take(ShelfEntry entry) => Want(entry, Me.Id);

    private void Want(ShelfEntry entry, string forId)
    {
        lock (_gate)
        {
            _wanted.RemoveAll(w => w.EntryId == entry.Id && w.ForId == forId);
            if (_wanted.Count < 1000) _wanted.Add(new(entry.OwnerId, entry.Id, forId));
        }
        News();
    }

    /// <summary>Something changed: answers every open poll, and refreshes the page here.</summary>
    internal void News()
    {
        TaskCompletionSource news;
        lock (_gate) { _revision++; news = _news; _news = new(TaskCreationOptions.RunContinuationsAsynchronously); }
        news.TrySetResult();
        Changed?.Invoke();
    }

    /// <summary>Notices devices that went quiet, and drops what nobody fetched for a week. Call every few seconds.</summary>
    public void Tick()
    {
        var changed = false;
        List<Relayed> old;
        lock (_gate)
        {
            foreach (var (id, visitor) in _visitors)
                if (visitor.Online != IsOnline(id)) { visitor.Online = !visitor.Online; changed = true; }
            old = _relayed.Values.Where(r => _clock.GetUtcNow() - r.Since > KeepRelayed).ToList();
        }
        foreach (var relay in old) { Forget(relay.Offer.Id); _chat?.NoteRelayed(relay.Offer, $"It wasn't fetched for {KeepRelayed.Days} days."); }
        if (_chat != null && _clock.GetUtcNow() - _receiptsLooked > TimeSpan.FromHours(6)) { _receiptsLooked = _clock.GetUtcNow(); _chat.DropOldReceipts(); }
        if (changed || old.Count > 0) News();
    }

    // ---- Answers to paired devices. "from" is the device whose key was used. ----------------------------

    internal async Task<FileSnapshot> PollAsync(PeerDevice from, FilePoll poll, CancellationToken ct)
    {
        var shelf = (poll.Shelf ?? []).Where(s => PartialFiles.IsId(s.Id) && s.Size >= 0).Take(200)
            .Select(s => s with { Name = SharedNames.Clean(s.Name), OwnerId = "", OwnerName = "" }).ToArray();
        var news = false;
        lock (_gate)
        {
            if (!_visitors.TryGetValue(from.Id, out var visitor)) _visitors[from.Id] = visitor = new();
            news = !visitor.Online || !visitor.Shelf.SequenceEqual(shelf) || visitor.Chat != (poll.Chat ?? 0);
            visitor.Seen = _clock.GetUtcNow(); visitor.Waiting++; visitor.Shelf = shelf; visitor.Online = true; visitor.Chat = poll.Chat ?? 0;
        }
        try
        {
            if (news) News();
            var wait = TimeSpan.FromSeconds(Math.Clamp(poll.WaitSeconds, 0, 30));
            Task next; bool same;
            lock (_gate) { next = _news.Task; same = poll.Since == _revision; }
            if (same && wait > TimeSpan.Zero)
                try { await next.WaitAsync(wait, _clock, ct); } catch (TimeoutException) { }
            return Snapshot(from, poll.Chat >= 1);
        }
        finally { lock (_gate) if (_visitors.TryGetValue(from.Id, out var visitor)) { visitor.Waiting--; visitor.Seen = _clock.GetUtcNow(); } }
    }

    private FileSnapshot Snapshot(PeerDevice from, bool chats)
    {
        // Read before the revision, so news that comes in between answers the next poll at once.
        long revision; lock (_gate) revision = _revision;
        var chat = chats && _chat != null ? ChatFor(_chat, from) : null;
        var own = _engine.ReadyFor(id => id == from.Id).Take(100)
            .Select(j => new FileOffer(j.Id, j.Name, j.Size, j.Sha256!, j.ModifiedUtc, j.Batch, j.PeerId, Me.Id, Me.Name)).ToArray();
        var mine = _engine.ShelfEntries().Select(s => s with { OwnerId = Me.Id, OwnerName = Me.Name });
        lock (_gate)
            return new(revision, from.Id, Me with { Chat = _chat != null, ChatVersion = _chat != null ? ChatEngine.Version : 0 }, _devices.Where(d => d.Id != from.Id).Select(Describe).ToArray(),
                [.. own, .. _relayed.Values.Where(r => r.Offer.ToId == from.Id).Select(r => r.Offer)],
                [.. mine, .. ShelvesExcept(from.Id)],
                _wanted.Where(w => w.OwnerId == from.Id).Select(w => new ShelfWant(w.EntryId, w.ForId)).ToArray(),
                Folder is { } folder ? new(folder.Id, folder.Revision) : null, chat);
    }

    // ---- Chat: posts for this device, and passing on to others ------------------------------------------

    private ChatNews ChatFor(ChatEngine chat, PeerDevice to)
    {
        try
        {
            var posts = new List<ChatPost>(); var room = 400_000; // Characters: a few long messages at a time.
            foreach (var post in chat.OutboxFor(to.Id, 100).Select(p => p with { FromId = Me.Id, FromName = Me.Name }).Concat(chat.PassingFor(to.Id, 100)))
            {
                if (posts.Count > 0 && (room -= post.Text?.Length ?? 0) < 0) break;
                posts.Add(post);
            }
            return new(posts, chat.ReceiptsFor(to.Id, 500));
        }
        catch (IOException ex) { PeerSyncLog.Error("chat", "Reading what waits for " + to.Name, ex); return new([], []); } // Files still go.
    }

    /// <summary>A device sends a message, to this one or to another.</summary>
    internal ChatAnswer ChatSend(PeerDevice from, ChatPost post)
    {
        if (_chat == null) throw new FileRefusedException("Chat isn't available on that computer.");
        post = ChatEngine.Check(post, from);
        if (post.ToId == Me.Id) { _chat.Receive(post); return new(Delivered: true); }
        if (post.ToId == from.Id || !Knows(post.ToId)) throw new FileRefusedException("That computer is no longer paired.", gone: true);
        _chat.PassOn(post); News();
        return new(Delivered: false);
    }

    /// <summary>A device has stored these posts and read these receipts.</summary>
    internal void ChatTaken(PeerDevice from, ChatTaken taken)
    {
        if (_chat == null) return;
        foreach (var id in taken.Posts ?? []) if (!_chat.Sent(id, delivered: true, peer: from.Id)) _chat.Passed(id, from.Id);
        foreach (var receipt in taken.Receipts ?? []) _chat.DropReceipt(from.Id, receipt);
        foreach (var id in taken.Refused ?? []) if (!_chat.Refused(id, from.Id)) _chat.Passed(id, from.Id, FileEngine.Blocked);
        News();
    }

    /// <summary>A device asks for something on a shelf here or on another device.</summary>
    internal async Task TakeAsync(PeerDevice from, string entryId)
    {
        if (_engine.Shelf().Any(s => s.Id == entryId) && _engine.IsBlocked(from.Id)) throw new PeerBlockedException(FileEngine.Blocked);
        if (_engine.Shelf().Any(s => s.Id == entryId)) { await _engine.AnswerAsync(entryId, Describe(from)); return; }
        ShelfEntry? entry;
        lock (_gate) entry = ShelvesExcept(from.Id).FirstOrDefault(s => s.Id == entryId);
        if (entry == null) throw new FileRefusedException("It isn't on the shelf any more, or that device is off.", gone: true);
        Want(entry, from.Id);
    }

    /// <summary>The owner of a shelf entry is sending it.</summary>
    internal void Answered(PeerDevice from, ShelfWant want) { lock (_gate) _wanted.RemoveAll(w => w.OwnerId == from.Id && w.EntryId == want.EntryId && w.ForId == want.ForId); }

    internal async Task<FileProgress> BeginUploadAsync(PeerDevice from, FileOffer offer, CancellationToken ct)
    {
        offer = offer with { FromId = from.Id, FromName = from.Name };
        if (offer.ToId == Me.Id) return await _engine.BeginReceiveAsync(offer, ct);
        if (offer.ToId == from.Id || !Knows(offer.ToId)) throw new FileRefusedException("That device isn't paired any more.", gone: true);
        offer = offer with { Name = FileEngine.CheckOffer(offer) };
        lock (_gate)
        {
            if (_relayed.TryGetValue(offer.Id, out var relay)) return relay.Offer.FromId == from.Id ? new(offer.Size, Done: true) : throw new ArgumentException("Invalid file details.");
            if (_passing.TryGetValue(offer.Id, out var other) && other.FromId != from.Id) throw new ArgumentException("Invalid file details.");
        }
        var have = await _relayParts.BeginAsync(offer.Id, offer.Size, offer.Sha256, ct);
        lock (_gate) _passing[offer.Id] = offer;
        return new(have);
    }

    internal async Task<FileProgress> UploadAsync(PeerDevice from, string id, long offset, Stream body, CancellationToken ct)
    {
        if (IsPassing(from, id)) return new(await _relayParts.AppendAsync(id, offset, body, null, ct));
        RequireFrom(from, id);
        return new(await _engine.ReceiveAsync(id, offset, body, ct));
    }

    internal async Task FinishUploadAsync(PeerDevice from, string id, CancellationToken ct)
    {
        if (!IsPassing(from, id)) { RequireFrom(from, id); await _engine.FinishReceiveAsync(id, ct); return; }
        FileOffer offer;
        lock (_gate) offer = _passing[id];
        var path = Path.Combine(_relayFolder, id + ".file");
        await _relayParts.FinishAsync(id, half => { File.Move(half, path, overwrite: true); return true; }, ct);
        lock (_gate) { _passing.Remove(id); _relayed[id] = new(offer, path, _clock.GetUtcNow()); }
        SaveRelayed(); News();
    }

    private bool IsPassing(PeerDevice from, string id) { lock (_gate) return _passing.TryGetValue(id, out var offer) && offer.FromId == from.Id; }
    /// <summary>One paired device can't touch another one's transfer, even if it learned its id.</summary>
    private void RequireFrom(PeerDevice from, string id)
    {
        if (_engine.Job(id) is not { Incoming: true } job || job.PeerId != from.Id) throw new FileRefusedException("This transfer is over.", gone: true);
    }

    internal async Task StopUploadAsync(PeerDevice from, string id)
    {
        if (IsPassing(from, id)) { lock (_gate) _passing.Remove(id); await _relayParts.DropAsync(id); }
        else if (_engine.Job(id) is { Incoming: true } job && job.PeerId == from.Id) _engine.Withdraw(id);
        else
        {
            bool relayed;
            lock (_gate) relayed = _relayed.TryGetValue(id, out var relay) && relay.Offer.FromId == from.Id;
            if (relayed) { Forget(id); News(); }
        }
    }

    /// <summary>Opens a file this device has for <paramref name="to"/>, from <paramref name="offset"/>.</summary>
    internal (Stream Content, long Size, bool Own) Open(PeerDevice to, string id, long offset)
    {
        Relayed? relay;
        lock (_gate) _relayed.TryGetValue(id, out relay);
        if (relay != null && relay.Offer.ToId == to.Id)
        {
            var file = new FileStream(relay.Path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.Asynchronous);
            file.Seek(Math.Min(offset, file.Length), SeekOrigin.Begin);
            return (file, relay.Offer.Size, false);
        }
        if (_engine.Job(id) is not { Incoming: false, IsOver: false, Sha256: not null } job || job.PeerId != to.Id)
            throw new FileRefusedException("The sender stopped it.", gone: true);
        try { return (_engine.OpenOutgoing(job, offset), job.Size, true); }
        catch (FileRefusedException ex) { _engine.Finish(id, ex.Message); News(); throw; }
    }

    internal void Sent(string id, long moved) => _engine.Progress(id, moved);
    internal void Interrupted(string id) => _engine.Pause(id);

    /// <summary>The receiving device has the whole file, or can't take it.</summary>
    internal void Received(PeerDevice to, string id, FileOutcome outcome)
    {
        FileOffer? relayed;
        lock (_gate) relayed = _relayed.TryGetValue(id, out var relay) && relay.Offer.ToId == to.Id ? relay.Offer : null;
        if (relayed != null) { Forget(id); _chat?.NoteRelayed(relayed, outcome.Ok ? null : Trim(outcome.Error)); }
        else if (_engine.Job(id) is { Incoming: false } job && job.PeerId == to.Id) _engine.Finish(id, outcome.Ok ? null : Trim(outcome.Error));
        News();
    }
    internal static string Trim(string? text) => string.IsNullOrWhiteSpace(text) ? "The other device couldn't save it." : text.Length > 300 ? text[..300] : text;

    // ---- Files waiting here for another device ---------------------------------------------------------

    private string RelayList => Path.Combine(_relayFolder, "list.json");

    private void Forget(string id)
    {
        Relayed? relay;
        lock (_gate) _relayed.Remove(id, out relay);
        if (relay == null) return;
        try { File.Delete(relay.Path); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        SaveRelayed();
    }

    private void SaveRelayed()
    {
        try { lock (_gate) PrivateFolders.WriteAll(RelayList, System.Text.Json.JsonSerializer.Serialize(_relayed.Values.ToArray())); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { PeerSyncLog.Error("files", "Saving the list of files to pass on", ex); }
    }

    private void LoadRelayed()
    {
        try
        {
            if (!File.Exists(RelayList)) return;
            foreach (var relay in System.Text.Json.JsonSerializer.Deserialize<Relayed[]>(File.ReadAllText(RelayList)) ?? [])
                if (File.Exists(relay.Path)) _relayed[relay.Offer.Id] = relay;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { PeerSyncLog.Error("files", "Reading the list of files to pass on", ex); }
    }

    public void Dispose() { _engine.WorkAdded -= News; _engine.ShelfChanged -= News; if (_chat != null) _chat.WorkAdded -= News; Folder = null; }
}
