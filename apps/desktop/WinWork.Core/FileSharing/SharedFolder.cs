using System.Text.Json;
using WinWork.Core.PeerSync;

namespace WinWork.Core.FileSharing;

/// <summary>One file in a shared folder. The path uses '/' and is legal on Windows and Mac.</summary>
public sealed record SharedFile(string Path, long Size, DateTime ModifiedUtc, string Hash);
/// <summary>A file that can't be shared as it is, and why.</summary>
public sealed record FolderSkip(string Path, string Reason);
/// <summary>
/// What is in a shared folder. <see cref="Blind"/> lists what couldn't be read just now (folders end in '/'):
/// "I can't see it" must never be taken for "it was deleted".
/// </summary>
public sealed record FolderListing(string FolderId, long Revision, IReadOnlyList<SharedFile> Files, IReadOnlyList<string> Blind, IReadOnlyList<FolderSkip> Skipped)
{
    public bool IsBlindTo(string path)
    {
        var key = SharedNames.Key(path);
        return Blind.Any(b => b.EndsWith('/') ? key.StartsWith(SharedNames.Key(b), StringComparison.Ordinal) : SharedNames.Key(b) == key);
    }
}

public sealed class FolderMissingException(string folder) : IOException(
    $"The shared folder “{folder}” is missing. If it is on another drive, connect that drive. Nothing was deleted on your other devices.");

/// <summary>
/// The shared folder on this device's disk. Finds out what changed, and replaces or removes a file only when it is still
/// the version the caller knows. Replaced and deleted files go to a hidden trash inside the folder for 30 days.
/// </summary>
public sealed class SharedFolder : IDisposable
{
    public const int MaxFiles = 50_000;
    public static readonly TimeSpan KeepTrash = TimeSpan.FromDays(30);
    public const long MaxTrashBytes = 10L * 1024 * 1024 * 1024;
    internal static TimeSpan SettleTime = TimeSpan.FromSeconds(2);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly string _cacheFile;
    private readonly System.Threading.Timer _settle;
    private Dictionary<string, SharedFile> _known = new(StringComparer.Ordinal); // By key, from the last scan.
    private FolderListing? _last;
    private FileSystemWatcher? _watcher;
    private long _revision = DateTime.UtcNow.Ticks;
    private volatile bool _disposed;

