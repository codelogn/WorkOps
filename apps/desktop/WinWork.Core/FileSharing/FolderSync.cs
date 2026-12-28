using System.Text.Json;
using WinWork.Core.PeerSync;

namespace WinWork.Core.FileSharing;

public enum FolderAction { Upload, Download, DeleteHere, DeleteThere, KeepBoth, Remember, Forget }
public sealed record FolderStep(FolderAction Action, string Path, SharedFile? Here, SharedFile? There);

/// <summary>
/// Decides what to do about each file by comparing three states: here, there, and what both had after the last sync.
/// A changed file always wins over a deleted one, and two different changes keep both versions.
/// </summary>
public static class FolderPlanner
{
    public static IReadOnlyList<FolderStep> Plan(IReadOnlyDictionary<string, string> before, FolderListing here, FolderListing there)
    {
        var mine = here.Files.ToDictionary(f => SharedNames.Key(f.Path)); var theirs = there.Files.ToDictionary(f => SharedNames.Key(f.Path));
        var steps = new List<FolderStep>();
        foreach (var key in mine.Keys.Concat(theirs.Keys).Concat(before.Keys).Distinct().Order(StringComparer.Ordinal))
        {
            var h = mine.GetValueOrDefault(key); var t = theirs.GetValueOrDefault(key); var b = before.GetValueOrDefault(key);
            var path = h?.Path ?? t?.Path ?? key;
            if (h == null && here.IsBlindTo(path) || t == null && there.IsBlindTo(path)) continue; // Can't tell yet.
            void Add(FolderAction action) => steps.Add(new(action, path, h, t));
            if (h?.Hash == t?.Hash) { if (h == null) Add(FolderAction.Forget); else if (b != h.Hash) Add(FolderAction.Remember); }
            else if (h?.Hash == b) Add(t == null ? FolderAction.DeleteHere : FolderAction.Download);
            else if (t?.Hash == b) Add(h == null ? FolderAction.DeleteThere : FolderAction.Upload);
            else if (h == null) Add(FolderAction.Download);
            else if (t == null) Add(FolderAction.Upload);
            else Add(FolderAction.KeepBoth);
        }
        return steps;
    }

    /// <summary>Ten or more files and over half of the folder at once looks like an accident, so somebody is asked first.</summary>
    public static bool IsSuspicious(int deletes, int before) => deletes >= 10 && deletes * 2 > before;
}

/// <summary>The shared folder on the device that shares, as reached over the network.</summary>
public interface IFolderHost
{
    Task<FolderListing> ListAsync(CancellationToken ct);
    /// <summary>Continues at <paramref name="offset"/>. Throws <see cref="FileRefusedException"/> when that version is gone.</summary>
    Task<Stream> DownloadAsync(SharedFile file, long offset, CancellationToken ct);
    /// <summary>False when the file there is no longer <paramref name="replaces"/>.</summary>
    Task<bool> UploadAsync(SharedFile file, string? replaces, Func<long, Task<Stream>> open, CancellationToken ct);
    Task<bool> DeleteAsync(string path, string hash, CancellationToken ct);
}

public sealed record FolderReport(int Sent = 0, int Received = 0, int Deleted = 0, int KeptBoth = 0, int Files = 0, int HeldDeletes = 0, bool HeldAreHere = false,
    bool Again = false, IReadOnlyList<FolderSkip>? Skipped = null, string? Problem = null)
{
    /// <summary>Set when files are gone but it is too early to pass that on: how long until the next look.</summary>
    public TimeSpan? LookAgainIn { get; init; }
}

/// <summary>
/// Keeps this device's shared folder the same as the sharing device's. One run at a time.
/// Somebody deleting many files takes a while, and a run can start in the middle of it. So deletions wait until no more
/// files disappear for <see cref="QuietTime"/>, and those of the last <see cref="OneDeletion"/> count together.
/// </summary>
public sealed class FolderSync(SharedFolder folder, IFolderHost host, string dataFolder, string deviceName, TimeProvider? clock = null)
{
    internal static readonly TimeSpan QuietTime = TimeSpan.FromSeconds(3);
    /// <summary>Also the longest that a deletion waits in a folder where files keep disappearing.</summary>
    internal static readonly TimeSpan OneDeletion = TimeSpan.FromMinutes(5);

