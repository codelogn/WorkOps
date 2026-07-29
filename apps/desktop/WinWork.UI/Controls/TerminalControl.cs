using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using VtNetCore.VirtualTerminal;
using VtNetCore.VirtualTerminal.Layout;
using VtNetCore.VirtualTerminal.Model;
using VtNetCore.XTermParser;
using WinWork.Core.Services;
using WinWork.Core.Utils;
using WinWork.Models;
using WinWork.UI.Utils;

namespace WinWork.UI.Controls;

/// <summary>Why a terminal session ended, when there is something worth telling the user.</summary>
public sealed class TerminalDisconnectedEventArgs : EventArgs
{
    public TerminalDisconnectedEventArgs(string? reason)
    {
        Reason = reason;
    }

    /// <summary>Null when the shell simply exited cleanly.</summary>
    public string? Reason { get; }
}

/// <summary>
/// A real interactive terminal surface: feeds raw ConPTY output through a VT100/xterm parser
/// (VtNetCore) and renders the resulting screen buffer directly, while forwarding raw keystrokes
/// back to the session. Used for both standalone Server connections and Terminal Workspace tabs.
///
/// Scroll position is owned here, in <see cref="_viewTop"/>, and never written back to the VT
/// controller: its own TopRow is where the *shell* draws, so moving it corrupts the buffer.
/// </summary>
public class TerminalControl : FrameworkElement
{
    private const int ScrollbackLines = 10_000;
    private const int WheelLinesPerNotch = 3;
    private static readonly TimeSpan CursorBlinkInterval = TimeSpan.FromMilliseconds(530);

