using WinWork.Core.PeerSync;

namespace WinWork.Core.FileSharing;

public enum ChatSound
{
    /// <summary>Somebody wrote, in a conversation that isn't in sight.</summary>
    Message,
    /// <summary>Somebody wrote in the open conversation.</summary>
    InChat,
    /// <summary>What was written here is on its way.</summary>
    Sent
}

/// <summary>A notification about one conversation. It takes the place of the one before it, where the system can do that.</summary>
/// <param name="Sound">It comes with <see cref="ChatSound.Message"/>, unless the system is in a quiet mode.</param>
public sealed record ChatNotice(string Conversation, string Title, string Text, bool Sound);

/// <summary>How a system shows and plays. Called on any thread, and must not throw.</summary>
public interface IChatAlertOutput
{
    void Show(ChatNotice notice);
    /// <summary>The conversation was read, so its notification has nothing to say any more.</summary>
    void Clear(string conversation);
    void Play(ChatSound sound);
    /// <summary>Opens the chat with this conversation if its window is closed, without taking the keyboard from what the person does.</summary>
    void Open(string conversation);
    /// <summary>So many messages wait to be opened: the icons move until it is 0.</summary>
    void Waiting(int count);
    /// <summary>Files that came without the chat, for example from a shelf.</summary>
    void ShowFiles(string title, string text);
}

/// <summary>
/// Decides what is worth a notification or a sound when something arrives in the chat; the apps only show and play.
/// The first message is told at once. What follows within a few seconds is gathered, so a computer that catches up
/// with a hundred messages rings twice and not a hundred times.
/// </summary>
public sealed class ChatAlerts : IDisposable
{
    internal static readonly TimeSpan Between = TimeSpan.FromSeconds(5), BetweenInChat = TimeSpan.FromSeconds(1), LookAfter = TimeSpan.FromMilliseconds(300);
    private sealed class Held { public int Count; public string Title = "", Text = ""; }
    private readonly FileEngine _files;
    private readonly ChatEngine? _chat;
    private readonly TimeProvider _clock;
    private readonly ITimer _timer, _look;
    private readonly object _gate = new();
    private readonly Dictionary<string, Held> _held = new(StringComparer.Ordinal);
    private DateTimeOffset _next, _nextInChat;
    private bool _looking;
    private int _waiting;

