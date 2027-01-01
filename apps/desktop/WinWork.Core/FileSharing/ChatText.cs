namespace WinWork.Core.FileSharing;

public enum ChatTone { Plain, Good, Bad }

/// <summary>One message as a page shows it.</summary>
public sealed record ChatLine(string Id, bool Incoming, string Who, string When, string? Text, string? Title, string Detail, ChatTone Tone, double? Progress,
    bool CanRetry, bool CanStop, bool CanOpen, string? Path)
{
    /// <summary>What stands above an answer: whose message it is about, and the start of it.</summary>
    public (string Who, string Text)? Quote { get; init; }
    /// <summary>A picture on this disk to show in the message: one that was received completely, or that was sent from here.</summary>
    public string? Picture { get; init; }
    public bool Pinned { get; init; }
}

/// <summary>A pinned message at the top of its conversation.</summary>
/// <param name="Text">All of it, to copy; null for a file.</param>
public sealed record ChatPinned(string Id, string Who, string Short, string? Text);

/// <summary>A message that a search found, with the found word apart so it can stand out.</summary>
public sealed record ChatHit(string Message, string Where, string When, string Before, string Match, string After);

/// <summary>What the lines depend on besides the messages themselves.</summary>
/// <param name="PassesOn">On a paired device: the name of the computer that everything goes through.</param>
/// <param name="HostId">Its id; null on that computer itself.</param>
public sealed record ChatAround(IReadOnlyList<FilePeer> Peers, string? PassesOn, string? HostId, IReadOnlyDictionary<string, string> Names, Func<string, bool> Blocked);

/// <summary>The words of the Computer chat window, the same on Windows and Mac.</summary>
public static class ChatText
{
    public const string Title = "Computer chat";
    public const string Everyone = "All computers";
    public const string TurnOn = "Chat and share files with my paired computers";
    public const string TurnOnHint = "Turn this on here and on the other computers. Only computers you paired in LAN sync can write to this one.";
    public const string NotPaired = "Pair your other computer first, in Settings → LAN sync.";
    public const string Hint = "Write a message, or drop or paste files here";
    public const string Empty = "Nothing here yet. Send a text or a file, and it shows up on the other computer.";
    public const string Pick = "Pick a computer on the left.";
    public const string TooNew = "This message needs a newer WorkOps. Update WorkOps on this computer to see messages like it.";
    public const string NotThere = "It isn't there any more. It may have been moved.";
    public const string DeleteTitle = "Delete this conversation here?";
    public const string DeleteHint = "It is deleted on this computer only. Other computers keep their copy, and received files stay where they are. Messages and files that haven't left this computer yet won't be sent.";
    /// <summary>After <see cref="DeleteHint"/>, for a group this computer is in.</summary>
    public const string DeleteKeepsGroup = " This computer stays in the group.";
    public const string Block = "Block", Unblock = "Unblock", SendAgain = "Send again";
    // What the buttons with only a symbol do: their tooltip, and what a screen reader says.
    public const string SendButton = "Send", SendFiles = "Send files", SendFolder = "Send a folder", Rename = "Rename", Delete = "Delete this conversation", Copy = "Copy", Open = "Open", Stop = "Stop";
    public const string NewGroup = "New group", EditGroup = "Change the group", LeaveGroup = "Leave the group", Reply = "Reply", Pin = "Pin at the top", Unpin = "Unpin", Search = "Search messages and files",
        ClearSearch = "Clear the search", CancelReply = "Don't reply to this", Newest = "Go to the newest messages";
    public const string Mute = "Mute", Unmute = "Unmute", SoundsOn = "Sounds on", SoundsOff = "Sounds off", NotificationsOn = "Notifications on", NotificationsOff = "Notifications off", OpensOn = "Opens by itself", OpensOff = "Stays closed";
    /// <summary>Behind the name of the app, where the icon moves.</summary>
    public static string Waiting(int count) => $"WorkOps - {(count == 1 ? "1 new chat message" : count + " new chat messages")}";
    public const string GroupHint = "Pick the computers. Every one of them sees the group's messages, and can change its name and who is in it.";
    public const string PickTwo = "Pick at least two other computers for a group.", PickOne = "Pick at least one other computer, or leave the group.";
    public const string TooFew = "A group needs at least two other computers. Pair another one in Settings → LAN sync.";
    public const string NotInGroup = "This computer isn't in this group any more.";
    public const string LeaveTitle = "Leave this group?", LeaveHint = "This computer gets no more messages from it. The others keep the group, and can add this computer again. What was said stays here until you delete it.";
    /// <summary>Above what a search found.</summary>
    public static string Found(int hits) => hits switch { 0 => "Nothing found on this computer.", 1 => "1 message", ChatModel.MostHits => $"The newest {hits} messages", _ => $"{hits} messages" };
    public const string MessageGone = "This message isn't on this computer any more.";
    public const string BlockedHint = "Blocked on this computer. Its messages and files are refused, and nothing goes to it. LAN sync and the shared folder carry on.";
    public const string RenameHint = "The name is only used on this computer. Leave it empty to use its own name.";

