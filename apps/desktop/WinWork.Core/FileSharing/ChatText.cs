namespace WinWork.Core.FileSharing;

public enum ChatTone { Plain, Good, Bad }

/// <summary>One message as a page shows it.</summary>
public sealed record ChatLine(string Id, bool Incoming, string Who, string When, string? Text, string? Title, string Detail, ChatTone Tone, double? Progress,
    bool CanRetry, bool CanStop, bool CanOpen, string? Path);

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
    public const string Block = "Block", Unblock = "Unblock", SendAgain = "Send again";
    // What the buttons with only a symbol do: their tooltip, and what a screen reader says.
    public const string SendButton = "Send", SendFiles = "Send files", SendFolder = "Send a folder", Rename = "Rename", Delete = "Delete this conversation", Copy = "Copy", Open = "Open", Stop = "Stop";
    public const string BlockedHint = "Blocked on this computer. Its messages and files are refused, and nothing goes to it. LAN sync and the shared folder carry on.";
    public const string RenameHint = "The name is only used on this computer. Leave it empty to use its own name.";

    /// <summary>Files a press on Open may open. Anything that could run or change something is only shown in its folder.</summary>
    private static readonly HashSet<string> Harmless = new(StringComparer.OrdinalIgnoreCase)
    {
        ".txt", ".md", ".log", ".csv", ".json", ".pdf", ".png", ".jpg", ".jpeg", ".gif", ".webp", ".bmp", ".tif", ".tiff", ".heic",
        ".docx", ".xlsx", ".pptx", ".odt", ".ods", ".odp", ".mp3", ".m4a", ".wav", ".flac", ".mp4", ".mov", ".mkv", ".avi", ".webm"
    };
    public static bool CanOpen(string? path) => path != null && Harmless.Contains(System.IO.Path.GetExtension(path));

    /// <summary>Under a conversation's name: whether what is written now gets there.</summary>
    public static string Status(ChatContact contact, ChatAround around)
    {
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
    private static string Old(string name) => $"{name} runs an older WorkOps without the chat. Files arrive, and texts wait until WorkOps is updated there.";
    private static string Host(ChatAround around) => around.HostId is { } id && around.Names.TryGetValue(id, out var given) ? given : around.PassesOn ?? "the sharing computer";
    private static bool HostIsAway(ChatAround around, string to) => around.HostId != null && around.HostId != to && around.Peers.FirstOrDefault(p => p.Id == around.HostId) is { Online: false };
    private static bool HostIsOld(ChatAround around) => around.HostId != null && around.Peers.FirstOrDefault(p => p.Id == around.HostId) is { Online: true, Chat: false };

    /// <summary>The newest message in the list of conversations, on one line.</summary>
    public static string Preview(ChatMessage? message)
    {
        if (message == null) return "";
        var text = message.Text?.ReplaceLineEndings(" ") ?? message.FileName ?? "";
        return (message.Incoming ? "" : "You: ") + (text.Length > 80 ? text[..80] + "…" : text);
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
        var who = !message.Incoming ? "You" : around.Names.TryGetValue(message.FromId, out var given) ? given : message.FromName;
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
            : $"Delivered to {arrived} of {states.Length}. " + string.Join(" ", message.To.Zip(states).Where(s => s.First.State != ChatState.Delivered).Select(s => $"{NameOf(s.First, around)}: {char.ToLower(s.Second.Words[0])}{s.Second.Words[1..]}."));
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
