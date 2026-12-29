using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WinWork.Core.FileSharing;
using WinWork.UI.Utils;
using Path = System.IO.Path;

namespace WinWork.UI.Views;

/// <summary>
/// Computer chat: the paired computers on the left, the open conversation on the right. The same parts and words as the
/// Mac window; <see cref="ChatModel"/> decides and this only draws it. Not to be confused with the AI chat, <see cref="ChatWindow"/>.
/// </summary>
public sealed class ComputerChatWindow : Window
{
    // See-through like in the other windows, so the background colour chosen in Settings shows through everything.
    private static readonly Brush Soft = Frozen("#CCFFFFFF"), Good = Frozen("#64DC78"), Bad = Frozen("#FF8278"), Off = Frozen("#66FFFFFF"), Edge = Frozen("#33FFFFFF"), Side = Frozen("#1A000000"),
        Accent = Frozen("#0A84FF"), Mine = Frozen("#80007ACC"), Theirs = Frozen("#33FFFFFF"), Chosen = Frozen("#4D007ACC"), Hover = Frozen("#33FFFFFF");
    private static Brush Frozen(string hex) => ThemedFrame.Brush(hex);

    private static ComputerChatWindow? _open;
    private readonly FileShareService _files;
    private readonly ChatModel _model;
    // Changes come many times a second while a file moves; drawing a few times a second is enough.
    private readonly DispatcherTimer _redraw = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private volatile bool _changed = true;
    private bool _drawing;
    private ChatView? _view;
    private string? _shown;

    private readonly CheckBox _on = new() { Content = ChatText.TurnOn, Foreground = Brushes.White, FontSize = 14 };
    private readonly StackPanel _contacts = new(), _lines = new() { Margin = new Thickness(0, 0, 14, 0) }, _turnOn = new() { Margin = new Thickness(0, 10, 0, 0) };
    private readonly TextBlock _name = Words("", 20, bold: true), _state = Words("", 13, Soft), _empty = Words("", 14, Soft), _message = Words("", 13, Soft);
    private readonly Button _rename, _block, _delete, _earlier;
    private readonly ScrollViewer _scroll;
    private readonly WrapPanel _staged = new();
    private readonly TextBox _input = new()
    {
        AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 44, MaxHeight = 160, FontSize = 14, Padding = new Thickness(8), VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        Foreground = Brushes.White, CaretBrush = Brushes.White, BorderBrush = Frozen("#665B9BD5"), VerticalContentAlignment = VerticalAlignment.Center
    };
    private readonly TextBlock _hint = Words(ChatText.Hint, 14, Soft);
    private readonly StackPanel _composer = new() { Margin = new Thickness(0, 12, 0, 0) };
    private readonly Dictionary<string, ContactRow> _rows = [];
    private readonly Dictionary<string, Bubble> _bubbles = [];

    /// <summary>True while the window is in front: what arrives is in sight, so it needs no notification.</summary>
    public static bool IsInFront => _open?.IsActive == true;

    /// <summary>Opens the window, or brings it to the front.</summary>
    public static void Open()
    {
        if (FileShareWindow.Service is not { } files) return;
        if (_open == null) { _open = new(files); _open.Closed += (_, _) => _open = null; _open.Show(); }
        if (_open.WindowState == WindowState.Minimized) _open.WindowState = WindowState.Normal;
        _open.Activate();
    }

