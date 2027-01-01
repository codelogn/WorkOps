using System.Text;
using WinWork.Core.PeerSync;

namespace WinWork.Core.FileSharing;

/// <summary>
/// The chat between paired computers, whichever device shares: conversations, what waits to go out, and what arrived.
/// Knows nothing about the network; <see cref="FileHub"/> and <see cref="FileLink"/> carry the posts. A file in the chat
/// is an ordinary transfer of <see cref="FileEngine"/>, and the message only points at it.
/// </summary>
public sealed class ChatEngine : IDisposable
{
    /// <summary>The conversation with all computers. No device has this id: theirs are 32 hex digits.</summary>
    public const string Everyone = "all";
    public const int MaxText = 100_000;
    /// <summary>Messages the sharing device keeps for one computer that is off.</summary>
    internal const int MaxPassing = 5000;
    /// <summary>2 added groups and replies. Unknown fields are ignored, so every version can talk to every other.</summary>
    internal const int Version = 2;
    internal const int MaxMembers = 100, MaxName = 80, MaxQuote = 200;
    private readonly FileEngine _files;
    private readonly ChatStore _store;
    private readonly Dictionary<string, int> _arrived = new(StringComparer.Ordinal); // Files of a folder that came in so far.
    private readonly object _counting = new();
    private volatile HashSet<string> _blocked, _muted; // Replaced whole, never changed.

    public ChatEngine(FileEngine files)
    {
        _files = files; _store = new(Path.Combine(files.Paths.Data, "chat.db"));
        _blocked = [.. _store.Blocked()]; _muted = [.. _store.Muted()]; files.IsBlocked = IsBlocked;
        files.Ended += OnEnded; files.Renewed += OnRenewed;
    }

    /// <summary>Raised (on any thread) when something a page shows has changed.</summary>
    public event Action? Changed;
    /// <summary>Raised for a new text. A file is announced by <see cref="FileEngine.Arrived"/> once it is there. <see cref="ChatAlerts"/> makes notifications of both.</summary>
    public event Action<ChatArrival>? Arrived;
    /// <summary>Raised when the unread messages of a conversation were seen.</summary>
    internal event Action<string>? WasRead;
    internal event Action? WorkAdded;
    /// <summary>The device everything goes through, or null when this is that device.</summary>
    internal string? HostId { get; private set; }
    private bool _caughtUp;
    internal void SetRole(string? hostId)
    {
        HostId = hostId;
        if (_caughtUp) return;
        // What finished just before WorkOps closed. Only now, because what "finished" means depends on the role.
        _caughtUp = true;
        Quietly(() => { foreach (var message in _store.UnfinishedFiles()) Refresh(message.Id); });
    }

    // ---- What a page shows ----------------------------------------------------------------------------

    public IReadOnlyList<ChatMessage> Messages(string conversation, int newest = 200) => _store.Messages(conversation, newest);
    /// <summary>The newest messages as a page shows them, oldest first.</summary>
    public IReadOnlyList<ChatLine> Lines(string conversation, ChatAround around, int newest = 200)
        => Drawn(_store.Messages(conversation, newest), conversation, around);
    private ChatLine[] Drawn(IReadOnlyList<ChatMessage> messages, string conversation, ChatAround around)
    {
        var now = DateTime.Now; var pinned = _store.Pinned(conversation).Select(m => m.Id).ToHashSet();
        return messages.Select(m => ChatText.Line(m, _files, around, now) with { Pinned = pinned.Contains(m.Id) }).ToArray();
    }
    /// <summary>The messages around an old one, and whether there are more before and after them.</summary>
    internal (IReadOnlyList<ChatLine> Lines, bool Earlier, bool Later) LinesAround(string conversation, ChatAround around, long seq, int before, int after)
    {
        var (messages, earlier, later) = _store.Around(conversation, seq, before, after);
        return (Drawn(messages, conversation, around), earlier, later);
    }
    internal (long Seq, int Newer)? Place(string message) => _store.Place(message);
    internal ChatMessage? Message(string id) => _store.Message(id);
    public int Count(string conversation) => _store.Count(conversation);
    public int Unread() => _store.Unread();

