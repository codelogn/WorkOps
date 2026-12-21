using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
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
    private readonly Dictionary<int, Window> _itemWindows = new();
    private MacBoardServer? _boards;
    private bool _ready;
    private bool _exiting;
    public MainWindow Main { get; }

    public MacSession(IClassicDesktopStyleApplicationLifetime desktop, MacWorkspace workspace, IMacProcess process)
    {
        _desktop = desktop; _workspace = workspace; _process = process;
        _notifications = workspace.Toasts;
        _notifications.SetCustomNotificationHandler((title, message) =>
        {
            _overlay?.Close(); _overlay = new NotificationOverlay(title, message); _overlay.Show();
        }); _tray = new(process, _notifications);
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
        _tray.SearchRequested = () => { ShowMain(); Main.FocusSearch(); };
        _tray.SettingsRequested = () => _ = Main.Run(ShowSettingsAsync);
        _tray.TodosRequested = () => _ = Main.Run(ShowTodosAsync);
        _tray.NotificationsRequested = () => _ = Main.Run(ShowNotificationsAsync);
        _tray.WeatherRequested = () => _ = Main.Run(ShowWeatherAsync);
        _tray.RecentRequested = () => _ = Main.Run(ShowRecentAsync);
        _tray.OpenItemRequested = link => Main.OpenAsync(link);
        // The macOS app menu's Quit (Cmd+Q) calls TryShutdown; do not let close-to-menu-bar cancel it.
        _desktop.ShutdownRequested += (_, _) => _exiting = true;
        _hotkeys.HotKeyPressed += (_, _) => Dispatcher.UIThread.Post(() => _ = Main.Run(ShowNotesAsync));
        _workspace.Changed += OnWorkspaceChanged;
    }

    public async Task InitializeAsync()
    {
        try
        {
            await _workspace.InitializeAsync();
            try { await _workspace.PeerSync.RestoreAsync(); }
            catch (Exception ex) { Main.Status.Text = "LAN sync could not start: " + ex.Message; }
            _tray.Initialize("WorkOps");
            var preferences = await _workspace.ReadPreferencesAsync();
            await Main.RefreshAsync();
            await ApplyAsync(preferences, startup: true);
            _workspace.StartReminders();
            _ready = true;
            await OpenAtLaunchAsync();
        }
        finally
        {
            // A startup failure is reported in the status line; it must never leave the whole window disabled.
            Main.IsEnabled = true;
        }
    }
    public void ShowMain() => Show(Main);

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
            _tray.RefreshMenu(await _workspace.ReadHotNavsAsync(), await _workspace.ReadLibraryAsync());
        }));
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
        _settings = new(_workspace, current, SavePreferencesAsync, PreviewAppearance, _workspace.SaveAppearanceAsync);
        _settings.Closed += (_, _) => _settings = null;
        _settings.ApplyAppearance(current); Show(_settings);
    }
    private async Task SavePreferencesAsync(MacPreferences preferences)
    {
        // Validate and register first. Registration failure leaves the old shortcut/settings intact.
        if (!MacShortcut.TryParse(preferences.Shortcut, out var shortcut))
            throw new ArgumentException("Use a valid shortcut such as Cmd+Option+N.");
        var previous = await _workspace.ReadPreferencesAsync();
        if (!_hotkeys.RegisterHotKey("QuickNotes", shortcut!.Key, shortcut.Modifiers))
            throw new InvalidOperationException("That shortcut is unavailable. Choose another combination.");
        try { await _workspace.SavePreferencesAsync(preferences); }
        catch
        {
            if (MacShortcut.TryParse(previous.Shortcut, out var old))
                _hotkeys.RegisterHotKey("QuickNotes", old!.Key, old.Modifiers);
            throw;
        }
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
        _transfer?.ApplyAppearance(preferences); _times?.ApplyAppearance(preferences);
        GlassWindow.ApplyAppearanceTo(_desktop.Windows, preferences);
    }
    private async Task ApplyAsync(MacPreferences preferences, bool startup = false)
    {
        PreviewAppearance(preferences);
        if (startup && MacShortcut.TryParse(preferences.Shortcut, out var shortcut) &&
            !_hotkeys.RegisterHotKey("QuickNotes", shortcut!.Key, shortcut.Modifiers))
            Main.Status.Text = "Quick Notes shortcut unavailable. Choose another in Settings.";
        _tray.RefreshMenu(await _workspace.ReadHotNavsAsync(), await _workspace.ReadLibraryAsync());
        if (preferences.TrayEnabled) _tray.Show(); else _tray.Hide();
        if (preferences.WeatherEnabled) await ShowWeatherAsync(); else _weather?.Hide();
        if (preferences.RecentEnabled) await ShowRecentAsync(); else _recent?.Hide();
    }
    private void Exit() { _exiting = true; _desktop.Shutdown(); }
    public void Dispose()
    {
        _exiting = true; _workspace.Changed -= OnWorkspaceChanged;
        _overlay?.Close();
        _hotkeys.Dispose(); _tray.Dispose(); _notifications.Dispose();
        // Stop the local whiteboard server off the UI thread so its shutdown can never wait on the dispatcher.
        if (_boards is { } boards) Task.Run(() => boards.DisposeAsync().AsTask()).Wait(TimeSpan.FromSeconds(3));
        _workspace.Dispose();
    }
}
