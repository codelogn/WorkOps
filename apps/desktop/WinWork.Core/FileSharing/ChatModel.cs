namespace WinWork.Core.FileSharing;

/// <summary>What the Computer chat window shows right now.</summary>
public sealed record ChatView(bool Enabled, string? Problem, IReadOnlyList<ChatContact> Contacts, ChatContact? Selected, string Status,
    IReadOnlyList<ChatLine> Lines, bool HasEarlier, IReadOnlyList<string> Staged)
{
    public bool CanWrite => Enabled && Selected is { CanSend: true };
    /// <summary>Not at the end of the conversation, because an older message was looked for.</summary>
    public bool HasLater { get; init; }
    /// <summary>The message that was looked for, to stand out.</summary>
    public string? Focus { get; init; }
    public IReadOnlyList<ChatPinned> Pinned { get; init; } = [];
    /// <summary>The message that what is being written answers.</summary>
    public (string Who, string Text)? ReplyTo { get; init; }
    public bool Sounds { get; init; }
    public bool Notifications { get; init; }
    public bool Opens { get; init; }
}

/// <summary>
/// The Computer chat window without its drawing, the same for Windows and Mac: which conversation is open, what is being
/// written in each, and what the buttons do. Used from one thread, the window's.
/// </summary>
public sealed class ChatModel(FileShareService files)
{
    private const int Page = 200, Around = 100;
    internal const int MostHits = 100;
    private sealed class Draft { public string Text = ""; public List<string> Files = []; public int Shown = Page; public string? Reply; public long? At; public int Before = Around; }
    private readonly Dictionary<string, Draft> _drafts = new(StringComparer.Ordinal);
    private ChatEngine Chat => files.Chat ?? throw new InvalidOperationException(files.ChatProblem ?? "The chat isn't available.");

    /// <summary>The open conversation.</summary>
    public string? Selected { get; private set; }
    // Kept per conversation, so what was written to one computer can't go to another by a click in between.
    private Draft Now => Of(Selected ?? "");
    private Draft Of(string id) => _drafts.TryGetValue(id, out var draft) ? draft : _drafts[id] = new();
    public string Text { get => Now.Text; set => Now.Text = value ?? ""; }
    private string? _focus;

    /// <param name="visible">The window is in front, so what it shows counts as read.</param>
    public ChatView Read(bool visible)
    {
        if (files.Chat is not { } chat) return new(files.Enabled, files.ChatProblem, [], null, "", [], false, []);
        var around = files.ChatAround();
        var contacts = chat.Contacts(around.Peers);
        if (Selected == null || contacts.All(c => c.Id != Selected))
            Selected = (contacts.FirstOrDefault(c => c.Unread > 0) ?? contacts.FirstOrDefault(c => !c.IsEveryone) ?? contacts.FirstOrDefault())?.Id;
        if (visible && Selected != null && contacts.Any(c => c.Id == Selected && c.Unread > 0)) { chat.MarkRead(Selected); contacts = chat.Contacts(around.Peers); }
        files.Alerts.InSight = visible ? Selected ?? "" : null;
        var selected = contacts.FirstOrDefault(c => c.Id == Selected);
        if (selected == null) return new(files.Enabled, null, contacts, null, files.Enabled ? files.StatusText : "", [], false, []) { Sounds = files.Alerts.Sounds, Notifications = files.Alerts.Notifications, Opens = files.Alerts.Opens };
        var (lines, earlier, later) = Now.At is { } at ? chat.LinesAround(selected.Id, around, at, Now.Before, Around) : (chat.Lines(selected.Id, around, Now.Shown), chat.Count(selected.Id) > Now.Shown, false);
        return new(files.Enabled, null, contacts, selected, files.Enabled ? ChatText.Status(selected, around) : "", lines, earlier, Now.Files.ToArray())
        {
            Sounds = files.Alerts.Sounds, Notifications = files.Alerts.Notifications, Opens = files.Alerts.Opens, HasLater = later, Focus = _focus, Pinned = chat.Pinned(selected.Id).Select(m => ChatText.Pinned(m, around)).ToArray(),
            ReplyTo = Now.Reply is { } reply && chat.QuoteOf(reply) is { } quote ? ChatText.Quote(quote, around) : null
        };
    }

    /// <summary>The window went behind another one or closed, so what arrives is no longer in sight.</summary>
    public void Leave() => files.Alerts.InSight = null;
    public Task SetSoundsAsync(bool on) => files.SetChatSoundsAsync(on);
    public Task SetNotificationsAsync(bool on) => files.SetChatNotificationsAsync(on);
    public Task SetOpensAsync(bool on) => files.SetChatOpensAsync(on);
    public void SetMuted(string conversation, bool muted) => Chat.Mute(conversation, muted);
    public void Select(string conversation) { if (Selected == conversation) return; if (Selected != null) ShowNewest(); Selected = conversation; }
    public void ShowEarlier() { if (Now.At == null) Now.Shown += Page; else Now.Before += Page; }
    public void ShowNewest() { Now.At = null; _focus = null; }

    // ---- Finding a message, and going to it --------------------------------------------------------------

