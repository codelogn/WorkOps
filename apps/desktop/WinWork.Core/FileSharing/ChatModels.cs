namespace WinWork.Core.FileSharing;

/// <summary>
/// What travels for one message to one computer. <see cref="Kind"/> is "text", "file" (a transfer with this
/// <see cref="Key"/> belongs to the chat) or "stopped" (that transfer won't come any more).
/// The sharing device fills in who it is from; what a sender says about that is ignored.
/// </summary>
/// <remarks>
/// <see cref="Group"/>, <see cref="Message"/> and <see cref="Quote"/> came with <see cref="ChatEngine.Version"/> 2. A WorkOps
/// before that doesn't know them: there a group's message is an ordinary one from its sender. A change to a group without a
/// message is a "stopped" for a transfer that never was, because an older WorkOps ignores that without a word.
/// </remarks>
/// <param name="Message">The sender's own id of the message, the same for every computer it goes to.</param>
public sealed record ChatPost(string Id, string ToId, string Kind, DateTime SentUtc, bool ToAll = false, string? Text = null, string? Key = null,
    string? Name = null, long Size = 0, int Count = 1, bool IsFolder = false, string FromId = "", string FromName = "",
    ChatGroupInfo? Group = null, string? Message = null, ChatQuote? Quote = null)
{
    public const string TextKind = "text", FileKind = "file", StoppedKind = "stopped";
}

public sealed record ChatMember(string Id, string Name);

/// <summary>
/// A group as one computer tells another. Every message of a group carries it, so a computer that missed a change hears of
/// it with the next message, whoever writes it. The higher version counts, and between two at once the higher stamp.
/// </summary>
/// <param name="Members">Everybody but the sender. A computer that finds itself missing was taken out.</param>
/// <param name="Left">The sender itself is no longer in it.</param>
public sealed record ChatGroupInfo(string Id, string Name, IReadOnlyList<ChatMember> Members, int Version, string Stamp, bool Left = false);

/// <summary>A group as this computer keeps it.</summary>
/// <param name="Members">The other computers in it.</param>
/// <param name="Left">This computer isn't in it any more. What was said can still be read.</param>
public sealed record ChatGroup(string Id, string Name, IReadOnlyList<ChatMember> Members, int Version, string Stamp, bool Left = false)
{
    /// <summary>The conversation's id. The letter in front keeps it apart from the ids of computers.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public string Conversation => "g" + Id;
}

/// <summary>A computer in the window where a group is made or changed.</summary>
/// <param name="Note">Why it can't be picked, or what to know about it.</param>
public sealed record ChatGroupChoice(string Id, string Name, bool In, bool CanPick, string Note);

/// <summary>The message an answer is about, short enough to stand above it. Kept with the answer, because the message may be deleted or unknown.</summary>
/// <param name="Message">The id its writer gave it.</param>
/// <param name="Mine">Written by the one who answers; on this disk: by this computer.</param>
public sealed record ChatQuote(string Message, bool Mine, string FromId, string FromName, string Text);

/// <summary>What became of something the sharing device passed on: a text (Key is the post's id) or a transfer (Key is the transfer's).</summary>
public sealed record ChatReceipt(string Key, int Arrived, int Failed, string? Error = null);
/// <summary>The chat's part of a poll answer. Missing when the sharing device runs a WorkOps without chat.</summary>
public sealed record ChatNews(IReadOnlyList<ChatPost> Posts, IReadOnlyList<ChatReceipt> Receipts);
/// <summary>A paired device says which posts it has stored, which receipts it has read, and which posts it refused because it blocked their sender.</summary>
public sealed record ChatTaken(IReadOnlyList<string> Posts, IReadOnlyList<ChatReceipt> Receipts, IReadOnlyList<string>? Refused = null);
/// <summary><see cref="Delivered"/> is false when the sharing device keeps the post for another computer.</summary>
public sealed record ChatAnswer(bool Delivered);

public enum ChatState { Waiting, PassedOn, Delivered, Failed, Stopped }

/// <summary>One message's way to one computer.</summary>
public sealed class ChatDelivery
{
    /// <summary>The post that carries it. A second try of a text keeps it, so it can't arrive twice.</summary>
    public required string PostId { get; set; }
    public required string PeerId { get; init; }
    public required string PeerName { get; init; }
    /// <summary>The transfer, for a file.</summary>
    public string? Key { get; set; }
    public ChatState State { get; set; }
    public string? Error { get; set; }
    /// <summary>Files another computer fetched from the sharing device, or couldn't.</summary>
    public int Arrived { get; set; }
    public int Refused { get; set; }
}

/// <summary>One message in a conversation: a text, or a file or folder.</summary>
public sealed class ChatMessage
{
    public required string Id { get; init; }
    /// <summary>The other computer's id, a group's <see cref="ChatGroup.Conversation"/>, or <see cref="ChatEngine.Everyone"/>.</summary>
    public required string Conversation { get; init; }
    public bool Incoming { get; init; }
    public string FromId { get; init; } = "";
    public string FromName { get; init; } = "";
    public DateTime SentUtc { get; init; }
    public string? Text { get; init; }
    /// <summary>Incoming: the id its sender gave it, which is the same on every computer of a group.</summary>
    public string? Origin { get; init; }
    public ChatQuote? Quote { get; init; }

    public string? FileName { get; init; }
    public long Size { get; init; }
    public int Count { get; init; } = 1;
    public bool IsFolder { get; init; }
    /// <summary>Outgoing: what was sent, so it can be sent again.</summary>
    public string[] Sources { get; init; } = [];
    /// <summary>Outgoing: one per computer it goes to.</summary>
    public List<ChatDelivery> To { get; init; } = [];

    /// <summary>Incoming file: its transfer, how it went, and where it was saved.</summary>
    public string? Key { get; init; }
    public ChatState State { get; set; }
    public string? Error { get; set; }
    public string? Path { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public bool IsFile => FileName != null;
}

/// <summary>A conversation in the list: a computer, a group, or all of them.</summary>
/// <param name="LastBy">Who wrote <paramref name="Last"/>, in a group.</param>
public sealed record ChatContact(string Id, string Name, bool Online, bool CanSend, int Unread, ChatMessage? Last, bool Blocked = false, ChatGroup? Group = null, string LastBy = "", bool Muted = false)
{
    public bool IsEveryone => Id == ChatEngine.Everyone;
}

/// <summary>A new message, for one notification.</summary>
/// <param name="FromName">Who wrote it, and in which group.</param>
public sealed record ChatArrival(string Conversation, string FromName, string Text);

/// <summary>How one transfer stands, counted over all its files.</summary>
/// <param name="Cleared">It arrived, and has since left the list of transfers.</param>
internal sealed record FileTally(int Total, int Done, int Failed, int Stopped, long Moved, long Size, bool Moving, string? Path, string? Error, bool Cleared = false)
{
    public bool IsOver => Done + Failed + Stopped >= Total;
}
/// <summary>A transfer that was just queued.</summary>
internal sealed record QueuedFile(string Key, string Name, long Size, int Count, bool IsFolder, string[] Sources);