    private ComputerChatWindow(FileShareService files)
    {
        _files = files; _model = new(files);
        Title = "WorkOps - " + ChatText.Title; Width = 920; Height = 700; MinWidth = 640; MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterScreen; FontSize = 14;
        _input.SetResourceReference(BackgroundProperty, "FormFieldBackgroundBrush");
        AutomationProperties.SetLiveSetting(_message, AutomationLiveSetting.Polite); AutomationProperties.SetName(_input, "Message");

        _rename = Act(ChatText.Rename, () =>
        {
            if (_view?.Selected is { IsEveryone: false } c && ThemedInputDialog.Prompt(this, "Rename", ChatText.RenameHint, c.Name) is { } name) _model.Rename(c.Id, name);
            return Task.CompletedTask;
        }, ChatIcons.Rename);
        _block = Act(ChatText.Block, () => { if (_view?.Selected is { } c) _model.SetBlocked(c.Id, !c.Blocked); return Task.CompletedTask; }, ChatIcons.Block);
        _delete = Act(ChatText.Delete, () =>
        {
            if (ThemedConfirmDialog.Confirm(this, ChatText.DeleteTitle, ChatText.DeleteHint, "Delete", "Cancel")) { _model.DeleteConversation(); _shown = null; }
            return Task.CompletedTask;
        }, ChatIcons.Delete);
        _delete.Foreground = Bad; _delete.ToolTip = ChatText.Delete + " on this PC";
        _earlier = Act("Show earlier messages", () => { _model.ShowEarlier(); return Task.CompletedTask; }); _earlier.HorizontalAlignment = HorizontalAlignment.Center;

        // Left: the computers.
        var left = new Border { Width = 240, Padding = new Thickness(12, 16, 12, 16), Background = Side, BorderBrush = Edge, BorderThickness = new Thickness(0, 0, 1, 0), CornerRadius = new CornerRadius(0, 0, 0, 7), Child = new ScrollViewer { Content = _contacts, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } };
        // Right: who, the messages, and what is being written.
        var buttons = Row(_rename, _block, _delete); buttons.VerticalAlignment = VerticalAlignment.Top;
        var who = new StackPanel { Margin = new Thickness(0, 0, 12, 0) }; who.Children.Add(_name); who.Children.Add(_state);
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        DockPanel.SetDock(buttons, Dock.Right); head.Children.Add(buttons); head.Children.Add(who);
        var talk = new StackPanel(); talk.Children.Add(_earlier); talk.Children.Add(_empty); talk.Children.Add(_lines);
        _scroll = new() { Content = talk, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var attach = Row(Act(ChatText.SendFiles, () => { _model.Stage(PickFiles()); return Task.CompletedTask; }, ChatIcons.Paperclip), Act(ChatText.SendFolder, () => { _model.Stage(PickFolder()); return Task.CompletedTask; }, ChatIcons.FolderPlus));
        attach.VerticalAlignment = VerticalAlignment.Bottom;
        var send = Act(ChatText.SendButton, SendAsync, ChatIcons.Send, primary: true); send.Width = 52; send.Margin = new Thickness(8, 0, 0, 3); send.VerticalAlignment = VerticalAlignment.Bottom;
        _hint.IsHitTestVisible = false; _hint.Margin = new Thickness(14, 0, 0, 0); _hint.VerticalAlignment = VerticalAlignment.Center;
        var box = new Grid(); box.Children.Add(_input); box.Children.Add(_hint);
        var typing = new DockPanel(); DockPanel.SetDock(attach, Dock.Left); DockPanel.SetDock(send, Dock.Right); typing.Children.Add(attach); typing.Children.Add(send); typing.Children.Add(box);
        _composer.Children.Add(_staged); _composer.Children.Add(typing);
        _turnOn.Children.Add(_on); _turnOn.Children.Add(Words(ChatText.TurnOnHint, 13, Soft));
        var bottom = new StackPanel(); bottom.Children.Add(_composer); bottom.Children.Add(_turnOn); bottom.Children.Add(_message);
        var right = new DockPanel { Margin = new Thickness(20, 16, 12, 12), AllowDrop = true, Background = Brushes.Transparent };
        DockPanel.SetDock(head, Dock.Top); DockPanel.SetDock(bottom, Dock.Bottom);
        right.Children.Add(head); right.Children.Add(bottom); right.Children.Add(_scroll);
        var all = new DockPanel(); DockPanel.SetDock(left, Dock.Left); all.Children.Add(left); all.Children.Add(right);
        ThemedFrame.Apply(this, "💬 " + ChatText.Title, all, "ComputerChat");

        // Enter sends, Shift+Enter is a new line.
        _input.PreviewKeyDown += async (_, e) =>
        {
            if (e.Key != Key.Enter || Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) return;
            e.Handled = true; await Run(SendAsync);
        };
        _input.TextChanged += (_, _) => { _hint.Visibility = _input.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; if (!_drawing) _model.Text = _input.Text; };
        // A text box offers Paste only for text, so files and pictures are asked for here.
        CommandManager.AddPreviewCanExecuteHandler(_input, (_, e) => { if (e.Command == ApplicationCommands.Paste && !Clipboard.ContainsText() && (Clipboard.ContainsFileDropList() || Clipboard.ContainsImage())) { e.CanExecute = true; e.Handled = true; } });
        CommandManager.AddPreviewExecutedHandler(_input, async (_, e) => { if (e.Command == ApplicationCommands.Paste && !Clipboard.ContainsText()) { e.Handled = true; await Run(() => { PasteFiles(); return Task.CompletedTask; }); } });
        // The box would take dropped files for text; the whole right side takes them instead.
        right.PreviewDragOver += (_, e) => { if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return; e.Effects = _view?.CanWrite == true ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };
        right.PreviewDrop += (_, e) =>
        {
            if (e.Data.GetData(DataFormats.FileDrop) is not string[] paths) return;
            e.Handled = true;
            if (_view?.CanWrite == true) { _model.Stage(paths); Draw(); Activate(); _input.Focus(); }
        };
        // Off the UI thread: closing the connection can take a moment. A failure puts the tick back.
        _on.Click += async (_, _) => { var on = _on.IsChecked == true; await Run(() => Task.Run(() => _files.SetEnabledAsync(on))); };
        _files.Changed += OnChanged;
        _redraw.Tick += (_, _) => { if (_changed || _view?.Selected?.Unread > 0 && IsActive) Draw(); };
        Activated += (_, _) => _changed = true;
        Say("");
        Loaded += (_, _) => { _redraw.Start(); _input.Focus(); };
        Closed += (_, _) => { _redraw.Stop(); _files.Changed -= OnChanged; };
        Draw();
    }
    private void OnChanged() => _changed = true;

    private async Task SendAsync()
    {
        try { await _model.SendAsync(); }
        finally { if (_input.Text != _model.Text) { _drawing = true; _input.Text = _model.Text; _drawing = false; } _scroll.ScrollToEnd(); }
    }

    private void PasteFiles()
    {
        if (Clipboard.ContainsFileDropList()) { _model.Stage(Clipboard.GetFileDropList().Cast<string>()); return; }
        if (Clipboard.GetImage() is not { } picture) return;
        var path = _model.NewPicture(); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(picture));
        using (var file = File.Create(path)) encoder.Save(file);
        _model.Stage([path]);
    }

