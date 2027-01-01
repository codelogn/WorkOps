using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;
using WinWork.UI.Views;

namespace WinWork.UI.Utils;

/// <summary>
/// Chat messages wait: the taskbar button of the chat (or of the main window, while the chat is closed) flashes and shows how
/// many, until all are opened. It doesn't flash while its window is in front. UI thread only.
/// </summary>
internal static class TaskbarSignal
{
    // Windows come and go and nothing tells about all of it, so this looks twice a second while something waits.
    private static readonly DispatcherTimer Clock = new(TimeSpan.FromMilliseconds(500), DispatcherPriority.Background, (_, _) => Look(), Dispatcher.CurrentDispatcher) { IsEnabled = false };
    private static int _count, _shown;
    private static Window? _on;
    private static bool _flashing;

    public static void Show(int count) { _count = count; Clock.IsEnabled = count > 0; Look(); }

    private static void Look()
    {
        var target = _count == 0 ? null : ComputerChatWindow.Current ?? (Window?)Application.Current.Windows.OfType<MainWindow>().FirstOrDefault(w => w.IsVisible);
        if (_on != null && _on != target) { Flash(false); Mark(_on, 0); _on = null; }
        if (target == null) return;
        if (_on == null || _shown != _count) Mark(target, _count);
        _on = target; Flash(!target.IsActive);
    }

    private static void Mark(Window window, int count)
    {
        _shown = count;
        if (new WindowInteropHelper(window).Handle == 0) return; // Closed.
        (window.TaskbarItemInfo ??= new TaskbarItemInfo()).Overlay = count == 0 ? null : Badge(count);
    }

    internal static ImageSource Badge(int count)
    {
        var text = new FormattedText(count > 9 ? "9+" : count.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), count > 9 ? 9 : 11, Brushes.White, 1);
        var drawing = new DrawingGroup();
        using (var g = drawing.Open())
        {
            g.DrawEllipse(ThemedFrame.Brush("#E5383B"), null, new Point(8, 8), 8, 8);
            g.DrawText(text, new Point(8 - text.Width / 2, 8 - text.Height / 2));
        }
        drawing.Freeze(); var image = new DrawingImage(drawing); image.Freeze(); return image;
    }

    private static void Flash(bool on)
    {
        if (on == _flashing || _on == null) return;
        var handle = new WindowInteropHelper(_on).Handle; if (handle == 0) { _flashing = false; return; }
        _flashing = on;
        // 2 is the button and 4 is without an end; 0 stops it.
        var info = new FlashInfo { Size = (uint)Marshal.SizeOf<FlashInfo>(), Window = handle, Flags = on ? 6u : 0u, Count = on ? uint.MaxValue : 0 };
        FlashWindowEx(ref info);
    }
    [StructLayout(LayoutKind.Sequential)] private struct FlashInfo { public uint Size; public nint Window; public uint Flags; public uint Count; public uint Timeout; }
    [DllImport("user32.dll")] private static extern bool FlashWindowEx(ref FlashInfo info);
}
