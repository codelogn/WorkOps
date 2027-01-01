using WinWork.Core.FileSharing;

namespace WorkOps.Mac.Platform;

/// <summary>
/// Notifications and sounds of the computer chat on a Mac. The sound of a notification is played by macOS, so Focus, the
/// alert volume and the settings for notifications apply to it. macOS finds such a sound only in a Sounds folder, so one
/// file goes into the user's own. The sounds of the open chat window are played directly.
/// </summary>
public sealed class MacChatAlerts(MacNotifications notifications, IMacProcess process, string folder, string? library = null) : IChatAlertOutput
{
    /// <summary>The name of the sound, as macOS lists it.</summary>
    public const string SoundName = "WorkOps Message";
    private readonly string _library = library ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Sounds");

    public void Show(ChatNotice notice) =>
        notifications.Show(notice.Title, notice.Text, notice.Sound && Put(ChatSound.Message, Path.Combine(_library, SoundName + ".wav")) != null ? SoundName : null);
    /// <summary>macOS lets an app take back only what it showed under its own name, and these come through a script.</summary>
    public void Clear(string conversation) { }
    /// <summary>A message came while the chat is closed. Raised on any thread, with its conversation.</summary>
    public event Action<string>? Opened;
    /// <summary>How many messages wait to be opened. Raised on any thread.</summary>
    public event Action<int>? WaitingChanged;
    public void Open(string conversation) => Opened?.Invoke(conversation);
    public void Waiting(int count) => WaitingChanged?.Invoke(count);
    public void ShowFiles(string title, string text) => notifications.ShowReminder(title, text);

    public async void Play(ChatSound sound)
    {
        if (Put(sound, Path.Combine(folder, sound + ".wav")) is not { } file) return;
        try { await process.RunAsync("/usr/bin/afplay", [file]); }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or PlatformNotSupportedException or InvalidOperationException or System.ComponentModel.Win32Exception) { } // Only a sound.
    }

    /// <summary>The sound as a file, written when it isn't there or is another version. Null when that didn't work.</summary>
    private static string? Put(ChatSound sound, string file)
    {
        try
        {
            using var source = ChatAlerts.Open(sound);
            if (new FileInfo(file) is { Exists: true } there && there.Length == source.Length) return file;
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            using var target = File.Create(file); source.CopyTo(target);
            return file;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }
}
