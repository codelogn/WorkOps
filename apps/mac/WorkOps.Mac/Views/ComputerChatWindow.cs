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
    private static readonly IBrush Quiet = Brush.Parse("#1A000000"), Good = Brush.Parse("#64DC78"), Bad = Brush.Parse("#FF8278"), Off = Brush.Parse("#6B7280"), CardLine = Brush.Parse("#2A2E36"),
        Mine = Brush.Parse("#1F4B7A"), Theirs = Brush.Parse("#3A3F47"), Chosen = Brush.Parse("#33FFFFFF");
    private readonly FileShareService _files;
    private readonly ChatModel _model;
    private readonly Func<string, Task> _reveal, _open;
    // Changes come many times a second while a file moves; drawing a few times a second is enough.
    private readonly DispatcherTimer _redraw = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private volatile bool _changed = true;
    private bool _drawing;
    private ChatView? _view;
    private string? _shown, _goTo;
    // Typing in the search box shows results instead of the computers. Only the answer to the last word counts.
    private readonly DispatcherTimer _look = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private int _asked;

    private readonly CheckBox _on = new() { Content = ChatText.TurnOn, Name = "ChatOn" };
    private readonly StackPanel _contacts = new() { Spacing = 4 }, _hits = new() { Spacing = 2, IsVisible = false }, _pins = new() { Spacing = 2 };
    private readonly TextBox _search = new() { Name = "ChatSearch", Watermark = "Search", MinWidth = 0 };
    private readonly TextBlock _answerWho = OneLine("", 12, true), _answerText = OneLine("", 12);
    private readonly Border _pinned, _answer;
    private readonly TextBlock _name = Ui.Styled("", "title"), _state = Ui.Text("", 13, Ui.Muted), _empty = Ui.Text("", 14, Ui.Muted);
    private readonly Button _rename, _edit, _mute, _block, _delete, _earlier, _newest, _send, _sounds, _notifications, _opens;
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
        _edit = Act(ChatText.EditGroup, ChatIcons.Group, async () => { if (_view?.Selected?.Group is { } group) await ChatGroupWindow.ChangeAsync(this, _model, group); });
        _mute = Act(ChatText.Mute, ChatIcons.Bell, () => { if (_view?.Selected is { } c) _model.SetMuted(c.Id, !c.Muted); return Task.CompletedTask; });
        _block = Act(ChatText.Block, ChatIcons.Block, () => { if (_view?.Selected is { } c) _model.SetBlocked(c.Id, !c.Blocked); return Task.CompletedTask; });
        _delete = Act(ChatText.Delete, ChatIcons.Delete, async () =>
        {
            if (await new ConfirmWindow(ChatText.DeleteTitle, ChatText.DeleteHint + (_view?.Selected?.Group is { Left: false } ? ChatText.DeleteKeepsGroup : "")) { Height = 300 }.ShowDialog<bool>(this)) { _model.DeleteConversation(); _shown = null; }
        }, "danger");
        ToolTip.SetTip(_delete, ChatText.Delete + " on this Mac");
        _earlier = Ui.Button("Show earlier messages", () => _ = Do(() => { _model.ShowEarlier(); return Task.CompletedTask; })); _earlier.HorizontalAlignment = HorizontalAlignment.Center;
        _send = Act(ChatText.SendButton, ChatIcons.Send, SendAsync, "accent"); _send.Width = 52; _send.VerticalAlignment = VerticalAlignment.Bottom;
        var attach = Act(ChatText.SendFiles, ChatIcons.Paperclip, async () => _model.Stage(await PickFilesAsync())); var folder = Act(ChatText.SendFolder, ChatIcons.FolderPlus, async () => _model.Stage(await PickFolderAsync()));
        attach.VerticalAlignment = folder.VerticalAlignment = VerticalAlignment.Bottom;

        _newest = Ui.Button(ChatText.Newest, () => _ = Do(() => { _model.ShowNewest(); _shown = null; return Task.CompletedTask; })); _newest.HorizontalAlignment = HorizontalAlignment.Center;

        // Left: finding a message, a new group, and the computers.
        var group = Act(ChatText.NewGroup, ChatIcons.GroupPlus, () => ChatGroupWindow.NewAsync(this, _model)); group.Height = 34;
        var clear = Bare(ChatText.ClearSearch, () => _search.Text = ""); clear.IsVisible = false; _search.InnerRightContent = clear;
        Avalonia.Automation.AutomationProperties.SetName(_search, ChatText.Search); ToolTip.SetTip(_search, ChatText.Search + " (⌘F)");
        var tools = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 8, Margin = new Thickness(0, 0, 0, 12), Children = { _search, group } }; Grid.SetColumn(group, 1);
        // Below the computers: sounds and notifications of the whole chat. The words say how it is now.
        _sounds = Symbol(ChatText.SoundsOn, ChatIcons.Sound, () => _ = Do(async () => { var on = _view?.Sounds != true; await _model.SetSoundsAsync(on); if (on) _files.Alerts.Output?.Play(ChatSound.Message); }), words: true, small: true);
        _notifications = Symbol(ChatText.NotificationsOn, ChatIcons.Bell, () => _ = Do(() => _model.SetNotificationsAsync(_view?.Notifications != true)), words: true, small: true);
        _opens = Symbol(ChatText.OpensOn, ChatIcons.Window, () => _ = Do(() => _model.SetOpensAsync(_view?.Opens != true)), words: true, small: true);
        foreach (var button in new[] { _sounds, _notifications, _opens }) button.HorizontalAlignment = HorizontalAlignment.Stretch;
        var alerts = new StackPanel { Spacing = 6, Margin = new Thickness(0, 12, 0, 0), Children = { _sounds, _notifications, _opens } };
        var side = new DockPanel(); DockPanel.SetDock(alerts, Dock.Bottom); side.Children.Add(alerts); DockPanel.SetDock(tools, Dock.Top); side.Children.Add(tools); side.Children.Add(new ScrollViewer { Content = new StackPanel { Children = { _contacts, _hits } } });
        var left = new Border { Width = 240, Padding = new Thickness(14, 20), BorderBrush = CardLine, BorderThickness = new Thickness(0, 0, 1, 0), Child = side };
        // Right: who, the messages, and what is being written.
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Top, Children = { _edit, _rename, _mute, _block, _delete } };
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        DockPanel.SetDock(buttons, Dock.Right); head.Children.Add(buttons); head.Children.Add(new StackPanel { Spacing = 4, Margin = new Thickness(0, 0, 12, 0), Children = { _name, _state } });
        _pinned = new() { Margin = new Thickness(0, 0, 14, 12), Padding = new Thickness(10, 6, 6, 6), Background = Quiet, BorderBrush = CardLine, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Child = new ScrollViewer { Content = _pins, MaxHeight = 116 } };
        _scroll = new() { Content = new StackPanel { Spacing = 10, Children = { _earlier, _empty, _lines, _newest } } };
        var typing = new Grid { ColumnDefinitions = new("Auto,Auto,*,Auto"), ColumnSpacing = 8, Children = { attach, folder, _input, _send } };
        Grid.SetColumn(folder, 1); Grid.SetColumn(_input, 2); Grid.SetColumn(_send, 3);
        var no = Bare(ChatText.CancelReply, () => { _model.Reply(null); Draw(); }); no.VerticalAlignment = VerticalAlignment.Top; var about = new DockPanel(); DockPanel.SetDock(no, Dock.Right); about.Children.Add(no); about.Children.Add(new StackPanel { Spacing = 2, Children = { _answerWho, _answerText } });
        _answer = new() { Padding = new Thickness(10, 6, 4, 6), Background = Quiet, BorderBrush = Ui.Accent, BorderThickness = new Thickness(3, 0, 0, 0), CornerRadius = new CornerRadius(4), Child = about };
        _composer = new() { Padding = new Thickness(0, 12, 0, 0), Child = new StackPanel { Spacing = 8, Children = { _answer, _staged, typing } } };
        _turnOn = new() { Spacing = 6, Children = { _on, Ui.Text(ChatText.TurnOnHint, 13, Ui.Muted) } };
        var right = new DockPanel { Margin = new Thickness(20) };
        var bottom = new StackPanel { Spacing = 8, Children = { _composer, _turnOn, Status } };
        DockPanel.SetDock(head, Dock.Top); DockPanel.SetDock(_pinned, Dock.Top); DockPanel.SetDock(bottom, Dock.Bottom);
        right.Children.Add(head); right.Children.Add(_pinned); right.Children.Add(bottom); right.Children.Add(_scroll);
        var all = new DockPanel(); DockPanel.SetDock(left, Dock.Left); all.Children.Add(left); all.Children.Add(right);
        Content = all;

        // Before the box sees it: Return sends, Shift+Return is a new line.
        _input.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Enter || e.KeyModifiers.HasFlag(KeyModifiers.Shift)) return;
            e.Handled = true; _ = Do(SendAsync);
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        // Escape first drops the answer, then the search. ⌘F searches from anywhere.
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.F && e.KeyModifiers == KeyModifiers.Meta) { _search.Focus(); _search.SelectAll(); e.Handled = true; }
            else if (e.Key == Key.Escape && _view?.ReplyTo != null && !_search.IsFocused) { _model.Reply(null); Draw(); e.Handled = true; }
            else if (e.Key == Key.Escape && _search.Text is { Length: > 0 }) { _search.Text = ""; _input.Focus(); e.Handled = true; }
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        _search.TextChanged += (_, _) => { var any = _search.Text is { Length: > 0 }; clear.IsVisible = any; _look.Stop(); if (any) _look.Start(); else ShowHits(null); };
        _look.Tick += (_, _) => { _look.Stop(); _ = Do(SearchAsync); };
        _input.TextChanged += (_, _) => { if (!_drawing) _model.Text = _input.Text ?? ""; };
        _input.PastingFromClipboard += (_, e) => { e.Handled = true; _ = Do(PasteAsync); };
        _on.IsCheckedChanged += (_, _) => { if (!_drawing) { var on = _on.IsChecked == true; _ = Do(() => Task.Run(() => _files.SetEnabledAsync(on))); } };
        AllowDrop(right);
        _files.Changed += OnChanged;
        _redraw.Tick += (_, _) => { if (_changed || _view?.Selected?.Unread > 0 && IsActive) Draw(); };
        Opened += (_, _) => { Draw(); _redraw.Start(); _input.Focus(); };
        Activated += (_, _) => _changed = true; Deactivated += (_, _) => _model.Leave();
        Closed += (_, _) => { _model.Leave(); _redraw.Stop(); _look.Stop(); _files.Changed -= OnChanged; };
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
        if (_view?.Selected is not { IsEveryone: false, Group: null } contact) return;
        if (await new InputWindow("Rename", ChatText.RenameHint, contact.Name, "Rename").ShowDialog<string?>(this) is { } name) _model.Rename(contact.Id, name);
    }

    public async Task SearchAsync()
    {
        var asked = ++_asked; var found = await _model.SearchAsync(_search.Text ?? "");
        if (asked == _asked && !string.IsNullOrWhiteSpace(_search.Text)) ShowHits(found);
    }

    /// <summary>What was found, in place of the computers; null brings those back.</summary>
    private void ShowHits(IReadOnlyList<ChatHit>? hits)
    {
        if (hits == null) _asked++; // An answer still on its way is no longer wanted.
        _hits.Children.Clear(); _hits.IsVisible = hits != null; _contacts.IsVisible = hits == null;
        if (hits == null) return;
        _hits.Children.Add(Ui.Text(ChatText.Found(hits.Count), 12, Ui.Muted));
        foreach (var hit in hits)
        {
            var text = new TextBlock { FontSize = 12, Foreground = Ui.Muted, TextWrapping = TextWrapping.Wrap, MaxLines = 3, TextTrimming = TextTrimming.CharacterEllipsis };
            text.Inlines = [new Avalonia.Controls.Documents.Run(hit.Before), new Avalonia.Controls.Documents.Run(hit.Match) { Foreground = Brushes.White, FontWeight = FontWeight.SemiBold }, new Avalonia.Controls.Documents.Run(hit.After)];
            var row = Flat(new StackPanel { Children = { OneLine(hit.Where, 13, true), OneLine(hit.When, 11), text } }, () => GoTo(() => _model.GoTo(hit.Message)), new Thickness(10, 7));
            Avalonia.Automation.AutomationProperties.SetName(row, $"{hit.Where}, {hit.When}: {hit.Before}{hit.Match}{hit.After}"); _hits.Children.Add(row);
        }
    }

    /// <summary>Opens the conversation at a message, and shows which one it is.</summary>
    private void GoTo(Action go) => _ = Do(() => { go(); _goTo = _model.Read(false).Focus; return Task.CompletedTask; });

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
            _rename.IsVisible = view.Selected is { IsEveryone: false, Group: null }; _edit.IsVisible = view.Selected?.Group is { Left: false }; _delete.IsVisible = view.Selected is { } s && (s.Last != null || s.Group is { Left: true });
            _mute.IsVisible = view.Selected is { Blocked: false }; DrawAlerts(view);
            _block.IsVisible = view.Selected is { IsEveryone: false, Group: null } c && (c.CanSend || c.Blocked);
            if (view.Selected is { } about) DrawHead(about);
            _composer.IsVisible = view.CanWrite; _turnOn.IsVisible = !view.Enabled && view.Problem == null; _on.IsChecked = view.Enabled;
            _empty.Text = view.Selected == null ? view.Enabled ? ChatText.NotPaired : "" : view.CanWrite ? ChatText.Empty : ""; _empty.IsVisible = view.Lines.Count == 0;
            _earlier.IsVisible = view.HasEarlier; _newest.IsVisible = view.HasLater;
            DrawPins(view.Pinned); _answer.IsVisible = view.ReplyTo != null;
            if (view.ReplyTo is { } reply) { _answerWho.Text = "Reply to " + (reply.Who == "You" ? "yourself" : reply.Who); _answerText.Text = reply.Text; }
            var other = _shown != view.Selected?.Id;
            if (other) { _shown = view.Selected?.Id; _input.Text = _model.Text; _bubbles.Clear(); _lines.Children.Clear(); }
            var atEnd = !view.HasLater && (other || AtEnd); var added = DrawLines(view);
            if (_goTo is { } to) { _goTo = null; Dispatcher.UIThread.Post(() => ShowMessage(to), DispatcherPriority.Background); }
            else if (added && atEnd) Dispatcher.UIThread.Post(_scroll.ScrollToEnd, DispatcherPriority.Background);
            DrawStaged(view.Staged);
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException) { Status.Text = ex.Message; }
        finally { _drawing = false; }
    }

    private bool AtEnd => _scroll.Offset.Y >= _scroll.Extent.Height - _scroll.Viewport.Height - 40;

    /// <summary>A picture that is there now makes its message taller. What was in sight stays in sight.</summary>
    private void Grow(Action change)
    {
        var end = AtEnd; var focus = _view?.Focus;
        change();
        Dispatcher.UIThread.Post(() => { if (end && _view?.HasLater != true) _scroll.ScrollToEnd(); else if (focus != null && _view?.Focus == focus) ShowMessage(focus); }, DispatcherPriority.Background);
    }

    /// <summary>Scrolls to a message, with some of what was said before it.</summary>
    private void ShowMessage(string id)
    {
        if (!_bubbles.TryGetValue(id, out var bubble)) return;
        UpdateLayout();
        if (bubble.TranslatePoint(default, (Visual)_scroll.Content!) is { } at) _scroll.Offset = new(0, Math.Clamp(at.Y - _scroll.Viewport.Height / 4, 0, Math.Max(0, _scroll.Extent.Height - _scroll.Viewport.Height)));
    }

    private void DrawPins(IReadOnlyList<ChatPinned> pins)
    {
        _pinned.IsVisible = pins.Count > 0;
        if (_pins.Tag is IReadOnlyList<ChatPinned> now && now.SequenceEqual(pins)) return;
        _pins.Tag = pins; _pins.Children.Clear();
        foreach (var pin in pins)
        {
            var row = new Grid { ColumnDefinitions = new("Auto,*,Auto,Auto"), ColumnSpacing = 6 };
            void Put(Control part, int column) { Grid.SetColumn(part, column); row.Children.Add(part); }
            Put(Filled(Ui.Icon(ChatIcons.Pin, 13, Ui.Muted), Ui.Muted), 0);
            var words = OneLine(pin.Short, 13); words.Foreground = Brushes.White; var go = Flat(words, () => GoTo(() => _model.GoTo(pin.Id)), new Thickness(4, 3)); go.VerticalAlignment = VerticalAlignment.Center; Name(go, $"Pinned, {pin.Who}: {pin.Short}"); Put(go, 1);
            if (pin.Text is { } text) Put(Symbol(ChatText.Copy, ChatIcons.Copy, () => _ = Do(() => CopyAsync(text)), small: true), 2);
            Put(Bare(ChatText.Unpin, () => { _model.Pin(pin.Id, false); Draw(); }), 3);
            _pins.Children.Add(row);
        }
    }

    /// <summary>The symbols say who they are about. Unblock keeps its word, so it is plain why nothing can be written.</summary>
    private void DrawHead(ChatContact about)
    {
        var block = (about.Blocked ? ChatText.Unblock : ChatText.Block) + " " + about.Name;
        if (ToolTip.GetTip(_block) as string != block) { Dress(_block, about.Blocked ? ChatText.Unblock : null, ChatIcons.Block, 18); Name(_block, block); }
        var mute = (about.Muted ? ChatText.Unmute : ChatText.Mute) + " " + about.Name;
        if (ToolTip.GetTip(_mute) as string != mute) { Dress(_mute, null, about.Muted ? ChatIcons.BellOff : ChatIcons.Bell, 18); Name(_mute, mute); }
        if (ToolTip.GetTip(_edit) as string != ChatText.EditGroup + " " + about.Name) Name(_edit, ChatText.EditGroup + " " + about.Name);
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
    /// <summary>A button that is only its content, for rows and small things like closing.</summary>
    private static Button Flat(Control content, Action action, Thickness padding)
    {
        var button = new Button { Content = content, Padding = padding, MinHeight = 0, MinWidth = 0, Background = Brushes.Transparent, BorderThickness = default, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        button.Click += (_, _) => action();
        return button;
    }
    private static Button Bare(string label, Action action) { var button = Flat(Ui.Icon(ChatIcons.Close, 12, Ui.Muted), action, new Thickness(7)); button.HorizontalAlignment = HorizontalAlignment.Center; button.VerticalAlignment = VerticalAlignment.Center; Name(button, label); return button; }
    private static TextBlock OneLine(string text, double size, bool bold = false) => new() { Text = text, FontSize = size, Foreground = bold ? Brushes.White : Ui.Muted, FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal, TextTrimming = TextTrimming.CharacterEllipsis };
    private static Avalonia.Controls.Shapes.Path Outline(Control symbol) => (Avalonia.Controls.Shapes.Path)((Canvas)((Viewbox)symbol).Child!).Children[0];
    private static Control Filled(Control symbol, IBrush color) { Outline(symbol).Fill = color; return symbol; }
    private static void Name(Button button, string label) { ToolTip.SetTip(button, label); Avalonia.Automation.AutomationProperties.SetName(button, label); }
    private static void Dress(Button button, string? words, string icon, double size)
    {
        var symbol = Ui.Icon(icon, size);
        button.Content = words == null ? symbol : new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7, Children = { symbol, new TextBlock { Text = words, VerticalAlignment = VerticalAlignment.Center } } };
        button.Padding = new Thickness(size * 0.55, 0); button.HorizontalContentAlignment = HorizontalAlignment.Center;
    }

    private void DrawAlerts(ChatView view)
    {
        void Set(Button button, string words, string icon)
        {
            if (button.Tag != null && ToolTip.GetTip(button) as string == words) return;
            button.Tag = icon; Dress(button, words, icon, 14); button.HorizontalContentAlignment = HorizontalAlignment.Left; Name(button, words);
        }
        Set(_sounds, view.Sounds ? ChatText.SoundsOn : ChatText.SoundsOff, view.Sounds ? ChatIcons.Sound : ChatIcons.SoundOff);
        Set(_notifications, view.Notifications ? ChatText.NotificationsOn : ChatText.NotificationsOff, view.Notifications ? ChatIcons.Bell : ChatIcons.BellOff);
        Set(_opens, view.Opens ? ChatText.OpensOn : ChatText.OpensOff, view.Opens ? ChatIcons.Window : ChatIcons.WindowOff); _opens.IsEnabled = view.Notifications;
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
    private bool DrawLines(ChatView view)
    {
        var lines = view.Lines;
        foreach (var gone in _bubbles.Keys.Except(lines.Select(l => l.Id)).ToArray()) _bubbles.Remove(gone);
        foreach (var line in lines)
        {
            if (!_bubbles.TryGetValue(line.Id, out var bubble)) _bubbles[line.Id] = bubble = new(this, line);
            bubble.Set(line, view.CanWrite); bubble.BorderBrush = line.Id == view.Focus ? Ui.Accent : Brushes.Transparent;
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
        private readonly Border _dot = new() { Width = 9, Height = 9, Margin = new Thickness(2.5, 0), CornerRadius = new CornerRadius(5), VerticalAlignment = VerticalAlignment.Center };
        private readonly TextBlock _name = new() { FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis }, _last = new() { FontSize = 12, Foreground = Ui.Muted, TextTrimming = TextTrimming.CharacterEllipsis };
        private readonly Control _people = Ui.Icon(ChatIcons.Group, 14, Off), _silent = Ui.Icon(ChatIcons.BellOff, 13, Ui.Muted);
        private readonly TextBlock _count = new() { FontSize = 12, FontWeight = FontWeight.SemiBold };
        private readonly Border _badge;
        public ContactRow(Action pick)
        {
            _badge = new() { Background = Ui.Accent, CornerRadius = new CornerRadius(9), Padding = new Thickness(7, 1), VerticalAlignment = VerticalAlignment.Center, Child = _count };
            var words = new StackPanel { Children = { _name, _last } }; var marks = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _silent, _badge } };
            var grid = new Grid { ColumnDefinitions = new("Auto,*,Auto"), ColumnSpacing = 10, Children = { _dot, _people, words, marks } };
            Grid.SetColumn(words, 1); Grid.SetColumn(marks, 2);
            Content = grid; HorizontalAlignment = HorizontalAlignment.Stretch; HorizontalContentAlignment = HorizontalAlignment.Stretch; Padding = new Thickness(10, 8); BorderThickness = default;
            Click += (_, _) => pick();
        }
        public void Set(ChatContact contact, bool chosen)
        {
            _name.Text = contact.Name; _last.Text = contact.Blocked ? "Blocked" : ChatText.Preview(contact); _last.IsVisible = _last.Text.Length > 0;
            _dot.Background = contact.Blocked ? Bad : contact.Online ? Good : Off; _dot.IsVisible = contact.Group == null; _people.IsVisible = contact.Group != null; Outline(_people).Stroke = _dot.Background;
            _count.Text = contact.Unread > 99 ? "99+" : contact.Unread.ToString(); _badge.IsVisible = contact.Unread > 0; _silent.IsVisible = contact.Muted;
            Background = chosen ? Chosen : Brushes.Transparent;
            var state = (contact.Group != null ? "group, " : "") + (contact.Blocked ? "blocked" : contact.Online ? "connected" : "not connected");
            Avalonia.Automation.AutomationProperties.SetName(this, $"{contact.Name}, {state}" + (contact.Muted ? ", muted" : "") + (contact.Unread > 0 ? $", {contact.Unread} unread" : ""));
            ToolTip.SetTip(this, $"{contact.Name}: {state}");
        }
    }

    private sealed class Bubble : Border
    {
        private readonly ComputerChatWindow _window;
        private readonly TextBlock _detail = Ui.Text("", 12, Ui.Muted);
        private readonly ProgressBar _bar = new() { Maximum = 1, Height = 4 };
        private readonly StackPanel _buttons = new() { Orientation = Orientation.Horizontal, Spacing = 6 };
        private readonly Button? _picture;
        private readonly Image _image = new() { Stretch = Stretch.Uniform };
        private readonly LayoutTransformControl _turned = new() { HorizontalAlignment = HorizontalAlignment.Left };
        private ChatLine? _line;
        private bool _canWrite;
        public Bubble(ComputerChatWindow window, ChatLine line)
        {
            _window = window;
            CornerRadius = new CornerRadius(10); Padding = new Thickness(10, 6); BorderThickness = new Thickness(2); BorderBrush = Brushes.Transparent; MaxWidth = 560;
            HorizontalAlignment = line.Incoming ? HorizontalAlignment.Left : HorizontalAlignment.Right; Background = line.Incoming ? Theirs : Mine;
            // Shown as text and never as a link: what another computer sent is only ever copied.
            Control what = line.Text != null ? new SelectableTextBlock { Text = line.Text, TextWrapping = TextWrapping.Wrap, FontSize = 14, Foreground = Brushes.White, SelectionBrush = Ui.Accent }
                : new TextBlock { Text = line.Title, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
            if (line.Title != null) ToolTip.SetTip(what, line.Title);
            var all = new StackPanel { Spacing = 5, Children = { Ui.Text($"{line.Who} · {line.When}", 12, Ui.Muted) } };
            if (line.Quote is { } quote)
            {
                var above = Flat(new Border { BorderBrush = Ui.Accent, BorderThickness = new Thickness(3, 0, 0, 0), Padding = new Thickness(8, 0, 0, 0), Child = new StackPanel { Children = { OneLine(quote.Who, 12, true), OneLine(quote.Text, 12) } } },
                    () => _window.GoTo(() => _window._model.GoToQuoted(line.Id)), new Thickness(4, 4, 8, 4));
                above.Background = Quiet; Name(above, $"In reply to {quote.Who}: {quote.Text}"); all.Children.Add(above);
            }
            if (line.Title != null)
            {
                _turned.Child = _image; _picture = Flat(_turned, () => _ = _window.Do(OpenAsync), default); _picture.HorizontalAlignment = HorizontalAlignment.Left; _picture.IsVisible = false;
                Name(_picture, ChatText.Open + " " + line.Title); all.Children.Add(_picture);
            }
            all.Children.AddRange([what, _bar, _detail, _buttons]); Child = all;
            var delete = new MenuItem { Header = "Delete on this Mac" }; delete.Click += (_, _) => { _window._model.DeleteMessage(line.Id); _window.Draw(); };
            ContextMenu = new ContextMenu { ItemsSource = new[] { delete } };
        }
        private Task OpenAsync() => File.Exists(_line!.Path) ? _window._open(_line.Path) : throw new IOException(ChatText.NotThere);

        private async Task ShowPictureAsync(string? path)
        {
            if (_picture == null) return;
            if (path == null) { _picture.IsVisible = false; return; }
            if (await ChatPictures.LoadAsync(path) is not var (bitmap, look) || _line?.Picture != path) return;
            _window.Grow(() =>
            {
                _image.Source = bitmap; var (width, height) = look.Shown; (_image.Width, _image.Height) = look.OnItsSide ? (height, width) : (width, height);
                _turned.LayoutTransform = look.Turn == 1 ? null : new TransformGroup { Children = { new ScaleTransform(look.Mirrored ? -1 : 1, 1), new RotateTransform(look.Degrees) } };
                _picture.IsVisible = true;
            });
        }

        public void Set(ChatLine line, bool canWrite)
        {
            if (line == _line && canWrite == _canWrite) return;
            if (line.Picture != _line?.Picture) Dispatcher.UIThread.Post(() => _ = ShowPictureAsync(line.Picture));
            _detail.Text = line.Detail; _detail.IsVisible = line.Detail.Length > 0; _detail.Foreground = line.Tone switch { ChatTone.Good => Good, ChatTone.Bad => Bad, _ => Ui.Muted };
            _bar.IsVisible = line.Progress != null; _bar.Value = line.Progress ?? 0;
            var before = _line; var could = _canWrite; _line = line; _canWrite = canWrite;
            if (before != null && could == canWrite && (before.CanRetry, before.CanStop, before.CanOpen, before.Path, before.Pinned) == (line.CanRetry, line.CanStop, line.CanOpen, line.Path, line.Pinned)) return;
            _buttons.Children.Clear();
            void Add(string label, string icon, Func<Task> action, bool words = false) => _buttons.Children.Add(Symbol(label, icon, () => _ = _window.Do(action), words, small: true));
            if (line.Text is { } text) Add(ChatText.Copy, ChatIcons.Copy, () => _window.CopyAsync(text));
            if (line.CanOpen) Add(ChatText.Open, ChatIcons.Open, OpenAsync);
            if (line.Path != null) Add("Show in Finder", ChatIcons.Folder, () => File.Exists(line.Path) || Directory.Exists(line.Path) ? _window._reveal(line.Path) : throw new IOException(ChatText.NotThere));
            if (line.CanRetry) Add(ChatText.SendAgain, ChatIcons.Again, () => _window._model.RetryAsync(line.Id), words: true);
            if (line.CanStop) Add(ChatText.Stop, ChatIcons.Stop, () => { _window._model.Stop(line.Id); return Task.CompletedTask; });
            if (canWrite) Add(ChatText.Reply, ChatIcons.Reply, () => { _window._model.Reply(line.Id); _window._input.Focus(); return Task.CompletedTask; });
            Add(line.Pinned ? ChatText.Unpin : ChatText.Pin, ChatIcons.Pin, () => { _window._model.Pin(line.Id, !line.Pinned); return Task.CompletedTask; });
            if (line.Pinned) Filled((Control)((Button)_buttons.Children[^1]).Content!, Brushes.White);
        }
    }
}
