using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;

namespace WorkOps.Mac.Platform;

/// <summary>What the chat needs of the Dock and of AppKit's windows, which Avalonia doesn't offer.</summary>
public interface IMacDock
{
    /// <summary>A WorkOps window is in front.</summary>
    bool IsActive { get; }
    /// <summary>The Dock icon jumps until WorkOps comes to the front or <see cref="Rest"/>.</summary>
    void Jump();
    void Rest();
    /// <summary>The red number on the Dock icon; 0 takes it away.</summary>
    void Badge(int count);
    /// <summary>Puts a window above those of other apps without making it the active one.</summary>
    void Raise(Window window);
}

/// <summary>
/// Chat messages wait: the menu bar icon takes turns with a speech bubble whose dots come one by one, and the Dock icon
/// jumps and shows how many, until all are opened. UI thread only.
/// </summary>
public sealed class MacChatSignal : IDisposable
{
    private readonly MacTrayService _tray;
    private readonly IMacDock _dock;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly Lazy<WindowIcon[]> _bubbles = new(() => [Icon(1), Icon(2), Icon(3)]);
    private int _step;
    private bool _jumping;

    public MacChatSignal(MacTrayService tray, IMacDock dock) { _tray = tray; _dock = dock; _timer.Tick += (_, _) => Next(); }

    public void Show(int count)
    {
        _dock.Badge(count); _tray.ShowWaiting(count);
        if (count > 0) { if (!_timer.IsEnabled) { _timer.Start(); Next(); } return; }
        if (!_timer.IsEnabled) return;
        _timer.Stop(); _step = 0; _tray.ShowPicture(null); _dock.Rest(); _jumping = false;
    }

    /// <summary>One step of the picture, twice a second.</summary>
    public void Next()
    {
        _step = (_step + 1) % 4; _tray.ShowPicture(_step == 0 ? null : _bubbles.Value[_step - 1]);
        // macOS ends the jumping when WorkOps comes to the front. Left again with messages still waiting, it starts anew.
        if (_dock.IsActive) _jumping = false;
        else if (!_jumping) { _jumping = true; _dock.Jump(); }
    }

    /// <summary>One colour, with the dots left out of it: macOS tints it like its own icons.</summary>
    private static WindowIcon Icon(int dots)
    {
        using var file = new MemoryStream(); using (var picture = Picture(dots)) picture.Save(file);
        file.Position = 0; return new(file);
    }
    public static RenderTargetBitmap Picture(int dots)
    {
        var holes = string.Concat(Enumerable.Range(0, dots).Select(i => $" M{8 + i * 8} 15 a2.4 2.4 0 1 0 4.8 0 a2.4 2.4 0 1 0 -4.8 0 Z"));
        var picture = new RenderTargetBitmap(new PixelSize(36, 36), new Vector(96, 96));
        using (var g = picture.CreateDrawingContext())
            g.DrawGeometry(Brushes.Black, null, Geometry.Parse("F0 M8 4 h20 a5 5 0 0 1 5 5 v12 a5 5 0 0 1 -5 5 h-9 l-8 7 v-7 h-3 a5 5 0 0 1 -5 -5 v-12 a5 5 0 0 1 5 -5 Z" + holes));
        return picture;
    }

    public void Dispose() { Show(0); _timer.Stop(); }
}

/// <summary>AppKit through the Objective-C runtime. Does nothing on another system, where only the tests run.</summary>
public sealed class MacDock : IMacDock
{
    private nint _request;
    private static nint App => Send(objc_getClass("NSApplication"), sel_registerName("sharedApplication"));

    public bool IsActive => OperatingSystem.IsMacOS() && SendBool(App, sel_registerName("isActive")) != 0;
    public void Jump()
    {
        if (!OperatingSystem.IsMacOS()) return;
        Rest(); _request = Send(App, sel_registerName("requestUserAttention:"), 0); // 0 is NSCriticalRequest: until WorkOps is active, not one jump.
    }
    public void Rest()
    {
        if (!OperatingSystem.IsMacOS() || _request == 0) return;
        Send(App, sel_registerName("cancelUserAttentionRequest:"), _request); _request = 0;
    }
    public void Badge(int count)
    {
        if (!OperatingSystem.IsMacOS()) return;
        var label = count == 0 ? 0 : SendText(objc_getClass("NSString"), sel_registerName("stringWithUTF8String:"), count > 99 ? "99+" : count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Send(Send(App, sel_registerName("dockTile")), sel_registerName("setBadgeLabel:"), label);
    }
    public void Raise(Window window)
    {
        if (OperatingSystem.IsMacOS() && window.TryGetPlatformHandle() is IMacOSTopLevelPlatformHandle { NSWindow: not 0 } handle) Send(handle.NSWindow, sel_registerName("orderFrontRegardless"));
    }

    private const string Runtime = "/usr/lib/libobjc.A.dylib";
    [DllImport(Runtime)] private static extern nint objc_getClass([MarshalAs(UnmanagedType.LPUTF8Str)] string name);
    [DllImport(Runtime)] private static extern nint sel_registerName([MarshalAs(UnmanagedType.LPUTF8Str)] string name);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")] private static extern nint Send(nint to, nint what);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")] private static extern nint Send(nint to, nint what, nint with);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")] private static extern byte SendBool(nint to, nint what);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")] private static extern nint SendText(nint to, nint what, [MarshalAs(UnmanagedType.LPUTF8Str)] string with);
}
