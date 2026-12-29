using WinWork.Core.PeerSync;

namespace WinWork.Core.FileSharing;

/// <summary>One line in the list of transfers: a file, or a whole folder that was sent at once.</summary>
public sealed record TransferLine(string Key, bool Incoming, string Title, string Detail, double Progress, FileJobState State, string? Path)
{
    public bool CanStop => State is FileJobState.Preparing or FileJobState.Waiting or FileJobState.Moving;
    public bool CanRetry => !Incoming && State is FileJobState.Failed or FileJobState.Stopped && !Incoming;
    public bool CanShow => Path != null && State == FileJobState.Done;
}

/// <summary>The words of the Share files window, the same on Windows and Mac.</summary>
public static class FileShareText
{
    public const string Title = "Share files";
    public const string Intro = "Send files between your paired computers. They go straight from one to the other over your own network, encrypted.";
    public const string TurnOn = "Share files with my paired devices";
    public const string TurnOnHint = "Turn this on here and on the other computer. Only devices you paired in LAN sync can send files here or take files from your shelf.";
    public const string TurnOnFirst = "Turn on file sharing first.";
    public const string NotConnected = "The other device can't be reached right now.";
    public const string SendTitle = "Send to a device";
    public const string DropHint = "Drop files or folders here, or choose them.";
    public const string ShelfTitle = "Shelf";
    public const string ShelfHint = "Put files here so your other computers can take them when they need them. Nothing is copied until then, and this computer has to be on.";
    public const string FolderTitle = "Shared folder";
    public const string FolderTurnOn = "Keep a shared folder the same on my computers";
    public const string FolderHint = "Anything you put in this folder appears on your other computers. If a file changes in two places, both versions stay. " +
        "Deleted and replaced files are kept for 30 days in the folder's hidden trash.";

    public static string Size(long bytes)
    {
        string[] units = ["bytes", "KB", "MB", "GB", "TB"];
        double size = bytes; var unit = 0;
        while (size >= 1000 && unit < units.Length - 1) { size /= 1024; unit++; }
        return unit == 0 ? bytes == 1 ? "1 byte" : $"{bytes} bytes" : $"{(size >= 100 ? size.ToString("0") : size.ToString("0.#"))} {units[unit]}";
    }

    public static string Files(int count) => count == 1 ? "1 file" : $"{count:N0} files";

    public static string Status(bool enabled, bool sharing, bool paired, IReadOnlyList<FilePeer> peers, FileLinkState? link, string? pairedName)
    {
        var name = pairedName ?? "the paired device";
        if (!sharing && !paired) return "Pair your computers first, in Settings → LAN sync.";
        if (!enabled) return "File sharing is off on this computer.";
        if (sharing)
        {
            if (peers.Count == 0) return "Pair your other computer first, in Settings → LAN sync there.";
            var online = peers.Where(p => p.Online).Select(p => p.Name).ToArray();
            return online.Length > 0 ? "Connected to " + string.Join(", ", online)
                : "Your other computer isn't connected. WorkOps must be open there, with file sharing turned on. Files you send wait here until it is.";
        }
        return link switch
        {
            FileLinkState.Online => "Connected to " + name,
            FileLinkState.OffThere => $"File sharing is off on {name}. Turn it on in Share files there.",
            FileLinkState.OldVersion => $"{name} runs an older WorkOps without file sharing. Update WorkOps there.",
            FileLinkState.PairAgain => $"{name} doesn't recognise this computer for file sharing. In Settings → LAN sync, unpair, then pair again.",
            FileLinkState.Unreachable => $"{name} can't be reached. It must be on, on this network, with WorkOps open. Files you send wait here until it is.",
            _ => $"Connecting to {name}…"
        };
    }

    public static string Folder(bool enabled, string? problem, bool sharing, string? pairedName, bool? onThere, (int Done, int Total)? progress, FolderReport? last)
    {
        var name = pairedName ?? "the other device";
        if (!enabled) return "";
        if (problem != null) return problem;
        if (sharing) return "On. Your paired computers keep their folder the same as this one.";
        if (onThere == null) return $"Waiting for {name}. Changes are copied when it is connected.";
        if (onThere == false) return $"Turn on the shared folder on {name} too.";
        if (progress is { } p) return $"Copying {p.Done:N0} of {p.Total:N0}…";
        if (last == null) return "Comparing both folders…";
        if (last.HeldDeletes > 0) return last.HeldAreHere
            ? $"{Files(last.HeldDeletes)} disappeared from the folder on {name} at once. They are still here. Delete them here too?"
            : $"{Files(last.HeldDeletes)} disappeared from this folder at once. They are still on {name}. Delete them there too?";
        return $"Up to date: {Files(last.Files)}." + (last.KeptBoth > 0 ? $" {Files(last.KeptBoth)} changed in both places, so both versions are there." : "");
    }

