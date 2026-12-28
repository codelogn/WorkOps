namespace WinWork.Core.FileSharing;

/// <summary>What the Computer chat window shows right now.</summary>
public sealed record ChatView(bool Enabled, string? Problem, IReadOnlyList<ChatContact> Contacts, ChatContact? Selected, string Status,
    IReadOnlyList<ChatLine> Lines, bool HasEarlier, IReadOnlyList<string> Staged)
{
    public bool CanWrite => Enabled && Selected is { CanSend: true };
}

/// <summary>
/// The Computer chat window without its drawing, the same for Windows and Mac: which conversation is open, what is being
/// written in each, and what the buttons do. Used from one thread, the window's.
/// </summary>
public sealed class ChatModel(FileShareService files)
{
    private const int Page = 200;
    private sealed class Draft { public string Text = ""; public List<string> Files = []; public int Shown = Page; }
    private readonly Dictionary<string, Draft> _drafts = new(StringComparer.Ordinal);
    private ChatEngine Chat => files.Chat ?? throw new InvalidOperationException(files.ChatProblem ?? "The chat isn't available.");

    /// <summary>The open conversation.</summary>
    public string? Selected { get; private set; }
    // Kept per conversation, so what was written to one computer can't go to another by a click in between.
    private Draft Now => Of(Selected ?? "");
    private Draft Of(string id) => _drafts.TryGetValue(id, out var draft) ? draft : _drafts[id] = new();
    public string Text { get => Now.Text; set => Now.Text = value ?? ""; }

    /// <param name="visible">The window is in front, so what it shows counts as read.</param>
    public ChatView Read(bool visible)
    {
        if (files.Chat is not { } chat) return new(files.Enabled, files.ChatProblem, [], null, "", [], false, []);
        var around = files.ChatAround();
        var contacts = chat.Contacts(around.Peers);
        if (Selected == null || contacts.All(c => c.Id != Selected))
            Selected = (contacts.FirstOrDefault(c => c.Unread > 0) ?? contacts.FirstOrDefault(c => !c.IsEveryone) ?? contacts.FirstOrDefault())?.Id;
        if (visible && Selected != null && contacts.Any(c => c.Id == Selected && c.Unread > 0)) { chat.MarkRead(Selected); contacts = chat.Contacts(around.Peers); }
        var selected = contacts.FirstOrDefault(c => c.Id == Selected);
        if (selected == null) return new(files.Enabled, null, contacts, null, files.Enabled ? files.StatusText : "", [], false, []);
        return new(files.Enabled, null, contacts, selected, files.Enabled ? ChatText.Status(selected, around) : "", chat.Lines(selected.Id, around, Now.Shown),
            chat.Count(selected.Id) > Now.Shown, Now.Files.ToArray());
    }

    public void Select(string conversation) => Selected = conversation;
    public void ShowEarlier() => Now.Shown += Page;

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
        var draft = Of(conversation); var to = files.PeersOf(conversation);
        if (draft.Files.Count == 0 || !string.IsNullOrWhiteSpace(draft.Text)) { Chat.SendText(conversation, draft.Text, to); draft.Text = ""; }
        if (draft.Files.Count == 0) return;
        var staged = draft.Files; draft.Files = []; // A second press while this runs mustn't send them twice.
        try { await Chat.SendFilesAsync(conversation, staged, to); }
        catch { draft.Files = [.. staged, .. draft.Files]; throw; }
    }

    public Task RetryAsync(string message) => Chat.RetryAsync(message);
    public void Stop(string message) => Chat.Stop(message);
    public void DeleteMessage(string message) => Chat.DeleteMessage(message);
    public void DeleteConversation() { if (Selected is { } id) { Chat.DeleteConversation(id); _drafts.Remove(id); } }
    public void Rename(string conversation, string? name) => Chat.Rename(conversation, name);
    public void SetBlocked(string conversation, bool blocked) { if (blocked) Chat.Block(conversation); else Chat.Unblock(conversation); }
}
