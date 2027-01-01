using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using WinWork.Core.FileSharing;
using WinWork.Core.Services;
using WinWork.Models;
using WorkOps.Mac.Platform;
using WorkOps.Mac.Views;

namespace WorkOps.Mac;

/// <summary>Owns native lifetimes and UI windows; no unsupported Core features are started.</summary>
public sealed class MacSession : IDisposable
{
    private readonly IClassicDesktopStyleApplicationLifetime _desktop;
    private readonly MacWorkspace _workspace;
    private readonly IMacProcess _process;
    private readonly CarbonHotkeysService _hotkeys = new();
    private readonly MacNotifications _notifications;
    private readonly MacTrayService _tray;
    private readonly IMacDock _dock;
    private readonly MacChatSignal _signal;
    private QuickNoteWindow? _notes;
    private WeatherWindow? _weather;
    private RecentItemsWindow? _recent;
    private SettingsWindow? _settings;
    private TodoWindow? _todos;
    private NotificationsWindow? _history;
    private NotificationOverlay? _overlay;
    private TagsWindow? _tags;
    private HotNavsWindow? _hotNavs;
    private TransferWindow? _transfer;
    private TimesWindow? _times;
    private FileShareWindow? _files;
    private ComputerChatWindow? _chat;
    private readonly Dictionary<int, Window> _itemWindows = new();
    private MacBoardServer? _boards;
    private SearchWindow? _search;
    private readonly Queue<ShareRequest> _shares = new();
    private bool _sharing;
    private readonly MacLoginItem _login;
    private readonly DispatcherTimer _syncClock = new() { Interval = TimeSpan.FromSeconds(30) };
    public const string QuickNotesHotkey = "QuickNotes";
    public const string SearchHotkey = "Search";
    /// <summary>Started by the login item: stay in the menu bar instead of showing the main window.</summary>
    public bool StartHidden { get; set; }
    private bool _ready;
    private bool _exiting;
    public MainWindow Main { get; }
    public bool IsMenuBarIconVisible => _tray.IsVisible;

