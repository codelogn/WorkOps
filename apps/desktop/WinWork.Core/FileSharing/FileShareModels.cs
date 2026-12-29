namespace WinWork.Core.FileSharing;

/// <summary>What one device tells another about a file it wants to send. <see cref="Name"/> can hold folders ("Trip/a.jpg").</summary>
public sealed record FileOffer(string Id, string Name, long Size, string Sha256, DateTime ModifiedUtc, string? Batch, string ToId,
    string FromId = "", string FromName = "");

/// <summary>A device that files can go to. <see cref="Chat"/> says whether its WorkOps has the chat; null when that isn't known yet.</summary>
/// <param name="ChatVersion">Its <see cref="ChatEngine.Version"/>. 0 before version 2, and when it isn't known yet.</param>
public sealed record FilePeer(string Id, string Name, string Platform, bool Online, bool? Chat = null, int ChatVersion = 0)
{
    /// <summary>It has a chat, but one without groups and replies.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool HasOldChat => Chat == true && ChatVersion < 2;
}

/// <summary>Something on a shelf. The file itself stays on its owner's disk until another device takes it.</summary>
public sealed record ShelfEntry(string Id, string Name, long Size, bool IsFolder, DateTime AddedUtc, string OwnerId = "", string OwnerName = "");

/// <summary>Another device wants this shelf entry; its owner answers by sending it.</summary>
public sealed record ShelfWant(string EntryId, string ForId);

/// <summary>The sharing device's shared folder, as other devices see it. The revision changes with its contents.</summary>
public sealed record FolderHint(string FolderId, long Revision);

/// <summary>Everything the sharing device has for one paired device right now.</summary>
public sealed record FileSnapshot(long Revision, string You, FilePeer Host, IReadOnlyList<FilePeer> Others, IReadOnlyList<FileOffer> Offers,
    IReadOnlyList<ShelfEntry> Shelf, IReadOnlyList<ShelfWant> Wanted, FolderHint? Folder, ChatNews? Chat = null);

/// <param name="Chat">Set by a WorkOps that has the chat. Older ones leave it out, and get no messages.</param>
public sealed record FilePoll(long Since, int WaitSeconds, IReadOnlyList<ShelfEntry> Shelf, int? Chat = null);
/// <summary>Where to continue an upload. <see cref="Done"/> means the other device already has the whole file.</summary>
public sealed record FileProgress(long Offset, bool Done = false);
public sealed record FileOutcome(bool Ok, string? Error = null);
public sealed record FileProblem(string Error);

public enum FileJobState { Preparing, Waiting, Moving, Done, Failed, Stopped }

/// <summary>One file on its way to or from another device.</summary>
public sealed class FileJob
{
    public required string Id { get; init; }
    public required bool Incoming { get; init; }
    public required string Name { get; init; }
    public required string PeerId { get; init; }
    public required string PeerName { get; init; }
    /// <summary>Outgoing: the file being sent. Incoming: where it was saved, once it is there.</summary>
    public string? Path { get; set; }
    public long Size { get; set; }
    public long Moved { get; set; }
    public DateTime ModifiedUtc { get; set; }
    public string? Sha256 { get; set; }
    /// <summary>Files dropped together, so a folder arrives as one folder and shows as one line.</summary>
    public string? Batch { get; init; }
    public FileJobState State { get; set; } = FileJobState.Waiting;
    public string? Error { get; set; }
    public DateTime CreatedUtc { get; init; } = DateTime.UtcNow;
    [System.Text.Json.Serialization.JsonIgnore] public bool IsOver => State is FileJobState.Done or FileJobState.Failed or FileJobState.Stopped;
    public FileJob Copy() => (FileJob)MemberwiseClone();
}

/// <summary>A file or folder on this device's shelf.</summary>
public sealed record ShelfItem(string Id, string Path, string Name, long Size, bool IsFolder, DateTime AddedUtc);

/// <summary>Files that arrived together, for one notification.</summary>
public sealed record FileArrival(string FromName, IReadOnlyList<string> Paths)
{
    /// <summary>The transfer each path came with.</summary>
    internal IReadOnlyList<string> Keys { get; init; } = [];
}

/// <summary>The other device answered, but refused or could not do it. The message is shown as is.</summary>
public class FileRefusedException(string message, bool gone = false) : IOException(message)
{
    /// <summary>The transfer itself is over (stopped or changed), so trying again won't help.</summary>
    public bool Gone { get; } = gone;
}

/// <summary>The person on the other device blocked this one.</summary>
public sealed class PeerBlockedException(string message) : FileRefusedException(message);

/// <summary>Where file sharing keeps its lists and, unless the person chooses otherwise, puts files.</summary>
public sealed record FileSharePaths(string Data, string Receive, string Folder)
{
    public static FileSharePaths Default(string? data = null)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        data ??= System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WorkOps", "FileSharing");
        return new(data, System.IO.Path.Combine(home, "Downloads", "WorkOps"), System.IO.Path.Combine(home, "WorkOps Shared"));
    }
}