    /// <summary>The newest messages here, in every conversation, whose text or file name has all these words.</summary>
    public async Task<IReadOnlyList<ChatHit>> SearchAsync(string words)
    {
        if (string.IsNullOrWhiteSpace(words) || files.Chat is not { } chat) return [];
        var around = files.ChatAround(); var now = DateTime.Now;
        return await Task.Run(() =>
        {
            var names = chat.Contacts(around.Peers).ToDictionary(c => c.Id, c => c.Name);
            return chat.Find(words, MostHits).Select(m => ChatText.Hit(m, words, names.GetValueOrDefault(m.Conversation, "?"), around, now)).ToArray();
        });
    }

    /// <summary>Opens the conversation a message is in, at that message.</summary>
    public void GoTo(string message)
    {
        if (Chat.Message(message) is not { } found || Chat.Place(message) is not { } place) throw new InvalidOperationException(ChatText.MessageGone);
        Select(found.Conversation); _focus = message;
        // One that is nearly in sight only takes a longer page; for an old one the page starts around it.
        if (place.Newer < 2 * Page) { Now.At = null; Now.Shown = Math.Max(Now.Shown, place.Newer + 50); }
        else { Now.At = place.Seq; Now.Before = Around; }
    }

    /// <summary>Goes to the message that this one answers.</summary>
    public void GoToQuoted(string message) =>
        GoTo(Chat.Message(message) is { Quote: { } quote } answer && Chat.Quoted(quote, answer.Conversation) is { } about ? about : throw new InvalidOperationException(ChatText.MessageGone));

    // ---- Replies, pins and groups -------------------------------------------------------------------------

    /// <summary>What is sent next answers this message; null for an ordinary one.</summary>
    public void Reply(string? message) => Now.Reply = message;
    public void Pin(string message, bool pinned) => Chat.Pin(message, pinned);

    /// <summary>The computers to pick from for a new group, or for the open one.</summary>
    public IReadOnlyList<ChatGroupChoice> GroupChoices(ChatGroup? group)
    {
        var around = files.ChatAround(); var chat = Chat;
        ChatGroupChoice Make(string id, string itsOwn, FilePeer? peer)
        {
            var inside = group?.Members.Any(m => m.Id == id) == true; var blocked = chat.IsBlocked(id);
            var note = blocked ? "You blocked it" : peer == null ? "No longer paired" : peer.HasOldChat ? "Older WorkOps: gets the messages in its chat with their writer" : peer.Online ? "" : "Not connected now";
            // One that can't be reached can be taken out, and stays in otherwise.
            return new(id, around.Names.TryGetValue(id, out var given) ? given : itsOwn, inside, inside || peer != null && !blocked, note);
        }
        return [.. around.Peers.Select(p => Make(p.Id, p.Name, p)), .. (group?.Members ?? []).Where(m => around.Peers.All(p => p.Id != m.Id)).Select(m => Make(m.Id, m.Name, null))];
    }
    public void CreateGroup(string name, IReadOnlyCollection<string> members)
    {
        if (!files.Enabled) throw new InvalidOperationException(FileShareText.TurnOnFirst);
        Select(Chat.CreateGroup(name, members, files.Peers()).Conversation);
    }
    public void ChangeGroup(ChatGroup group, string name, IReadOnlyCollection<string> members) => Chat.ChangeGroup(group.Conversation, name, members, files.Peers());
    public void LeaveGroup(ChatGroup group) => Chat.LeaveGroup(group.Conversation, files.Peers());

    // ---- Sending --------------------------------------------------------------------------------------------

    /// <summary>Puts files beside the text, to go with the next press of Send.</summary>
    public void Stage(IEnumerable<string> paths) { foreach (var path in paths) if (!Now.Files.Contains(path)) Now.Files.Add(path); }
    public void Unstage(string path) => Now.Files.Remove(path);
    /// <summary>Where a picture from the clipboard is kept until it was sent.</summary>
    public string NewPicture() => Chat.NewPicture(DateTime.Now);

    /// <summary>Sends the text and the files beside it. What couldn't be sent stays in the box.</summary>
    public async Task SendAsync()
    {
        if (Selected is not { } conversation) throw new InvalidOperationException(ChatText.NotPaired);
        if (!files.Enabled) throw new InvalidOperationException(FileShareText.TurnOnFirst);
        var draft = Of(conversation); var to = files.PeersOf(conversation); var quote = draft.Reply is { } reply ? Chat.QuoteOf(reply) : null;
        ShowNewest(); // What was written belongs at the end, so that is what shows.
        if (draft.Files.Count == 0 || !string.IsNullOrWhiteSpace(draft.Text)) { Chat.SendText(conversation, draft.Text, to, quote); draft.Text = ""; draft.Reply = null; quote = null; if (draft.Files.Count == 0) files.Alerts.WasSent(conversation); }
        if (draft.Files.Count == 0) return;
        var staged = draft.Files; draft.Files = []; // A second press while this runs mustn't send them twice.
        try { await Chat.SendFilesAsync(conversation, staged, to, quote); draft.Reply = null; files.Alerts.WasSent(conversation); }
        catch { draft.Files = [.. staged, .. draft.Files]; throw; }
    }

    public Task RetryAsync(string message) => Chat.RetryAsync(message);
    public void Stop(string message) => Chat.Stop(message);
    public void DeleteMessage(string message) => Chat.DeleteMessage(message);
    public void DeleteConversation() { if (Selected is { } id) { Chat.DeleteConversation(id); _drafts.Remove(id); } }
    public void Rename(string conversation, string? name) => Chat.Rename(conversation, name);
    public void SetBlocked(string conversation, bool blocked) { if (blocked) Chat.Block(conversation); else Chat.Unblock(conversation); }
}
