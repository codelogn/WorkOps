using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using WinWork.Core.FileSharing;

namespace WorkOps.Mac.Views;

/// <summary>
/// Computer chat: the paired computers on the left, the open conversation on the right. The same parts and words as the
/// Windows window; <see cref="ChatModel"/> decides and this only draws it.
/// </summary>
public sealed class ComputerChatWindow : GlassWindow
{
    private static readonly IBrush Good = Brush.Parse("#64DC78"), Bad = Brush.Parse("#FF8278"), Off = Brush.Parse("#6B7280"), CardLine = Brush.Parse("#2A2E36"),
        Mine = Brush.Parse("#1F4B7A"), Theirs = Brush.Parse("#3A3F47"), Chosen = Brush.Parse("#33FFFFFF");
    private readonly FileShareService _files;
    private readonly ChatModel _model;
    private readonly Func<string, Task> _reveal, _open;
    // Changes come many times a second while a file moves; drawing a few times a second is enough.
    private readonly DispatcherTimer _redraw = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private volatile bool _changed = true;
    private bool _drawing;
    private ChatView? _view;
    private string? _shown;

    private readonly CheckBox _on = new() { Content = ChatText.TurnOn, Name = "ChatOn" };
    private readonly StackPanel _contacts = new() { Spacing = 4 };
    private readonly TextBlock _name = Ui.Styled("", "title"), _state = Ui.Text("", 13, Ui.Muted), _empty = Ui.Text("", 14, Ui.Muted);
    private readonly Button _rename, _block, _delete, _earlier, _send;
    private readonly StackPanel _lines = new() { Spacing = 10, Margin = new Thickness(0, 0, 14, 0) };
    private readonly ScrollViewer _scroll;
    private readonly WrapPanel _staged = new();
    private readonly TextBox _input = new() { Name = "ChatInput", Watermark = ChatText.Hint, AcceptsReturn = true, AcceptsTab = false, TextWrapping = TextWrapping.Wrap, MinHeight = 44, MaxHeight = 160 };
    private readonly Border _composer;
    private readonly StackPanel _turnOn;
    private readonly Dictionary<string, (ContactRow Row, ChatContact Contact)> _rows = [];
    private readonly Dictionary<string, Bubble> _bubbles = [];

    /// <param name="reveal">Shows a file in Finder.</param>
    /// <param name="open">Opens a file, only ever after a press on Open.</param>
    public ComputerChatWindow(FileShareService files, Func<string, Task> reveal, Func<string, Task> open)
    {
        _files = files; _model = new(files); _reveal = reveal; _open = open;
        Title = "WorkOps · " + ChatText.Title; Width = 900; Height = 680; MinWidth = 620; MinHeight = 420;
        Button Act(string label, string icon, Func<Task> action, params string[] classes) => Symbol(label, icon, () => _ = Do(action), classes: classes);

        _rename = Act(ChatText.Rename, ChatIcons.Rename, RenameAsync);
        _block = Act(ChatText.Block, ChatIcons.Block, () => { if (_view?.Selected is { } c) _model.SetBlocked(c.Id, !c.Blocked); return Task.CompletedTask; });
        _delete = Act(ChatText.Delete, ChatIcons.Delete, async () =>
        {
            if (await new ConfirmWindow(ChatText.DeleteTitle, ChatText.DeleteHint) { Height = 300 }.ShowDialog<bool>(this)) { _model.DeleteConversation(); _shown = null; }
        }, "danger");
        ToolTip.SetTip(_delete, ChatText.Delete + " on this Mac");
        _earlier = Ui.Button("Show earlier messages", () => _ = Do(() => { _model.ShowEarlier(); return Task.CompletedTask; })); _earlier.HorizontalAlignment = HorizontalAlignment.Center;
        _send = Act(ChatText.SendButton, ChatIcons.Send, SendAsync, "accent"); _send.Width = 52; _send.VerticalAlignment = VerticalAlignment.Bottom;
        var attach = Act(ChatText.SendFiles, ChatIcons.Paperclip, async () => _model.Stage(await PickFilesAsync())); var folder = Act(ChatText.SendFolder, ChatIcons.FolderPlus, async () => _model.Stage(await PickFolderAsync()));
        attach.VerticalAlignment = folder.VerticalAlignment = VerticalAlignment.Bottom;

        // Left: the computers.
        var left = new Border { Width = 240, Padding = new Thickness(14, 20), BorderBrush = CardLine, BorderThickness = new Thickness(0, 0, 1, 0), Child = new ScrollViewer { Content = _contacts } };
        // Right: who, the messages, and what is being written.
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Top, Children = { _rename, _block, _delete } };
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        DockPanel.SetDock(buttons, Dock.Right); head.Children.Add(buttons); head.Children.Add(new StackPanel { Spacing = 4, Margin = new Thickness(0, 0, 12, 0), Children = { _name, _state } });
        _scroll = new() { Content = new StackPanel { Spacing = 10, Children = { _earlier, _empty, _lines } } };
        var typing = new Grid { ColumnDefinitions = new("Auto,Auto,*,Auto"), ColumnSpacing = 8, Children = { attach, folder, _input, _send } };
        Grid.SetColumn(folder, 1); Grid.SetColumn(_input, 2); Grid.SetColumn(_send, 3);
        _composer = new() { Padding = new Thickness(0, 12, 0, 0), Child = new StackPanel { Spacing = 8, Children = { _staged, typing } } };
        _turnOn = new() { Spacing = 6, Children = { _on, Ui.Text(ChatText.TurnOnHint, 13, Ui.Muted) } };
        var right = new DockPanel { Margin = new Thickness(20) };
        var bottom = new StackPanel { Spacing = 8, Children = { _composer, _turnOn, Status } };
        DockPanel.SetDock(head, Dock.Top); DockPanel.SetDock(bottom, Dock.Bottom);
        right.Children.Add(head); right.Children.Add(bottom); right.Children.Add(_scroll);
        var all = new DockPanel(); DockPanel.SetDock(left, Dock.Left); all.Children.Add(left); all.Children.Add(right);
        Content = all;