    /// <summary>All computers, the groups, each paired computer, and those that only have a history here.</summary>
    public IReadOnlyList<ChatContact> Contacts(IReadOnlyList<FilePeer> peers)
    {
        var talks = _store.Conversations().ToDictionary(t => t.Id); var names = _store.Names();
        ChatContact Make(string id, string name, bool online, bool canSend) =>
            talks.Remove(id, out var talk) ? new(id, name, online, canSend, talk.Unread, talk.Last, IsBlocked(id), Muted: IsMuted(id)) : new(id, name, online, canSend, 0, null, IsBlocked(id), Muted: IsMuted(id));
        var contacts = new List<ChatContact>();
        if (peers.Count > 1 || talks.ContainsKey(Everyone)) contacts.Add(Make(Everyone, ChatText.Everyone, peers.Any(p => p.Online), peers.Any(p => !IsBlocked(p.Id))));
        string By(ChatMessage? last) => last is not { Incoming: true } ? "" : names.TryGetValue(last.FromId, out var given) && given.Given ? given.Name : last.FromName;
        foreach (var group in _store.Groups())
        {
            // Remembered but not shown, so a late message from a computer that hasn't heard doesn't bring this one back in.
            if (group.Left && !talks.ContainsKey(group.Conversation)) continue;
            var contact = Make(group.Conversation, group.Name, !group.Left && peers.Any(p => p.Online && group.Members.Any(m => m.Id == p.Id)), Reached(group, peers).Count > 0);
            contacts.Add(contact with { Group = group, LastBy = By(contact.Last) });
        }
        foreach (var peer in peers) contacts.Add(Make(peer.Id, names.TryGetValue(peer.Id, out var given) && given.Given ? given.Name : peer.Name, peer.Online, !IsBlocked(peer.Id)));
        foreach (var (id, _, last) in talks.Values.ToArray())
            contacts.Add(Make(id, names.TryGetValue(id, out var known) ? known.Name : last.Incoming ? last.FromName : last.To.FirstOrDefault()?.PeerName ?? "?", false, false));
        return contacts;
    }

    /// <summary>What to call a computer: the name given to it here, or its own.</summary>
    public string NameOf(string id, string itsOwn) => _store.Names().TryGetValue(id, out var name) && name.Given ? name.Name : itsOwn;
    public IReadOnlyDictionary<string, string> GivenNames() => _store.Names().Where(n => n.Value.Given).ToDictionary(n => n.Key, n => n.Value.Name);

    /// <summary>Gives a computer another name, on this computer only. An empty one brings its own name back.</summary>
    public void Rename(string id, string? name)
    {
        name = name == null ? "" : CleanText(name).ReplaceLineEndings(" ").Trim();
        if (name.Length > MaxName) throw new ArgumentException($"A name can have {MaxName} characters at most.");
        _store.Name(id, name.Length == 0 ? null : name); Changed?.Invoke();
    }

    public void MarkRead(string conversation) { if (_store.MarkRead(conversation)) { Changed?.Invoke(); WasRead?.Invoke(conversation); } }
    internal int UnreadIn(string conversation) => _store.Unread(conversation);
    /// <summary>Unread messages that the person wants to know about: not of a muted conversation, nor of a blocked computer.</summary>
    internal int Waiting() => _store.UnreadByConversation().Where(u => !IsMuted(u.Conversation) && !IsBlocked(u.Conversation)).Sum(u => u.Count);

    /// <summary>A muted conversation gets its messages without a notification or a sound, on this computer only.</summary>
    public bool IsMuted(string conversation) => _muted.Contains(conversation);
    public void Mute(string conversation, bool muted) { _store.Mute(conversation, muted); _muted = [.. _store.Muted()]; Changed?.Invoke(); }

    /// <summary>The message that a received file belongs to, or null when it came without the chat.</summary>
    internal ChatMessage? IncomingFile(string key) => _store.MessageFor(key) is { Incoming: true, IsFile: true } message ? message : null;
    /// <summary>Who wrote a message, and in which group.</summary>
    internal string Writer(ChatMessage message) => NameOf(message.FromId, message.FromName) + (Group(message.Conversation) is { } group ? " in " + group.Name : "");

    // ---- Groups -----------------------------------------------------------------------------------------

    /// <summary>The group a conversation belongs to, or null when it is with one computer or with all.</summary>
    public ChatGroup? Group(string conversation) => conversation.StartsWith('g') ? _store.Group(conversation[1..]) : null;

    /// <summary>The computers a message to a group goes to now: paired, still in it, and not blocked here.</summary>
    internal IReadOnlyList<FilePeer> Reached(ChatGroup group, IReadOnlyList<FilePeer> peers) =>
        group.Left ? [] : peers.Where(p => !IsBlocked(p.Id) && group.Members.Any(m => m.Id == p.Id)).ToArray();

    /// <summary>Starts a group with these computers. It shows up on them at once.</summary>
    public ChatGroup CreateGroup(string name, IReadOnlyCollection<string> members, IReadOnlyList<FilePeer> peers)
    {
        var group = new ChatGroup(PartialFiles.NewId(), GroupName(name), peers.Where(p => members.Contains(p.Id)).Select(p => new ChatMember(p.Id, p.Name)).ToArray(), 1, PartialFiles.NewId());
        if (group.Members.Count < 2) throw new ArgumentException(ChatText.PickTwo);
        Tell(group, group.Members, peers);
        return group;
    }