    /// <summary>Files a press on Open may open. Anything that could run or change something is only shown in its folder.</summary>
    private static readonly HashSet<string> Harmless = new(StringComparer.OrdinalIgnoreCase)
    {
        ".txt", ".md", ".log", ".csv", ".json", ".pdf", ".png", ".jpg", ".jpeg", ".gif", ".webp", ".bmp", ".tif", ".tiff", ".heic",
        ".docx", ".xlsx", ".pptx", ".odt", ".ods", ".odp", ".mp3", ".m4a", ".wav", ".flac", ".mp4", ".mov", ".mkv", ".avi", ".webm"
    };
    public static bool CanOpen(string? path) => path != null && Harmless.Contains(System.IO.Path.GetExtension(path));

    /// <summary>Pictures that are shown in the chat, of kinds that both Windows and the Mac can draw.</summary>
    public static bool IsPicture(string? path) => path != null && System.IO.Path.GetExtension(path).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".gif" or ".webp" or ".bmp";

    /// <summary>Where a word is in a text, whatever its case and accents; -1 when it isn't there.</summary>
    internal static int IndexOf(string? text, string word) => IndexOf(text, word, out _);
    private static int IndexOf(string? text, string word, out int length)
    {
        length = 0;
        return text == null ? -1 : System.Globalization.CultureInfo.InvariantCulture.CompareInfo.IndexOf(text, word, System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace, out length);
    }

