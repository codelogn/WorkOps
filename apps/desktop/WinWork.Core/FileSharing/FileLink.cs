using System.Net;
using System.Net.Http.Json;
using WinWork.Core.PeerSync;

namespace WinWork.Core.FileSharing;

/// <summary>Where the paired device's requests go: its address, pinned certificate and this device's key.</summary>
public sealed record FileLinkTarget(string BaseUrl, string Fingerprint, string ApiKey, string Name);

public enum FileLinkState { Connecting, Online, Unreachable, OffThere, OldVersion, PairAgain }

/// <summary>
/// File sharing on a paired device. Holds one request open to the sharing device, so a file sent from there starts at
/// once, and sends this device's own files. Everything waits and continues by itself when the connection comes and goes.
/// </summary>
public sealed class FileLink : IFolderHost, IAsyncDisposable
{
    private readonly FileEngine _engine;
    private readonly FileLinkTarget _target;
    private readonly string _deviceName;
    private readonly HttpClient _http;
    private readonly CancellationTokenSource _closed = new();
    private readonly SemaphoreSlim _toSend = new(0), _toFetch = new(0), _toSync = new(0), _toChat = new(0);
    private readonly ChatEngine? _chat;
    private readonly HashSet<string> _answered = new(StringComparer.Ordinal);
    private readonly List<Task> _loops = [];
    private readonly object _gate = new();
    private (string Id, CancellationTokenSource Stop)? _current;
    private (string Id, CancellationTokenSource Stop)? _fetching;
    private FileSnapshot? _snapshot;
    private bool _pollNow;
    private CancellationTokenSource? _poll;
    private FolderSync? _sync;
    private SharedFolder? _folder;
    private Action<int, int>? _progress;

    internal TimeSpan IdleTimeout = TimeSpan.FromSeconds(30);
    internal Func<int, TimeSpan> Backoff = failures => TimeSpan.FromSeconds(Math.Min(30, 1 << Math.Min(failures, 5)));
    internal TimeSpan FolderEvery = TimeSpan.FromMinutes(1);

    /// <param name="chat">The chat, or null to behave like a WorkOps without one.</param>
    public FileLink(FileEngine engine, FileLinkTarget target, string deviceName, ChatEngine? chat = null)
    {
        _engine = engine; _target = target; _deviceName = deviceName; _chat = chat;
        _http = new(PeerCertificatePin.CreateHandler(target.Fingerprint)) { BaseAddress = PeerCertificatePin.ValidateBaseUrl(target.BaseUrl), Timeout = Timeout.InfiniteTimeSpan };
        _http.DefaultRequestHeaders.Add("X-WorkOps-Api-Key", target.ApiKey);
        engine.WorkAdded += OnWork; engine.ShelfChanged += OnShelf; engine.Stopped += OnStopped;
        if (chat != null) chat.WorkAdded += OnChat;
    }

    public FileLinkState State { get; private set; } = FileLinkState.Connecting;
    public FileSnapshot? Snapshot => State == FileLinkState.Online ? _snapshot : null;
    /// <summary>The device this one sends to, known from earlier even while it is off.</summary>
    public FileLinkTarget Target => _target;
    public FolderReport? LastFolder { get; private set; }
    public DateTime? LastFolderUtc { get; private set; }
    public (int Done, int Total)? FolderProgress { get; private set; }
    public string? FolderProblem { get; private set; }
    /// <summary>Raised (on any thread) when what a page shows has changed.</summary>
    public event Action? Changed;
    /// <summary>Raised after several failures in a row: the device may have a new address.</summary>
    public event Action? Lost;

    public void Start()
    {
        _loops.Add(Task.Run(PollLoopAsync)); _loops.Add(Task.Run(SendLoopAsync));
        _loops.Add(Task.Run(FetchLoopAsync)); _loops.Add(Task.Run(FolderLoopAsync));
        if (_chat != null) _loops.Add(Task.Run(() => ChatLoopAsync(_chat)));
    }