    /// <summary>Gives a group another name or other computers. Every computer in it may, and all of them hear of it.</summary>
    public void ChangeGroup(string conversation, string name, IReadOnlyCollection<string> members, IReadOnlyList<FilePeer> peers)
    {
        if (Group(conversation) is not { Left: false } group) throw new InvalidOperationException(ChatText.NotInGroup);
        var now = group.Members.Where(m => members.Contains(m.Id)).Concat(peers.Where(p => members.Contains(p.Id) && group.Members.All(m => m.Id != p.Id)).Select(p => new ChatMember(p.Id, p.Name))).ToArray();
        if (now.Length == 0) throw new ArgumentException(ChatText.PickOne);
        name = GroupName(name);
        if (name == group.Name && now.SequenceEqual(group.Members)) return;
        // Those who were taken out hear it too.
        Tell(group with { Name = name, Members = now, Version = group.Version + 1, Stamp = PartialFiles.NewId() }, group.Members.Union(now), peers);
    }

    /// <summary>Takes this computer out of a group. What was said stays here until the conversation is deleted.</summary>
    public void LeaveGroup(string conversation, IReadOnlyList<FilePeer> peers)
    {
        if (Group(conversation) is not { Left: false } group) return;
        Tell(group with { Left = true, Version = group.Version + 1, Stamp = PartialFiles.NewId() }, group.Members, peers);
    }

    private static string GroupName(string? name)
    {
        name = OneLine(name);
        return name.Length == 0 ? throw new ArgumentException("Give the group a name first.")
            : name.Length > MaxName ? throw new ArgumentException($"A name can have {MaxName} characters at most.") : name;
    }
    private static string OneLine(string? text) => CleanText(text).Replace('\n', ' ').Replace('\t', ' ').Trim();
    private static string Cut(string text, int most) => text.Length <= most ? text : text[..(char.IsHighSurrogate(text[most - 1]) ? most - 1 : most)] + "…";

    private void Tell(ChatGroup group, IEnumerable<ChatMember> who, IReadOnlyList<FilePeer> peers)
    {
        _store.Together(() =>
        {
            _store.Save(group);
            foreach (var peer in peers.Where(p => !IsBlocked(p.Id) && who.Any(m => m.Id == p.Id)))
                _store.Queue(new(PartialFiles.NewId(), peer.Id, ChatPost.StoppedKind, DateTime.UtcNow, Key: PartialFiles.NewId(), Group: Info(group)));
        });
        Changed?.Invoke(); WorkAdded?.Invoke();
    }
    private static ChatGroupInfo Info(ChatGroup group) => new(group.Id, group.Name, group.Members, group.Version, group.Stamp, group.Left);

    /// <summary>
    /// Takes in what another computer says about a group. When that is older than what is known here, the other one missed
    /// a change, for example while it was blocked by whoever made it, and is told. True when there is something to send.
    /// </summary>
    private bool Learn(ChatPost post)
    {
        if (post.Group is not { } heard) return false;
        if (_store.Group(heard.Id) is { } known && (known.Version > heard.Version || known.Version == heard.Version && string.CompareOrdinal(known.Stamp, heard.Stamp) >= 0))
        {
            if (known.Stamp == heard.Stamp) return false;
            _store.Queue(new(PartialFiles.NewId(), post.FromId, ChatPost.StoppedKind, DateTime.UtcNow, Key: PartialFiles.NewId(), Group: Info(known)));
            return true;
        }
        // The list is the sender's, so it names this computer and not the sender.
        var others = heard.Members.Where(m => m.Id != post.ToId && m.Id != post.FromId).ToList();
        if (!heard.Left) others.Insert(0, new(post.FromId, post.FromName));
        _store.Save(new ChatGroup(heard.Id, heard.Name, others, heard.Version, heard.Stamp, heard.Members.All(m => m.Id != post.ToId)));
        return false;
    }

    private static ChatGroupInfo? Check(ChatGroupInfo? group) =>
        group is not { Members: not null } || !PartialFiles.IsId(group.Id) || !PartialFiles.IsId(group.Stamp) || group.Version is < 1 or > 1_000_000_000 ? null
        : group with
        {
            Name = Cut(OneLine(group.Name), MaxName) is { Length: > 0 } name ? name : "Group",
            Members = group.Members.Where(m => m is { Id.Length: > 0 and <= 128 }).DistinctBy(m => m.Id).Take(MaxMembers).Select(m => new ChatMember(m.Id, Cut(OneLine(m.Name), MaxName))).ToArray()
        };

    // ---- Replies, pins and finding things ----------------------------------------------------------------

    /// <summary>What stands above an answer to this message.</summary>
    internal ChatQuote? QuoteOf(string messageId) => _store.Message(messageId) is not { } message ? null
        : new(message.Origin ?? message.Id, !message.Incoming, message.FromId, message.FromName, Cut(OneLine(message.Text ?? message.FileName), MaxQuote));

