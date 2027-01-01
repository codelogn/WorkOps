using System.Media;
using System.Runtime.InteropServices;
using Microsoft.Toolkit.Uwp.Notifications;
using Windows.UI.Notifications;
using WinWork.Core.FileSharing;
using WinWork.Core.Interfaces;
using WinWork.Core.PeerSync;

namespace WinWork.Core.Services;

/// <summary>
/// Notifications and sounds of the computer chat on Windows. The notification itself is silent and the sound is ours, so
/// nothing rings twice. Windows holds back notifications in Do not disturb by itself; the sound asks first.
/// </summary>
public sealed class WindowsChatAlerts : IChatAlertOutput, IDisposable
{
    private const string Group = "computer-chat", OpenChat = "open-chat";
    private readonly IToastService _toasts;
    private readonly Dictionary<ChatSound, SoundPlayer> _sounds = [];
    private readonly object _gate = new();

    public WindowsChatAlerts(IToastService toasts)
    {
        _toasts = toasts;
        Quietly(() => ToastNotificationManagerCompat.OnActivated += OnPressed);
    }

    /// <summary>A notification was pressed. Raised on any thread, with its conversation.</summary>
    public event Action<string>? Pressed;
    /// <summary>A message came while the chat is closed. Raised on any thread, with its conversation; not while a game or presentation fills the screen.</summary>
    public event Action<string>? Opened;
    /// <summary>How many messages wait to be opened. Raised on any thread.</summary>
    public event Action<int>? WaitingChanged;
    public void Open(string conversation) => Quietly(() => { if (!IsQuiet()) Opened?.Invoke(conversation); });
    public void Waiting(int count) => Quietly(() => WaitingChanged?.Invoke(count));
    private void OnPressed(ToastNotificationActivatedEventArgsCompat e) => Quietly(() =>
    {
        var arguments = ToastArguments.Parse(e.Argument);
        if (arguments.TryGetValue("action", out string action) && action == OpenChat && arguments.TryGetValue("conversation", out string conversation)) Pressed?.Invoke(conversation);
    });

    public void Show(ChatNotice notice)
    {
        var allowed = true;
        try
        {
            var content = new ToastContentBuilder().AddArgument("action", OpenChat).AddArgument("conversation", notice.Conversation)
                .AddText(notice.Title).AddText(notice.Text).AddAudio(new ToastAudio { Silent = true }).GetToastContent();
            var notifier = ToastNotificationManagerCompat.CreateToastNotifier();
            allowed = IsAllowed(notifier);
            // The same tag takes the place of the conversation's notification before.
            if (allowed) notifier.Show(new ToastNotification(content.GetXml()) { Tag = notice.Conversation, Group = Group, ExpirationTime = DateTimeOffset.Now.AddHours(12) });
        }
        catch (Exception ex) // What Windows throws here depends on how WorkOps was installed. The older kind always works, with Windows' own sound.
        {
            PeerSyncLog.Error("chat", "Showing a notification", ex);
            Quietly(() => _toasts.ShowReminder(notice.Title, notice.Text));
            return;
        }
        if (allowed && notice.Sound) Play(ChatSound.Message); // Turned off for WorkOps in Windows' settings: then no sound either.
    }
    private static bool IsAllowed(ToastNotifierCompat notifier) { try { return notifier.Setting == NotificationSetting.Enabled; } catch (Exception) { return true; } } // Not known before the first one.

    public void Clear(string conversation) => Quietly(() => ToastNotificationManagerCompat.History.Remove(conversation, Group));
    public void ShowFiles(string title, string text) => Quietly(() => _toasts.ShowReminder(title, text));

    public void Play(ChatSound sound) => Quietly(() =>
    {
        if (IsQuiet()) return;
        lock (_gate)
        {
            if (!_sounds.TryGetValue(sound, out var player)) { player = _sounds[sound] = new(ChatAlerts.Open(sound)); player.Load(); }
            player.Play(); // In the background; a new sound ends the one before.
        }
    });

    /// <summary>A game, film or presentation fills the screen, or Do not disturb is on.</summary>
    private static bool IsQuiet()
    {
        // 2 busy (full screen), 3 a full-screen game, 4 presentation mode, 6 the first hour of a new Windows, 7 a full-screen app.
        if (SHQueryUserNotificationState(out var state) == 0 && state is 2 or 3 or 4 or 6 or 7) return true;
        try
        {
            // Windows has no documented way to ask about Do not disturb (Focus assist in Windows 10). This is what other apps
            // read: 0 off, 1 priority only, 2 alarms only. If a later Windows doesn't have it, the sound plays.
            var name = 0x0D83063EA3BF1C75UL; var size = (uint)sizeof(uint);
            return NtQueryWnfStateData(ref name, 0, 0, out _, out var profile, ref size) == 0 && size == sizeof(uint) && profile is 1 or 2;
        }
        catch (EntryPointNotFoundException) { return false; }
    }
    [DllImport("shell32.dll")] private static extern int SHQueryUserNotificationState(out int state);
    [DllImport("ntdll.dll")] private static extern int NtQueryWnfStateData(ref ulong name, nint type, nint scope, out uint stamp, out uint data, ref uint size);

    private static void Quietly(Action act)
    {
        try { act(); }
        catch (Exception ex) { PeerSyncLog.Error("chat", "A notification or sound", ex); } // A message is never lost over its sound.
    }

    public void Dispose()
    {
        Quietly(() => ToastNotificationManagerCompat.OnActivated -= OnPressed);
        Quietly(() => ToastNotificationManagerCompat.History.RemoveGroup(Group)); // Pressing one later would only start WorkOps.
        lock (_gate) { foreach (var player in _sounds.Values) player.Dispose(); _sounds.Clear(); }
    }
}
