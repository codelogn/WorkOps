using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using WinWork.Core.FileSharing;
using Timer = System.Windows.Forms.Timer;

namespace WinWork.Core.Services;

/// <summary>Chat messages wait: the tray icon takes turns with a speech bubble whose dots come one by one, until all are opened. UI thread only.</summary>
public sealed class TrayChatSignal : IDisposable
{
    private readonly NotifyIcon _tray;
    private readonly Icon? _icon;
    private readonly string _text;
    private readonly Timer _timer = new() { Interval = 500 };
    private readonly (Icon Icon, nint Handle)[] _bubbles;
    private int _step;

    public TrayChatSignal(NotifyIcon tray)
    {
        _tray = tray; _icon = tray.Icon; _text = tray.Text; _bubbles = [Draw(1), Draw(2), Draw(3)];
        _timer.Tick += (_, _) => Next();
    }

    public void Show(int count)
    {
        if (count > 0) { _tray.Text = ChatText.Waiting(count); if (!_timer.Enabled) { _timer.Start(); Next(); } }
        else if (_timer.Enabled) { _timer.Stop(); _step = 0; _tray.Icon = _icon; _tray.Text = _text; }
    }

    private void Next() { _step = (_step + 1) % 4; _tray.Icon = _step == 0 ? _icon : _bubbles[_step - 1].Icon; }

    private static (Icon, nint) Draw(int dots)
    {
        using var picture = Picture(dots, Math.Max(16, SystemInformation.SmallIconSize.Width));
        var handle = picture.GetHicon(); return (Icon.FromHandle(handle), handle);
    }

    /// <summary>The bubble, blue with white dots, so it stands out on a light and a dark taskbar.</summary>
    public static Bitmap Picture(int dots, int size)
    {
        var picture = new Bitmap(size, size); using var g = Graphics.FromImage(picture);
        g.SmoothingMode = SmoothingMode.AntiAlias; g.ScaleTransform(size / 16f, size / 16f);
        using var shape = new GraphicsPath(); using var blue = new SolidBrush(Color.FromArgb(0x0A, 0x84, 0xFF));
        shape.AddArc(0.5f, 1, 5, 5, 180, 90); shape.AddArc(10.5f, 1, 5, 5, 270, 90); shape.AddArc(10.5f, 7, 5, 5, 0, 90);
        shape.AddLine(8, 12, 4, 15.5f); shape.AddLine(4, 15.5f, 4, 12); shape.AddArc(0.5f, 7, 5, 5, 90, 90); shape.CloseFigure();
        g.FillPath(blue, shape);
        for (var i = 0; i < dots; i++) g.FillEllipse(Brushes.White, 2.6f + i * 4, 5.2f, 2.8f, 2.8f);
        return picture;
    }

    public void Dispose()
    {
        _timer.Dispose();
        foreach (var (icon, handle) in _bubbles) { icon.Dispose(); DestroyIcon(handle); }
    }
    [DllImport("user32.dll")] private static extern bool DestroyIcon(nint icon);
}