    private static ChatQuote? Check(ChatQuote? quote) => quote == null || !PartialFiles.IsId(quote.Message) ? null
        : quote with { FromId = Cut(quote.FromId ?? "", 128), FromName = Cut(OneLine(quote.FromName), MaxName), Text = Cut(OneLine(quote.Text), MaxQuote + 1) };

    /// <summary>The message a quote is about, when it is in the same conversation here.</summary>
    internal string? Quoted(ChatQuote quote, string conversation) => (_store.Message(quote.Message) ?? _store.MessageFor(quote.Message)) is { } message && message.Conversation == conversation ? message.Id : null;

    /// <summary>Keeps a message at the top of its conversation, on this computer only.</summary>
    public void Pin(string messageId, bool pinned) { _store.Pin(messageId, pinned); Changed?.Invoke(); }
    internal IReadOnlyList<ChatMessage> Pinned(string conversation) => _store.Pinned(conversation);

    /// <summary>The newest messages on this computer whose text or file name has all these words.</summary>
    internal IReadOnlyList<ChatMessage> Find(string words, int most)
    {
        var each = words.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Take(10).ToArray();
        return each.Length == 0 ? [] : _store.Find(each, most);
    }

    // ---- Blocking: a choice of this computer only -------------------------------------------------------

    public bool IsBlocked(string peer) => _blocked.Contains(peer);

    /// <summary>
    /// Blocks a computer: its texts and files are refused here, nothing goes to it, and what was still under way stops.
    /// Its messages to other computers aren't touched. What it sent meanwhile doesn't come by itself after unblocking.
    /// </summary>
    public void Block(string peer)
    {
        _store.Block(peer, true); _blocked = [.. _store.Blocked()];
        foreach (var post in _store.OutboxFor(peer, int.MaxValue))
            Change(post.Id, (_, d) => { if (d.Key == null) d.State = ChatState.Stopped; });
        _files.StopPeer(peer);
        Changed?.Invoke();
    }

    public void Unblock(string peer) { _store.Block(peer, false); _blocked = [.. _store.Blocked()]; Changed?.Invoke(); }

    // ---- Sending --------------------------------------------------------------------------------------

    /// <summary>Line ends as '\n', and none of the invisible control characters that could change what a pasted command does.</summary>
    internal static string CleanText(string? text)
    {
        var clean = new StringBuilder((text ?? "").Length);
        foreach (var c in (text ?? "").ReplaceLineEndings("\n")) if (!char.IsControl(c) || c is '\n' or '\t') clean.Append(c);
        return clean.ToString().TrimStart('\n').TrimEnd();
    }

    public ChatMessage SendText(string conversation, string text, IReadOnlyList<FilePeer> to, ChatQuote? quote = null)
    {
        text = CleanText(text);
        if (text.Length == 0) throw new ArgumentException("Write a message first.");
        if (text.Length > MaxText) throw new ArgumentException($"A message can have {MaxText:N0} characters at most, and this one has {text.Length:N0}. Save it as a file and send that.");
        RequireSomeone(to);
        var message = new ChatMessage
        {
            Id = PartialFiles.NewId(), Conversation = conversation, SentUtc = DateTime.UtcNow, Text = text, Quote = quote,
            To = to.Select(p => new ChatDelivery { PostId = PartialFiles.NewId(), PeerId = p.Id, PeerName = p.Name }).ToList()
        };
        _store.Together(() => { _store.Add(message, unread: false); Announce(message, message.To); });
        Changed?.Invoke(); WorkAdded?.Invoke();
        return message;
    }

    /// <summary>Sends files and folders, one message each. Many loose files at once are one message. Returns how many files that is.</summary>
    public async Task<int> SendFilesAsync(string conversation, IReadOnlyList<string> paths, IReadOnlyList<FilePeer> to, ChatQuote? quote = null)
    {
        RequireSomeone(to);
        var messages = new List<ChatMessage>(); var files = 0;
        try
        {
            foreach (var peer in to)
            {
                var queued = await _files.QueueAsync(paths, peer);
                for (var i = 0; i < queued.Count; i++)
                {
                    var file = queued[i];
                    if (messages.Count <= i)
                    {
                        messages.Add(new() { Id = PartialFiles.NewId(), Conversation = conversation, SentUtc = DateTime.UtcNow, FileName = file.Name, Size = file.Size, Count = file.Count, IsFolder = file.IsFolder, Sources = file.Sources, Quote = i == 0 ? quote : null });
                        files += file.Count;
                    }
                    messages[i].To.Add(new() { PostId = PartialFiles.NewId(), PeerId = peer.Id, PeerName = peer.Name, Key = file.Key });
                }
            }
        }
        finally
        {
            // Also when it stopped halfway: what was queued is going, so it shows.
            _store.Together(() => { foreach (var message in messages) { _store.Add(message, unread: false); Announce(message, message.To); } });
            foreach (var message in messages) Refresh(message.Id); // A small file may be there already.
            Changed?.Invoke(); WorkAdded?.Invoke();
        }
        return files;
    }

