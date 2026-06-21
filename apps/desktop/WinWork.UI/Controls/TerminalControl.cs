using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using VtNetCore.VirtualTerminal;
using VtNetCore.XTermParser;
using WinWork.Core.Services;

namespace WinWork.UI.Controls;

/// <summary>
/// A real interactive terminal surface: feeds raw ConPTY output through a VT100/xterm parser
/// (VtNetCore) and renders the resulting screen buffer directly, while forwarding raw keystrokes
/// back to the session. Used for both standalone Server connections and Terminal Workspace tabs.
/// </summary>
public class TerminalControl : FrameworkElement
{
    private const double FontSize = 14;

    private readonly VirtualTerminalController _controller = new();
    private readonly DataConsumer _consumer;
    private readonly Typeface _typeface = new(new FontFamily("Consolas"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    private readonly Typeface _boldTypeface = new(new FontFamily("Consolas"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

    private double _cellWidth;
    private double _cellHeight;

    private ConPtySessionService? _session;
    private CancellationTokenSource? _readCts;
    private string? _pendingCredentialSecret;
    private DateTime _loginPromptDeadline;
    private readonly StringBuilder _loginPromptBuffer = new();

    public event EventHandler? Disconnected;

    public TerminalControl()
    {
        _consumer = new DataConsumer(_controller);
        _controller.SendData += (_, e) => WriteToSession(e.Data);

        Focusable = true;
        FocusVisualStyle = null;
        ClipToBounds = true;

        MeasureCell();

        SizeChanged += (_, _) => OnControlResized();
        Loaded += (_, _) => Focus();
        MouseDown += (_, _) => Focus();
        Unloaded += (_, _) => Detach();
    }

    private void MeasureCell()
    {
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var probe = new FormattedText("M", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _typeface, FontSize, Brushes.White, dpi);
        _cellWidth = probe.WidthIncludingTrailingWhitespace;
        _cellHeight = probe.Height;
    }

    /// <summary>
    /// Starts reading from an already-started ConPTY session and renders/forwards input for it.
    /// If <paramref name="credentialSecret"/> is supplied, it is typed once automatically the
    /// first time a password/passphrase prompt appears in the output (within a short window).
    /// </summary>
    public void AttachSession(ConPtySessionService session, string? credentialSecret)
    {
        Detach();

        _session = session;
        _pendingCredentialSecret = credentialSecret;
        _loginPromptDeadline = DateTime.UtcNow.AddSeconds(15);
        _loginPromptBuffer.Clear();

        OnControlResized();

        _readCts = new CancellationTokenSource();
        _ = ReadLoopAsync(_session, _readCts.Token);
    }

    public void Detach()
    {
        _readCts?.Cancel();
        _readCts = null;
        _session = null;
    }

    private async Task ReadLoopAsync(ConPtySessionService session, CancellationToken ct)
    {
        var buf = new byte[8192];
        try
        {
            while (!ct.IsCancellationRequested && session.IsRunning && session.OutputStream != null)
            {
                int n = await session.OutputStream.ReadAsync(buf, 0, buf.Length, ct);
                if (n <= 0) break;

                var chunk = new byte[n];
                Array.Copy(buf, chunk, n);

                if (_pendingCredentialSecret != null)
                    CheckForLoginPrompt(chunk);

                await Dispatcher.InvokeAsync(() =>
                {
                    _consumer.Push(chunk);
                    InvalidateVisual();
                });
            }
        }
        catch (OperationCanceledException) { }
        catch { /* session ended */ }

        if (!ct.IsCancellationRequested)
            await Dispatcher.InvokeAsync(() => Disconnected?.Invoke(this, EventArgs.Empty));
    }

    private void CheckForLoginPrompt(byte[] chunk)
    {
        if (DateTime.UtcNow > _loginPromptDeadline)
        {
            _pendingCredentialSecret = null;
            return;
        }

        _loginPromptBuffer.Append(Encoding.UTF8.GetString(chunk));
        if (_loginPromptBuffer.Length > 4096)
            _loginPromptBuffer.Remove(0, _loginPromptBuffer.Length - 4096);

        var text = _loginPromptBuffer.ToString().ToLowerInvariant();
        if (text.Contains("password:") || text.Contains("password for") || text.Contains("passphrase"))
        {
            var secret = _pendingCredentialSecret;
            _pendingCredentialSecret = null;
            if (secret != null)
                WriteToSession(Encoding.UTF8.GetBytes(secret + "\r"));
        }
    }

    private void WriteToSession(byte[] data)
    {
        var input = _session?.InputStream;
        if (input == null) return;
        _ = Task.Run(async () =>
        {
            try
            {
                await input.WriteAsync(data, 0, data.Length);
                await input.FlushAsync();
            }
            catch { /* session likely closed */ }
        });
    }

    private void OnControlResized()
    {
        int cols, rows;
        if (_cellWidth <= 0 || _cellHeight <= 0 || ActualWidth <= 0 || ActualHeight <= 0)
        {
            cols = 80;
            rows = 24;
        }
        else
        {
            cols = Math.Max(1, (int)(ActualWidth / _cellWidth));
            rows = Math.Max(1, (int)(ActualHeight / _cellHeight));
        }

        _controller.ResizeView(cols, rows);
        _session?.Resize(cols, rows);
        InvalidateVisual();
    }

    // ── Rendering ────────────────────────────────────────────────────────────

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Black, null, new Rect(0, 0, ActualWidth, ActualHeight));

        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var pageRows = _controller.GetPageSpans(_controller.ViewPort.TopRow, _controller.VisibleRows, _controller.VisibleColumns);

        double y = 0;
        foreach (var row in pageRows)
        {
            double x = 0;
            foreach (var span in row.Spans)
            {
                if (string.IsNullOrEmpty(span.Text))
                    continue;

                var width = span.Text.Length * _cellWidth;
                var bg = ParseColor(span.BackgroundColor);
                if (bg.HasValue)
                    dc.DrawRectangle(new SolidColorBrush(bg.Value), null, new Rect(x, y, width, _cellHeight));

                var fg = ParseColor(span.ForgroundColor) ?? Colors.White;
                var formatted = new FormattedText(
                    span.Text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    span.Bold ? _boldTypeface : _typeface, FontSize, new SolidColorBrush(fg), dpi);
                if (span.Underline)
                    formatted.SetTextDecorations(TextDecorations.Underline);

                dc.DrawText(formatted, new Point(x, y));
                x += width;
            }
            y += _cellHeight;
        }

        if (_controller.CursorState.ShowCursor)
        {
            var cursor = _controller.ViewPort.CursorPosition;
            var caretRect = new Rect(cursor.Column * _cellWidth, cursor.Row * _cellHeight, _cellWidth, _cellHeight);
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(120, 255, 255, 255)), null, caretRect);
        }
    }