    private SharedFolder(string root, string id, string dataFolder)
    {
        Root = root; Id = id;
        _cacheFile = Path.Combine(dataFolder, $"folder-{id}.json");
        Partials = new(Path.Combine(Private, "arriving"));
        _settle = new(_ => _ = CheckAsync());
        try { if (File.Exists(_cacheFile)) _known = JsonSerializer.Deserialize<Dictionary<string, SharedFile>>(File.ReadAllText(_cacheFile)) ?? new(StringComparer.Ordinal); }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException) { } // Only saves time.
        Watch();
    }

    public string Root { get; }
    /// <summary>Travels with the folder, so an empty drive mounted in its place isn't mistaken for it.</summary>
    public string Id { get; }
    public long Revision => Interlocked.Read(ref _revision);
    public PartialFiles Partials { get; }
    /// <summary>Raised (on any thread) after the contents really changed.</summary>
    public event Action? Changed;
    private string Private => Path.Combine(Root, SharedNames.PrivateFolder);
    private static string Marker(string root) => Path.Combine(root, SharedNames.PrivateFolder, "folder.json");
    private sealed record MarkerFile(string Id);

    /// <summary>
    /// Opens a shared folder. Only <paramref name="create"/> (the person just switched it on) makes a missing one:
    /// after that, a folder without its marker is a missing folder.
    /// </summary>
    public static SharedFolder Open(string root, string dataFolder, bool create)
    {
        FileEngine.CheckFolder(root);
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        if (ReadId(root) is { } id) return new(root, id, dataFolder);
        if (!create) throw new FolderMissingException(root);
        Directory.CreateDirectory(root);
        id = PartialFiles.NewId();
        PrivateFolders.WriteAll(Marker(root), JsonSerializer.Serialize(new MarkerFile(id)));
        return new(root, id, dataFolder);
    }

    private static string? ReadId(string root)
    {
        try { return File.Exists(Marker(root)) && JsonSerializer.Deserialize<MarkerFile>(File.ReadAllText(Marker(root))) is { } m && PartialFiles.IsId(m.Id) ? m.Id : null; }
        catch (JsonException) { return null; }
    }

    private void RequireFolder() { if (ReadId(Root) != Id) throw new FolderMissingException(Root); }

    // ---- Looking --------------------------------------------------------------------------------------

    /// <summary>Lists the folder, reading only files that changed since last time.</summary>
    public async Task<FolderListing> ScanAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        FolderListing listing; bool changed;
        try { (listing, changed) = await ScanCoreAsync(ct); }
        finally { _gate.Release(); }
        if (changed) Changed?.Invoke();
        return listing;
    }

    private async Task<(FolderListing, bool)> ScanCoreAsync(CancellationToken ct)
    {
        RequireFolder();
        var found = new Dictionary<string, SharedFile>(StringComparer.Ordinal);
        var blind = new List<string>(); var skipped = new List<FolderSkip>();
        var now = DateTime.UtcNow; var again = false;
        async Task Walk(DirectoryInfo folder, string prefix)
        {
            FileSystemInfo[] entries;
            try { entries = folder.GetFileSystemInfos(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { blind.Add(prefix); return; }
            foreach (var entry in entries.OrderBy(e => e.Name, StringComparer.Ordinal))
            {
                ct.ThrowIfCancellationRequested();
                if (SharedNames.IsJunk(entry.Name)) continue;
                var path = prefix + SharedNames.Compose(entry.Name);
                if (entry.LinkTarget != null) { skipped.Add(new(path, "It is a link. Put the file itself in the folder.")); continue; }
                if (!SharedNames.IsPortable(path)) { skipped.Add(new(path, "Windows and Mac don't both allow this name. Rename it.")); continue; }
                if (entry is DirectoryInfo sub) { await Walk(sub, path + "/"); continue; }
                var key = SharedNames.Key(path);
                if (found.ContainsKey(key)) { skipped.Add(new(path, "Another file has the same name apart from capital letters. Rename one.")); continue; }
                if (found.Count >= MaxFiles) throw new IOException($"The shared folder holds more than {MaxFiles:N0} files. Move some out.");
                var file = (FileInfo)entry;
                try
                {
                    var modified = file.LastWriteTimeUtc;
                    if (_known.TryGetValue(key, out var known) && known.Size == file.Length && known.ModifiedUtc == modified) { found[key] = known with { Path = path }; continue; }
                    var age = now - modified;
                    if (age >= TimeSpan.Zero && age < SettleTime) { blind.Add(path); again = true; continue; } // Probably still being written.
                    var size = file.Length;
                    var hash = await PartialFiles.HashAsync(file.FullName, ct);
                    file.Refresh();
                    if (!file.Exists || file.Length != size || file.LastWriteTimeUtc != modified) { blind.Add(path); again = true; continue; }
                    found[key] = new(path, size, modified, hash);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { blind.Add(path); again = true; }
            }
        }
        await Walk(new DirectoryInfo(Root), "");
        RequireFolder(); // The drive could have gone away halfway.
        // What can't be read now keeps its last known state, so it is recognised when it can be read again.
        var next = new Dictionary<string, SharedFile>(found, StringComparer.Ordinal);
        var probe = new FolderListing(Id, 0, [], blind, []);
        if (blind.Count > 0) foreach (var (key, file) in _known) if (!next.ContainsKey(key) && probe.IsBlindTo(file.Path)) next[key] = file;
        var files = found.Values.OrderBy(f => f.Path, StringComparer.Ordinal).ToArray();
        var changed = _last == null || !_last.Files.SequenceEqual(files);
        if (changed)
        {
            Interlocked.Increment(ref _revision);
            try { PrivateFolders.WriteAll(_cacheFile, JsonSerializer.Serialize(next)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        _known = next;
        _last = new(Id, Revision, files, blind, skipped);
        if (again && !_disposed) _settle.Change(SettleTime + TimeSpan.FromSeconds(1), Timeout.InfiniteTimeSpan);
        return (_last, changed);
    }

    /// <summary>Looks for changes and raises <see cref="Changed"/> when there are any. Never throws.</summary>
    public async Task CheckAsync()
    {
        if (_disposed) return;
        try { await ScanAsync(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ObjectDisposedException) { PeerSyncLog.Error("folder", "Looking through the shared folder", ex); }
    }

    private void Watch()
    {
        try
        {
            _watcher = new(Root) { IncludeSubdirectories = true, InternalBufferSize = 64 * 1024 };
            void Noticed(string? name)
            {
                if (_disposed || name != null && (name == SharedNames.PrivateFolder || name.StartsWith(SharedNames.PrivateFolder + Path.DirectorySeparatorChar, StringComparison.Ordinal))) return;
                try { _settle.Change(TimeSpan.FromSeconds(1), Timeout.InfiniteTimeSpan); } catch (ObjectDisposedException) { }
            }
            _watcher.Changed += (_, e) => Noticed(e.Name); _watcher.Created += (_, e) => Noticed(e.Name);
            _watcher.Deleted += (_, e) => Noticed(e.Name); _watcher.Renamed += (_, _) => Noticed(null);
            _watcher.Error += (_, _) => Noticed(null);
            _watcher.EnableRaisingEvents = true;
        }
        // Some drives can't be watched. The regular look every minute still finds changes.
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or PlatformNotSupportedException) { _watcher?.Dispose(); _watcher = null; }
    }

    // ---- Changing -------------------------------------------------------------------------------------

    /// <summary>Opens a file when it is still the version with this hash.</summary>
    public async Task<FileStream> OpenAsync(string path, string hash, long offset, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            RequireFolder();
            if (Find(path) is not { } file || file.Hash != hash || !IsStill(file)) { _settle.Change(TimeSpan.FromSeconds(1), Timeout.InfiniteTimeSpan); throw new FileRefusedException("The file changed. It will be copied in a moment.", gone: true); }
            var stream = new FileStream(SharedNames.Inside(Root, file.Path), FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.Asynchronous | FileOptions.SequentialScan);
            stream.Seek(Math.Min(offset, stream.Length), SeekOrigin.Begin);
            return stream;
        }
        finally { _gate.Release(); }
    }

    private SharedFile? Find(string path) => _known.GetValueOrDefault(SharedNames.Key(path));
    private bool IsStill(SharedFile file)
    {
        var info = new FileInfo(SharedNames.Inside(Root, file.Path));
        return info.Exists && info.Length == file.Size && info.LastWriteTimeUtc == file.ModifiedUtc;
    }

    /// <summary>
    /// Whether the file at <paramref name="path"/> is exactly the version with this hash, or absent when that is null.
    /// Looks at the disk, not at the last scan.
    /// </summary>
    private async Task<bool> IsVersionAsync(string path, string? hash, CancellationToken ct)
    {
        var full = SharedNames.Inside(Root, Find(path)?.Path ?? path);
        if (!SharedNames.Exists(full)) return hash == null;
        if (hash == null || !File.Exists(full)) return false;
        if (Find(path) is { } known && IsStill(known)) return known.Hash == hash;
        return await PartialFiles.HashAsync(full, ct) == hash;
    }

    /// <summary>
    /// Moves a complete file into the folder when what is there now is still <paramref name="replaces"/> (null: nothing).
    /// Returns false, and changes nothing, when it isn't. The old version goes to the trash.
    /// </summary>
    public async Task<bool> PutAsync(SharedFile file, string half, string? replaces, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            RequireFolder();
            if (!SharedNames.IsPortable(file.Path) || SharedNames.IsJunk(file.Path.Split('/')[^1])) throw new IOException("This file name can't be used here.");
            if (!await IsVersionAsync(file.Path, replaces, ct)) return false;
            // Keeps the spelling (capitals) this device already uses.
            var target = SharedNames.Inside(Root, Find(file.Path)?.Path ?? file.Path);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            FileEngine.SetModified(half, file.ModifiedUtc);
            if (replaces != null) Discard(target);
            File.Move(half, target, overwrite: false);
            Remember(target, file.Hash);
            return true;
        }
        finally { _gate.Release(); }
    }

    /// <summary>Moves a file to the trash when it is still this version. True when it is gone afterwards.</summary>
    public async Task<bool> RemoveAsync(string path, string hash, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            RequireFolder();
            if (await IsVersionAsync(path, null, ct)) return true;
            if (!await IsVersionAsync(path, hash, ct)) return false;
            var full = SharedNames.Inside(Root, Find(path)?.Path ?? path);
            Discard(full);
            _known.Remove(SharedNames.Key(path));
            // Folders themselves aren't shared, so one emptied by this goes too.
            for (var folder = Path.GetDirectoryName(full); folder != null && folder.Length > Root.Length; folder = Path.GetDirectoryName(folder))
            {
                if (Directory.EnumerateFileSystemEntries(folder).Any(e => !SharedNames.IsJunk(Path.GetFileName(e)))) break;
                try { Directory.Delete(folder, recursive: false); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { break; }
            }
            return true;
        }
        finally { _gate.Release(); }
    }

    /// <summary>Both sides changed this file: the version here steps aside under a new name. Null when it changed again meanwhile.</summary>
    public async Task<SharedFile?> SetAsideAsync(SharedFile file, string deviceName, DateTime nowLocal, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            RequireFolder();
            if (!await IsVersionAsync(file.Path, file.Hash, ct)) return null;
            var full = SharedNames.Inside(Root, file.Path);
            var name = Path.GetFileName(full); var extension = Path.GetExtension(name);
            if (extension.Length == name.Length) extension = "";
            var target = FileEngine.MoveToFreeName(full, Path.GetDirectoryName(full)!,
                SharedNames.Clean($"{name[..^extension.Length]} ({SharedNames.Clean(deviceName)} {nowLocal:yyyy-MM-dd}){extension}"));
            _known.Remove(SharedNames.Key(file.Path));
            return Remember(target, file.Hash);
        }
        finally { _gate.Release(); }
    }

    private SharedFile Remember(string full, string hash)
    {
        var info = new FileInfo(full);
        var path = SharedNames.Compose(Path.GetRelativePath(Root, full).Replace(Path.DirectorySeparatorChar, '/'));
        var file = new SharedFile(path, info.Length, info.LastWriteTimeUtc, hash);
        _known[SharedNames.Key(path)] = file;
        try { _settle.Change(TimeSpan.FromSeconds(1), Timeout.InfiniteTimeSpan); } catch (ObjectDisposedException) { }
        return file;
    }

    private string Trash => Path.Combine(Private, "trash");
    private void Discard(string full)
    {
        var folder = Path.Combine(Trash, DateTime.Now.ToString("yyyy-MM-dd"));
        PrivateFolders.Create(Trash); Directory.CreateDirectory(folder);
        FileEngine.MoveToFreeName(full, folder, Path.GetFileName(full));
    }

    /// <summary>Where replaced and deleted files are kept.</summary>
    public string TrashFolder => Trash;

    /// <summary>Empties the trash of days older than 30, and the oldest days beyond 10 GB.</summary>
    public void PruneTrash(DateTime today)
    {
        if (!Directory.Exists(Trash)) return;
        long kept = 0;
        foreach (var day in new DirectoryInfo(Trash).GetDirectories().OrderByDescending(d => d.Name, StringComparer.Ordinal))
        {
            if (!DateTime.TryParseExact(day.Name, "yyyy-MM-dd", null, System.Globalization.DateTimeStyles.None, out var date)) continue;
            kept += day.EnumerateFiles().Sum(f => f.Length);
            if (today - date <= KeepTrash && (kept <= MaxTrashBytes || date >= today)) continue;
            try { day.Delete(recursive: true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        Partials.Prune(DateTime.UtcNow);
    }

    public void Dispose() { _disposed = true; _watcher?.Dispose(); _settle.Dispose(); }
}