    /// <summary>What a skipped file needs, for the shared folder's list.</summary>
    public static string Skipped(FolderSkip skip) => $"“{skip.Path}” isn't shared. {skip.Reason}";

    /// <summary>"Robi's Mac sent you report.pdf" or "… sent you 12 files".</summary>
    public static string Arrival(FileArrival arrival, string receiveFolder)
    {
        var where = Path.GetFileName(Path.TrimEndingDirectorySeparator(receiveFolder));
        return arrival.Paths.Count == 1 ? $"{Path.GetFileName(arrival.Paths[0])} from {arrival.FromName} is in your {where} folder."
            : $"{Files(arrival.Paths.Count)} from {arrival.FromName} are in your {where} folder.";
    }

    /// <summary>The same under the name of the one who sent them.</summary>
    internal static string ArrivalInChat(IReadOnlyList<string> paths, string receiveFolder)
    {
        var where = Path.GetFileName(Path.TrimEndingDirectorySeparator(receiveFolder));
        return paths.Count == 1 ? $"Sent {Path.GetFileName(paths[0])}. It is in your {where} folder." : $"Sent {Files(paths.Count)}. They are in your {where} folder.";
    }

    /// <summary>The transfers to show, newest first. A folder sent at once is one line.</summary>
    public static IReadOnlyList<TransferLine> Lines(IReadOnlyList<FileJob> jobs, IReadOnlyList<FilePeer> peers) =>
        jobs.GroupBy(j => j.Batch ?? j.Id).OrderByDescending(g => g.Max(j => j.CreatedUtc)).Select(g => Line(g.Key, g.ToArray(), peers)).ToArray();

    private static TransferLine Line(string key, FileJob[] jobs, IReadOnlyList<FilePeer> peers)
    {
        var first = jobs[0]; var folder = first.Batch != null && first.Name.Contains('/');
        var failed = jobs.FirstOrDefault(j => j.State == FileJobState.Failed);
        var state = jobs.Any(j => j.State == FileJobState.Moving) ? FileJobState.Moving
            : jobs.All(j => j.State == FileJobState.Done) ? FileJobState.Done
            : jobs.Any(j => j.State == FileJobState.Waiting) ? FileJobState.Waiting
            : jobs.Any(j => j.State == FileJobState.Preparing) ? FileJobState.Preparing
            : failed != null ? FileJobState.Failed : FileJobState.Stopped;
        long size = jobs.Sum(j => j.Size), moved = jobs.Sum(j => j.State == FileJobState.Done ? j.Size : j.Moved);
        var title = folder ? $"{first.Name.Split('/')[0]} ({Files(jobs.Length)})" : jobs.Length > 1 ? Files(jobs.Length) : first.Name;
        var who = (first.Incoming ? "from " : "to ") + first.PeerName;
        var online = first.Incoming || peers.FirstOrDefault(p => p.Id == first.PeerId)?.Online == true;
        var detail = state switch
        {
            FileJobState.Moving => $"{Size(moved)} of {Size(size)} {who}",
            FileJobState.Done => $"{(first.Incoming ? "Received" : "Sent")} {Size(size)} {who}",
            FileJobState.Waiting => online ? $"Next, {who}" : $"Waiting for {first.PeerName} to connect",
            FileJobState.Preparing => $"Getting ready, {who}",
            FileJobState.Failed => $"Not {(first.Incoming ? "received" : "sent")}: {failed!.Error}",
            _ => "Stopped" + (jobs.FirstOrDefault(j => j.Error != null)?.Error is { } why ? ": " + why : "")
        };
        // The folder that arrived, or the file itself.
        var path = first.Path;
        if (folder && first.Incoming && path != null)
            for (var depth = first.Name.Count(c => c == '/'); depth > 0 && path != null; depth--) path = Path.GetDirectoryName(path);
        return new(key, first.Incoming, title, detail, size == 0 ? state == FileJobState.Done ? 1 : 0 : (double)moved / size, state, path);
    }
}