    public ChatAlerts(FileEngine files, ChatEngine? chat, TimeProvider? clock = null)
    {
        _files = files; _chat = chat; _clock = clock ?? TimeProvider.System;
        _timer = _clock.CreateTimer(_ => Tell(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _look = _clock.CreateTimer(_ => Look(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        files.Arrived += OnFiles;
        if (chat != null) { chat.Arrived += OnText; chat.WasRead += OnRead; chat.Changed += LookSoon; }
    }

    /// <summary>Null until the app is ready to show something. Nothing is kept for later; the unread count says enough.</summary>
    public IChatAlertOutput? Output { get => _output; set { _output = value; _waiting = 0; LookSoon(); } }
    private volatile IChatAlertOutput? _output;
    public bool Sounds { get; set; } = true;
    /// <summary>Everything that is seen: the notification, the moving icons, and the window that opens by itself.</summary>
    public bool Notifications { get => _notifications; set { _notifications = value; LookSoon(); } }
    private volatile bool _notifications = true;
    /// <summary>A closed chat opens by itself when something arrives.</summary>
    public bool Opens { get; set; } = true;
    /// <summary>The conversation that is in sight: open, in the window in front. Null when the chat isn't in front.</summary>
    public string? InSight { get => _inSight; set => _inSight = value; }
    private volatile string? _inSight;

    private void OnText(ChatArrival arrival) => Came(arrival.Conversation, arrival.FromName, ChatText.Notification(arrival));

    private void OnFiles(FileArrival arrival)
    {
        var folder = _files.ReceiveFolder; var own = new List<string>();
        try
        {
            foreach (var group in arrival.Paths.Zip(arrival.Keys).Select(f => (Path: f.First, Message: _chat?.IncomingFile(f.Second))).GroupBy(f => f.Message?.Conversation))
                if (group.Key == null) own.AddRange(group.Select(f => f.Path));
                else Came(group.Key, _chat!.Writer(group.First().Message!), FileShareText.ArrivalInChat(group.Select(f => f.Path).ToArray(), folder));
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException) { own = [.. arrival.Paths]; }
        if (own.Count > 0) Output?.ShowFiles(FileShareText.Title, FileShareText.Arrival(arrival with { Paths = own, Keys = [] }, folder));
    }

    private void Came(string conversation, string title, string text)
    {
        if (Output is not { } output || !Sounds && !Notifications || _chat!.IsMuted(conversation)) return;
        var now = _clock.GetUtcNow(); var sound = ChatSound.Message;
        lock (_gate)
        {
            if (InSight is not { } open)
            {
                if (!_held.TryGetValue(conversation, out var held)) _held[conversation] = held = new();
                held.Count++; held.Title = title; held.Text = text;
                // Always by the timer, so a writer never waits for the system's notifications.
                _timer.Change(now >= _next ? TimeSpan.Zero : _next - now, Timeout.InfiniteTimeSpan);
                return;
            }
            // The chat is in front. Its list shows what is new in the others, so a sound is enough for those.
            if (open == conversation) { sound = ChatSound.InChat; if (now < _nextInChat) return; _nextInChat = now + BetweenInChat; }
            else { if (now < _next) return; _next = now + Between; }
        }
        if (Sounds) output.Play(sound);
    }

    private void Tell()
    {
        (string Conversation, Held Held)[] all;
        lock (_gate)
        {
            if (_held.Count == 0) return;
            all = _held.Select(h => (h.Key, h.Value)).ToArray(); _held.Clear(); _next = _clock.GetUtcNow() + Between;
        }
        if (Output is not { } output) return;
        var sound = Sounds; string? open = null;
        try
        {
            foreach (var (conversation, held) in all)
            {
                if (_chat!.IsMuted(conversation) || _chat.UnreadIn(conversation) == 0) continue; // Muted or read in the meantime.
                if (Notifications) output.Show(new(conversation, held.Title, held.Count == 1 ? held.Text : $"{held.Count} new messages. {held.Text}", sound));
                else if (sound) output.Play(ChatSound.Message);
                sound = false; // Once for all of them.
                open ??= conversation;
            }
            if (open != null && Notifications && Opens) output.Open(open);
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException) { PeerSyncLog.Error("chat", "Telling about a message", ex); }
    }

    /// <summary>The chat changes many times a second while files move, so this waits a moment and then looks once.</summary>
    private void LookSoon()
    {
        lock (_gate) { if (_looking || _chat == null) return; _looking = true; _look.Change(LookAfter, Timeout.InfiniteTimeSpan); }
    }

    private void Look()
    {
        lock (_gate) _looking = false;
        if (Output is not { } output) return;
        try
        {
            var count = Notifications ? _chat!.Waiting() : 0;
            if (Interlocked.Exchange(ref _waiting, count) != count) output.Waiting(count);
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException) { PeerSyncLog.Error("chat", "Counting what waits", ex); }
    }

    private void OnRead(string conversation)
    {
        lock (_gate) _held.Remove(conversation);
        Output?.Clear(conversation);
    }

    /// <summary>Something written in the chat window was sent.</summary>
    internal void WasSent(string conversation) { if (Sounds && _chat?.IsMuted(conversation) == false) Output?.Play(ChatSound.Sent); }

    /// <summary>The sound as a WAV file.</summary>
    public static Stream Open(ChatSound sound) => typeof(ChatAlerts).Assembly.GetManifestResourceStream(sound switch { ChatSound.InChat => "chat-sounds/in-chat.wav", ChatSound.Sent => "chat-sounds/sent.wav", _ => "chat-sounds/message.wav" })!;

    public void Dispose()
    {
        _files.Arrived -= OnFiles;
        if (_chat != null) { _chat.Arrived -= OnText; _chat.WasRead -= OnRead; _chat.Changed -= LookSoon; }
        _timer.Dispose(); _look.Dispose();
    }
}