    public MacSession(IClassicDesktopStyleApplicationLifetime desktop, MacWorkspace workspace, IMacProcess process,
        MacLoginItem? login = null, IMacDock? dock = null)
    {
        _desktop = desktop; _workspace = workspace; _process = process; _login = login ?? new();
        _notifications = workspace.Toasts;
        _notifications.SetCustomNotificationHandler((title, message) =>
        {
            _overlay?.Close(); _overlay = new NotificationOverlay(title, message); _overlay.Show();
        }); _tray = new(process, _notifications); _dock = dock ?? new MacDock(); _signal = new(_tray, _dock);
        Main = new(workspace);
        Main.IsEnabled = false;
        Main.QuickNotesRequested += () => _ = Main.Run(ShowNotesAsync);
        Main.WeatherRequested += () => _ = Main.Run(ShowWeatherAsync);
        Main.RecentRequested += () => _ = Main.Run(ShowRecentAsync);
        Main.TodosRequested += () => _ = Main.Run(ShowTodosAsync);
        Main.NotificationsRequested += () => _ = Main.Run(ShowNotificationsAsync);
        Main.SettingsRequested += () => _ = Main.Run(ShowSettingsAsync);
        Main.TagsRequested += () => _ = Main.Run(ShowTagsAsync);
        Main.HotNavsRequested += () => _ = Main.Run(ShowHotNavsAsync);
        Main.TransferRequested += () => _ = Main.Run(ShowTransferAsync);
        Main.TimesRequested += () => _ = Main.Run(ShowTimesAsync);
        Main.FilesRequested += () => _ = Main.Run(ShowFilesAsync);
        Main.ChatRequested += () => _ = Main.Run(ShowChatAsync);
        Main.ItemWindowRequested += OpenItemWindowAsync;
        Main.Closing += (_, e) =>
        {
            if (_exiting) return;
            if (_tray.IsVisible && _ready) { e.Cancel = true; Main.Hide(); }
            else { _exiting = true; _desktop.Shutdown(); }
        };
        _tray.ShowMainWindow += (_, _) => Show(Main);
        _tray.ExitApplication += (_, _) => Exit();
        _tray.QuickNotesRequested = () => _ = Main.Run(ShowNotesAsync);
        _tray.SearchRequested = () => _ = Main.Run(ShowSearchAsync);
        _tray.SyncNowRequested = () => _ = Main.Run(async () => { await _workspace.PeerSync.SyncNowAsync(); await UpdateSyncStatusAsync(); });
        _tray.FilesRequested = () => _ = Main.Run(ShowFilesAsync);
        _tray.ChatRequested = () => _ = Main.Run(ShowChatAsync);
        _tray.SettingsRequested = () => _ = Main.Run(ShowSettingsAsync);
        _tray.TodosRequested = () => _ = Main.Run(ShowTodosAsync);
        _tray.NotificationsRequested = () => _ = Main.Run(ShowNotificationsAsync);
        _tray.WeatherRequested = () => _ = Main.Run(ShowWeatherAsync);
        _tray.RecentRequested = () => _ = Main.Run(ShowRecentAsync);
        _tray.OpenItemRequested = link => Main.OpenAsync(link);
        // The macOS app menu's Quit (Cmd+Q) calls TryShutdown; do not let close-to-menu-bar cancel it.
        _desktop.ShutdownRequested += (_, _) => _exiting = true;
        _hotkeys.HotKeyPressed += (_, name) => Dispatcher.UIThread.Post(() =>
            _ = Main.Run(name == SearchHotkey ? ShowSearchAsync : ShowNotesAsync));
        _workspace.PeerSync.StatusChanged += () => Dispatcher.UIThread.Post(() => _ = UpdateSyncStatusAsync());
        _workspace.PeerSync.Manager.Pairing.Changed += () => Dispatcher.UIThread.Post(ShowPairingQuestion);
        var alerts = new MacChatAlerts(_notifications, _process, Path.Combine(Path.GetDirectoryName(_workspace.DatabasePath)!, "chat-sounds"));
        alerts.Opened += conversation => Dispatcher.UIThread.Post(() => _ = Main.Run(() => AppearChatAsync(conversation)));
        alerts.WaitingChanged += count => Dispatcher.UIThread.Post(() => { if (!_exiting) _signal.Show(count); });
        _workspace.Files.Alerts.Output = alerts;
        if (_workspace.Files.Chat is { } chat) chat.Changed += () => Dispatcher.UIThread.Post(ShowUnread);
        _syncClock.Tick += (_, _) => _ = UpdateSyncStatusAsync(); // Keeps "3 min ago" current.
        _workspace.Changed += OnWorkspaceChanged;
    }

    public async Task InitializeAsync()
    {
        try
        {
            await _workspace.InitializeAsync();
            var preferences = await _workspace.ReadPreferencesAsync();
            // The icon comes first: after a start at login it is all there is to see, so nothing below may delay it.
            _tray.Initialize("WorkOps");
            ShowUnread();
            if (preferences.TrayEnabled) _tray.Show();
            try { _login.RepairIfMoved(); }
            catch (Exception) { /* Only the next login depends on it; Settings reports problems when it is changed. */ }
            await Main.RefreshAsync();
            await ApplyAsync(preferences, startup: true);
            try { await _workspace.PeerSync.RestoreAsync(); }
            catch (Exception ex) { Main.Status.Text = "LAN sync could not start: " + ex.Message; }
            try { await _workspace.Files.StartAsync(); }
            catch (Exception ex) { Main.Status.Text = "File sharing could not start: " + ex.Message; }
            _workspace.StartReminders();
            await UpdateSyncStatusAsync();
            _syncClock.Start();
            _ready = true;
            // Without a menu bar icon there would be no way back to a hidden window.
            if (StartHidden && !preferences.TrayEnabled) ShowMain();
            _ = ShowNextShareAsync(); // Anything shared while WorkOps was starting.
            if (!StartHidden) await OfferSampleDataAsync();
            await OpenAtLaunchAsync();
        }
        catch (Exception)
        {
            // Started at login there is no window, and maybe no icon yet: show the window, which says what went wrong.
            if (StartHidden) ShowMain();
            throw;
        }
        finally
        {
            // A startup failure is reported in the status line; it must never leave the whole window disabled.
            Main.IsEnabled = true;
        }
    }
    public void ShowMain() => Show(Main);