    private void RequireSomeone(IReadOnlyList<FilePeer> to)
    {
        if (to.Count == 0) throw new InvalidOperationException(ChatText.NotPaired);
        if (to.FirstOrDefault(p => IsBlocked(p.Id)) is { } blocked) throw new InvalidOperationException($"You blocked {NameOf(blocked.Id, blocked.Name)}. Unblock it in {ChatText.Title} first.");
    }

    private void Announce(ChatMessage message, IEnumerable<ChatDelivery> to)
    {
        var group = Group(message.Conversation) is { } known ? Info(known) : null;
        foreach (var delivery in to)
        {
            _store.Heard(delivery.PeerId, delivery.PeerName);
            _store.Queue(new(delivery.PostId, delivery.PeerId, message.IsFile ? ChatPost.FileKind : ChatPost.TextKind, message.SentUtc, message.Conversation == Everyone,
                message.Text, delivery.Key, message.FileName, message.Size, message.Count, message.IsFolder, Group: group, Message: message.Id, Quote: message.Quote));
        }
    }

    /// <summary>Tries again where it failed or was stopped.</summary>
    public async Task RetryAsync(string messageId)
    {
        if (_store.Message(messageId) is not { Incoming: false } message) return;
        var again = message.To.Where(d => d.State is ChatState.Failed or ChatState.Stopped).ToArray();
        RequireSomeone(again.Select(d => new FilePeer(d.PeerId, d.PeerName, "", false)).ToArray());
        foreach (var delivery in again)
        {
            if (delivery.Key == null) Change(messageId, delivery.PostId, (m, d) => { d.State = ChatState.Waiting; d.Error = null; Announce(m, [d]); });
            else if (!_files.RetryAll(delivery.Key)) // This side finished it, but the other computer never got it.
            {
                var queued = await _files.QueueAsync(message.Sources, new(delivery.PeerId, delivery.PeerName, "", false));
                Renew(messageId, delivery.Key, queued[0].Key);
            }
        }
        Changed?.Invoke(); WorkAdded?.Invoke();
    }

    /// <summary>Stops a message that hasn't left yet, or a transfer that is under way.</summary>
    public void Stop(string messageId)
    {
        if (_store.Message(messageId) is not { } message) return;
        if (message.Incoming) { if (message.Key != null) _files.StopAll(message.Key); }
        else foreach (var delivery in message.To.Where(d => d.State == ChatState.Waiting))
        {
            if (delivery.Key != null) _files.StopAll(delivery.Key);
            else Change(messageId, delivery.PostId, (_, d) => { if (_store.Unqueue(d.PostId)) d.State = ChatState.Stopped; });
        }
        Changed?.Invoke();
    }

    // ---- Pictures from the clipboard --------------------------------------------------------------------

    private string Pictures => Path.Combine(_files.Paths.Data, "pasted");

    /// <summary>A free path for a pasted picture. It has to stay until it was sent; pictures older than 30 days go.</summary>
    internal string NewPicture(DateTime now)
    {
        PrivateFolders.Create(Pictures);
        foreach (var old in new DirectoryInfo(Pictures).EnumerateFiles().Where(f => f.LastWriteTime < now.AddDays(-30))) Remove(old.FullName);
        return SharedNames.Free(Pictures, $"Picture {now:yyyy-MM-dd HH.mm.ss}.png");
    }
    private static void Remove(string file) { try { File.Delete(file); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } }

    // ---- Deleting: on this computer only --------------------------------------------------------------

    public void DeleteMessage(string id) { if (_store.Message(id) is { } message) Delete([message]); }
    /// <summary>A group itself stays in the list, unless this computer isn't in it any more: see <see cref="Contacts"/>.</summary>
    public void DeleteConversation(string conversation) => Delete(_store.All(conversation));

    private void Delete(IReadOnlyList<ChatMessage> messages)
    {
        foreach (var message in messages.Where(m => !m.Incoming && m.IsFile)) Stop(message.Id);
        _store.Together(() =>
        {
            var waiting = _store.Outbox();
            foreach (var message in messages)
            {
                foreach (var delivery in message.To)
                    if (_store.Unqueue(delivery.PostId) && delivery.Key != null) // It never heard of the file, so it needn't hear that it was stopped.
                        foreach (var post in waiting.Where(p => p.Key == delivery.Key)) _store.Unqueue(post.Id);
                _store.Delete(message.Id);
            }
        });
        _store.Forget();
        foreach (var source in messages.SelectMany(m => m.Sources).Where(s => Path.GetDirectoryName(s) == Pictures)) Remove(source);
        Changed?.Invoke();
    }

    /// <summary>A computer was removed: what waited for it won't go any more.</summary>
    internal void ForgetPeers(Func<string, bool> known)
    {
        foreach (var peer in _store.OutboxPeers().Where(p => !known(p)))
            foreach (var post in _store.OutboxFor(peer, int.MaxValue)) Fail(post.Id, null);
    }