    private string[] PickFiles()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Choose files", Multiselect = true, CheckFileExists = true };
        return dialog.ShowDialog(this) == true ? dialog.FileNames : [];
    }
    private string[] PickFolder()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Send a folder" };
        return dialog.ShowDialog(this) == true ? [dialog.FolderName] : [];
    }

    /// <summary>Shows where a file is, without opening it.</summary>
    private static void Reveal(string path)
    {
        if (!File.Exists(path) && !Directory.Exists(path)) throw new IOException(ChatText.NotThere);
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = false })?.Dispose();
    }
    /// <summary>Opens a file in its usual app. Only after a press on Open, and only kinds that can't run anything.</summary>
    private static void OpenFile(string path)
    {
        if (!File.Exists(path) || !ChatText.CanOpen(path)) throw new IOException(ChatText.NotThere);
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
    }

    private void Copy(string text)
    {
        // Windows apps expect their own line ends, a command prompt above all.
        try { Clipboard.SetText(text.ReplaceLineEndings("\r\n")); Say("Copied."); }
        catch (System.Runtime.InteropServices.ExternalException) { Say("Another app is using the clipboard. Try again.", Bad); }
    }

    private void Say(string text, Brush? color = null) { _message.Text = text; _message.Foreground = color ?? Soft; Show(_message, text.Length > 0); }
    private async Task Run(Func<Task> action)
    {
        try { Say(""); await action(); }
        catch (Exception ex) { Say(ex.Message, Bad); }
        Draw();
    }
    private static void Show(UIElement element, bool visible) => element.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;

    // ---- Drawing --------------------------------------------------------------------------------------

    /// <summary>Shows the present state. Rows stay the same controls, so a button can be pressed while a file moves.</summary>
    private void Draw()
    {
        if (_drawing) return;
        _drawing = true; _changed = false;
        try
        {
            var view = _view = _model.Read(IsActive);
            DrawContacts(view);
            _name.Text = view.Selected?.Name ?? ChatText.Title; _state.Text = view.Problem ?? view.Status;
            Show(_rename, view.Selected is { IsEveryone: false }); Show(_delete, view.Selected?.Last != null);
            Show(_block, view.Selected is { IsEveryone: false } c && (c.CanSend || c.Blocked));
            if (view.Selected is { } about) DrawHead(about);
            Show(_composer, view.CanWrite); Show(_turnOn, !view.Enabled && view.Problem == null); _on.IsChecked = view.Enabled;
            _empty.Text = view.Selected == null ? view.Enabled ? ChatText.NotPaired : "" : view.CanWrite ? ChatText.Empty : ""; Show(_empty, view.Lines.Count == 0);
            Show(_earlier, view.HasEarlier);
            var other = _shown != view.Selected?.Id;
            if (other) { _shown = view.Selected?.Id; _input.Text = _model.Text; _bubbles.Clear(); _lines.Children.Clear(); }
            var atEnd = other || _scroll.VerticalOffset >= _scroll.ScrollableHeight - 40;
            if (DrawLines(view.Lines) && atEnd) _scroll.Dispatcher.BeginInvoke(_scroll.ScrollToEnd, DispatcherPriority.Background);
            DrawStaged(view.Staged);
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException) { Say(ex.Message, Bad); }
        finally { _drawing = false; }
    }

    /// <summary>The symbols say who they are about. Unblock keeps its word, so it is plain why nothing can be written.</summary>
    private void DrawHead(ChatContact about)
    {
        var block = (about.Blocked ? ChatText.Unblock : ChatText.Block) + " " + about.Name;
        if (_block.ToolTip as string != block) { Dress(_block, about.Blocked ? ChatText.Unblock : null, ChatIcons.Block, 18); Name(_block, block); }
        if (_rename.ToolTip as string != ChatText.Rename + " " + about.Name) Name(_rename, ChatText.Rename + " " + about.Name);
    }

    private void DrawContacts(ChatView view)
    {
        foreach (var gone in _rows.Keys.Except(view.Contacts.Select(c => c.Id)).ToArray()) _rows.Remove(gone);
        foreach (var contact in view.Contacts)
        {
            if (!_rows.TryGetValue(contact.Id, out var row)) _rows[contact.Id] = row = new(() => { _model.Select(contact.Id); Draw(); _input.Focus(); });
            row.Set(contact, contact.Id == view.Selected?.Id);
        }
        var wanted = view.Contacts.Select(c => (UIElement)_rows[c.Id]).ToArray();
        if (_contacts.Children.Cast<UIElement>().SequenceEqual(wanted)) return;
        _contacts.Children.Clear(); foreach (var row in wanted) _contacts.Children.Add(row);
    }

    /// <summary>True when messages were added.</summary>
    private bool DrawLines(IReadOnlyList<ChatLine> lines)
    {
        foreach (var gone in _bubbles.Keys.Except(lines.Select(l => l.Id)).ToArray()) _bubbles.Remove(gone);
        foreach (var line in lines)
        {
            if (!_bubbles.TryGetValue(line.Id, out var bubble)) _bubbles[line.Id] = bubble = new(this, line);
            bubble.Set(line);
        }
        var wanted = lines.Select(l => (UIElement)_bubbles[l.Id]).ToArray(); var now = _lines.Children.Cast<UIElement>().ToArray();
        if (now.SequenceEqual(wanted)) return false;
        // Usually one more at the end; anything else is drawn anew.
        var keep = now.Length < wanted.Length && now.SequenceEqual(wanted[..now.Length]) ? now.Length : 0;
        if (keep == 0) _lines.Children.Clear();
        foreach (var bubble in wanted[keep..]) _lines.Children.Add(bubble);
        return true;
    }

    private void DrawStaged(IReadOnlyList<string> staged)
    {
        if (_staged.Children.Cast<Button>().Select(b => (string)b.Tag).SequenceEqual(staged)) return;
        _staged.Children.Clear();
        foreach (var path in staged)
        {
            var chip = Act(Path.GetFileName(path) + "  ✕", () => { _model.Unstage(path); return Task.CompletedTask; });
            chip.Tag = path; chip.ToolTip = "Don't send " + path; _staged.Children.Add(chip);
        }
    }

    // ---- Small builders -------------------------------------------------------------------------------

    // An underscore in a button's text would be taken for an access key, so names go in as text blocks.
    private static TextBlock Words(string text, double size, Brush? color = null, bool bold = false) => new()
    { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap, Foreground = color ?? Brushes.White, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, Margin = new Thickness(0, 0, 0, 4) };

    /// <param name="icon">From <see cref="ChatIcons"/>. The button then shows only that, unless <paramref name="words"/>; the label is its tooltip and its name for a screen reader.</param>
    private Button Act(string label, Func<Task> action, string? icon = null, bool words = false, bool primary = false, bool small = false)
    {
        var button = new Button { FontSize = small ? 12 : 14, Margin = new Thickness(0, 0, small ? 6 : 8, small ? 0 : 3) };
        if (Application.Current?.TryFindResource(primary ? "SuccessButtonStyle" : "ModernButtonStyle") is Style style) button.Style = style;
        if (icon == null) { button.Content = new TextBlock { Text = label }; button.Padding = small ? new Thickness(10, 4, 10, 4) : new Thickness(14, 8, 14, 8); AutomationProperties.SetName(button, label); }
        else { Dress(button, words ? label : null, icon, small ? 14 : 18); button.Height = small ? 26 : 38; Name(button, label); }
        button.Click += async (_, _) => await Run(action);
        return button;
    }
    private static void Name(Button button, string label) { button.ToolTip = label; AutomationProperties.SetName(button, label); }
    /// <summary>Puts a symbol on a button, in the button's own colour, with or without a word beside it.</summary>
    private static void Dress(Button button, string? words, string icon, double size)
    {
        var path = new System.Windows.Shapes.Path { Data = Geometry.Parse(icon), StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
        path.SetBinding(System.Windows.Shapes.Shape.StrokeProperty, new System.Windows.Data.Binding(nameof(Foreground)) { Source = button });
        var symbol = new Viewbox { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center, Child = new Canvas { Width = 24, Height = 24, Children = { path } } };
        button.Content = words == null ? symbol : Row(symbol, new TextBlock { Text = words, Margin = new Thickness(7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        button.Padding = new Thickness(size * 0.55, 0, size * 0.55, 0);
    }
    private static StackPanel Row(params UIElement[] items) { var row = new StackPanel { Orientation = Orientation.Horizontal }; foreach (var item in items) row.Children.Add(item); return row; }

    private sealed class ContactRow : Border
    {
        private readonly Border _dot = new() { Width = 9, Height = 9, CornerRadius = new CornerRadius(5), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        private readonly TextBlock _name = new() { FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis }, _last = new() { FontSize = 12, Foreground = Soft, TextTrimming = TextTrimming.CharacterEllipsis };
        private readonly TextBlock _count = new() { FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White };
        private readonly Border _badge;
        private readonly Button _button;
        public ContactRow(Action pick)
        {
            _badge = new() { Background = Accent, CornerRadius = new CornerRadius(9), Padding = new Thickness(7, 1, 7, 1), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Child = _count };
            var words = new StackPanel(); words.Children.Add(_name); words.Children.Add(_last);
            var inside = new DockPanel(); DockPanel.SetDock(_dot, Dock.Left); DockPanel.SetDock(_badge, Dock.Right);
            inside.Children.Add(_dot); inside.Children.Add(_badge); inside.Children.Add(words);
            // A real button, so it works from the keyboard and with a screen reader; its own look is only its content.
            var face = new FrameworkElementFactory(typeof(ContentPresenter)); face.SetValue(MarginProperty, new Thickness(10, 8, 10, 8));
            var frame = new FrameworkElementFactory(typeof(Border)); frame.Name = "Frame"; frame.SetValue(BackgroundProperty, Brushes.Transparent); frame.SetValue(CornerRadiusProperty, new CornerRadius(8)); frame.AppendChild(face);
            var template = new ControlTemplate(typeof(Button)) { VisualTree = frame };
            template.Triggers.Add(new Trigger { Property = IsMouseOverProperty, Value = true, Setters = { new Setter(BackgroundProperty, Hover, "Frame") } });
            _button = new() { Content = inside, HorizontalContentAlignment = HorizontalAlignment.Stretch, Cursor = Cursors.Hand, Template = template };
            _button.Click += (_, _) => pick();
            CornerRadius = new CornerRadius(8); Margin = new Thickness(0, 0, 0, 4); Child = _button;
        }
        public void Set(ChatContact contact, bool chosen)
        {
            _name.Text = contact.Name; _last.Text = contact.Blocked ? "Blocked" : ChatText.Preview(contact.Last); Show(_last, _last.Text.Length > 0);
            _dot.Background = contact.Blocked ? Bad : contact.Online ? Good : Off;
            _count.Text = contact.Unread > 99 ? "99+" : contact.Unread.ToString(); Show(_badge, contact.Unread > 0);
            Background = chosen ? Chosen : Brushes.Transparent;
            var state = contact.Blocked ? "blocked" : contact.Online ? "connected" : "not connected";
            AutomationProperties.SetName(_button, $"{contact.Name}, {state}" + (contact.Unread > 0 ? $", {contact.Unread} unread" : "")); _button.ToolTip = $"{contact.Name}: {state}";
        }
    }

    private sealed class Bubble : Border
    {
        private readonly ComputerChatWindow _window;
        private readonly TextBlock _detail = Words("", 12, Soft);
        private readonly ProgressBar _bar = new() { Maximum = 1, Margin = new Thickness(0, 4, 0, 4) };
        private readonly StackPanel _buttons = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };
        private ChatLine? _line;
        public Bubble(ComputerChatWindow window, ChatLine line)
        {
            _window = window; _bar.SetResourceReference(StyleProperty, "ModernProgressBarStyle");
            if (!line.Incoming) _bar.Foreground = Brushes.White; // The usual blue is hard to see on the blue of one's own messages.
            CornerRadius = new CornerRadius(10); Padding = new Thickness(12, 8, 12, 6); MaxWidth = 560; Margin = new Thickness(0, 0, 0, 10);
            HorizontalAlignment = line.Incoming ? HorizontalAlignment.Left : HorizontalAlignment.Right; Background = line.Incoming ? Theirs : Mine;
            // Shown as text and never as a link: what another computer sent is only ever copied. Read-only, so parts can be selected.
            FrameworkElement what = line.Text != null
                ? new TextBox { Text = line.Text, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, FontSize = 14, Foreground = Brushes.White, Background = Brushes.Transparent, BorderThickness = default, Padding = default, Margin = new Thickness(-2, 0, 0, 4), SelectionBrush = Accent, ContextMenu = null }
                : new TextBlock { Text = line.Title, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = line.Title };
            var all = new StackPanel();
            foreach (var part in new UIElement[] { Words($"{line.Who} · {line.When}", 12, Soft), what, _bar, _detail, _buttons }) all.Children.Add(part);
            Child = all;
            var delete = new MenuItem { Header = "Delete on this PC" }; delete.Click += async (_, _) => await _window.Run(() => { _window._model.DeleteMessage(line.Id); return Task.CompletedTask; });
            ContextMenu = new ContextMenu(); ContextMenu.Items.Add(delete);
        }
        public void Set(ChatLine line)
        {
            if (line == _line) return;
            _detail.Text = line.Detail; Show(_detail, line.Detail.Length > 0); _detail.Foreground = line.Tone switch { ChatTone.Good => Good, ChatTone.Bad => Bad, _ => Soft };
            Show(_bar, line.Progress != null); _bar.Value = line.Progress ?? 0;
            var before = _line; _line = line;
            if (before != null && (before.CanRetry, before.CanStop, before.CanOpen, before.Path) == (line.CanRetry, line.CanStop, line.CanOpen, line.Path)) return;
            _buttons.Children.Clear();
            void Add(string label, string icon, Action action) => _buttons.Children.Add(_window.Act(label, () => { action(); return Task.CompletedTask; }, icon, small: true));
            if (line.Text is { } text) Add(ChatText.Copy, ChatIcons.Copy, () => _window.Copy(text));
            if (line.CanOpen) Add(ChatText.Open, ChatIcons.Open, () => OpenFile(line.Path!));
            if (line.Path != null) Add("Show in Explorer", ChatIcons.Folder, () => Reveal(line.Path));
            if (line.CanRetry) _buttons.Children.Add(_window.Act(ChatText.SendAgain, () => _window._model.RetryAsync(line.Id), ChatIcons.Again, words: true, small: true));
            if (line.CanStop) Add(ChatText.Stop, ChatIcons.Stop, () => _window._model.Stop(line.Id));
        }
    }
}