    /// <summary>Once per library, like Windows: offer Mac sample items (they open Mac apps and folders).</summary>
    private async Task OfferSampleDataAsync()
    {
        if (!await _workspace.TakeSampleDataOfferAsync()) return;
        var ask = new ConfirmWindow("Add sample items?",
            "A few example links and to-dos show what WorkOps can do on your Mac: a Finder folder, Calculator, a web page, a note. You can delete the Sample Data folder any time.",
            confirm: "Add samples", cancel: "No thanks", windowTitle: "Welcome to WorkOps");
        ask.ApplyAppearance(await _workspace.ReadPreferencesAsync());
        if (await ask.ShowDialog<bool>(Main)) await _workspace.AddMacSampleDataAsync();
    }

    /// <summary>A page or file shared from another app; asked about one at a time once WorkOps is ready.</summary>
    public void EnqueueShare(ShareRequest request) => Dispatcher.UIThread.Post(() =>
    {
        if (_shares.Count < 20) _shares.Enqueue(request);
        _ = ShowNextShareAsync();
    });

    private async Task ShowNextShareAsync()
    {
        if (!_ready || _sharing || _shares.Count == 0) return;
        _sharing = true;
        var request = _shares.Dequeue();
        var window = new ShareWindow(_workspace, request);
        window.Closed += (_, _) =>
        {
            _sharing = false;
            if (window.Saved is { } saved) Main.Status.Text = $"Saved “{saved.Name}” to WorkOps.";
            _ = ShowNextShareAsync();
        };
        try
        {
            window.ApplyAppearance(await _workspace.ReadPreferencesAsync());
            await window.Run(window.LoadAsync);
            Show(window);
        }
        catch (Exception ex) { _sharing = false; Main.Status.Text = "Could not show Save to WorkOps: " + ex.Message; }
    }

    private LanPairingWindow? _pairing;

    /// <summary>Another device asks to pair: show its code here, whatever WorkOps window is open.</summary>
    private void ShowPairingQuestion()
    {
        var manager = _workspace.PeerSync.Manager;
        var current = _exiting ? null : manager.Pairing.Current;
        if (_pairing != null && _pairing.Request.Id != current?.Id) _pairing.Withdraw();
        if (current == null || _pairing?.Request.Id == current.Id) return;
        var window = _pairing = new LanPairingWindow(manager, current);
        // Requests expire without an event when nobody answers.
        var expiry = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        expiry.Tick += (_, _) => { if (manager.Pairing.Current?.Id != current.Id) window.Withdraw(); };
        window.Closed += (_, _) => { expiry.Stop(); if (_pairing == window) _pairing = null; };
        expiry.Start();
        Show(window);
    }

    /// <summary>The menu bar's sync light and "last synced" line, from the LAN sync state.</summary>
    public async Task UpdateSyncStatusAsync()
    {
        try
        {
            var sync = _workspace.PeerSync;
            // Sync is on demand: after a few days without one, say so (at most once a day).
            if (_ready && await sync.Client.TakeReminderAsync(DateTime.UtcNow) is { } reminder) _notifications.ShowReminder("LAN sync", reminder);
            var sharing = !sync.IsPaired && (await sync.GetInfoAsync()).Running;
            _tray.SetSyncStatus(Sync.SyncStatusDisplay.For(sync.IsPaired, sharing, sync.Status, sync.LastSync, DateTime.UtcNow), sync.IsPaired);
        }
        catch (Exception) { /* Status is informational; the next tick tries again. */ }
    }

    /// <summary>The global search box (shortcut or menu bar), reused so it appears instantly.</summary>
    public async Task ShowSearchAsync()
    {
        if (_search == null)
            _search = new SearchWindow(_workspace, async link =>
            {
                if (link.Type == LinkType.Folder) ShowMain();
                await Main.OpenAsync(link);
            });
        _search.ApplyAppearance(await _workspace.ReadPreferencesAsync());
        await _search.PrepareAsync();
        Show(_search);
        _search.Query.Focus();
    }