    // ---- How messages fare ----------------------------------------------------------------------------

    /// <summary>The oldest post for one of these computers. In order per computer: the next one only shows once this one is off the list.</summary>
    internal ChatPost? Next(Func<string, bool> peer) => _store.OutboxPeers().Where(peer).Select(p => _store.OutboxFor(p, 1).FirstOrDefault()).FirstOrDefault(p => p != null);
    internal IReadOnlyList<ChatPost> OutboxFor(string peer, int most) => _store.OutboxFor(peer, most);

    /// <summary>A post is with the other computer, or with the sharing device that passes it on. False when no such post was waiting for <paramref name="peer"/>.</summary>
    internal bool Sent(string postId, bool delivered, string? peer = null)
    {
        if (peer != null && _store.Queued(postId)?.ToId != peer) return false;
        Change(postId, (_, d) => { if (d.Key == null) { d.State = delivered ? ChatState.Delivered : ChatState.PassedOn; d.Error = null; } });
        return true;
    }

    /// <summary>The computer it was for refused it. False when no such post was waiting for that computer.</summary>
    internal bool Refused(string postId, string peer)
    {
        if (_store.Queued(postId)?.ToId != peer) return false;
        Fail(postId, FileEngine.Blocked);
        return true;
    }

    internal void Fail(string postId, string? error) =>
        Change(postId, (_, d) => { if (d.Key == null) { d.State = ChatState.Failed; d.Error = error ?? $"{d.PeerName} is no longer paired."; } });

    /// <summary>Takes a post off the list and notes on its message what became of it.</summary>
    private void Change(string postId, Action<ChatMessage, ChatDelivery> change)
    {
        _store.Together(() =>
        {
            _store.Unqueue(postId);
            if (_store.MessageFor(postId) is { } message && message.To.FirstOrDefault(d => d.PostId == postId) is { } delivery) { change(message, delivery); _store.Save(message); }
        });
        Changed?.Invoke();
    }
    private void Change(string messageId, string postId, Action<ChatMessage, ChatDelivery> change) => _store.Together(() =>
    {
        if (_store.Message(messageId) is not { } message || message.To.FirstOrDefault(d => d.PostId == postId) is not { } delivery) return;
        change(message, delivery); _store.Save(message);
    });

    private void OnEnded(FileJob job) => Quietly(() =>
    {
        var key = job.Batch ?? job.Id;
        if (job is { Incoming: true, State: FileJobState.Done }) lock (_counting) _arrived[key] = _arrived.GetValueOrDefault(key) + 1;
        if (_store.MessageFor(key) is { } message && Refresh(message.Id)) { Changed?.Invoke(); WorkAdded?.Invoke(); }
    });

    private void OnRenewed(string oldKey, string newKey) => Quietly(() =>
    {
        if (_store.MessageFor(oldKey) is not { } message) return;
        Renew(message.Id, oldKey, newKey); Changed?.Invoke(); WorkAdded?.Invoke();
    });

    /// <summary>The file goes again as another transfer, so the other computer hears about it again.</summary>
    private void Renew(string messageId, string oldKey, string newKey) => _store.Together(() =>
    {
        if (_store.Message(messageId) is not { } message || message.To.FirstOrDefault(d => d.Key == oldKey) is not { } delivery) return;
        if (oldKey == newKey && delivery.State is ChatState.Waiting) return; // The rest of a folder: already told.
        delivery.Key = newKey; delivery.PostId = PartialFiles.NewId(); delivery.State = ChatState.Waiting; delivery.Error = null; delivery.Arrived = delivery.Refused = 0;
        _store.Save(message); Announce(message, [delivery]);
    });

