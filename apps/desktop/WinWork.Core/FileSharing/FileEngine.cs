using System.Text.Json;
using WinWork.Core.PeerSync;

namespace WinWork.Core.FileSharing;

/// <summary>
/// This device's side of file sharing, whichever device shares: what it is sending, what arrived, and its shelf.
/// Knows nothing about the network; <see cref="FileHub"/> and <see cref="FileLink"/> move the bytes.
/// Files being sent are read where they are, never copied first. The lists survive a restart.
/// </summary>
public sealed class FileEngine : IDisposable
{
    public const int MaxFilesAtOnce = 5000;
    private const int KeepFinished = 60;
    private readonly object _gate = new();
    private readonly string _stateFile;
    private readonly List<FileJob> _jobs = [];
    private readonly List<ShelfItem> _shelf = [];
    private readonly Dictionary<string, string> _batchFolders = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _received = new(StringComparer.Ordinal); // Id → where it was saved.
    private readonly CancellationTokenSource _closed = new();
    private readonly SemaphoreSlim _preparing = new(1, 1);
    private readonly List<(string From, string Path, string Key)> _arrivals = [];
    private readonly System.Threading.Timer _announce;
    private readonly System.Threading.Timer _save;
    private bool _dirty;
    private string _receiveFolder;
    private PartialFiles _partials;

    private sealed class State
    {
        public List<FileJob> Jobs { get; set; } = [];
        public List<ShelfItem> Shelf { get; set; } = [];
        public Dictionary<string, string> BatchFolders { get; set; } = [];
        public Dictionary<string, string> Received { get; set; } = [];
    }

    public FileEngine(FileSharePaths paths)
    {
        Paths = paths; _receiveFolder = paths.Receive;
        _partials = new(PartialsIn(_receiveFolder));
        _stateFile = Path.Combine(paths.Data, "files.json");
        _announce = new(_ => Announce());
        _save = new(_ => WriteState());
        Load();
    }

    public FileSharePaths Paths { get; }
    /// <summary>Raised (on any thread) when something a page shows has changed.</summary>
    public event Action? Changed;
    /// <summary>Raised when there is something new to send.</summary>
    public event Action? WorkAdded;
    public event Action? ShelfChanged;
    /// <summary>Raised once for files that arrived together.</summary>
    public event Action<FileArrival>? Arrived;
    /// <summary>Raised when a transfer was stopped here, so the other device can be told.</summary>
    internal event Action<FileJob>? Stopped;
    /// <summary>Raised when a transfer is over, whichever way.</summary>
    internal event Action<FileJob>? Ended;
    /// <summary>Raised when a file is sent again: its transfer's old key and the new one. A batch keeps its key.</summary>
    internal event Action<string, string>? Renewed;

    /// <summary>Where received files go. Never a drive root or the home folder itself.</summary>
    public string ReceiveFolder
    {
        get => _receiveFolder;
        set
        {
            CheckFolder(value);
            lock (_gate) { _receiveFolder = Path.GetFullPath(value); _partials = new(PartialsIn(_receiveFolder)); }
            Changed?.Invoke();
        }
    }
    // On the same disk as the receive folder, so the finished file moves into place in one step.
    private static string PartialsIn(string folder) => Path.Combine(folder, SharedNames.PrivateFolder, "arriving");
    internal PartialFiles Partials { get { lock (_gate) return _partials; } }