    /// <summary>
    /// Items marked "Open when WorkOps starts" (the shared start-with-Windows flag) open after launch, and pinned
    /// sticky notes come back on screen, as on Windows. One failure never stops the rest.
    /// </summary>
    private async Task OpenAtLaunchAsync()
    {
        var library = await _workspace.ReadLibraryAsync();
        var failed = 0;
        foreach (var link in library.Where(l => (l.IsWinStartEnabled || (l.Type == LinkType.StickyNote && l.StickyNotePinned))
                     && l.Type != LinkType.Folder && Platform.MacLinkOpener.SupportedTypes.Contains(l.Type)).Take(20))
        {
            try { await Main.OpenAsync(link); }
            catch (Exception) { failed++; }
        }
        if (failed > 0) Main.Status.Text = $"{failed} item(s) set to open at launch could not be opened on this Mac.";
    }

    /// <summary>Notes and sticky notes, whiteboards, spreadsheets and web services each get one window per item.</summary>
    public async Task OpenItemWindowAsync(Link link)
    {
        if (link.Type == LinkType.Whiteboard) { await OpenWhiteboardAsync(link); return; }
        if (_itemWindows.TryGetValue(link.Id, out var open)) { Show(open); return; }
        var fresh = await _workspace.ReadItemAsync(link.Id) ?? throw new InvalidOperationException("This item no longer exists.");
        GlassWindow window = fresh.Type switch
        {
            LinkType.Notes or LinkType.StickyNote => new NoteWindow(_workspace, fresh),
            LinkType.Spreadsheet => new SpreadsheetWindow(_workspace, fresh),
            LinkType.WebService => new WebServiceWindow(_workspace, fresh),
            _ => throw new InvalidOperationException("This item has no window.")
        };
        window.ApplyAppearance(await _workspace.ReadPreferencesAsync());
        _itemWindows[link.Id] = window;
        window.Closed += (_, _) => _itemWindows.Remove(link.Id);
        Show(window);
        if (window is SpreadsheetWindow sheet) await sheet.Run(sheet.LoadAsync);
    }

    /// <summary>Whiteboards open in the default browser with the same Excalidraw editor as Windows, served by WorkOps on 127.0.0.1.</summary>
    private async Task OpenWhiteboardAsync(Link link)
    {
        _boards ??= new MacBoardServer(_workspace, async id =>
        {
            if (await _workspace.ReadItemAsync(id) is { } target) await Dispatcher.UIThread.InvokeAsync(() => Main.OpenAsync(target));
        });
        await _boards.StartAsync();
        var result = await _process.RunAsync("/usr/bin/open", [_boards.BoardUrl(link.Id)]);
        if (result.ExitCode != 0) throw new IOException("macOS could not open the whiteboard in your browser.");
        Main.Status.Text = $"Opened “{link.Name}” in your browser. Keep WorkOps open while you draw; it saves automatically.";
    }