    private static void Quietly(Action action)
    {
        try { action(); }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException) { PeerSyncLog.Error("chat", "Updating a message", ex); }
    }

    /// <summary>Brings a file message in line with its transfer. True when that changed it.</summary>
    private bool Refresh(string messageId) => _store.Together(() =>
    {
        if (_store.Message(messageId) is not { } message) return false;
        var changed = message.Incoming ? RefreshIncoming(message) : message.To.Where(d => d.Key != null).ToArray().Count(d => RefreshOutgoing(message, d)) > 0;
        if (changed) _store.Save(message);
        return changed;
    });

    private bool RefreshIncoming(ChatMessage message)
    {
        if (message.Key == null || _files.Tally(message.Key, message.FromId) is not { } tally) return false;
        int counted; lock (_counting) counted = _arrived.GetValueOrDefault(message.Key);
        var done = Math.Max(tally.Done, counted);
        // The files of a folder come one after the other, so "all known ones are over" isn't the end yet.
        var (state, error) = tally.Cleared || done >= message.Count ? (ChatState.Delivered, null)
            : !tally.IsOver || done + tally.Failed + tally.Stopped < message.Count ? (ChatState.Waiting, null)
            : tally.Failed > 0 ? (ChatState.Failed, tally.Error) : (ChatState.Stopped, tally.Error);
        if (message.State == state && message.Path == tally.Path || state == ChatState.Waiting && message.State == ChatState.Stopped && tally.IsOver) return false;
        message.State = state; message.Error = error; message.Path = tally.Path;
        return true;
    }

    private bool RefreshOutgoing(ChatMessage message, ChatDelivery delivery)
    {
        var tally = _files.Tally(delivery.Key!);
        var before = (delivery.State, delivery.Error);
        if (tally is { IsOver: false }) { delivery.State = ChatState.Waiting; delivery.Error = null; }
        else if (tally is { Failed: > 0 }) { delivery.State = ChatState.Failed; delivery.Error = tally.Error; }
        else if (tally is { Stopped: > 0 }) { delivery.State = ChatState.Stopped; delivery.Error = null; }
        else if (tally != null && (HostId == null || HostId == delivery.PeerId)) { delivery.State = ChatState.Delivered; delivery.Error = null; }
        else if (tally != null || delivery.State == ChatState.PassedOn)
        {
            // The sharing device has all of it; its receipts say what the other computer fetched.
            delivery.State = delivery.Arrived >= message.Count ? ChatState.Delivered : delivery.Arrived + delivery.Refused >= message.Count ? ChatState.Failed : ChatState.PassedOn;
            if (delivery.State != ChatState.Failed) delivery.Error = null; else delivery.Error ??= $"{delivery.PeerName} couldn't save it.";
        }
        if (before == (delivery.State, delivery.Error)) return false;
        if (delivery.State is ChatState.Failed or ChatState.Stopped && before.State == ChatState.Waiting)
            _store.Queue(new(PartialFiles.NewId(), delivery.PeerId, ChatPost.StoppedKind, DateTime.UtcNow, Key: delivery.Key));
        return true;
    }

    // ---- Receiving ------------------------------------------------------------------------------------

    /// <summary>A post as this device keeps it, whatever the other one wrote. Throws when it makes no sense.</summary>
    internal static ChatPost Check(ChatPost post, PeerDevice? from = null)
    {
        if (from != null) post = post with { FromId = from.Id, FromName = from.Name };
        if (!PartialFiles.IsId(post.Id) || string.IsNullOrEmpty(post.FromId) || string.IsNullOrEmpty(post.ToId) || post.Kind is not { Length: > 0 and < 20 }) throw new ArgumentException("Invalid message.");
        var now = DateTime.UtcNow; var sent = post.SentUtc.ToUniversalTime();
        post = post with
        {
            SentUtc = sent > now.AddMinutes(5) || sent.Year < 2020 ? now : sent, // A clock that runs ahead would put it in the future.
            Group = Check(post.Group), Quote = Check(post.Quote), Message = PartialFiles.IsId(post.Message) ? post.Message : null
        };
        switch (post.Kind)
        {
            case ChatPost.TextKind:
                var text = CleanText(post.Text);
                if (text.Length is 0 or > MaxText) throw new ArgumentException("Invalid message.");
                return post with { Text = text, Key = null, Name = null };
            case ChatPost.FileKind:
                if (!PartialFiles.IsId(post.Key) || post.Size < 0 || post.Count is < 1 or > FileEngine.MaxFilesAtOnce) throw new ArgumentException("Invalid message.");
                return post with { Name = SharedNames.Clean(post.Name), Text = null };
            case ChatPost.StoppedKind:
                return PartialFiles.IsId(post.Key) ? post with { Text = null, Name = null } : throw new ArgumentException("Invalid message.");
            default: // From a later WorkOps. Better a line that says so than a message that silently isn't there.
                return post with { Text = ChatText.TooNew, Key = null, Name = null };
        }
    }

    /// <summary>Stores a post from another computer. It is on disk when this returns, and never stored twice.</summary>
    internal void Receive(ChatPost post)
    {
        post = Check(post);
        if (IsBlocked(post.FromId)) throw new PeerBlockedException(FileEngine.Blocked);
        ChatMessage? added = null; string? changed = null; var toTell = false;
        _store.Together(() =>
        {
            if (!_store.SeeFirst(post.Id)) return;
            _store.Heard(post.FromId, post.FromName);
            toTell = Learn(post);
            var known = post.Key == null ? null : _store.MessageFor(post.Key);
            if (known != null && (!known.Incoming || known.FromId != post.FromId)) return; // Somebody else's transfer.
            if (post.Kind == ChatPost.StoppedKind)
            {
                if (known is { State: ChatState.Waiting }) { known.State = ChatState.Stopped; known.Error = "The sender stopped it."; _store.Save(known); }
                return;
            }
            if (known != null) { known.State = ChatState.Waiting; known.Error = null; _store.Save(known); changed = known.Id; return; } // The rest of a folder comes after all.
            var its = post.Group is { } info ? _store.Group(info.Id) : null;
            added = new()
            {
                Id = post.Id, Conversation = its?.Conversation ?? (post.ToAll ? Everyone : post.FromId), Origin = post.Message, Quote = Turned(post), Incoming = true, FromId = post.FromId, FromName = post.FromName, SentUtc = post.SentUtc,
                Text = post.Text, FileName = post.Name, Key = post.Key, Size = post.Size, Count = post.Count, IsFolder = post.IsFolder, State = post.Key == null ? ChatState.Delivered : ChatState.Waiting
            };
            _store.Add(added, unread: true);
        });
        if ((added is { IsFile: true } ? added.Id : changed) is { } file) Refresh(file); // It may have been quicker than its message.
        Changed?.Invoke(); if (toTell) WorkAdded?.Invoke();
        if (added is { Text: { } text }) Arrived?.Invoke(new(added.Conversation, Writer(added), text));
    }

    /// <summary>A quote as seen from this computer: what the sender calls its own isn't, and what was written here is.</summary>
    private static ChatQuote? Turned(ChatPost post) => post.Quote is not { } quote ? null
        : quote.Mine ? quote with { Mine = false, FromId = post.FromId, FromName = post.FromName } : quote with { Mine = quote.FromId == post.ToId };

    /// <summary>What the sharing device reports about messages it passed on. Returns the ones that are settled, so it can forget them.</summary>
    internal IReadOnlyList<ChatReceipt> TakeReceipts(IReadOnlyList<ChatReceipt> receipts)
    {
        var settled = new List<ChatReceipt>(); var changed = false;
        foreach (var receipt in receipts)
            _store.Together(() =>
            {
                var message = _store.MessageFor(receipt.Key);
                var delivery = message?.To.FirstOrDefault(d => d.Key == receipt.Key || d.PostId == receipt.Key);
                if (message == null || delivery == null) { settled.Add(receipt); return; } // Deleted here, or it was from the shelf.
                if (delivery.Key == null)
                {
                    settled.Add(receipt);
                    delivery.State = receipt.Arrived > 0 ? ChatState.Delivered : ChatState.Failed; delivery.Error = receipt.Arrived > 0 ? null : receipt.Error;
                }
                else
                {
                    if (receipt.Arrived + receipt.Failed >= message.Count) settled.Add(receipt);
                    if (delivery.Arrived == receipt.Arrived && delivery.Refused == receipt.Failed) return;
                    delivery.Arrived = receipt.Arrived; delivery.Refused = receipt.Failed; delivery.Error = receipt.Error;
                    RefreshOutgoing(message, delivery);
                }
                _store.Save(message); changed = true;
            });
        if (changed) Changed?.Invoke();
        return settled;
    }

    // ---- On the sharing device: passing on --------------------------------------------------------------

    internal void PassOn(ChatPost post)
    {
        if (_store.PassingCount(post.ToId) >= MaxPassing) throw new FileRefusedException("Too many messages are waiting for that computer. Turn it on, then try again.");
        _store.PassOn(post);
    }
    internal IReadOnlyList<ChatPost> PassingFor(string peer, int most) => _store.PassingFor(peer, most);
    internal IReadOnlyList<ChatReceipt> ReceiptsFor(string sender, int most) => _store.ReceiptsFor(sender, most);
    internal void DropReceipt(string sender, ChatReceipt receipt) => _store.DropReceipt(sender, receipt);
    internal void DropOldReceipts() => _store.DropOldReceipts(DateTimeOffset.UtcNow.AddDays(-30));

    /// <summary>The computer it is for has the post, or refused it, and its sender hears that.</summary>
    internal void Passed(string id, string to, string? error = null) => _store.Together(() =>
    {
        if (_store.TakePassing(id, to) is { Kind: not (ChatPost.FileKind or ChatPost.StoppedKind) } post) _store.AddReceipt(post.FromId, id, error == null, error);
    });

    /// <summary>A file that was passed on arrived, or won't.</summary>
    internal void NoteRelayed(FileOffer offer, string? error) => Quietly(() => _store.AddReceipt(offer.FromId, offer.Batch ?? offer.Id, error == null, error));

    /// <summary>Messages for a computer that was removed go back to their senders as not delivered.</summary>
    internal void DropPassing(Func<string, bool> known) => Quietly(() =>
    {
        foreach (var peer in _store.PassingPeers().Where(p => !known(p)))
            _store.Together(() =>
            {
                foreach (var post in _store.PassingFor(peer, int.MaxValue))
                    if (_store.TakePassing(post.Id, peer) != null && post.Kind == ChatPost.TextKind) _store.AddReceipt(post.FromId, post.Id, arrived: false, "That computer is no longer paired.");
            });
    });

    public void Dispose() { _files.Ended -= OnEnded; _files.Renewed -= OnRenewed; _store.Dispose(); }
}