    private static Color? ParseColor(string? webColor)
    {
        if (string.IsNullOrWhiteSpace(webColor))
            return null;
        try { return (Color)ColorConverter.ConvertFromString(webColor); }
        catch { return null; }
    }

    // ── Keyboard input ───────────────────────────────────────────────────────

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (_session?.InputStream == null) return;

        var ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);

        if (ctrl && e.Key >= Key.A && e.Key <= Key.Z)
        {
            var letter = (char)('A' + (e.Key - Key.A));
            var bytes = TerminalKeyEncoder.EncodeControlChar(letter);
            if (bytes != null)
            {
                WriteToSession(bytes);
                e.Handled = true;
                return;
            }
        }

        var terminalKey = MapKey(e.Key);
        if (terminalKey.HasValue)
        {
            var bytes = TerminalKeyEncoder.Encode(terminalKey.Value, _controller.CursorState.ApplicationCursorKeysMode);
            if (bytes != null)
            {
                WriteToSession(bytes);
                e.Handled = true;
            }
        }
    }

    protected override void OnTextInput(TextCompositionEventArgs e)
    {
        base.OnTextInput(e);
        if (!string.IsNullOrEmpty(e.Text) && _session?.InputStream != null)
        {
            WriteToSession(Encoding.UTF8.GetBytes(e.Text));
            e.Handled = true;
        }
    }

    private static TerminalKey? MapKey(Key key) => key switch
    {
        Key.Up => TerminalKey.Up,
        Key.Down => TerminalKey.Down,
        Key.Left => TerminalKey.Left,
        Key.Right => TerminalKey.Right,
        Key.Home => TerminalKey.Home,
        Key.End => TerminalKey.End,
        Key.PageUp => TerminalKey.PageUp,
        Key.PageDown => TerminalKey.PageDown,
        Key.Tab => TerminalKey.Tab,
        Key.Enter => TerminalKey.Enter,
        Key.Back => TerminalKey.Backspace,
        Key.Delete => TerminalKey.Delete,
        Key.Escape => TerminalKey.Escape,
        Key.F1 => TerminalKey.F1,
        Key.F2 => TerminalKey.F2,
        Key.F3 => TerminalKey.F3,
        Key.F4 => TerminalKey.F4,
        Key.F5 => TerminalKey.F5,
        Key.F6 => TerminalKey.F6,
        Key.F7 => TerminalKey.F7,
        Key.F8 => TerminalKey.F8,
        Key.F9 => TerminalKey.F9,
        Key.F10 => TerminalKey.F10,
        Key.F11 => TerminalKey.F11,
        Key.F12 => TerminalKey.F12,
        _ => null
    };
}