    private sealed record PassedOn(FolderAction Kind, DateTimeOffset At, int Files);
    private sealed class Memory
    {
        public string HostFolderId { get; set; } = "";
        public Dictionary<string, string> Files { get; set; } = [];
        /// <summary>Deletions already carried out on the other side, as long as more of the same may follow.</summary>
        public List<PassedOn> Deleted { get; set; } = [];
        /// <summary>What was asked about and not answered yet. Waiting long enough is not an answer.</summary>
        public HashSet<FolderAction> Asked { get; set; } = [];
    }
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private HashSet<(FolderAction, string)> _missing = [];
    private DateTimeOffset _firstMissing, _lastMissing;
    private readonly string _memoryFile = Path.Combine(dataFolder, $"folder-{folder.Id}-synced.json");
    private bool _allowDeletes, _undoDeletes;
    /// <summary>How far a run is: done, of how many.</summary>
    public event Action<int, int>? Progress;

    /// <summary>The person says the missing files really were deleted: the next run deletes them on the other side too.</summary>
    public void AllowDeletes() { _allowDeletes = true; _undoDeletes = false; }
    /// <summary>The person wants them back: the next run copies them back from the side that still has them.</summary>
    public void UndoDeletes() { _undoDeletes = true; _allowDeletes = false; }