        // Before the box sees it: Return sends, Shift+Return is a new line.
        _input.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Enter || e.KeyModifiers.HasFlag(KeyModifiers.Shift)) return;
            e.Handled = true; _ = Do(SendAsync);
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        _input.TextChanged += (_, _) => { if (!_drawing) _model.Text = _input.Text ?? ""; };
        _input.PastingFromClipboard += (_, e) => { e.Handled = true; _ = Do(PasteAsync); };
        _on.IsCheckedChanged += (_, _) => { if (!_drawing) { var on = _on.IsChecked == true; _ = Do(() => Task.Run(() => _files.SetEnabledAsync(on))); } };
        AllowDrop(right);
        _files.Changed += OnChanged;
        _redraw.Tick += (_, _) => { if (_changed || _view?.Selected?.Unread > 0 && IsActive) Draw(); };
        Opened += (_, _) => { Draw(); _redraw.Start(); _input.Focus(); };
        Activated += (_, _) => _changed = true;
        Closed += (_, _) => { _redraw.Stop(); _files.Changed -= OnChanged; };
        Draw();
    }
    private void OnChanged() => _changed = true;
    private async Task Do(Func<Task> action) { await Run(action); Draw(); }

    /// <summary>Opens a conversation, for example from a notification.</summary>
    public void Show(string conversation) { _model.Select(conversation); Draw(); _input.Focus(); }

    public async Task SendAsync()
    {
        try { await _model.SendAsync(); }
        finally { if (_input.Text != _model.Text) { _drawing = true; _input.Text = _model.Text; _drawing = false; } _scroll.ScrollToEnd(); }
    }

    private async Task RenameAsync()
    {
        if (_view?.Selected is not { IsEveryone: false } contact) return;
        if (await new InputWindow("Rename", ChatText.RenameHint, contact.Name, "Rename").ShowDialog<string?>(this) is { } name) _model.Rename(contact.Id, name);
    }

    /// <summary>Files and pictures from the clipboard go beside the text; anything else is pasted as text.</summary>
    private async Task PasteAsync()
    {
        if (Clipboard is not { } board) return;
        var paths = (await board.TryGetFilesAsync())?.Select(f => f.TryGetLocalPath()).OfType<string>().ToArray() ?? [];
        if (paths.Length > 0) { _model.Stage(paths); return; }
        if (await board.TryGetTextAsync() is { Length: > 0 } text) { _input.SelectedText = text; return; }
        using var picture = await board.TryGetBitmapAsync();
        if (picture == null) return;
        var path = _model.NewPicture(); picture.Save(path); _model.Stage([path]);
    }

    private async Task<IReadOnlyList<string>> PickFilesAsync() =>
        (await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Choose files", AllowMultiple = true })).Select(f => f.TryGetLocalPath()).OfType<string>().ToArray();
    private async Task<IReadOnlyList<string>> PickFolderAsync() =>
        (await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Send a folder" })).Select(f => f.TryGetLocalPath()).OfType<string>().ToArray();

    private void AllowDrop(Control area)
    {
        DragDrop.SetAllowDrop(area, true);
#pragma warning disable CS0618 // IDataObject is the drag payload API on Avalonia 11.
        area.AddHandler(DragDrop.DragOverEvent, (_, e) => e.DragEffects = _view?.CanWrite == true && e.Data.Contains(DataFormats.Files) ? DragDropEffects.Copy : DragDropEffects.None);
        area.AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            var paths = e.Data.GetFiles()?.Select(f => f.TryGetLocalPath()).OfType<string>().ToArray() ?? [];
            if (_view?.CanWrite == true) { _model.Stage(paths); Draw(); _input.Focus(); }
        });
#pragma warning restore CS0618
    }

    // ---- Drawing --------------------------------------------------------------------------------------

    /// <summary>Shows the present state. Rows stay the same controls, so a button can be pressed while a file moves.</summary>
    public void Draw()
    {
        if (_drawing) return;
        _drawing = true; _changed = false;
        try
        {
            var view = _view = _model.Read(IsActive);
            Title = "WorkOps · " + ChatText.Title;
            DrawContacts(view);
            _name.Text = view.Selected?.Name ?? ChatText.Title; _state.Text = view.Problem ?? view.Status;
            _rename.IsVisible = view.Selected is { IsEveryone: false }; _delete.IsVisible = view.Selected?.Last != null;
            _block.IsVisible = view.Selected is { IsEveryone: false } c && (c.CanSend || c.Blocked);
            if (view.Selected is { } about) DrawHead(about);
            _composer.IsVisible = view.CanWrite; _turnOn.IsVisible = !view.Enabled && view.Problem == null; _on.IsChecked = view.Enabled;
            _empty.Text = view.Selected == null ? view.Enabled ? ChatText.NotPaired : "" : view.CanWrite ? ChatText.Empty : ""; _empty.IsVisible = view.Lines.Count == 0;
            _earlier.IsVisible = view.HasEarlier;
            var other = _shown != view.Selected?.Id;
            if (other) { _shown = view.Selected?.Id; _input.Text = _model.Text; _bubbles.Clear(); _lines.Children.Clear(); }
            var atEnd = other || _scroll.Offset.Y >= _scroll.Extent.Height - _scroll.Viewport.Height - 40;
            if (DrawLines(view.Lines) && atEnd) Dispatcher.UIThread.Post(_scroll.ScrollToEnd, DispatcherPriority.Background);
            DrawStaged(view.Staged);
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException) { Status.Text = ex.Message; }
        finally { _drawing = false; }
    }

    /// <summary>The symbols say who they are about. Unblock keeps its word, so it is plain why nothing can be written.</summary>
    private void DrawHead(ChatContact about)
    {
        var block = (about.Blocked ? ChatText.Unblock : ChatText.Block) + " " + about.Name;
        if (ToolTip.GetTip(_block) as string != block) { Dress(_block, about.Blocked ? ChatText.Unblock : null, ChatIcons.Block, 18); Name(_block, block); }
        if (ToolTip.GetTip(_rename) as string != ChatText.Rename + " " + about.Name) Name(_rename, ChatText.Rename + " " + about.Name);
    }

    /// <summary>A button with a symbol from <see cref="ChatIcons"/>. The label is its tooltip and its name for a screen reader, and shows only with <paramref name="words"/>.</summary>
    private static Button Symbol(string label, string icon, Action action, bool words = false, bool small = false, params string[] classes)
    {
        var button = new Button { Height = small ? 26 : 38, MinHeight = 0, FontSize = small ? 12 : 13 };
        button.Classes.AddRange(classes); Dress(button, words ? label : null, icon, small ? 14 : 18); Name(button, label);
        button.Click += (_, _) => action();
        return button;
    }
    private static void Name(Button button, string label) { ToolTip.SetTip(button, label); Avalonia.Automation.AutomationProperties.SetName(button, label); }
    private static void Dress(Button button, string? words, string icon, double size)
    {
        var symbol = Ui.Icon(icon, size);
        button.Content = words == null ? symbol : new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7, Children = { symbol, new TextBlock { Text = words, VerticalAlignment = VerticalAlignment.Center } } };
        button.Padding = new Thickness(size * 0.55, 0); button.HorizontalContentAlignment = HorizontalAlignment.Center;
    }

    private void DrawContacts(ChatView view)
    {
        foreach (var gone in _rows.Keys.Except(view.Contacts.Select(c => c.Id)).ToArray()) _rows.Remove(gone);
        foreach (var contact in view.Contacts)
        {
            if (!_rows.TryGetValue(contact.Id, out var row)) row = (new(() => { _model.Select(contact.Id); Draw(); _input.Focus(); }), contact);
            _rows[contact.Id] = (row.Row, contact); row.Row.Set(contact, contact.Id == view.Selected?.Id);
        }
        var wanted = view.Contacts.Select(c => (Control)_rows[c.Id].Row).ToArray();
        if (!_contacts.Children.SequenceEqual(wanted)) { _contacts.Children.Clear(); _contacts.Children.AddRange(wanted); }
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
        var wanted = lines.Select(l => (Control)_bubbles[l.Id]).ToArray();
        if (_lines.Children.SequenceEqual(wanted)) return false;
        // Usually one more at the end; anything else is drawn anew.
        if (_lines.Children.Count < wanted.Length && _lines.Children.SequenceEqual(wanted[.._lines.Children.Count])) _lines.Children.AddRange(wanted[_lines.Children.Count..]);
        else { _lines.Children.Clear(); _lines.Children.AddRange(wanted); }
        return true;
    }

    private void DrawStaged(IReadOnlyList<string> staged)
    {
        if (_staged.Children.Select(c => (string)c.Tag!).SequenceEqual(staged)) return;
        _staged.Children.Clear();
        foreach (var path in staged)
        {
            var chip = Ui.Button(Path.GetFileName(path) + "  ✕", () => { _model.Unstage(path); Draw(); });
            chip.Tag = path; chip.Margin = new Thickness(0, 0, 6, 6); ToolTip.SetTip(chip, "Don't send " + path);
            _staged.Children.Add(chip);
        }
    }

    private async Task CopyAsync(string text) { if (Clipboard is { } board) { await board.SetTextAsync(text); Status.Text = "Copied."; } }

    private sealed class ContactRow : Button
    {
        protected override Type StyleKeyOverride => typeof(Button);
        private readonly Border _dot = new() { Width = 9, Height = 9, CornerRadius = new CornerRadius(5), VerticalAlignment = VerticalAlignment.Center };
        private readonly TextBlock _name = new() { FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis }, _last = new() { FontSize = 12, Foreground = Ui.Muted, TextTrimming = TextTrimming.CharacterEllipsis };
        private readonly TextBlock _count = new() { FontSize = 12, FontWeight = FontWeight.SemiBold };
        private readonly Border _badge;
        public ContactRow(Action pick)
        {
            _badge = new() { Background = Ui.Accent, CornerRadius = new CornerRadius(9), Padding = new Thickness(7, 1), VerticalAlignment = VerticalAlignment.Center, Child = _count };
            var words = new StackPanel { Children = { _name, _last } };
            var grid = new Grid { ColumnDefinitions = new("Auto,*,Auto"), ColumnSpacing = 10, Children = { _dot, words, _badge } };
            Grid.SetColumn(words, 1); Grid.SetColumn(_badge, 2);
            Content = grid; HorizontalAlignment = HorizontalAlignment.Stretch; HorizontalContentAlignment = HorizontalAlignment.Stretch; Padding = new Thickness(10, 8); BorderThickness = default;
            Click += (_, _) => pick();
        }
        public void Set(ChatContact contact, bool chosen)
        {
            _name.Text = contact.Name; _last.Text = contact.Blocked ? "Blocked" : ChatText.Preview(contact.Last); _last.IsVisible = _last.Text.Length > 0;
            _dot.Background = contact.Blocked ? Bad : contact.Online ? Good : Off;
            _count.Text = contact.Unread > 99 ? "99+" : contact.Unread.ToString(); _badge.IsVisible = contact.Unread > 0;
            Background = chosen ? Chosen : Brushes.Transparent;
            var state = contact.Blocked ? "blocked" : contact.Online ? "connected" : "not connected";
            Avalonia.Automation.AutomationProperties.SetName(this, $"{contact.Name}, {state}" + (contact.Unread > 0 ? $", {contact.Unread} unread" : ""));
            ToolTip.SetTip(this, $"{contact.Name}: {state}");
        }
    }

    private sealed class Bubble : Border
    {
        private readonly ComputerChatWindow _window;
        private readonly TextBlock _detail = Ui.Text("", 12, Ui.Muted);
        private readonly ProgressBar _bar = new() { Maximum = 1, Height = 4 };
        private readonly StackPanel _buttons = new() { Orientation = Orientation.Horizontal, Spacing = 6 };
        private ChatLine? _line;
        public Bubble(ComputerChatWindow window, ChatLine line)
        {
            _window = window;
            CornerRadius = new CornerRadius(10); Padding = new Thickness(12, 8); MaxWidth = 560;
            HorizontalAlignment = line.Incoming ? HorizontalAlignment.Left : HorizontalAlignment.Right; Background = line.Incoming ? Theirs : Mine;
            // Shown as text and never as a link: what another computer sent is only ever copied.
            Control what = line.Text != null ? new SelectableTextBlock { Text = line.Text, TextWrapping = TextWrapping.Wrap, FontSize = 14, Foreground = Brushes.White, SelectionBrush = Ui.Accent }
                : new TextBlock { Text = line.Title, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
            if (line.Title != null) ToolTip.SetTip(what, line.Title);
            Child = new StackPanel { Spacing = 5, Children = { Ui.Text($"{line.Who} · {line.When}", 12, Ui.Muted), what, _bar, _detail, _buttons } };
            var delete = new MenuItem { Header = "Delete on this Mac" }; delete.Click += (_, _) => { _window._model.DeleteMessage(line.Id); _window.Draw(); };
            ContextMenu = new ContextMenu { ItemsSource = new[] { delete } };
        }
        public void Set(ChatLine line)
        {
            if (line == _line) return;
            _detail.Text = line.Detail; _detail.IsVisible = line.Detail.Length > 0; _detail.Foreground = line.Tone switch { ChatTone.Good => Good, ChatTone.Bad => Bad, _ => Ui.Muted };
            _bar.IsVisible = line.Progress != null; _bar.Value = line.Progress ?? 0;
            var before = _line; _line = line;
            if (before != null && (before.CanRetry, before.CanStop, before.CanOpen, before.Path) == (line.CanRetry, line.CanStop, line.CanOpen, line.Path)) return;
            _buttons.Children.Clear();
            void Add(string label, string icon, Func<Task> action, bool words = false) => _buttons.Children.Add(Symbol(label, icon, () => _ = _window.Do(action), words, small: true));
            if (line.Text is { } text) Add(ChatText.Copy, ChatIcons.Copy, () => _window.CopyAsync(text));
            if (line.CanOpen) Add(ChatText.Open, ChatIcons.Open, () => File.Exists(line.Path) ? _window._open(line.Path) : throw new IOException(ChatText.NotThere));
            if (line.Path != null) Add("Show in Finder", ChatIcons.Folder, () => File.Exists(line.Path) || Directory.Exists(line.Path) ? _window._reveal(line.Path) : throw new IOException(ChatText.NotThere));
            if (line.CanRetry) Add(ChatText.SendAgain, ChatIcons.Again, () => _window._model.RetryAsync(line.Id), words: true);
            if (line.CanStop) Add(ChatText.Stop, ChatIcons.Stop, () => { _window._model.Stop(line.Id); return Task.CompletedTask; });
        }
    }
}