    /// <summary>A found message in one line, with some words around the first match.</summary>
    internal static ChatHit Hit(ChatMessage message, string words, string conversation, ChatAround around, DateTime now)
    {
        var who = Who(message, around); var text = message.Text ?? message.FileName ?? ""; var at = 0; var length = 0;
        foreach (var word in words.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)) if ((at = Math.Max(0, IndexOf(text, word, out length))) > 0 || length > 0) break;
        var from = at > 40 ? at - 30 : 0; var to = Math.Min(text.Length, at + length + 120);
        static string Flat(string part) => string.Concat(part.Select(c => c is '\n' or '\t' ? ' ' : c));
        return new(message.Id, who == conversation ? who : $"{conversation} · {who}", When(message.SentUtc, now), (from > 0 ? "…" : "") + Flat(text[from..at]), Flat(text[at..(at + length)]), Flat(text[(at + length)..to]) + (to < text.Length ? "…" : ""));
    }

    internal static ChatPinned Pinned(ChatMessage message, ChatAround around)
    {
        var text = (message.Text ?? Name(message)).ReplaceLineEndings(" ");
        return new(message.Id, Who(message, around), text.Length > 200 ? text[..200] + "…" : text, message.Text);
    }
    internal static (string Who, string Text) Quote(ChatQuote quote, ChatAround around) => (quote.Mine ? "You" : around.Names.TryGetValue(quote.FromId, out var given) ? given : quote.FromName, quote.Text);
    private static string Who(ChatMessage message, ChatAround around) => !message.Incoming ? "You" : around.Names.TryGetValue(message.FromId, out var given) ? given : message.FromName;

    /// <summary>Under a conversation's name: whether what is written now gets there.</summary>
    public static string Status(ChatContact contact, ChatAround around)
    {
        if (contact.Group is { } group) return Status(contact, group, around);
        if (contact.Blocked) return BlockedHint;
        if (contact.IsEveryone && !contact.CanSend && around.Peers.Count > 0) return "You blocked every computer. Unblock one to write to it.";
        if (!contact.CanSend) return "No longer paired. You can still read what was said.";
        if (contact.IsEveryone)
        {
            var to = around.Peers.Where(p => !around.Blocked(p.Id)).ToArray(); var online = to.Count(p => p.Online);
            var without = to.Length < around.Peers.Count ? " Blocked ones are left out." : "";
            return (online == to.Length ? $"{to.Length} connected." : $"{online} of {to.Length} connected. The others get messages when they are back.") + without;
        }
        var peer = around.Peers.FirstOrDefault(p => p.Id == contact.Id);
        if (HostIsAway(around, contact.Id)) return $"Messages to {contact.Name} go through {Host(around)}, which can't be reached. They wait here until it is back.";
        if (HostIsOld(around)) return Old(Host(around));
        if (peer is not { Online: true }) return "Not connected. Messages wait until it is.";
        return peer.Chat == false ? Old(contact.Name) : "Connected";
    }
    private static string Status(ChatContact contact, ChatGroup group, ChatAround around)
    {
        if (group.Left) return "This computer isn't in this group any more. You can still read what was said.";
        string Called(string id, string itsOwn) => around.Names.TryGetValue(id, out var given) ? given : itsOwn;
        var with = "With " + string.Join(", ", group.Members.Select(m => Called(m.Id, around.Peers.FirstOrDefault(p => p.Id == m.Id)?.Name ?? m.Name) + (around.Blocked(m.Id) ? " (blocked)" : around.Peers.All(p => p.Id != m.Id) ? " (no longer paired)" : ""))) + ".";
        if (!contact.CanSend) return with + " Nobody in it can get messages from this computer now.";
        var to = around.Peers.Where(p => !around.Blocked(p.Id) && group.Members.Any(m => m.Id == p.Id)).ToArray(); var online = to.Count(p => p.Online);
        var words = with + (online == to.Length ? "" : $" {online} of {to.Length} connected; the others get messages when they are back.");
        // The sharing device hands the messages on, and one that doesn't know groups drops which group they belong to.
        if (around.HostId != null && around.Peers.FirstOrDefault(p => p.Id == around.HostId) is { HasOldChat: true }) return words + $" {Host(around)} passes them on and runs an older WorkOps, so they show up as single messages until it is updated.";
        var old = to.Where(p => p.HasOldChat).Select(p => Called(p.Id, p.Name)).ToArray();
        return old.Length == 0 ? words : words + $" {string.Join(" and ", old)} {(old.Length == 1 ? "runs" : "run")} an older WorkOps: there, these messages show up in the chat with this computer.";
    }
    private static string Old(string name) => $"{name} runs an older WorkOps without the chat. Files arrive, and texts wait until WorkOps is updated there.";
    private static string Host(ChatAround around) => around.HostId is { } id && around.Names.TryGetValue(id, out var given) ? given : around.PassesOn ?? "the sharing computer";
    private static bool HostIsAway(ChatAround around, string to) => around.HostId != null && around.HostId != to && around.Peers.FirstOrDefault(p => p.Id == around.HostId) is { Online: false };
    private static bool HostIsOld(ChatAround around) => around.HostId != null && around.Peers.FirstOrDefault(p => p.Id == around.HostId) is { Online: true, Chat: false };

    /// <summary>The newest message in the list of conversations, on one line.</summary>
    public static string Preview(ChatContact contact)
    {
        if (contact.Last is not { } message) return "";
        var text = message.Text?.ReplaceLineEndings(" ") ?? message.FileName ?? "";
        return (!message.Incoming ? "You: " : contact.Group != null ? contact.LastBy + ": " : "") + (text.Length > 80 ? text[..80] + "…" : text);
    }

    /// <summary>A notification shows the start of a message, never all of a long one.</summary>
    public static string Notification(ChatArrival arrival) { var text = arrival.Text.ReplaceLineEndings(" "); return text.Length > 160 ? text[..160] + "…" : text; }

    public static string When(DateTime utc, DateTime now)
    {
        var local = utc.ToLocalTime();
        return local.Date == now.Date ? local.ToString("t") : local.ToString(local.Year == now.Year ? "MMM d, " : "MMM d yyyy, ") + local.ToString("t");
    }

    internal static ChatLine Line(ChatMessage message, FileEngine files, ChatAround around, DateTime now)
    {
        var line = Plain(message, files, around, now);
        return line with { Quote = message.Quote is { } quote ? Quote(quote, around) : null, Picture = message is { IsFile: true, IsFolder: false, Count: 1 } && IsPicture(line.Path) ? line.Path : null };
    }

    private static ChatLine Plain(ChatMessage message, FileEngine files, ChatAround around, DateTime now)
    {
        var who = Who(message, around);
        var when = When(message.SentUtc, now);
        if (message.Incoming)
        {
            if (!message.IsFile) return new(message.Id, true, who, when, message.Text, null, "", ChatTone.Plain, null, false, false, false, null);
            var (detail, tone, progress) = Incoming(message, message.State == ChatState.Waiting ? files.Tally(message.Key!, message.FromId) : null);
            var there = message.State == ChatState.Delivered ? message.Path : null;
            return new(message.Id, true, who, when, null, Name(message), detail, tone, progress, false, message.State == ChatState.Waiting && progress != null, !message.IsFolder && message.Count == 1 && CanOpen(there), there);
        }
        var states = message.To.Select(d => Outgoing(message, d, files, around)).ToArray();
        var arrived = message.To.Count(d => d.State == ChatState.Delivered);
        var problem = message.To.Any(d => d.State is ChatState.Failed or ChatState.Stopped);
        var words = states.Length == 1 ? states[0].Words
            : arrived == states.Length ? $"Delivered to all {states.Length}"
            : $"Delivered to {arrived} of {states.Length}. " + string.Join(" ", message.To.Zip(states).Where(s => s.First.State != ChatState.Delivered).Select(s => $"{NameOf(s.First, around)}: {char.ToLower(s.Second.Words[0])}{s.Second.Words[1..]}{(s.Second.Words.EndsWith('…') ? "" : ".")}"));
        if (message.IsFile) words = $"{FileShareText.Size(message.Size)}, {char.ToLower(words[0])}{words[1..]}";
        var moving = states.Where(s => s.Progress != null).Select(s => s.Progress!.Value).ToArray();
        return new(message.Id, false, who, when, message.Text, message.IsFile ? Name(message) : null, words,
            problem ? ChatTone.Bad : arrived == states.Length ? ChatTone.Good : ChatTone.Plain, moving.Length > 0 ? moving.Average() : null,
            problem, message.To.Any(d => d.State == ChatState.Waiting), message.Sources.Length == 1 && !message.IsFolder && CanOpen(message.Sources[0]), message.Sources.FirstOrDefault());
    }

    private static string Name(ChatMessage message) => message.IsFolder ? $"{message.FileName} ({FileShareText.Files(message.Count)})" : message.FileName!;
    private static string NameOf(ChatDelivery delivery, ChatAround around) => around.Names.TryGetValue(delivery.PeerId, out var given) ? given : delivery.PeerName;

    private static (string Detail, ChatTone Tone, double? Progress) Incoming(ChatMessage message, FileTally? tally)
    {
        var size = FileShareText.Size(message.Size);
        return message.State switch
        {
            ChatState.Delivered => ($"{size}, saved in {System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(message.Path)) ?? "your folder"}", ChatTone.Good, null),
            ChatState.Failed => ("Not received: " + message.Error, ChatTone.Bad, null),
            ChatState.Stopped => ("Not received" + (message.Error is { } why ? ": " + why : "."), ChatTone.Bad, null),
            _ when tally is { Cleared: false } => ($"{FileShareText.Size(Math.Min(tally.Moved, message.Size))} of {size}", ChatTone.Plain, message.Size == 0 ? 0 : Math.Min(1, (double)tally.Moved / message.Size)),
            _ => ($"{size}, on its way", ChatTone.Plain, null)
        };
    }

    private static (string Words, double? Progress) Outgoing(ChatMessage message, ChatDelivery delivery, FileEngine files, ChatAround around)
    {
        var name = NameOf(delivery, around);
        switch (delivery.State)
        {
            case ChatState.Delivered: return ("Delivered", null);
            case ChatState.PassedOn: return ($"With {Host(around)}, waiting for {name}", null);
            case ChatState.Failed: return ("Not delivered: " + delivery.Error?.TrimEnd('.'), null);
            case ChatState.Stopped: return ("Stopped", null);
        }
        if (delivery.Key != null && files.Tally(delivery.Key) is { Moving: true } tally)
            return ($"{FileShareText.Size(tally.Moved)} sent", tally.Size == 0 ? 0 : (double)tally.Moved / tally.Size);
        if (HostIsAway(around, delivery.PeerId)) return ($"Waiting for {Host(around)}, which passes it on", null);
        var peer = around.Peers.FirstOrDefault(p => p.Id == delivery.PeerId);
        // The sharing device takes messages for a computer that is off, so there only its own connection counts.
        if (around.HostId == null || around.HostId == delivery.PeerId) if (peer is not { Online: true }) return ($"Waiting for {name} to connect", null);
        if (delivery.Key == null && HostIsOld(around)) return ($"Waiting until WorkOps is updated on {Host(around)}", null);
        if (delivery.Key == null && peer?.Chat == false) return ($"Waiting until WorkOps is updated on {name}", null);
        return ("Sending…", null);
    }
}