    /// <summary>Which folder to keep the same as the other device's, or null for none.</summary>
    public void SetFolder(SharedFolder? folder)
    {
        lock (_gate)
        {
            if (ReferenceEquals(_folder, folder)) return;
            if (_folder != null) _folder.Changed -= WakeFolder;
            _folder = folder; LastFolder = null; FolderProblem = null; LastFolderUtc = null;
            _sync = folder == null ? null : new(folder, this, _engine.Paths.Data, _deviceName);
            if (_sync != null) _sync.Progress += _progress ??= (done, total) => { FolderProgress = (done, total); Changed?.Invoke(); };
            if (folder != null) folder.Changed += WakeFolder;
        }
        WakeFolder(); Changed?.Invoke();
    }
    public void WakeFolder() { if (_toSync.CurrentCount == 0) _toSync.Release(); }
    public void AnswerHeldDeletes(bool delete) { if (delete) _sync?.AllowDeletes(); else _sync?.UndoDeletes(); LastFolder = null; WakeFolder(); Changed?.Invoke(); }

    private void OnWork() => _toSend.Release();
    private void OnChat() => _toChat.Release();

    /// <summary>Tells the other device about the shelf now rather than when this poll ends.</summary>
    private void OnShelf()
    {
        lock (_gate) { _pollNow = true; try { _poll?.Cancel(); } catch (ObjectDisposedException) { } }
    }

    private void OnStopped(FileJob job)
    {
        lock (_gate)
        {
            foreach (var running in new[] { _current, _fetching })
                if (running?.Id == job.Id) try { running?.Stop.Cancel(); } catch (ObjectDisposedException) { }
        }
        _ = Quietly(() => job.Incoming ? PostAsync<FileOutcome>("received?id=" + job.Id, new FileOutcome(false, $"It was stopped on {_deviceName}."), _closed.Token)
            : PostAsync<FileOutcome>("stop", new FileId(job.Id), _closed.Token));
    }

    // ---- Hearing about news ---------------------------------------------------------------------------

    private async Task PollLoopAsync()
    {
        var failures = 0; long since = 0;
        while (!_closed.IsCancellationRequested)
        {
            using var poll = CancellationTokenSource.CreateLinkedTokenSource(_closed.Token);
            bool now;
            lock (_gate) { _poll = poll; now = _pollNow; _pollNow = false; }
            try
            {
                // Off the poll, or after sending news, ask for the state at once; otherwise wait there for something new.
                var wait = State == FileLinkState.Online && !now ? 25 : 0;
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(poll.Token);
                limit.CancelAfter(TimeSpan.FromSeconds(wait + 15));
                var snapshot = await PostAsync<FileSnapshot>("poll", new FilePoll(since, wait, _engine.ShelfEntries(), _chat == null ? null : ChatEngine.Version), limit.Token);
                failures = 0; since = snapshot.Revision;
                await TakeInAsync(snapshot);
            }
            catch (OperationCanceledException) when (_closed.IsCancellationRequested) { return; }
            catch (OperationCanceledException) when (poll.IsCancellationRequested) { continue; } // Own news to tell.
            catch (Exception ex) when (IsTrouble(ex))
            {
                failures++;
                Set(StateFor(ex));
                if (failures == 3 || failures % 20 == 0) Lost?.Invoke();
                // A refused key must not be repeated quickly: the other device would lock this address out for a minute.
                var pause = State is FileLinkState.PairAgain or FileLinkState.OldVersion or FileLinkState.OffThere ? TimeSpan.FromSeconds(20) : Backoff(failures);
                try { await Task.Delay(pause, _closed.Token); } catch (OperationCanceledException) { return; }
            }
            finally { lock (_gate) _poll = null; }
        }
    }

    private async Task TakeInAsync(FileSnapshot snapshot)
    {
        var before = _snapshot; _snapshot = snapshot;
        _chat?.SetRole(snapshot.Host.Id);
        var cameBack = State != FileLinkState.Online;
        Set(FileLinkState.Online);
        // Transfers that the sender no longer offers are over.
        foreach (var job in _engine.Jobs().Where(j => j is { Incoming: true, IsOver: false } && snapshot.Offers.All(o => o.Id != j.Id)))
            if (_fetching?.Id != job.Id) _engine.Withdraw(job.Id);
        if (snapshot.Offers.Count > 0) _toFetch.Release();
        if (cameBack) { _toSend.Release(); _toChat.Release(); }
        if (_chat != null && snapshot.Chat is { } news) await TakeChatAsync(_chat, news);
        if (cameBack || before?.Folder != snapshot.Folder) WakeFolder();
        foreach (var want in snapshot.Wanted)
        {
            if (!_answered.Add(want.EntryId + want.ForId)) continue;
            var to = want.ForId == snapshot.Host.Id ? snapshot.Host : snapshot.Others.FirstOrDefault(p => p.Id == want.ForId);
            if (to != null) await _engine.AnswerAsync(want.EntryId, to);
            await PostAsync<FileOutcome>("answered", want, _closed.Token);
            _answered.Remove(want.EntryId + want.ForId);
        }
        Changed?.Invoke();
    }