    public async Task<FolderReport> RunAsync(CancellationToken ct = default)
    {
        var there = await host.ListAsync(ct);
        var here = await folder.ScanAsync(ct);
        var memory = Load();
        // Another folder on the other side: nothing is known about it, so the two are merged and nothing is deleted.
        if (memory.HostFolderId != there.FolderId) memory = new() { HostFolderId = there.FolderId };
        var steps = FolderPlanner.Plan(memory.Files, here, there);
        var report = new FolderReport(Files: here.Files.Count, Skipped: [.. here.Skipped, .. there.Skipped.Select(s => s with { Reason = s.Reason + " (On the other device.)" })], Again: here.Blind.Count + there.Blind.Count > 0);

        var held = new HashSet<FolderStep>();
        var now = _clock.GetUtcNow();
        memory.Deleted.RemoveAll(d => !memory.Asked.Contains(d.Kind) && (now - d.At > OneDeletion || d.At > now));
        var settled = Settled(steps, now, out var wait);
        foreach (var kind in new[] { FolderAction.DeleteHere, FolderAction.DeleteThere })
        {
            var deletes = steps.Where(s => s.Action == kind).ToArray();
            if (_undoDeletes) { foreach (var step in deletes) { memory.Files.Remove(SharedNames.Key(step.Path)); held.Add(step); } if (deletes.Length > 0) report = report with { Again = true }; }
            else if (!_allowDeletes && deletes.Length > 0)
            {
                var before = memory.Deleted.Where(d => d.Kind == kind).Sum(d => d.Files);
                if (FolderPlanner.IsSuspicious(deletes.Length + before, memory.Files.Count + before) && (settled || memory.Asked.Contains(kind)))
                {
                    held.UnionWith(deletes); memory.Asked.Add(kind);
                    report = report with { HeldDeletes = report.HeldDeletes + deletes.Length, HeldAreHere = kind == FolderAction.DeleteHere };
                    continue;
                }
                if (!settled) { held.UnionWith(deletes); report = report with { LookAgainIn = wait }; continue; }
            }
            memory.Asked.Remove(kind); // Answered, or the files are back.
        }
        // What the person agreed to is no reason to ask again about the next file.
        var agreed = _allowDeletes; if (_allowDeletes || _undoDeletes) memory.Deleted.Clear();
        _allowDeletes = _undoDeletes = false;

        var work = steps.Where(s => !held.Contains(s)).ToArray();
        // Remembering costs nothing; copies come before deletes, so a moved file is never missing from both.
        var ordered = work.OrderBy(s => s.Action switch { FolderAction.Remember or FolderAction.Forget => 0, FolderAction.DeleteHere or FolderAction.DeleteThere => 2, _ => 1 }).ToArray();
        var deleted = new Dictionary<FolderAction, int>();
        var total = ordered.Count(s => s.Action is not (FolderAction.Remember or FolderAction.Forget)); var done = 0;
        try
        {
            foreach (var step in ordered)
            {
                ct.ThrowIfCancellationRequested();
                if (step.Action is not (FolderAction.Remember or FolderAction.Forget)) Progress?.Invoke(++done, total);
                try
                {
                    if (!await DoAsync(step, memory)) report = report with { Again = true };
                }
                catch (FileRefusedException) { report = report with { Again = true }; } // Changed under our hands; next run sees the new state.
                catch (FolderMissingException) { throw; }
                // One file that can't be written here doesn't stop the others.
                catch (Exception ex) when (ex is UnauthorizedAccessException or IOException and not HttpIOException && ex.InnerException is not System.Net.Sockets.SocketException)
                { PeerSyncLog.Error("folder", step.Action.ToString(), ex); report = report with { Problem = $"“{step.Path}”: {ex.Message}" }; }
            }
        }
        finally
        {
            if (!agreed) memory.Deleted.AddRange(deleted.Select(d => new PassedOn(d.Key, now, d.Value)));
            Save(memory);
        }
        return report;

        async Task<bool> DoAsync(FolderStep step, Memory known)
        {
            var key = SharedNames.Key(step.Path);
            switch (step.Action)
            {
                case FolderAction.Remember: known.Files[key] = step.Here!.Hash; return true;
                case FolderAction.Forget: known.Files.Remove(key); return true;
                case FolderAction.Upload:
                    if (!await SendAsync(step.Here!, step.There?.Hash)) return false;
                    known.Files[key] = step.Here!.Hash; report = report with { Sent = report.Sent + 1 }; return true;
                case FolderAction.Download:
                    if (!await FetchAsync(step.There!, step.Here?.Hash)) return false;
                    known.Files[key] = step.There!.Hash; report = report with { Received = report.Received + 1 }; return true;
                case FolderAction.DeleteHere:
                    if (!await folder.RemoveAsync(step.Path, step.Here!.Hash, ct)) return false;
                    known.Files.Remove(key); deleted[step.Action] = deleted.GetValueOrDefault(step.Action) + 1; report = report with { Deleted = report.Deleted + 1 }; return true;
                case FolderAction.DeleteThere:
                    if (!await host.DeleteAsync(step.There!.Path, step.There.Hash, ct)) return false;
                    known.Files.Remove(key); deleted[step.Action] = deleted.GetValueOrDefault(step.Action) + 1; report = report with { Deleted = report.Deleted + 1 }; return true;
                default:
                    if (await folder.SetAsideAsync(step.Here!, deviceName, DateTime.Now, ct) is not { } aside) return false;
                    known.Files.Remove(key);
                    report = report with { KeptBoth = report.KeptBoth + 1 };
                    if (!await FetchAsync(step.There!, null)) return false;
                    known.Files[key] = step.There!.Hash;
                    if (!await SendAsync(aside, null)) return false;
                    known.Files[SharedNames.Key(aside.Path)] = aside.Hash; return true;
            }
        }

        Task<bool> SendAsync(SharedFile file, string? replaces) =>
            host.UploadAsync(file, replaces, async offset => await folder.OpenAsync(file.Path, file.Hash, offset, ct), ct);

        async Task<bool> FetchAsync(SharedFile file, string? replaces)
        {
            if (!PartialFiles.IsHash(file.Hash) || !SharedNames.IsPortable(file.Path)) throw new IOException("The other device sent invalid file details.");
            var id = file.Hash[..32].ToLowerInvariant(); // The same content continues where an earlier try stopped.
            var have = await folder.Partials.BeginAsync(id, file.Size, file.Hash, ct);
            if (have < file.Size)
            {
                await using var content = await host.DownloadAsync(file, have, ct);
                await folder.Partials.AppendAsync(id, have, content, null, ct);
            }
            var half = "";
            // PutAsync is async and checks the disk itself, so take the finished half out first.
            await folder.Partials.FinishAsync(id, path => { half = path + ".ready"; File.Move(path, half, overwrite: true); return true; }, ct);
            try { return await folder.PutAsync(file, half, replaces, ct); }
            finally { if (File.Exists(half)) File.Delete(half); }
        }
    }

    /// <summary>Whether the files that are gone stopped becoming more, so all of them can be counted.</summary>
    private bool Settled(IReadOnlyList<FolderStep> steps, DateTimeOffset now, out TimeSpan wait)
    {
        var missing = steps.Where(s => s.Action is FolderAction.DeleteHere or FolderAction.DeleteThere).Select(s => (s.Action, SharedNames.Key(s.Path))).ToHashSet();
        if (!_missing.Overlaps(missing)) _firstMissing = now;
        if (!missing.IsSubsetOf(_missing)) _lastMissing = now;
        _missing = missing;
        var quiet = now - _lastMissing;
        wait = quiet < TimeSpan.Zero ? QuietTime : QuietTime - quiet; // The clock was set back.
        return wait <= TimeSpan.Zero || now - _firstMissing >= OneDeletion;
    }

    private Memory Load()
    {
        try { return File.Exists(_memoryFile) ? JsonSerializer.Deserialize<Memory>(File.ReadAllText(_memoryFile)) ?? new() : new(); }
        catch (JsonException) { return new(); } // Then nothing is known: the folders merge and nothing is deleted.
    }
    private void Save(Memory memory) => PrivateFolders.WriteAll(_memoryFile, JsonSerializer.Serialize(memory));
}