    private async Task<T> ShowToolAsync<T>(T? existing, Func<T> create, Action<T?> set, Func<T, Task>? refresh = null) where T : GlassWindow
    {
        var window = existing;
        if (window == null)
        {
            window = create();
            window.Closed += (_, _) => set(null);
            set(window);
        }
        window.ApplyAppearance(await _workspace.ReadPreferencesAsync());
        Show(window);
        if (refresh != null) await window.Run(() => refresh(window));
        return window;
    }
    public Task ShowTagsAsync() => ShowToolAsync(_tags, () => new TagsWindow(_workspace), w => _tags = w, w => w.RefreshAsync());
    public Task ShowHotNavsAsync() => ShowToolAsync(_hotNavs, () => new HotNavsWindow(_workspace), w => _hotNavs = w, w => w.RefreshAsync());
    public Task ShowTimesAsync() => ShowToolAsync(_times, () => new TimesWindow(_workspace), w => _times = w, w => w.RefreshAsync());
    /// <summary>Share files between paired computers.</summary>
    public Task ShowFilesAsync() => ShowToolAsync(_files, () => new FileShareWindow(_workspace.Files, _workspace.RevealAsync), w => _files = w);
    /// <summary>The chat between paired computers.</summary>
    public Task ShowChatAsync() => ShowToolAsync(_chat, NewChat, w => _chat = w);
    private ComputerChatWindow NewChat() => new(_workspace.Files, _workspace.RevealAsync, _workspace.OpenReceivedAsync);
    /// <summary>A message came: a closed chat shows itself with the conversation, above the other windows but without taking the keyboard.</summary>
    public async Task AppearChatAsync(string conversation)
    {
        if (_chat != null || _exiting) return;
        var window = _chat = NewChat(); window.Closed += (_, _) => _chat = null;
        window.Show(conversation); window.ApplyAppearance(await _workspace.ReadPreferencesAsync());
        if (_chat != window || window.IsVisible) return; // Opened by hand in the meantime.
        window.ShowActivated = false; window.Show(); _dock.Raise(window);
    }
    private void ShowUnread()
    {
        try { Main.ShowUnread(_workspace.Files.Chat?.Unread() ?? 0); }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException) { } // Only a number.
    }
    public async Task ShowTransferAsync()
    {
        var folder = await _workspace.ReadSettingAsync("BackupFolder");
        await ShowToolAsync(_transfer, () => new TransferWindow(_workspace, folder), w => _transfer = w);
    }
    private void OnWorkspaceChanged(object? sender, EventArgs e)
    {
        Dispatcher.UIThread.Post(() => _ = Main.Run(async () =>
        {
            await Main.RefreshAsync();
            var library = await _workspace.ReadLibraryAsync();
            _tray.RefreshMenu(await _workspace.ReadHotNavsAsync(), library);
            RefreshNoteWindows(library);
        }));
    }

    /// <summary>Open notes follow changes saved elsewhere (the editor, LAN sync) and close when their item is deleted.</summary>
    private void RefreshNoteWindows(IReadOnlyList<Link> library)
    {
        var byId = library.ToDictionary(l => l.Id);
        foreach (var (id, window) in _itemWindows.ToArray())
        {
            if (window is not NoteWindow note) continue;
            if (byId.TryGetValue(id, out var link)) note.ApplyExternal(link);
            else note.Close();
        }
    }
    private static void Show(Window window) { window.Show(); window.Activate(); }
    public async Task ShowNotesAsync()
    {
        if (_notes == null)
        {
            _notes = new(_workspace);
            _notes.SetExpanded(await _workspace.ReadSettingAsync("QuickNotes.Expanded") != "false");
            _notes.Closing += (_, e) =>
            {
                if (_exiting) return;
                e.Cancel = true; _notes.Hide(); // Preserve an unsaved draft.
            };
        }
        _notes.ApplyAppearance(await _workspace.ReadPreferencesAsync());
        Show(_notes); _notes.FocusEditor();
    }
    public async Task ShowWeatherAsync()
    {
        if (_weather == null) { _weather = new(_workspace); _weather.Closed += (_, _) => _weather = null; }
        _weather.ApplyAppearance(await _workspace.ReadPreferencesAsync());
        Show(_weather); await _weather.Run(_weather.RefreshAsync);
    }
    public async Task ShowRecentAsync()
    {
        if (_recent == null)
        {
            _recent = new(_workspace, new RecentItemsService(new MacRecentItemsSource(_process)), _process);
            _recent.Closed += (_, _) => _recent = null;
        }
        _recent.ApplyAppearance(await _workspace.ReadPreferencesAsync());
        Show(_recent); await _recent.Run(_recent.RefreshAsync);
    }
    public async Task ShowTodosAsync()
    {
        if (_todos == null) { _todos = new(_workspace); _todos.Closed += (_, _) => _todos = null; }
        _todos.ApplyAppearance(await _workspace.ReadPreferencesAsync());
        Show(_todos); await _todos.Run(_todos.RefreshAsync);
    }
    public async Task ShowNotificationsAsync()
    {
        if (_history == null) { _history = new(_workspace); _history.Closed += (_, _) => _history = null; }
        _history.ApplyAppearance(await _workspace.ReadPreferencesAsync());
        Show(_history); await _history.Run(_history.RefreshAsync);
    }
    public async Task ShowSettingsAsync()
    {
        if (_settings != null) { Show(_settings); return; }
        var current = await _workspace.ReadPreferencesAsync();
        _settings = new(_workspace, current, SavePreferencesAsync, PreviewAppearance, _workspace.SaveAppearanceAsync, loginItem: _login);
        _settings.Closed += (_, _) => _settings = null;
        _settings.ApplyAppearance(current); Show(_settings);
    }
    private async Task SavePreferencesAsync(MacPreferences preferences)
    {
        // Validate and register first. Registration failure leaves the old shortcut/settings intact.
        if (!MacShortcut.TryParse(preferences.Shortcut, out var shortcut))
            throw new ArgumentException("Use a valid shortcut such as Cmd+Option+N.");
        if (!MacShortcut.TryParse(preferences.SearchShortcut, out var search))
            throw new ArgumentException("Use a valid search shortcut such as Cmd+Shift+Space.");
        if (shortcut == search) throw new ArgumentException("Quick Notes and Search need different shortcuts.");
        var previous = await _workspace.ReadPreferencesAsync();
        void Restore()
        {
            if (MacShortcut.TryParse(previous.Shortcut, out var old)) _hotkeys.RegisterHotKey(QuickNotesHotkey, old!.Key, old.Modifiers);
            if (MacShortcut.TryParse(previous.SearchShortcut, out var oldSearch)) _hotkeys.RegisterHotKey(SearchHotkey, oldSearch!.Key, oldSearch.Modifiers);
        }
        if (!_hotkeys.RegisterHotKey(QuickNotesHotkey, shortcut!.Key, shortcut.Modifiers))
            throw new InvalidOperationException("That Quick Notes shortcut is unavailable. Choose another combination.");
        if (!_hotkeys.RegisterHotKey(SearchHotkey, search!.Key, search.Modifiers))
        {
            Restore();
            throw new InvalidOperationException("That search shortcut is unavailable. Choose another combination.");
        }
        try { await _workspace.SavePreferencesAsync(preferences); }
        catch { Restore(); throw; }
        await ApplyAsync(preferences);
    }
    /// <summary>Live Settings preview: every open window, including hidden widgets and editors.</summary>
    private void PreviewAppearance(MacPreferences preferences)
    {
        Main.ApplyAppearance(preferences); _notes?.ApplyAppearance(preferences);
        _weather?.ApplyAppearance(preferences); _recent?.ApplyAppearance(preferences);
        _settings?.ApplyAppearance(preferences);
        _todos?.ApplyAppearance(preferences); _history?.ApplyAppearance(preferences);
        _tags?.ApplyAppearance(preferences); _hotNavs?.ApplyAppearance(preferences);
        _transfer?.ApplyAppearance(preferences); _times?.ApplyAppearance(preferences); _files?.ApplyAppearance(preferences); _chat?.ApplyAppearance(preferences);
        GlassWindow.ApplyAppearanceTo(_desktop.Windows, preferences);
    }
    private async Task ApplyAsync(MacPreferences preferences, bool startup = false)
    {
        PreviewAppearance(preferences);
        if (startup && MacShortcut.TryParse(preferences.Shortcut, out var shortcut) &&
            !_hotkeys.RegisterHotKey(QuickNotesHotkey, shortcut!.Key, shortcut.Modifiers))
            Main.Status.Text = "Quick Notes shortcut unavailable. Choose another in Settings.";
        if (startup && MacShortcut.TryParse(preferences.SearchShortcut, out var searchKey) &&
            !_hotkeys.RegisterHotKey(SearchHotkey, searchKey!.Key, searchKey.Modifiers))
            Main.Status.Text = "Search shortcut unavailable. Choose another in Settings.";
        _tray.RefreshMenu(await _workspace.ReadHotNavsAsync(), await _workspace.ReadLibraryAsync());
        if (preferences.TrayEnabled) _tray.Show(); else _tray.Hide();
        if (preferences.WeatherEnabled) await ShowWeatherAsync(); else _weather?.Hide();
        if (preferences.RecentEnabled) await ShowRecentAsync(); else _recent?.Hide();
    }
    private void Exit() { _exiting = true; _desktop.Shutdown(); }
    public void Dispose()
    {
        _exiting = true; _syncClock.Stop(); _workspace.Changed -= OnWorkspaceChanged;
        _overlay?.Close();
        _hotkeys.Dispose(); _signal.Dispose(); _tray.Dispose(); _notifications.Dispose();
        // Stop the local whiteboard server off the UI thread so its shutdown can never wait on the dispatcher.
        if (_boards is { } boards) Task.Run(() => boards.DisposeAsync().AsTask()).Wait(TimeSpan.FromSeconds(3));
        _workspace.Dispose();
    }
}
