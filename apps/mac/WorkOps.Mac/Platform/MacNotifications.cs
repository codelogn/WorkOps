using WinWork.Core.Interfaces;
using Avalonia.Threading;

namespace WorkOps.Mac.Platform;

public sealed class MacNotifications(IMacProcess process) : IToastService
{
    private Action<string, string>? _handler;
    private bool _disposed;
    public void SetCustomNotificationHandler(Action<string, string> handler) => _handler = handler;
    public void ShowReminder(string title, string message, int notificationType = 0)
    {
        if (_disposed) return;
        if (_handler != null && notificationType == 2) Dispatcher.UIThread.Post(() => _handler?.Invoke(title, message));
        else Show(title, message, sound: null);
    }

    /// <param name="sound">The name of a sound in a Sounds folder, or null for a silent one.</param>
    public async void Show(string title, string message, string? sound)
    {
        if (_disposed) return;
        try
        {
            await process.RunAsync("/usr/bin/osascript",
                ["-e", $"on run argv\ndisplay notification (item 2 of argv) with title (item 1 of argv){(sound == null ? "" : " sound name (item 3 of argv)")}\nend run",
                 title, message, .. sound == null ? Array.Empty<string>() : [sound]]);
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or PlatformNotSupportedException) { }
    }
    public void Dispose() { _disposed = true; _handler = null; }
}
