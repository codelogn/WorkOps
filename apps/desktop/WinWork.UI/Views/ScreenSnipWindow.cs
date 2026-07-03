using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace WinWork.UI.Views;

/// <summary>
/// Full-screen freeze-frame region selector, like the Windows Snipping Tool.
/// Captures the entire virtual screen on construction, displays it frozen,
/// lets the user drag-select a region, and exposes the cropped PNG bytes.
/// </summary>
public class ScreenSnipWindow : Window
{
    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    private const int SM_XVIRTUALSCREEN = 76;
    private const int SM_YVIRTUALSCREEN = 77;
    private const int SM_CXVIRTUALSCREEN = 78;
    private const int SM_CYVIRTUALSCREEN = 79;

    private readonly System.Drawing.Bitmap _screenshot;
    private readonly Canvas _canvas;
    private readonly System.Windows.Shapes.Path _dimPath;
    private readonly Rectangle _selectionBorder;
    private readonly TextBlock _hintText;

    private System.Windows.Point _dragStart;
    private bool _isDragging;

    /// <summary>Cropped region as PNG bytes; null if the user cancelled.</summary>
    public byte[]? CapturedPngBytes { get; private set; }
    public int CapturedPixelWidth { get; private set; }
    public int CapturedPixelHeight { get; private set; }

    public ScreenSnipWindow()
    {
        // 1. Freeze-frame: capture the whole virtual screen BEFORE showing this window
        var vx = GetSystemMetrics(SM_XVIRTUALSCREEN);
        var vy = GetSystemMetrics(SM_YVIRTUALSCREEN);
        var vw = GetSystemMetrics(SM_CXVIRTUALSCREEN);
        var vh = GetSystemMetrics(SM_CYVIRTUALSCREEN);

        _screenshot = new System.Drawing.Bitmap(vw, vh);
        using (var g = System.Drawing.Graphics.FromImage(_screenshot))
        {
            g.CopyFromScreen(vx, vy, 0, 0, new System.Drawing.Size(vw, vh));
        }

        // 2. Window setup: cover the full virtual screen (device-independent units)
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = SystemParameters.VirtualScreenLeft;
        Top = SystemParameters.VirtualScreenTop;
        Width = SystemParameters.VirtualScreenWidth;
        Height = SystemParameters.VirtualScreenHeight;
        Cursor = Cursors.Cross;

        // 3. Visual tree: frozen screenshot + dim overlay with a selection "hole"
        var screenshotSource = Imaging.CreateBitmapSourceFromHBitmap(
            _screenshot.GetHbitmap(), IntPtr.Zero, Int32Rect.Empty,
            BitmapSizeOptions.FromEmptyOptions());
        screenshotSource.Freeze();

        _canvas = new Canvas();
        _canvas.Children.Add(new Image
        {
            Source = screenshotSource,
            Stretch = Stretch.Fill,
            Width = Width,
            Height = Height
        });

        _dimPath = new System.Windows.Shapes.Path
        {
            Fill = new SolidColorBrush(Color.FromArgb(120, 0, 0, 0)),
            Data = new RectangleGeometry(new Rect(0, 0, Width, Height))
        };
        _canvas.Children.Add(_dimPath);

        _selectionBorder = new Rectangle
        {
            Stroke = new SolidColorBrush(Color.FromRgb(0x00, 0x78, 0xD4)),
            StrokeThickness = 2,
            StrokeDashArray = new DoubleCollection { 4, 2 },
            Visibility = Visibility.Collapsed
        };
        _canvas.Children.Add(_selectionBorder);

        _hintText = new TextBlock
        {
            Text = "Drag to capture a region — Esc to cancel",
            Foreground = Brushes.White,
            Background = new SolidColorBrush(Color.FromArgb(180, 0, 0, 0)),
            Padding = new Thickness(14, 8, 14, 8),
            FontSize = 14
        };
        Canvas.SetLeft(_hintText, Width / 2 - 160);
        Canvas.SetTop(_hintText, 24);
        _canvas.Children.Add(_hintText);

        Content = _canvas;

        MouseLeftButtonDown += OnMouseDown;
        MouseMove += OnMouseMove;
        MouseLeftButtonUp += OnMouseUp;
        KeyDown += (_, e) => { if (e.Key == Key.Escape) { DialogResult = false; Close(); } };
    }

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        _dragStart = e.GetPosition(_canvas);
        _isDragging = true;
        _hintText.Visibility = Visibility.Collapsed;
        _selectionBorder.Visibility = Visibility.Visible;
        UpdateSelection(_dragStart, _dragStart);
        CaptureMouse();
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (!_isDragging) return;
        UpdateSelection(_dragStart, e.GetPosition(_canvas));
    }

    private void OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isDragging) return;
        _isDragging = false;
        ReleaseMouseCapture();

        var end = e.GetPosition(_canvas);
        var rect = new Rect(_dragStart, end);
        if (rect.Width < 4 || rect.Height < 4)
        {
            // Too small — treat as cancel
            DialogResult = false;
            Close();
            return;
        }

        // Map DIU selection to bitmap pixels (same virtualization on both sides)
        var scaleX = _screenshot.Width / Width;
        var scaleY = _screenshot.Height / Height;
        var px = Math.Max(0, (int)(rect.X * scaleX));
        var py = Math.Max(0, (int)(rect.Y * scaleY));
        var pw = Math.Min(_screenshot.Width - px, (int)(rect.Width * scaleX));
        var ph = Math.Min(_screenshot.Height - py, (int)(rect.Height * scaleY));
        if (pw <= 0 || ph <= 0) { DialogResult = false; Close(); return; }

        using var cropped = _screenshot.Clone(
            new System.Drawing.Rectangle(px, py, pw, ph),
            _screenshot.PixelFormat);
        using var ms = new MemoryStream();
        cropped.Save(ms, System.Drawing.Imaging.ImageFormat.Png);

        CapturedPngBytes = ms.ToArray();
        CapturedPixelWidth = pw;
        CapturedPixelHeight = ph;
        DialogResult = true;
        Close();
    }

    private void UpdateSelection(System.Windows.Point a, System.Windows.Point b)
    {
        var rect = new Rect(a, b);
        Canvas.SetLeft(_selectionBorder, rect.X);
        Canvas.SetTop(_selectionBorder, rect.Y);
        _selectionBorder.Width = rect.Width;
        _selectionBorder.Height = rect.Height;

        // Dim everything EXCEPT the selection (even-odd "hole")
        var full = new RectangleGeometry(new Rect(0, 0, Width, Height));
        var hole = new RectangleGeometry(rect);
        _dimPath.Data = new CombinedGeometry(GeometryCombineMode.Exclude, full, hole);
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        _screenshot.Dispose();
    }
}