    private void Set(FileLinkState state) { if (State == state) return; State = state; PeerSyncLog.Write("files", $"File sharing with {_target.Name}: {state}."); Changed?.Invoke(); }

    private static bool IsTrouble(Exception ex) => ex is HttpRequestException or IOException or OperationCanceledException or System.Text.Json.JsonException or UnauthorizedAccessException or InvalidDataException;
    private static FileLinkState StateFor(Exception ex) => ex switch
    {
        HttpRequestException { StatusCode: HttpStatusCode.Unauthorized or HttpStatusCode.TooManyRequests } => FileLinkState.PairAgain,
        HttpRequestException { StatusCode: HttpStatusCode.NotFound } => FileLinkState.OldVersion,
        FileRefusedException { Message: FileRoutes.Off } => FileLinkState.OffThere,
        FileRefusedException { Message: FileRoutes.PairAgain } => FileLinkState.PairAgain,
        _ => FileLinkState.Unreachable
    };

    // ---- Chat -----------------------------------------------------------------------------------------

    /// <summary>Stores new messages, and only then says so. What isn't confirmed comes again.</summary>
    private async Task TakeChatAsync(ChatEngine chat, ChatNews news)
    {
        var stored = new List<string>(); var refused = new List<string>(); IReadOnlyList<ChatReceipt> read = [];
        try
        {
            foreach (var post in news.Posts)
                try { chat.Receive(post); stored.Add(post.Id); }
                catch (PeerBlockedException) { refused.Add(post.Id); }
                catch (ArgumentException) { stored.Add(post.Id); } // It will never make sense, so it needn't come again.
            read = chat.TakeReceipts(news.Receipts);
        }
        catch (IOException ex) { PeerSyncLog.Error("chat", "Saving messages", ex); } // The disk may be full. Files and later messages still get their chance.
        if (stored.Count + refused.Count + read.Count > 0) await PostAsync<FileOutcome>("chat/taken", new ChatTaken(stored, read, refused), _closed.Token);
    }

    private async Task ChatLoopAsync(ChatEngine chat)
    {
        while (!_closed.IsCancellationRequested)
        {
            try { await _toChat.WaitAsync(TimeSpan.FromSeconds(30), _closed.Token); } catch (OperationCanceledException) { return; }
            try
            {
                // One at a time, so they arrive in the order they were written.
                while (Snapshot is { Chat: not null } snapshot && chat.Next(id => id == snapshot.Host.Id || snapshot.Others.Any(o => o.Id == id)) is { } post)
                    try { chat.Sent(post.Id, (await PostAsync<ChatAnswer>("chat/send", post, _closed.Token)).Delivered); }
                    catch (FileRefusedException ex) when (StateFor(ex) == FileLinkState.Unreachable) { chat.Fail(post.Id, ex.Message); }
            }
            catch (OperationCanceledException) when (_closed.IsCancellationRequested) { return; }
            catch (Exception ex) when (IsTrouble(ex))
            {
                PeerSyncLog.Error("chat", "Sending", ex);
                _ = Task.Delay(TimeSpan.FromSeconds(1), _closed.Token).ContinueWith(_ => _toChat.Release(), TaskContinuationOptions.OnlyOnRanToCompletion);
            }
        }
    }

    // ---- Sending --------------------------------------------------------------------------------------