    private static readonly Brush MatchBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xC8, 0x00)));
    private static readonly Brush CurrentMatchBrush = Freeze(new SolidColorBrush(Color.FromArgb(0xB3, 0xFF, 0x8C, 0x00)));

    private readonly VirtualTerminalController _controller = new();
    private readonly DataConsumer _consumer;

    // ── Appearance (instance state so it can differ per profile) ───────────
    private ResolvedTerminalAppearance _appearance = TerminalAppearanceResolver.Resolve(null, null);
    private Typeface _typeface;
    private Typeface _boldTypeface;
    private Brush _backgroundBrush = Brushes.Black;
    private Brush _foregroundBrush = Brushes.White;
    private Brush _cursorBrush = Brushes.White;
    private readonly DispatcherTimer _cursorBlinkTimer;
    private bool _cursorBlinkOn = true;

    private readonly DispatcherTimer _resizeDebounceTimer;
    private int _pendingResizeCols, _pendingResizeRows;

    private double _cellWidth;
    private double _cellHeight;

    private ConPtySessionService? _session;
    private CancellationTokenSource? _readCts;
    private string? _pendingCredentialSecret;
    private DateTime _loginPromptDeadline;
    private readonly StringBuilder _loginPromptBuffer = new();

    // ── Scroll state (owned by the UI, never pushed into the controller) ────
    private int _viewTop;
    private bool _stickToBottom = true;
    private TerminalLine? _anchorLine;

    // ── Search corpus cache ────────────────────────────────────────────────
    private string[]? _corpus;
    private (int Change, int Bottom, int Columns, int FirstRow) _corpusKey = (-1, -1, -1, -1);

    // ── Selection ──────────────────────────────────────────────────────────
    private TerminalCell? _selectionStart;
    private TerminalCell? _selectionEnd;
    private bool _isDragging;
    private bool _selectionMadeByDrag;

    // ── Ctrl+hover / Ctrl+click links ────────────────────────────────────────
    private (int Row, int Start, int Length)? _hoveredLink;

    // ── Find highlights ────────────────────────────────────────────────────
    private IReadOnlyList<TerminalMatchSegment> _highlights = Array.Empty<TerminalMatchSegment>();
    private TerminalMatchSegment? _currentHighlight;

    public event EventHandler<TerminalDisconnectedEventArgs>? Disconnected;

    /// <summary>Raised when the scroll position or buffer extent changes, so a scrollbar can follow.</summary>
    public event EventHandler? ViewChanged;

    public TerminalControl()
    {
        _consumer = new DataConsumer(_controller);
        _controller.SendData += (_, e) => WriteToSession(e.Data);
        _controller.MaximumHistoryLines = ScrollbackLines;

        _typeface = new Typeface(new FontFamily(_appearance.FontFamily), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        _boldTypeface = new Typeface(new FontFamily(_appearance.FontFamily), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
        RebuildBrushes();

        Focusable = true;
        FocusVisualStyle = null;
        ClipToBounds = true;

        MeasureCell();

        _cursorBlinkTimer = new DispatcherTimer { Interval = CursorBlinkInterval };
        _cursorBlinkTimer.Tick += (_, _) => { _cursorBlinkOn = !_cursorBlinkOn; InvalidateVisual(); };

        // A splitter drag (or an outer-window resize drag) fires many SizeChanged events in a
        // burst; ResizePseudoConsole is native and not free, so only the trailing one after a
        // short quiet period actually reaches it. The VT buffer itself is resized immediately
        // below, unthrottled, so the visible reflow still tracks the drag with no lag.
        _resizeDebounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        _resizeDebounceTimer.Tick += (_, _) =>
        {
            _resizeDebounceTimer.Stop();
            _session?.Resize(_pendingResizeCols, _pendingResizeRows);
        };

        SizeChanged += (_, _) => OnControlResized();
        Loaded += (_, _) => Focus();
        Unloaded += (_, _) => Detach();
        MouseDown += (_, _) => Focus();
    }

    private static Brush Freeze(SolidColorBrush brush)
    {
        brush.Freeze();
        return brush;
    }

    private void MeasureCell()
    {
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var probe = new FormattedText("M", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _typeface, _appearance.FontSize, Brushes.White, dpi);
        _cellWidth = probe.WidthIncludingTrailingWhitespace;
        _cellHeight = probe.Height * _appearance.LineHeight;
    }

    // ── Appearance ───────────────────────────────────────────────────────────

    /// <summary>
    /// The resolved colour scheme, font, cursor style and opacity for this pane. Changing it
    /// re-measures the character cell (font changes affect cell size) and forces a resize, since
    /// the ConPTY column/row count is derived from cell size.
    /// </summary>
    public ResolvedTerminalAppearance Appearance
    {
        get => _appearance;
        set
        {
            if (_appearance == value) return;

            bool fontChanged = _appearance.FontFamily != value.FontFamily
                || Math.Abs(_appearance.FontSize - value.FontSize) > 0.01
                || Math.Abs(_appearance.LineHeight - value.LineHeight) > 0.01;

            _appearance = value;
            RebuildBrushes();

            if (fontChanged)
            {
                _typeface = new Typeface(new FontFamily(value.FontFamily), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
                _boldTypeface = new Typeface(new FontFamily(value.FontFamily), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
                MeasureCell();
                OnControlResized();
            }

            UpdateCursorBlinkTimer();
            InvalidateVisual();
        }
    }

    private void RebuildBrushes()
    {
        _backgroundBrush = Freeze(new SolidColorBrush(WithOpacity(ParseColorOrWhite(_appearance.Background), _appearance.Opacity)));
        _foregroundBrush = Freeze(new SolidColorBrush(ParseColorOrWhite(_appearance.Foreground)));
        _cursorBrush = Freeze(new SolidColorBrush(ParseColorOrWhite(_appearance.Cursor)));
    }

    private static Color WithOpacity(Color color, double opacity) =>
        Color.FromArgb((byte)Math.Round(Math.Clamp(opacity, 0, 1) * 255), color.R, color.G, color.B);

    private static Color ParseColorOrWhite(string hex) => ParseColor(hex) ?? Colors.White;

    private void UpdateCursorBlinkTimer()
    {
        _cursorBlinkOn = true;
        if (_appearance.CursorBlink && IsLoaded)
            _cursorBlinkTimer.Start();
        else
            _cursorBlinkTimer.Stop();
    }

    // ── Public view state ──────────────────────────────────────────────────

    /// <summary>Buffer row currently drawn at the top of the page.</summary>
    public int ViewTop
    {
        get => _viewTop;
        set
        {
            int clamped = TerminalScrollMath.ClampViewTop(value, LiveTop);
            if (clamped == _viewTop) return;

            _viewTop = clamped;
            _stickToBottom = TerminalScrollMath.IsAtBottom(_viewTop, LiveTop);
            CaptureAnchor();
            InvalidateVisual();
            ViewChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>The view top that shows live output — the bottom of the buffer.</summary>
    public int LiveTop => Math.Max(0, _controller.ViewPort.TopRow);

    /// <summary>Total lines held in the buffer, including scrollback.</summary>
    public int TotalLines => Math.Max(_controller.BottomRow, _controller.VisibleRows);

    public int VisibleRows => Math.Max(1, _controller.VisibleRows);

    public int TerminalWidth => Math.Max(1, _controller.VisibleColumns);

    /// <summary>True while an app such as vim owns the screen; that buffer has no scrollback.</summary>
    public bool IsAlternateScreen => TerminalBufferProbe.IsAlternate(_controller);

    /// <summary>Buffer row that <see cref="GetScrollbackLines"/>'s first entry represents.</summary>
    public int CorpusFirstRow => IsAlternateScreen ? LiveTop : 0;

    public bool HasSelection => TryGetSelection(out _, out _);

    // ── Session lifecycle ──────────────────────────────────────────────────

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

        ClearSelection();
        _stickToBottom = true;
        _anchorLine = null;

        OnControlResized();
        UpdateCursorBlinkTimer();

        _readCts = new CancellationTokenSource();
        _ = ReadLoopAsync(_session, _readCts.Token);
    }

    public void Detach()
    {
        _readCts?.Cancel();
        _readCts = null;
        _session = null;
        _cursorBlinkTimer.Stop();
        _resizeDebounceTimer.Stop();
    }

    private async Task ReadLoopAsync(ConPtySessionService session, CancellationToken ct)
    {
        var buf = new byte[8192];
        Exception? failure = null;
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
                    OnBufferChanged();
                });
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            // A broken pipe when the shell exits is routine, but swallowing everything here is
            // how a genuine failure used to turn into an unexplained black pane.
            failure = ex;
            FileLogger.Log($"Terminal read loop ended: {ex.GetType().Name}: {ex.Message}");
        }

        if (!ct.IsCancellationRequested)
        {
            var reason = BuildDisconnectReason(session, failure);
            await Dispatcher.InvokeAsync(() => Disconnected?.Invoke(this, new TerminalDisconnectedEventArgs(reason)));
        }
    }

    private static string? BuildDisconnectReason(ConPtySessionService session, Exception? failure)
    {
        // The process's own exit code is what explains a startup failure such as 0xC0000142.
        if (session.HasExited && TerminalExitCode.IsAbnormal(session.ExitCode))
            return TerminalExitCode.Describe(session.ExitCode);

        if (failure != null)
            return $"The terminal connection ended unexpectedly: {failure.Message}";

        return null;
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
        _pendingResizeCols = cols;
        _pendingResizeRows = rows;
        _resizeDebounceTimer.Stop();
        _resizeDebounceTimer.Start();

        // A resize moves the live bottom, so the saved view position may now be out of range.
        _viewTop = _stickToBottom ? LiveTop : TerminalScrollMath.ClampViewTop(_viewTop, LiveTop);
        InvalidateCorpus();
        InvalidateVisual();
        ViewChanged?.Invoke(this, EventArgs.Empty);
    }

    // ── Scrolling ──────────────────────────────────────────────────────────

    private void OnBufferChanged()
    {
        if (_stickToBottom)
        {
            _viewTop = LiveTop;
            _anchorLine = null;
        }
        else
        {
            ReanchorAfterTrim();
            _viewTop = TerminalScrollMath.ClampViewTop(_viewTop, LiveTop);
        }

        InvalidateVisual();
        ViewChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Keeps a scrolled-back view pinned to the same content as history is trimmed.
    ///
    /// Once the buffer is full, every new line shifts all absolute row indices down by one, so a
    /// raw row number silently drifts. The <see cref="TerminalLine"/> objects themselves are
    /// stable, so the held anchor identifies where the view really is.
    /// </summary>
    private void ReanchorAfterTrim()
    {
        if (_anchorLine == null) return;
        if (ReferenceEquals(SafeGetLine(_viewTop), _anchorLine)) return;

        int floor = Math.Max(0, _viewTop - 2048);
        for (int row = _viewTop - 1; row >= floor; row--)
        {
            if (ReferenceEquals(SafeGetLine(row), _anchorLine))
            {
                _viewTop = row;
                return;
            }
        }

        // The anchored line has aged out of history entirely; resume following live output.
        _stickToBottom = true;
        _anchorLine = null;
        _viewTop = LiveTop;
    }

    private TerminalLine? SafeGetLine(int row)
    {
        if (row < 0) return null;
        try { return _controller.ViewPort.GetLine(row); }
        catch { return null; }
    }

    private void CaptureAnchor() => _anchorLine = _stickToBottom ? null : SafeGetLine(_viewTop);

    /// <summary>Returns to live output — what any keystroke sent to the shell does.</summary>
    public void SnapToBottom()
    {
        if (_stickToBottom && _viewTop == LiveTop) return;

        _stickToBottom = true;
        _anchorLine = null;
        _viewTop = LiveTop;
        InvalidateVisual();
        ViewChanged?.Invoke(this, EventArgs.Empty);
    }

    public void ScrollToTop() => ViewTop = 0;

    public void ScrollPages(int pages) =>
        ViewTop = TerminalScrollMath.ApplyPage(_viewTop, pages, VisibleRows, LiveTop);

    /// <summary>Scrolls the least amount that brings a buffer row into view.</summary>
    public void ScrollRowIntoView(int row) =>
        ViewTop = TerminalScrollMath.ScrollIntoView(_viewTop, row, VisibleRows, LiveTop);

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);

        // While an app is tracking the mouse, the wheel belongs to it — unless Shift overrides,
        // matching how xterm lets you scroll out of a full-screen app.
        if (ShouldForwardMouseToApplication())
        {
            ForwardWheelToApplication(e.Delta);
            e.Handled = true;
            return;
        }

        // The alternate screen has no scrollback; send arrows so less/man page as expected.
        if (IsAlternateScreen)
        {
            ForwardWheelAsArrowKeys(e.Delta);
            e.Handled = true;
            return;
        }

        ViewTop = TerminalScrollMath.ApplyWheel(_viewTop, e.Delta, WheelLinesPerNotch, LiveTop);
        e.Handled = true;
    }

    private void ForwardWheelToApplication(int delta)
    {
        // Buttons 64/65 are xterm's wheel-up / wheel-down.
        var cursor = _controller.ViewPort.CursorPosition;
        int button = delta > 0 ? 64 : 65;
        for (int i = 0; i < WheelLinesPerNotch; i++)
        {
            try { _controller.MousePress(cursor.Column, cursor.Row, button, false, false); }
            catch { return; }
        }
    }

    private void ForwardWheelAsArrowKeys(int delta)
    {
        var key = delta > 0 ? TerminalKey.Up : TerminalKey.Down;
        for (int i = 0; i < WheelLinesPerNotch; i++)
        {
            var bytes = TerminalKeyEncoder.Encode(key, _controller.CursorState.ApplicationCursorKeysMode);
            if (bytes != null) WriteToSession(bytes);
        }
    }

    // ── Search corpus ──────────────────────────────────────────────────────

    private void InvalidateCorpus() => _corpusKey = (-1, -1, -1, -1);

    /// <summary>
    /// The scrollback as plain lines, for searching. Cached, because rebuilding it on every
    /// keystroke would be wasteful — and because the controller's own GetText is quadratic and
    /// takes over a minute at this buffer size.
    /// </summary>
    public IReadOnlyList<string> GetScrollbackLines()
    {
        int firstRow = CorpusFirstRow;
        var key = (_controller.ChangeCount, _controller.BottomRow, _controller.VisibleColumns, firstRow);
        if (_corpus != null && key == _corpusKey)
            return _corpus;

        int count = IsAlternateScreen ? VisibleRows : Math.Max(_controller.BottomRow, VisibleRows);

        TerminalLine[] lines;
        try { lines = _controller.ViewPort.GetLines(firstRow, count); }
        catch { return Array.Empty<string>(); }

        var result = new string[lines.Length];
        for (int i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            if (line == null || line.Count == 0)
            {
                result[i] = string.Empty;   // GetLines pads past the buffer end with nulls
                continue;
            }

            var chars = new char[line.Count];
            for (int c = 0; c < line.Count; c++)
                chars[c] = line[c].Char;
            result[i] = new string(chars);
        }

        _corpusKey = key;
        return _corpus = result;
    }

    /// <summary>Applies find highlighting. Pass an empty list to clear it.</summary>
    public void SetHighlights(IReadOnlyList<TerminalMatchSegment>? segments, TerminalMatchSegment? current)
    {
        _highlights = segments ?? Array.Empty<TerminalMatchSegment>();
        _currentHighlight = current;
        InvalidateVisual();
    }

    // ── Selection ──────────────────────────────────────────────────────────

    private bool ShouldForwardMouseToApplication() =>
        _controller.MouseTrackingEnabled && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);

    private TerminalCell HitTest(Point point)
    {
        int viewRow = _cellHeight > 0 ? (int)Math.Floor(point.Y / _cellHeight) : 0;
        int column = _cellWidth > 0 ? (int)Math.Floor(point.X / _cellWidth) : 0;

        viewRow = Math.Clamp(viewRow, 0, VisibleRows - 1);
        column = Math.Clamp(column, 0, Math.Max(0, _controller.VisibleColumns - 1));

        return new TerminalCell(_viewTop + viewRow, column);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();

        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            var cell = HitTest(e.GetPosition(this));
            var link = LinkAt(cell);
            if (link != null)
            {
                OpenLink(link.Value);
                e.Handled = true;
                return;
            }
        }

        if (ShouldForwardMouseToApplication())
        {
            var app = HitTest(e.GetPosition(this));
            try { _controller.MousePress(app.Column, app.Row - _viewTop, 0, false, false); } catch { }
            e.Handled = true;
            return;
        }

        var hit = HitTest(e.GetPosition(this));

        if (e.ClickCount >= 3)
        {
            SelectLine(hit.Row);
        }
        else if (e.ClickCount == 2)
        {
            SelectWord(hit);
        }
        else
        {
            _selectionStart = hit;
            _selectionEnd = hit;
            _isDragging = true;
            _selectionMadeByDrag = false;
            CaptureMouse();
        }

        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);

        if (_isDragging)
        {
            var newEnd = HitTest(e.GetPosition(this));
            if (_selectionEnd is TerminalCell prev && (prev.Row != newEnd.Row || prev.Column != newEnd.Column))
                _selectionMadeByDrag = true;
            _selectionEnd = newEnd;
            InvalidateVisual();
            return;
        }

        UpdateHoveredLink(e);
    }

    private void UpdateHoveredLink(MouseEventArgs e)
    {
        (int Row, int Start, int Length)? next = null;

        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            var cell = HitTest(e.GetPosition(this));
            var link = LinkAt(cell);
            if (link != null)
                next = (cell.Row, link.Value.Start, link.Value.Length);
        }

        if (next == _hoveredLink) return;

        _hoveredLink = next;
        Cursor = next.HasValue ? Cursors.Hand : Cursors.IBeam;
        InvalidateVisual();
    }

    private TerminalLinkMatch? LinkAt(TerminalCell cell)
    {
        var rows = GetScrollbackLines();
        int index = cell.Row - CorpusFirstRow;
        if (index < 0 || index >= rows.Count) return null;
        return TerminalLinkDetector.FindAt(rows[index], cell.Column);
    }

    private static void OpenLink(TerminalLinkMatch link)
    {
        try
        {
            if (link.Kind == TerminalLinkKind.Web)
            {
                if (!Uri.TryCreate(link.Url, UriKind.Absolute, out var uri)) return;
                if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return;
                Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
            }
            else
            {
                if (!System.IO.File.Exists(link.Url) && !System.IO.Directory.Exists(link.Url)) return;
                Process.Start(new ProcessStartInfo(link.Url) { UseShellExecute = true });
            }
        }
        catch (Exception ex)
        {
            FileLogger.Log($"Failed to open terminal link '{link.Url}': {ex.Message}");
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!_isDragging) return;

        _isDragging = false;
        ReleaseMouseCapture();
        _selectionEnd = HitTest(e.GetPosition(this));
        InvalidateVisual();

        // Mac-style copy-on-select: a genuine drag that produced a real selection copies
        // immediately, with no extra chord. A plain click (no movement) does not.
        if (_selectionMadeByDrag && HasSelection)
            CopySelection();
    }

    private void SelectWord(TerminalCell cell)
    {
        var rows = GetScrollbackLines();
        int index = cell.Row - CorpusFirstRow;
        if (index < 0 || index >= rows.Count) return;

        var (start, end) = TerminalSelection.WordAt(rows[index], cell.Column);
        if (end <= start) return;

        _selectionStart = new TerminalCell(cell.Row, start);
        _selectionEnd = new TerminalCell(cell.Row, end - 1);   // selection end is inclusive
        CopySelection();
    }

    private void SelectLine(int row)
    {
        var rows = GetScrollbackLines();
        int index = row - CorpusFirstRow;
        int length = index >= 0 && index < rows.Count ? rows[index].TrimEnd().Length : 0;

        _selectionStart = new TerminalCell(row, 0);
        _selectionEnd = new TerminalCell(row, Math.Max(0, length - 1));
        CopySelection();
    }

    public void SelectAll()
    {
        var rows = GetScrollbackLines();
        if (rows.Count == 0) return;

        int first = CorpusFirstRow;
        _selectionStart = new TerminalCell(first, 0);
        _selectionEnd = new TerminalCell(first + rows.Count - 1, Math.Max(0, TerminalWidth - 1));
        InvalidateVisual();
    }

    public void ClearSelection()
    {
        _selectionStart = null;
        _selectionEnd = null;
        _isDragging = false;
        _selectionMadeByDrag = false;
        InvalidateVisual();
    }

    private bool TryGetSelection(out TerminalCell start, out TerminalCell end)
    {
        start = default;
        end = default;
        if (_selectionStart is not TerminalCell a || _selectionEnd is not TerminalCell b)
            return false;

        (start, end) = TerminalSelection.Normalize(a, b);
        return !(start.Row == end.Row && start.Column == end.Column);
    }

    public string GetSelectedText()
    {
        if (!TryGetSelection(out var start, out var end))
            return string.Empty;

        return TerminalSelection.ExtractText(GetScrollbackLines(), start, end, CorpusFirstRow);
    }

    public void CopySelection()
    {
        var text = GetSelectedText();
        if (string.IsNullOrEmpty(text)) return;

        try { Clipboard.SetText(text); }
        catch (Exception ex) { FileLogger.Log($"Terminal copy failed: {ex.Message}"); }
    }

    public void PasteFromClipboard()
    {
        string text;
        try { text = Clipboard.GetText(); }
        catch (Exception ex)
        {
            FileLogger.Log($"Terminal paste failed: {ex.Message}");
            return;
        }

        if (string.IsNullOrEmpty(text)) return;
        if (_session?.InputStream == null) return;

        SnapToBottom();

        // Terminals expect a bare CR for line breaks.
        var payload = Encoding.UTF8.GetBytes(text.Replace("\r\n", "\r").Replace('\n', '\r'));

        // VtNetCore's own Paste() emits a malformed bracket sequence (wrong terminator plus a
        // stray comma), so the ESC [ 200~ … ESC [ 201~ framing is built here instead.
        if (_controller.BracketedPasteMode)
        {
            var open = Encoding.ASCII.GetBytes("[200~");
            var close = Encoding.ASCII.GetBytes("[201~");
            var framed = new byte[open.Length + payload.Length + close.Length];
            Buffer.BlockCopy(open, 0, framed, 0, open.Length);
            Buffer.BlockCopy(payload, 0, framed, open.Length, payload.Length);
            Buffer.BlockCopy(close, 0, framed, open.Length + payload.Length, close.Length);
            payload = framed;
        }

        WriteToSession(payload);
    }

    private TextRange? BuildSelectionRange()
    {
        if (!TryGetSelection(out var start, out var end))
            return null;

        return new TextRange
        {
            Start = new TextPosition(start.Column, start.Row),
            End = new TextPosition(end.Column, end.Row),
        };
    }

    // ── Rendering ────────────────────────────────────────────────────────────

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(_backgroundBrush, null, new Rect(0, 0, ActualWidth, ActualHeight));

        if (_cellWidth <= 0 || _cellHeight <= 0)
            return;

        int top = Math.Max(0, _viewTop);
        int rowCount = VisibleRows;

        List<LayoutRow> pageRows;
        try
        {
            pageRows = _controller.GetPageSpans(top, rowCount, _controller.VisibleColumns, BuildSelectionRange());
        }
        catch (ArgumentOutOfRangeException)
        {
            return;   // the buffer shrank underneath us; the next render will be correct
        }

        // Backgrounds first, then highlights, then text — every span carries an explicit
        // background, so a highlight drawn before them would simply be painted over.
        DrawSpanBackgrounds(dc, pageRows);
        DrawHighlights(dc, top, rowCount);
        DrawText(dc, pageRows);
        DrawLinkUnderline(dc, top, rowCount);
        DrawCaret(dc, top, rowCount);
    }

    private void DrawSpanBackgrounds(DrawingContext dc, List<LayoutRow> pageRows)
    {
        double y = 0;
        foreach (var row in pageRows)
        {
            double x = 0;
            foreach (var span in row.Spans)
            {
                if (string.IsNullOrEmpty(span.Text)) continue;

                double width = span.Text.Length * _cellWidth;
                var remapped = TerminalPaletteMapper.RemapBackground(span.BackgroundColor, _appearance.Palette);
                var bg = ParseColor(remapped);
                if (bg.HasValue)
                    dc.DrawRectangle(new SolidColorBrush(bg.Value), null, new Rect(x, y, width, _cellHeight));

                x += width;
            }
            y += _cellHeight;
        }
    }

    private void DrawHighlights(DrawingContext dc, int top, int rowCount)
    {
        if (_highlights.Count == 0) return;

        foreach (var segment in _highlights)
        {
            int viewRow = segment.Row - top;
            if (viewRow < 0 || viewRow >= rowCount) continue;

            bool isCurrent = _currentHighlight is TerminalMatchSegment c
                && c.Row == segment.Row && c.Column == segment.Column && c.Length == segment.Length;

            dc.DrawRectangle(
                isCurrent ? CurrentMatchBrush : MatchBrush,
                null,
                new Rect(segment.Column * _cellWidth, viewRow * _cellHeight, segment.Length * _cellWidth, _cellHeight));
        }
    }

    private void DrawText(DrawingContext dc, List<LayoutRow> pageRows)
    {
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        double y = 0;
        foreach (var row in pageRows)
        {
            double x = 0;
            foreach (var span in row.Spans)
            {
                if (string.IsNullOrEmpty(span.Text)) continue;

                double width = span.Text.Length * _cellWidth;
                var remapped = TerminalPaletteMapper.RemapForeground(span.ForgroundColor, _appearance.Palette);
                var fg = ParseColor(remapped);
                var brush = fg.HasValue ? new SolidColorBrush(fg.Value) : _foregroundBrush;
                var formatted = new FormattedText(
                    span.Text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    span.Bold ? _boldTypeface : _typeface, _appearance.FontSize, brush, dpi);
                if (span.Underline)
                    formatted.SetTextDecorations(TextDecorations.Underline);

                dc.DrawText(formatted, new Point(x, y));
                x += width;
            }
            y += _cellHeight;
        }
    }

    private void DrawLinkUnderline(DrawingContext dc, int top, int rowCount)
    {
        if (_hoveredLink is not (int row, int start, int length)) return;

        int viewRow = row - top;
        if (viewRow < 0 || viewRow >= rowCount) return;

        double y = viewRow * _cellHeight + _cellHeight - 1;
        var pen = new Pen(_foregroundBrush, 1);
        dc.DrawLine(pen, new Point(start * _cellWidth, y), new Point((start + length) * _cellWidth, y));
    }

    private void DrawCaret(DrawingContext dc, int top, int rowCount)
    {
        if (!_controller.CursorState.ShowCursor) return;
        if (_appearance.CursorBlink && !_cursorBlinkOn) return;

        // CursorPosition is screen-relative, so convert through the buffer to find where it
        // belongs on a page that may be scrolled away from the live bottom.
        var cursor = _controller.ViewPort.CursorPosition;
        int caretViewRow = _controller.ViewPort.TopRow + cursor.Row - top;
        if (caretViewRow < 0 || caretViewRow >= rowCount) return;

        double x = cursor.Column * _cellWidth;
        double y = caretViewRow * _cellHeight;

        switch (_appearance.CursorStyle)
        {
            case TerminalCursorStyle.Underline:
                dc.DrawRectangle(_cursorBrush, null, new Rect(x, y + _cellHeight - 2, _cellWidth, 2));
                break;
            case TerminalCursorStyle.Bar:
                dc.DrawRectangle(_cursorBrush, null, new Rect(x, y, 2, _cellHeight));
                break;
            default:
                var translucent = new SolidColorBrush(Color.FromArgb(120, _cursorBrushColor.R, _cursorBrushColor.G, _cursorBrushColor.B));
                dc.DrawRectangle(translucent, null, new Rect(x, y, _cellWidth, _cellHeight));
                break;
        }
    }

    private Color _cursorBrushColor => (_cursorBrush as SolidColorBrush)?.Color ?? Colors.White;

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

        var ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        var shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);

        // View and clipboard chords are claimed on Ctrl+Shift so no control character that the
        // shell relies on (^C, ^W, ^F, …) is taken away from it.
        if (ctrl && shift)
        {
            switch (e.Key)
            {
                case Key.C: CopySelection(); e.Handled = true; return;
                case Key.V: PasteFromClipboard(); e.Handled = true; return;
                case Key.A: SelectAll(); e.Handled = true; return;
                case Key.Home: ScrollToTop(); e.Handled = true; return;
                case Key.End: SnapToBottom(); e.Handled = true; return;
            }
        }

        if (shift && !ctrl)
        {
            switch (e.Key)
            {
                case Key.Insert: PasteFromClipboard(); e.Handled = true; return;
                case Key.PageUp: ScrollPages(-1); e.Handled = true; return;
                case Key.PageDown: ScrollPages(1); e.Handled = true; return;
            }
        }

        if (_session?.InputStream == null) return;

        // Anything the shell is about to receive means the user is working live again.
        SnapToBottom();

        if (ctrl && !shift && e.Key >= Key.A && e.Key <= Key.Z)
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
            SnapToBottom();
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