    public static void CheckFolder(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Path.IsPathFullyQualified(folder)) throw new ArgumentException("Choose a folder.");
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        var home = Path.TrimEndingDirectorySeparator(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        if (Path.GetPathRoot(full) == full || Path.GetDirectoryName(full) == null || string.Equals(full, home, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Choose a folder of its own, not a whole drive or your home folder.");
    }

    // ---- What a page shows ----------------------------------------------------------------------------

    public IReadOnlyList<FileJob> Jobs() { lock (_gate) return _jobs.Select(j => j.Copy()).ToArray(); }
    public IReadOnlyList<ShelfItem> Shelf() { lock (_gate) return _shelf.ToArray(); }
    public FileJob? Job(string id) { lock (_gate) return Find(id)?.Copy(); }
    private FileJob? Find(string id) => _jobs.FirstOrDefault(j => j.Id == id);

    // ---- Sending --------------------------------------------------------------------------------------

    /// <summary>Queues files and folders for another device. They wait here until it can take them.</summary>
    public async Task<int> SendAsync(IEnumerable<string> paths, FilePeer to, CancellationToken ct = default) => (await QueueAsync(paths, to, ct)).Sum(q => q.Count);

    /// <summary>More loose files than this, sent at once, are one transfer rather than a long list.</summary>
    internal const int LooseFiles = 10;

    /// <summary>Queues files and folders, and says which transfers that made: one per file or folder, or one for many loose files.</summary>
    internal Task<IReadOnlyList<QueuedFile>> QueueAsync(IEnumerable<string> paths, FilePeer to, CancellationToken ct = default) => Task.Run<IReadOnlyList<QueuedFile>>(() =>
    {
        var added = new List<FileJob>(); var queued = new List<QueuedFile>();
        var all = paths.Distinct().ToArray();
        var loose = all.Where(p => !Directory.Exists(p)).ToArray();
        var together = loose.Length > LooseFiles ? PartialFiles.NewId() : null;
        foreach (var path in all)
        {
            var folder = Directory.Exists(path);
            var batch = folder ? PartialFiles.NewId() : together;
            var jobs = Collect(path, MaxFilesAtOnce - added.Count).Select(f => new FileJob
            {
                Id = PartialFiles.NewId(), Incoming = false, Name = f.Name, Path = f.Path, Size = f.Size, ModifiedUtc = f.ModifiedUtc,
                Batch = batch, PeerId = to.Id, PeerName = to.Name, State = FileJobState.Preparing
            }).ToArray();
            added.AddRange(jobs);
            if (jobs.Length > 0 && (folder || together == null))
                queued.Add(new(jobs[0].Batch ?? jobs[0].Id, jobs[0].Name.Split('/')[0], jobs.Sum(j => j.Size), jobs.Length, folder, [path]));
        }
        if (added.Count == 0) throw new IOException("There are no files to send in there.");
        if (together != null)
        {
            var jobs = added.Where(j => j.Batch == together).ToArray();
            queued.Add(new(together, FileShareText.Files(jobs.Length), jobs.Sum(j => j.Size), jobs.Length, false, loose));
        }
        lock (_gate) _jobs.AddRange(added);
        Save(); Changed?.Invoke();
        _ = PrepareAsync();
        return queued;
    }, ct);

    /// <summary>How the transfer with this key (a file's id, or the batch of a folder) stands; null when nothing is known about it any more.</summary>
    /// <param name="from">For a transfer that comes in: only counts it when it is from this device.</param>
    internal FileTally? Tally(string key, string? from = null)
    {
        lock (_gate)
        {
            int total = 0, done = 0, failed = 0, stopped = 0; long moved = 0, size = 0; var moving = false; string? path = null, error = null;
            foreach (var job in _jobs)
            {
                if ((job.Batch ?? job.Id) != key || job.Incoming != (from != null) || from != null && job.PeerId != from) continue;
                total++; size += job.Size; path ??= job.Path;
                if (job.State == FileJobState.Done) { done++; moved += job.Size; } else moved += job.Moved;
                if (job.State == FileJobState.Failed) { failed++; error ??= job.Error; }
                if (job.State == FileJobState.Stopped) { stopped++; error ??= job.Error; }
                moving |= job.State == FileJobState.Moving;
            }
            if (_batchFolders.TryGetValue(key, out var folder)) path = folder;
            if (total > 0) return new(total, done, failed, stopped, moved, size, moving, path, error);
            return from != null && (path != null || _received.TryGetValue(key, out path)) ? new(1, 1, 0, 0, 0, 0, false, path, null, Cleared: true) : null;
        }
    }

    private string[] In(string key, params FileJobState[] states) { lock (_gate) return _jobs.Where(j => (j.Batch ?? j.Id) == key && states.Contains(j.State)).Select(j => j.Id).ToArray(); }
    /// <summary>Stops what is left of a transfer.</summary>
    internal void StopAll(string key) { foreach (var id in In(key, FileJobState.Preparing, FileJobState.Waiting, FileJobState.Moving)) Stop(id); }
    /// <summary>Sends the files of a transfer again that failed or were stopped. False when there are none.</summary>
    internal bool RetryAll(string key) { var ids = In(key, FileJobState.Failed, FileJobState.Stopped); foreach (var id in ids) Retry(id); return ids.Length > 0; }

    private sealed record Found(string Path, string Name, long Size, DateTime ModifiedUtc);

    /// <summary>The files behind a dropped path. Links aren't followed: they could lead anywhere, or in circles.</summary>
    private static List<Found> Collect(string path, int room)
    {
        path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        var files = new List<Found>();
        void Add(FileInfo file, string name)
        {
            if (files.Count >= room) throw new IOException($"That is more than {MaxFilesAtOnce:N0} files. Zip the folder first, then send the zip.");
            files.Add(new(file.FullName, SharedNames.CleanPath(name), file.Length, file.LastWriteTimeUtc));
        }
        if (File.Exists(path)) { Add(new FileInfo(path), SharedNames.Clean(Path.GetFileName(path))); return files; }
        if (!Directory.Exists(path)) throw new IOException($"“{Path.GetFileName(path)}” isn't there any more.");
        void Walk(DirectoryInfo folder, string name)
        {
            foreach (var entry in folder.EnumerateFileSystemInfos())
            {
                if (entry.LinkTarget != null || SharedNames.IsJunk(entry.Name)) continue;
                // Cleaned per name: on a Mac a name may hold '\' or ':', which must not turn into folders.
                var inside = name + "/" + SharedNames.Clean(entry.Name);
                if (entry is DirectoryInfo sub) Walk(sub, inside); else Add((FileInfo)entry, inside);
            }
        }
        Walk(new DirectoryInfo(path), SharedNames.Clean(Path.GetFileName(path)));
        return files;
    }

    /// <summary>Reads each new file once for its SHA-256, so the other device can prove it got the same one.</summary>
    internal async Task PrepareAsync()
    {
        try { await _preparing.WaitAsync(_closed.Token); } catch (OperationCanceledException) { return; }
        var told = 0L;
        try
        {
            while (!_closed.IsCancellationRequested)
            {
                FileJob? job;
                lock (_gate) job = _jobs.FirstOrDefault(j => !j.Incoming && j.State == FileJobState.Preparing);
                if (job == null) { if (told != 0) WorkAdded?.Invoke(); return; }
                try
                {
                    var hash = await PartialFiles.HashAsync(job.Path!, _closed.Token);
                    var now = new FileInfo(job.Path!);
                    Update(job.Id, j =>
                    {
                        if (j.State != FileJobState.Preparing) return; // Stopped meanwhile.
                        j.Sha256 = hash; j.Size = now.Length; j.ModifiedUtc = now.LastWriteTimeUtc; j.State = FileJobState.Waiting;
                    });
                    // The first one can go right away; thousands more needn't each be announced.
                    if (told == 0 || Environment.TickCount64 - told > 500) { told = Environment.TickCount64; WorkAdded?.Invoke(); }
                }
                catch (OperationCanceledException) { return; }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                { Update(job.Id, j => { j.State = FileJobState.Failed; j.Error = "Could not read it: " + ex.Message; }); }
            }
        }
        finally { _preparing.Release(); }
    }

    /// <summary>Files ready to go to a device, oldest first.</summary>
    internal IReadOnlyList<FileJob> ReadyFor(Func<string, bool> peer)
    {
        lock (_gate) return _jobs.Where(j => !j.Incoming && j.State is FileJobState.Waiting or FileJobState.Moving && j.Sha256 != null && peer(j.PeerId))
            .Select(j => j.Copy()).ToArray();
    }

    /// <summary>Opens a queued file for reading, unless it changed since its SHA-256 was taken.</summary>
    internal FileStream OpenOutgoing(FileJob job, long offset)
    {
        try
        {
            var stream = new FileStream(job.Path!, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.Asynchronous | FileOptions.SequentialScan);
            if (stream.Length == job.Size && File.GetLastWriteTimeUtc(job.Path!) == job.ModifiedUtc && offset <= job.Size)
            { stream.Seek(offset, SeekOrigin.Begin); return stream; }
            stream.Dispose();
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        { throw new FileRefusedException("The file isn't there any more.", gone: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { throw new FileRefusedException("The file is open in another app.", gone: true); }
        throw new FileRefusedException("The file changed after you sent it. Send it again.", gone: true);
    }

    // ---- Receiving ------------------------------------------------------------------------------------

    /// <summary>Devices whose files are refused. Set by the chat, where a person blocks them.</summary>
    internal Func<string, bool> IsBlocked { get; set; } = _ => false;
    internal const string Blocked = "That computer blocked this one. Unblock it there, then send it again.";
    /// <summary>Stops everything still going to or coming from a device.</summary>
    internal void StopPeer(string peer) { foreach (var job in Jobs().Where(j => !j.IsOver && j.PeerId == peer)) Stop(job.Id); }

    /// <summary>Another device starts or continues a file. Returns how much of it is here.</summary>
    internal async Task<FileProgress> BeginReceiveAsync(FileOffer offer, CancellationToken ct = default)
    {
        var name = CheckOffer(offer);
        if (IsBlocked(offer.FromId)) throw new PeerBlockedException(Blocked);
        lock (_gate)
        {
            if (_received.ContainsKey(offer.Id)) return new(offer.Size, Done: true); // Its "I have it" got lost on the way.
            if (Find(offer.Id) is { } other && (!other.Incoming || other.PeerId != offer.FromId)) throw new ArgumentException("Invalid file details.");
            if (Find(offer.Id) is { State: FileJobState.Stopped }) throw new FileRefusedException("It was stopped on the other device.", gone: true);
        }
        var have = await Partials.BeginAsync(offer.Id, offer.Size, offer.Sha256, ct);
        lock (_gate)
        {
            var job = Find(offer.Id);
            if (job == null)
                _jobs.Add(job = new() { Id = offer.Id, Incoming = true, Name = name, Size = offer.Size, ModifiedUtc = offer.ModifiedUtc, Sha256 = offer.Sha256, Batch = offer.Batch, PeerId = offer.FromId, PeerName = offer.FromName });
            job.State = FileJobState.Moving; job.Moved = have; job.Error = null;
        }
        Changed?.Invoke();
        return new(have);
    }

    internal static string CheckOffer(FileOffer offer)
    {
        if (!PartialFiles.IsId(offer.Id) || !PartialFiles.IsHash(offer.Sha256) || offer.Size < 0 || offer.Batch != null && !PartialFiles.IsId(offer.Batch))
            throw new ArgumentException("Invalid file details.");
        return SharedNames.CleanPath(offer.Name);
    }

    internal Task<long> ReceiveAsync(string id, long offset, Stream source, CancellationToken ct)
    {
        lock (_gate) if (Find(id) is { State: FileJobState.Stopped }) throw new FileRefusedException("It was stopped on the other device.", gone: true);
        return Partials.AppendAsync(id, offset, source, moved => Progress(id, moved), ct);
    }

    /// <summary>Checks a complete file and moves it into the receive folder under a free name. Returns where it is.</summary>
    internal async Task<string> FinishReceiveAsync(string id, CancellationToken ct = default)
    {
        FileJob job;
        lock (_gate)
        {
            if (_received.TryGetValue(id, out var saved)) return saved;
            job = Find(id)?.Copy() ?? throw new FileRefusedException("This transfer is over.", gone: true);
        }
        var path = await Partials.FinishAsync(id, half => Place(half, job), ct);
        Update(id, j => { j.State = FileJobState.Done; j.Moved = j.Size; j.Path = path; });
        lock (_gate)
        {
            _received[id] = path;
            foreach (var old in _received.Keys.Take(_received.Count - 10000).ToArray()) _received.Remove(old);
            _arrivals.Add((job.PeerName, path, job.Batch ?? job.Id));
        }
        Save();
        _announce.Change(1500, Timeout.Infinite);
        return path;
    }

    private string Place(string half, FileJob job)
    {
        var root = ReceiveFolder;
        Directory.CreateDirectory(root);
        var parts = job.Name.Split('/');
        // The top folder of a dropped folder gets a free name once; the rest of its files join it there.
        if (parts.Length > 1 && job.Batch != null)
        {
            string? top;
            lock (_gate) _batchFolders.TryGetValue(job.Batch, out top);
            if (top == null || Path.GetDirectoryName(top) != root || !Directory.Exists(top))
            {
                Directory.CreateDirectory(top = SharedNames.Free(root, parts[0]));
                lock (_gate) _batchFolders[job.Batch] = top;
            }
            root = top; parts = parts[1..];
        }
        var folder = parts.Length == 1 ? root : SharedNames.Inside(root, string.Join('/', parts[..^1]));
        Directory.CreateDirectory(folder);
        SetModified(half, job.ModifiedUtc);
        return MoveToFreeName(half, folder, parts[^1]);
    }

    internal static string MoveToFreeName(string from, string folder, string name)
    {
        for (var attempt = 0; ; attempt++)
        {
            var target = SharedNames.Free(folder, name);
            try { File.Move(from, target, overwrite: false); return target; }
            catch (IOException) when (attempt < 20 && SharedNames.Exists(target)) { } // Someone took the name just now.
        }
    }

    internal static void SetModified(string path, DateTime utc)
    {
        try { if (utc.Year is > 1980 and < 2100) File.SetLastWriteTimeUtc(path, utc); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
    }

    private void Announce()
    {
        (string From, string Path, string Key)[] arrived;
        lock (_gate)
        {
            if (_arrivals.Count == 0) return;
            if (_jobs.Any(j => j.Incoming && j.State == FileJobState.Moving)) { _announce.Change(1500, Timeout.Infinite); return; }
            arrived = [.. _arrivals]; _arrivals.Clear();
        }
        foreach (var group in arrived.GroupBy(a => a.From)) Arrived?.Invoke(new(group.Key, group.Select(a => a.Path).ToArray()) { Keys = group.Select(a => a.Key).ToArray() });
    }

    // ---- Changes to a transfer -------------------------------------------------------------------------

    internal void Progress(string id, long moved)
    {
        lock (_gate) { if (Find(id) is not { IsOver: false } job) return; job.Moved = moved; job.State = FileJobState.Moving; job.Error = null; }
        Changed?.Invoke();
    }

    internal void Finish(string id, string? error = null) => Update(id, j =>
    {
        if (j.IsOver) return;
        j.State = error == null ? FileJobState.Done : FileJobState.Failed; j.Error = error;
        if (error == null) j.Moved = j.Size;
    });

    /// <summary>The connection broke: the transfer waits and continues later.</summary>
    internal void Pause(string id, string? why = null) => Update(id, j => { if (!j.IsOver) { j.State = FileJobState.Waiting; j.Error = why; } });

    /// <summary>The other device stopped offering an incoming file.</summary>
    internal void Withdraw(string id) { Update(id, j => { if (!j.IsOver) { j.State = FileJobState.Stopped; j.Error = "The sender stopped it."; } }); _ = Partials.DropAsync(id); }

    /// <summary>The person here stops one transfer.</summary>
    public void Stop(string id)
    {
        FileJob? job = null;
        Update(id, j => { if (j.IsOver) return; j.State = FileJobState.Stopped; j.Error = null; job = j.Copy(); });
        if (job == null) return;
        if (job.Incoming) _ = Partials.DropAsync(id);
        Stopped?.Invoke(job);
        WorkAdded?.Invoke();
    }

    /// <summary>Sends a failed or stopped file again, as a new transfer.</summary>
    public void Retry(string id)
    {
        FileJob? old; var next = PartialFiles.NewId();
        lock (_gate)
        {
            old = Find(id);
            if (old is not { Incoming: false, State: FileJobState.Failed or FileJobState.Stopped }) return;
            _jobs[_jobs.IndexOf(old)] = new()
            {
                Id = next, Incoming = false, Name = old.Name, PeerId = old.PeerId, PeerName = old.PeerName, Path = old.Path,
                Size = old.Size, Batch = old.Batch, State = FileJobState.Preparing
            };
        }
        Renewed?.Invoke(old.Batch ?? id, old.Batch ?? next);
        Save(); Changed?.Invoke();
        _ = PrepareAsync();
    }

    /// <summary>Empties the list of finished transfers. The files stay. A folder that is still going stays whole.</summary>
    public void ClearFinished()
    {
        lock (_gate)
        {
            var going = _jobs.Where(j => !j.IsOver && j.Batch != null).Select(j => j.Batch).ToHashSet();
            _jobs.RemoveAll(j => j.IsOver && !(j.Batch != null && going.Contains(j.Batch)));
        }
        Save(); Changed?.Invoke();
    }

    /// <summary>A device was removed: nothing waits for it any more.</summary>
    internal void ForgetPeers(Func<string, bool> known)
    {
        var gone = new List<FileJob>();
        lock (_gate)
            foreach (var job in _jobs.Where(j => !j.IsOver && !known(j.PeerId)))
            { job.State = FileJobState.Failed; job.Error = $"{job.PeerName} is no longer paired."; gone.Add(job.Copy()); }
        if (gone.Count == 0) return;
        foreach (var job in gone) Ended?.Invoke(job);
        Save(); Changed?.Invoke();
    }

    private void Update(string id, Action<FileJob> change)
    {
        FileJob? ended = null;
        lock (_gate)
        {
            if (Find(id) is not { } job) return;
            var before = job.IsOver; change(job);
            if (!before && job.IsOver) ended = job.Copy();
        }
        if (ended != null) Ended?.Invoke(ended);
        Save(); Changed?.Invoke();
    }

    // ---- Shelf ----------------------------------------------------------------------------------------

    /// <summary>Puts files or folders on this device's shelf. Nothing is copied.</summary>
    public Task ShelveAsync(IEnumerable<string> paths, CancellationToken ct = default) => Task.Run(() =>
    {
        var items = paths.Distinct().Select(path =>
        {
            path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            var folder = Directory.Exists(path);
            var size = Collect(path, MaxFilesAtOnce).Sum(f => f.Size);
            return new ShelfItem(PartialFiles.NewId(), path, SharedNames.Clean(Path.GetFileName(path)), size, folder, DateTime.UtcNow);
        }).ToArray();
        lock (_gate)
        {
            _shelf.RemoveAll(s => items.Any(i => i.Path == s.Path));
            _shelf.AddRange(items);
            if (_shelf.Count > 200) throw new IOException("The shelf holds 200 things at most. Take some off first.");
        }
        Save(); Changed?.Invoke(); ShelfChanged?.Invoke();
    }, ct);

    public void Unshelve(string id) { lock (_gate) _shelf.RemoveAll(s => s.Id == id); Save(); Changed?.Invoke(); ShelfChanged?.Invoke(); }

    /// <summary>The shelf as other devices see it: names and sizes, never paths. Things that are gone from disk are left out.</summary>
    internal IReadOnlyList<ShelfEntry> ShelfEntries() => Shelf().Where(s => s.IsFolder ? Directory.Exists(s.Path) : File.Exists(s.Path))
        .Select(s => new ShelfEntry(s.Id, s.Name, s.Size, s.IsFolder, s.AddedUtc)).ToArray();

    /// <summary>Another device asked for something on this shelf: send it. Anything not on the shelf is ignored.</summary>
    internal async Task AnswerAsync(string entryId, FilePeer to)
    {
        ShelfItem? item;
        lock (_gate) item = _shelf.FirstOrDefault(s => s.Id == entryId);
        if (item == null || IsBlocked(to.Id)) return;
        try { await SendAsync([item.Path], to, _closed.Token); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { PeerSyncLog.Error("files", "Sending from the shelf", ex); }
    }

    // ---- Keeping it -----------------------------------------------------------------------------------

    private void Load()
    {
        State? state = null;
        try { if (File.Exists(_stateFile)) state = JsonSerializer.Deserialize<State>(File.ReadAllText(_stateFile)); }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException) { PeerSyncLog.Error("files", "Reading the transfer list", ex); }
        if (state == null) return;
        _shelf.AddRange(state.Shelf);
        foreach (var (key, value) in state.BatchFolders) _batchFolders[key] = value;
        foreach (var (key, value) in state.Received) _received[key] = value;
        foreach (var job in state.Jobs)
        {
            if (job is { IsOver: false, Incoming: true }) continue; // Its sender offers it again.
            if (job.State == FileJobState.Moving) job.State = FileJobState.Waiting;
            _jobs.Add(job);
        }
        _ = PrepareAsync();
    }

    /// <summary>Writes the lists a moment later, so a folder of thousands of files doesn't write them thousands of times.</summary>
    private void Save()
    {
        lock (_gate) { if (_dirty || _closed.IsCancellationRequested) return; _dirty = true; _save.Change(400, Timeout.Infinite); }
    }

    internal void WriteState()
    {
        lock (_gate)
        {
            if (!_dirty) return;
            _dirty = false;
            foreach (var old in _jobs.Where(j => j.IsOver && j.Batch == null).Reverse().Skip(KeepFinished).ToArray()) _jobs.Remove(old);
            foreach (var batch in _jobs.Where(j => j.Batch != null).GroupBy(j => j.Batch).Where(g => g.All(j => j.IsOver)).Reverse().Skip(10).ToArray())
                foreach (var old in batch.ToArray()) _jobs.Remove(old);
            foreach (var old in _batchFolders.Keys.Take(_batchFolders.Count - 200).ToArray()) _batchFolders.Remove(old);
            try
            {
                PrivateFolders.WriteAll(_stateFile, JsonSerializer.Serialize(new State { Jobs = _jobs, Shelf = _shelf, BatchFolders = _batchFolders, Received = _received }));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { PeerSyncLog.Error("files", "Saving the transfer list", ex); }
        }
    }

    public void Dispose() { WriteState(); _closed.Cancel(); _announce.Dispose(); _save.Dispose(); }
}