    private async Task SendLoopAsync()
    {
        while (!_closed.IsCancellationRequested)
        {
            try { await _toSend.WaitAsync(TimeSpan.FromSeconds(30), _closed.Token); } catch (OperationCanceledException) { return; }
            while (State == FileLinkState.Online && _snapshot is { } snapshot &&
                _engine.ReadyFor(id => id == snapshot.Host.Id || snapshot.Others.Any(o => o.Id == id)).FirstOrDefault() is { } job)
            {
                using var stop = CancellationTokenSource.CreateLinkedTokenSource(_closed.Token);
                lock (_gate) _current = (job.Id, stop);
                try { await SendAsync(job, stop.Token); _engine.Finish(job.Id); }
                catch (OperationCanceledException) when (stop.IsCancellationRequested) { if (_closed.IsCancellationRequested) { _engine.Pause(job.Id); return; } }
                catch (FileRefusedException ex) when (StateFor(ex) == FileLinkState.Unreachable) { _engine.Finish(job.Id, ex.Message); }
                catch (Exception ex) when (IsTrouble(ex))
                {
                    PeerSyncLog.Error("files", "Sending", ex);
                    _engine.Pause(job.Id);
                    try { await Task.Delay(TimeSpan.FromSeconds(1), _closed.Token); } catch (OperationCanceledException) { return; }
                    if (State != FileLinkState.Online) break;
                }
                finally { lock (_gate) _current = null; }
            }
        }
    }

    private Task SendAsync(FileJob job, CancellationToken ct) => UploadAsync(
        "begin", new FileOffer(job.Id, job.Name, job.Size, job.Sha256!, job.ModifiedUtc, job.Batch, job.PeerId), $"data?id={job.Id}", job.Size,
        offset => Task.FromResult<Stream>(_engine.OpenOutgoing(job, offset)), moved => _engine.Progress(job.Id, moved),
        () => PostAsync<FileOutcome>("finish", new FileId(job.Id), ct, patient: true), ct);

    private async Task<T?> UploadAsync<T>(string begin, object offer, string data, long size, Func<long, Task<Stream>> open, Action<long>? progress, Func<Task<T>> finish, CancellationToken ct)
    {
        var at = await PostAsync<FileProgress>(begin, offer, ct);
        if (at.Done) return default;
        var offset = at.Offset;
        if (offset < size)
        {
            await using var file = await open(offset);
            var buffer = new byte[FileRoutes.ChunkBytes];
            while (offset < size)
            {
                progress?.Invoke(offset);
                var want = (int)Math.Min(buffer.Length, size - offset);
                await file.ReadExactlyAsync(buffer.AsMemory(0, want), ct);
                using var limit = Limit(ct);
                using var response = await _http.PostAsync($"api/files/{data}&offset={offset}", new ByteArrayContent(buffer, 0, want), limit.Token);
                var next = (await ReadAsync<FileProgress>(response, limit.Token)).Offset;
                if (next != offset + want) file.Seek(next, SeekOrigin.Begin); // The other side has more or less than thought.
                offset = next;
            }
        }
        progress?.Invoke(size);
        return await finish();
    }

    // ---- Fetching -------------------------------------------------------------------------------------

    private async Task FetchLoopAsync()
    {
        var refused = new HashSet<string>(StringComparer.Ordinal);
        while (!_closed.IsCancellationRequested)
        {
            try { await _toFetch.WaitAsync(TimeSpan.FromSeconds(30), _closed.Token); } catch (OperationCanceledException) { return; }
            var tried = new HashSet<string>(StringComparer.Ordinal);
            while (Snapshot?.Offers.FirstOrDefault(o => !refused.Contains(o.Id) && !tried.Contains(o.Id)) is { } offer)
            {
                using var stop = CancellationTokenSource.CreateLinkedTokenSource(_closed.Token);
                lock (_gate) _fetching = (offer.Id, stop);
                try
                {
                    try { await FetchAsync(offer, stop.Token); refused.Add(offer.Id); }
                    catch (FileRefusedException ex) when (ex.Gone) { refused.Add(offer.Id); _engine.Withdraw(offer.Id); }
                    catch (PeerBlockedException ex) { refused.Add(offer.Id); await PostAsync<FileOutcome>("received?id=" + offer.Id, new FileOutcome(false, ex.Message), stop.Token); }
                    // This device can't store it (disk full, folder not writable, damaged): say so on the other one.
                    catch (Exception ex) when (ex is InvalidDataException or UnauthorizedAccessException or ArgumentException || ex is IOException and not HttpIOException and not FileRefusedException && ex.InnerException is null)
                    {
                        _engine.Finish(offer.Id, ex.Message); refused.Add(offer.Id);
                        await PostAsync<FileOutcome>("received?id=" + offer.Id, new FileOutcome(false, $"{_deviceName} couldn't save it: {ex.Message}"), stop.Token);
                    }
                }
                catch (OperationCanceledException) when (stop.IsCancellationRequested) { if (_closed.IsCancellationRequested) return; refused.Add(offer.Id); }
                catch (Exception ex) when (IsTrouble(ex))
                {
                    PeerSyncLog.Error("files", "Receiving", ex);
                    _engine.Pause(offer.Id); tried.Add(offer.Id);
                    _ = Task.Delay(TimeSpan.FromSeconds(1), _closed.Token).ContinueWith(_ => _toFetch.Release(), TaskContinuationOptions.OnlyOnRanToCompletion);
                }
                finally { lock (_gate) _fetching = null; }
            }
        }
    }

    private async Task FetchAsync(FileOffer offer, CancellationToken ct)
    {
        var at = await _engine.BeginReceiveAsync(offer, ct);
        if (!at.Done)
        {
            if (at.Offset < offer.Size)
            {
                await using var content = await DownloadAsync($"content?id={offer.Id}&offset={at.Offset}", ct);
                if (await _engine.ReceiveAsync(offer.Id, at.Offset, content, ct) < offer.Size) throw new HttpIOException(HttpRequestError.ResponseEnded);
            }
            await _engine.FinishReceiveAsync(offer.Id, ct);
        }
        await PostAsync<FileOutcome>("received?id=" + offer.Id, new FileOutcome(true), ct);
    }

    private async Task<Stream> DownloadAsync(string path, CancellationToken ct)
    {
        using var limit = Limit(ct);
        var response = await _http.SendAsync(new(HttpMethod.Get, "api/files/" + path), HttpCompletionOption.ResponseHeadersRead, limit.Token);
        if (!response.IsSuccessStatusCode) using (response) await ReadAsync<object>(response, limit.Token);
        return new SteadyStream(await response.Content.ReadAsStreamAsync(ct), response, IdleTimeout);
    }

    // ---- Shelf ----------------------------------------------------------------------------------------

    /// <summary>Asks the owner of a shelf entry to send it. It then arrives like any other file.</summary>
    public Task TakeAsync(string entryId, CancellationToken ct = default) => PostAsync<FileOutcome>("take", new FileId(entryId), ct, patient: true);

    // ---- Shared folder --------------------------------------------------------------------------------

    private async Task FolderLoopAsync()
    {
        var again = 0;
        while (!_closed.IsCancellationRequested)
        {
            try { await _toSync.WaitAsync(FolderEvery, _closed.Token); } catch (OperationCanceledException) { return; }
            FolderSync? sync; lock (_gate) sync = _sync;
            if (sync == null || Snapshot is not { Folder: not null }) continue;
            try
            {
                var report = await sync.RunAsync(_closed.Token);
                LastFolder = report; LastFolderUtc = DateTime.UtcNow; FolderProblem = report.Problem;
                again = report.Again ? Math.Min(again + 1, 5) : 0; // A file that stays open elsewhere isn't asked about every few seconds.
                if (report.Again || report.LookAgainIn != null) _ = Task.Delay(report.LookAgainIn ?? TimeSpan.FromSeconds(2 << again), _closed.Token).ContinueWith(_ => WakeFolder(), TaskContinuationOptions.OnlyOnRanToCompletion);
            }
            catch (OperationCanceledException) when (_closed.IsCancellationRequested) { return; }
            catch (Exception ex) when (IsTrouble(ex) || ex is ArgumentException)
            {
                PeerSyncLog.Error("folder", "Syncing the shared folder", ex);
                FolderProblem = ex is FolderMissingException or FileRefusedException || ex is IOException and not HttpIOException && ex.InnerException == null ? ex.Message : null;
                if (FolderProblem == null) _ = Task.Delay(TimeSpan.FromSeconds(5), _closed.Token).ContinueWith(_ => WakeFolder(), TaskContinuationOptions.OnlyOnRanToCompletion);
            }
            finally { FolderProgress = null; Changed?.Invoke(); }
        }
    }

    async Task<FolderListing> IFolderHost.ListAsync(CancellationToken ct)
    {
        // The other device may first have to read new files, so this one gets minutes rather than seconds.
        using var limit = Limit(ct, patient: true);
        using var response = await _http.GetAsync("api/files/folder", limit.Token);
        return await ReadAsync<FolderListing>(response, limit.Token);
    }

    Task<Stream> IFolderHost.DownloadAsync(SharedFile file, long offset, CancellationToken ct) =>
        DownloadAsync($"folder/content?path={Uri.EscapeDataString(file.Path)}&hash={file.Hash}&offset={offset}", ct);

    async Task<bool> IFolderHost.UploadAsync(SharedFile file, string? replaces, Func<long, Task<Stream>> open, CancellationToken ct)
    {
        var upload = new FolderUpload(file, replaces);
        return (await UploadAsync("folder/begin", upload, "folder/data?id=" + FileRoutes.PartOf(file), file.Size, open, null,
            () => PostAsync<FolderAnswer>("folder/finish", upload, ct, patient: true), ct))?.Done == true;
    }

    async Task<bool> IFolderHost.DeleteAsync(string path, string hash, CancellationToken ct) =>
        (await PostAsync<FolderAnswer>("folder/delete", new FolderDelete(path, hash), ct)).Done;

    // ---- Requests -------------------------------------------------------------------------------------

    private CancellationTokenSource Limit(CancellationToken ct, bool patient = false)
    {
        var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(patient ? TimeSpan.FromMinutes(30) : IdleTimeout * 2);
        return limit;
    }

    private async Task<T> PostAsync<T>(string path, object body, CancellationToken ct, bool patient = false)
    {
        using var limit = path == "poll" ? CancellationTokenSource.CreateLinkedTokenSource(ct) : Limit(ct, patient);
        using var response = await _http.PostAsync("api/files/" + path, JsonContent.Create(body, body.GetType(), options: FileRoutes.Json), limit.Token);
        return await ReadAsync<T>(response, limit.Token);
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.IsSuccessStatusCode) return await response.Content.ReadFromJsonAsync<T>(FileRoutes.Json, ct) ?? throw new InvalidDataException("Empty answer.");
        FileProblem? problem = null;
        try { problem = await response.Content.ReadFromJsonAsync<FileProblem>(FileRoutes.Json, ct); }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or NotSupportedException or InvalidOperationException) { }
        if (problem?.Error is { Length: > 0 } error && (int)response.StatusCode is 400 or 403 or 409 or 410 or 422)
            throw new FileRefusedException(FileHub.Trim(error), gone: response.StatusCode == HttpStatusCode.Gone);
        throw new HttpRequestException($"The other device answered {(int)response.StatusCode}.", null, response.StatusCode);
    }

    private static async Task Quietly(Func<Task> action) { try { await action(); } catch (Exception ex) when (IsTrouble(ex) || ex is ObjectDisposedException) { } }

    public async ValueTask DisposeAsync()
    {
        _engine.WorkAdded -= OnWork; _engine.ShelfChanged -= OnShelf; _engine.Stopped -= OnStopped;
        if (_chat != null) _chat.WorkAdded -= OnChat;
        SetFolder(null);
        _closed.Cancel();
        try { await Task.WhenAll(_loops); } catch (Exception ex) when (IsTrouble(ex)) { }
        _http.Dispose();
    }

    /// <summary>A download that fails when nothing arrives for a while, instead of hanging on a computer that went to sleep.</summary>
    private sealed class SteadyStream(Stream inner, HttpResponseMessage response, TimeSpan idle) : Stream
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct); limit.CancelAfter(idle);
            try { return await inner.ReadAsync(buffer, limit.Token); }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new HttpIOException(HttpRequestError.ResponseEnded, "The other device stopped answering."); }
        }
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken ct) => ReadAsync(buffer.AsMemory(offset, count), ct).AsTask();
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool disposing) { if (disposing) { inner.Dispose(); response.Dispose(); } base.Dispose(disposing); }
        public override bool CanRead => true; public override bool CanSeek => false; public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
