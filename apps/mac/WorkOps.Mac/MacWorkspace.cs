using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;
using WinWork.Data;
using WinWork.Data.Repositories;
using WinWork.Models;
using WorkOps.Mac.Platform;
using WorkOps.Mac.Sync;
using WinWork.Core.PeerSync;
using WinWork.Core.FileSharing;
using WinWork.Core.Utils;

namespace WorkOps.Mac;

public sealed record LinkDraft(int Id, int? ParentId, string Name, LinkType Type,
    string Url, string Notes, string Tags);
public sealed record MacPreferences(int Opacity, string BackgroundColor, string Shortcut,
    string City, string Unit, bool IncludeWebsites, bool TrayEnabled,
    bool WeatherEnabled, bool RecentEnabled, string TerminalApp = MacTerminalLauncher.DefaultTerminalApp,
    string SearchShortcut = MacPreferences.DefaultSearchShortcut)
{
    /// <summary>Global search box; Windows uses Ctrl+Shift+W, but Cmd+Shift+W closes windows in most Mac apps.</summary>
    public const string DefaultSearchShortcut = "Cmd+Shift+Space";
}

/// <summary>Short-lived EF scopes, serialized writes and the same Core services/schema as Windows.</summary>
public sealed partial class MacWorkspace : IDisposable
{
    private readonly ServiceProvider _services;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(15) };
    public string DatabasePath { get; }
    public MacPeerSync PeerSync { get; }
    public FileShareService Files { get; }
    public MacNotifications Toasts { get; }
    private readonly ReminderService _reminders;
    public event EventHandler? Changed;

    private readonly IMacProcess _process;
    public MacWorkspace(string databasePath, IMacProcess process)
    {
        DatabasePath = databasePath; _process = process;
        var services = new ServiceCollection();
        services.AddWinWorkDatabase(new SqliteConnectionStringBuilder { DataSource = databasePath }.ToString());
        // Register only portable core-set services and opt-in LAN sync.
        services.AddSingleton(process);
        services.AddSingleton<IToastService, MacNotifications>();
        services.AddScoped<INotificationRepository, NotificationRepository>();
        services.AddScoped<INotificationService, NotificationService>();
        services.AddSingleton<ReminderService>();
        services.AddSingleton<MacTerminalLauncher>();
        services.AddScoped<ILinkOpenerService>(p => new MacLinkOpener(process, p.GetRequiredService<MacTerminalLauncher>(),
            p.GetRequiredService<ILinkRepository>(), p.GetRequiredService<ISettingsService>(), p.GetRequiredService<ISecretStorage>()));
        services.AddScoped<ILinkService, LinkService>();
        services.AddScoped<ITagService, TagService>();
        services.AddScoped<ISettingsService, SettingsService>();
        services.AddScoped<IHotNavService, HotNavService>();
        services.AddScoped<QuickNoteService>();
        services.AddScoped<ISyncTrackingRepository, SyncTrackingRepository>();
        services.AddSingleton<IDataChangeNotifier, DataChangeNotifier>();
        services.AddSingleton<ISecretStorage>(new MacSecretStorage(process));
        services.AddSingleton(new MacPeerConfiguration(databasePath + ".peer.json"));
        services.AddSingleton<IStorageConfiguration>(p => p.GetRequiredService<MacPeerConfiguration>());
        services.AddSingleton<PeerSyncStore>();
        services.AddSingleton<PeerSyncHost>();
        services.AddSingleton<PeerSyncManager>();
        services.AddSingleton<PeerDiscoveryService>();
        services.AddSingleton<PeerSyncClient>();
        services.AddSingleton(FileSharePaths.Default(databasePath + ".files"));
        services.AddSingleton<FileShareService>();
        services.AddSingleton<MacPeerSync>();
        _services = services.BuildServiceProvider();
        PeerSync = _services.GetRequiredService<MacPeerSync>();
        Files = _services.GetRequiredService<FileShareService>(); // Before sharing starts, so its routes are there.
        Toasts = (MacNotifications)_services.GetRequiredService<IToastService>();
        _reminders = _services.GetRequiredService<ReminderService>();
        PeerSync.DataChanged += () => Changed?.Invoke(this, EventArgs.Empty);
    }

    public Task InitializeAsync() => WithScope(async provider =>
    {
        var directory = Path.GetDirectoryName(DatabasePath);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        var db = provider.GetRequiredService<WinWorkDbContext>();
        await db.Database.EnsureCreatedAsync();
        var result = await DatabaseConfiguration.EnsureSchemaUpdatesAsync(db);
        if (result.HasFailures) throw new IOException("The WorkOps database schema could not be initialized.");
        // Seeded Windows Hot Nav folders become Mac folders, unless this library already syncs with another
        // device (paired, or has ever shared on the LAN), where those rows are shared with Windows.
        var peer = provider.GetRequiredService<MacPeerConfiguration>();
        var unreadable = false;
        try { await peer.LoadAsync(); }
        catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException) { unreadable = true; } // LAN sync reports it later.
        var settings = provider.GetRequiredService<ISettingsService>();
        var synced = unreadable || peer.UsePeerSync || await db.SyncTrackingEntries.AnyAsync() ||
            !string.IsNullOrEmpty(await settings.GetSettingAsync("PeerSync.InstanceId"));
        await MacFirstRun.ApplyAsync(db, synced);
        return true;
    });

    /// <summary>
    /// Whether to offer Mac sample items: once per library, shared with Windows (so a library that already
    /// got the Windows samples, or declined them, is not asked again). Marks the offer as made.
    /// </summary>
    public Task<bool> TakeSampleDataOfferAsync() => WithScope(async provider =>
    {
        var settings = provider.GetRequiredService<ISettingsService>();
        if (await settings.GetSettingAsync<bool>(MacFirstRun.SamplePromptSetting) == true) return false;
        await settings.SetSettingAsync(MacFirstRun.SamplePromptSetting, true);
        return true;
    });

    /// <summary>Adds the "Sample Data" folder with Mac examples (Finder folder, Calculator.app, a web link, a note, to-dos).</summary>
    public async Task AddMacSampleDataAsync()
    {
        await WithScope(async provider =>
        {
            await new SampleDataSeedService(provider.GetRequiredService<ILinkService>(), provider.GetRequiredService<ITagService>(),
                SamplePlatform.Mac).SeedAsync();
            return true;
        });
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private async Task<T> WithScope<T>(Func<IServiceProvider, Task<T>> operation)
    {
        await _gate.WaitAsync();
        try
        {
            using var scope = _services.CreateScope();
            return await operation(scope.ServiceProvider);
        }
        finally { _gate.Release(); }
    }

    public void StartReminders() => _reminders.Start();

    public Task<Link> SaveTodoAsync(int id, string name, string? status, DateTime? dueUtc,
        int? priority, string description, bool remind, int interval, int notificationType) => WithScope(async provider =>
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Enter a task title.");
        if (priority is < 1 || interval < 1 || notificationType is < 0 or > 3)
            throw new ArgumentException("Priority and reminder interval must be positive.");
        var service = provider.GetRequiredService<ILinkService>();
        var link = id == 0 ? new Link { Type = LinkType.ToDo } :
            await service.GetLinkAsync(id) ?? throw new InvalidOperationException("Task no longer exists.");
        if (link.Type != LinkType.ToDo) throw new ArgumentException("This item is not a to-do.");
        link.Name = name.Trim(); link.Status = ToDoStatus.Normalize(status); link.StartAt = dueUtc;
        link.Priority = priority; link.Description = description;
        link.EnableReminder = remind; link.MinutesInterval = interval; link.NotificationType = notificationType;
        var result = id == 0 ? await service.CreateLinkAsync(link) : await service.UpdateLinkAsync(link);
        Changed?.Invoke(this, EventArgs.Empty);
        return result;
    });

    public Task SetTodoStatusAsync(int id, string status) => WithScope(async provider =>
    {
        var service = provider.GetRequiredService<ILinkService>();
        var link = await service.GetLinkAsync(id) ?? throw new InvalidOperationException("Task no longer exists.");
        if (link.Type != LinkType.ToDo) throw new ArgumentException("This item is not a to-do.");
        link.Status = ToDoStatus.Normalize(status);
        await service.UpdateLinkAsync(link);
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    });

    public Task<int> AddTodosAsync(string text) => WithScope(async provider =>
    {
        var names = text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (names.Length == 0 || names.Length > 200)
            throw new ArgumentException("Enter between 1 and 200 task titles, one per line.");
        var db = provider.GetRequiredService<WinWorkDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var service = provider.GetRequiredService<ILinkService>();
        foreach (var name in names)
            await service.CreateLinkAsync(new Link { Name = name, Type = LinkType.ToDo, Status = "Not Started" });
        await transaction.CommitAsync();
        Changed?.Invoke(this, EventArgs.Empty);
        return names.Length;
    });

    public Task<Notification[]> ReadNotificationsAsync() => WithScope(async provider =>
        (await provider.GetRequiredService<INotificationService>().GetRecentAsync(200)).ToArray());
    public Task<int> ReadUnreadCountAsync() => WithScope(provider =>
        provider.GetRequiredService<INotificationService>().GetUnreadCountAsync());
    public Task UpdateNotificationsAsync(int? id = null, bool delete = false) => WithScope(async provider =>
    {
        var service = provider.GetRequiredService<INotificationService>();
        if (delete) { if (id.HasValue) await service.DeleteAsync(id.Value); else await service.ClearAsync(); }
        else { if (id.HasValue) await service.MarkReadAsync(id.Value); else await service.MarkAllReadAsync(); }
        return true;
    });

    /// <summary>Persists history through the shared service, then uses the same native adapter as ReminderService.</summary>
    public Task NotifyAsync(string title, string message, int type) => WithScope(async provider =>
    {
        await provider.GetRequiredService<INotificationService>().LogAsync(title, message, type);
        Toasts.ShowReminder(title, message, type);
        return true;
    });

    public Task<IReadOnlyList<Link>> ReadLibraryAsync() => WithScope(async provider =>
        await provider.GetRequiredService<ILinkService>().GetAllLinksFlatAsync());

    public async Task<Link> SaveLinkAsync(LinkDraft draft)
    {
        if (!MacLinkOpener.SupportedTypes.Contains(draft.Type)) throw new ArgumentException("Unsupported link type.");
        var names = ParseTags(draft.Tags);
        var saved = await WithScope(async provider =>
        {
            var db = provider.GetRequiredService<WinWorkDbContext>();
            await using var transaction = await db.Database.BeginTransactionAsync();
            var links = provider.GetRequiredService<ILinkService>();
            var tags = provider.GetRequiredService<ITagService>();
            var link = draft.Id == 0 ? new Link { ParentId = draft.ParentId,
                SortOrder = await links.GetMaxSortOrderAsync(draft.ParentId) + 1 }
                : await links.GetLinkAsync(draft.Id) ?? throw new KeyNotFoundException("Link no longer exists.");
            link.Name = draft.Name.Trim();
            link.Url = draft.Url.Trim();
            link.Type = draft.Type;
            // Preserve Windows rich-text payloads; Mac only edits their other fields.
            if (!IsRichNote(link.Notes))
            {
                link.Notes = draft.Notes;
                link.NotesSearchText = draft.Notes;
            }
            link = draft.Id == 0 ? await links.CreateLinkAsync(link) : await links.UpdateLinkAsync(link);
            foreach (var old in (await tags.GetTagsForLinkAsync(link.Id)).ToArray())
                if (!names.Contains(old.Name, StringComparer.OrdinalIgnoreCase))
                    await tags.RemoveTagFromLinkAsync(link.Id, old.Id);
            foreach (var name in names)
            {
                var tag = await tags.GetTagByNameAsync(name) ??
                    await tags.CreateTagAsync(new Tag { Name = name, Color = "#60A5FA" });
                await tags.AddTagToLinkAsync(link.Id, tag.Id);
            }
            await transaction.CommitAsync();
            return link;
        });
        Changed?.Invoke(this, EventArgs.Empty);
        return saved;
    }

    /// <summary>
    /// Moves an item through the shared LinkService (which rejects folder-into-descendant moves).
    /// A null sort order appends after the target parent's last child, as the Windows tree does.
    /// </summary>
    public async Task MoveAsync(int id, int? parentId, int? sortOrder = null)
    {
        var moved = await WithScope(async provider =>
        {
            var links = provider.GetRequiredService<ILinkService>();
            return await links.MoveLinkAsync(id, parentId, sortOrder ?? await links.GetMaxSortOrderAsync(parentId) + 1);
        });
        if (!moved) throw new KeyNotFoundException("That item no longer exists.");
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Remembers a folder's expanded state in the shared Link.IsExpanded column (the Windows tree reads it too).
    /// Only that column is written so expanding does not change the item's "Updated" time. No Changed event:
    /// expanding must not rebuild open windows.
    /// </summary>
    public Task SetExpandedAsync(int id, bool expanded) => WithScope(async provider =>
        await provider.GetRequiredService<WinWorkDbContext>().Links.Where(l => l.Id == id)
            .ExecuteUpdateAsync(set => set.SetProperty(l => l.IsExpanded, expanded)));

    public async Task DeleteAsync(int id)
    {
        await WithScope(provider => provider.GetRequiredService<ILinkService>().DeleteLinkAsync(id));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public async Task<Link> SaveQuickNoteAsync(string content)
    {
        var result = await WithScope(provider => provider.GetRequiredService<QuickNoteService>().SaveAsync(content));
        Changed?.Invoke(this, EventArgs.Empty);
        return result;
    }

    /// <summary>Opens an item; returns a status line when opening did more than open (for example, copied a password).</summary>
    public Task<string?> OpenAsync(Link link) => WithScope(async provider =>
    {
        var opener = provider.GetRequiredService<ILinkOpenerService>();
        if (!await opener.OpenAsync(link)) throw new InvalidOperationException("Unable to open this item.");
        await provider.GetRequiredService<ILinkService>().UpdateAccessInfoAsync(link.Id);
        return (opener as MacLinkOpener)?.Notice;
    });

    public Task<MacPreferences> ReadPreferencesAsync() => WithScope(async provider =>
    {
        var settings = provider.GetRequiredService<ISettingsService>();
        return new MacPreferences(await settings.GetBackgroundOpacityAsync(),
            await settings.GetBackgroundColorAsync(),
            await settings.GetSettingAsync("Mac.Hotkey.QuickNotes") ?? "Cmd+Option+N",
            await settings.GetSettingAsync("Weather.City") ?? "",
            await settings.GetSettingAsync("Weather.Unit") ?? "C",
            await settings.GetSettingAsync<bool>("RecentItems.IncludeWebsites") ?? false,
            await settings.GetSettingAsync<bool>("Mac.Tray.Enabled") ?? true,
            await settings.GetSettingAsync<bool>("Mac.Weather.Enabled") ?? false,
            await settings.GetSettingAsync<bool>("Mac.RecentItems.Enabled") ?? false,
            await settings.GetSettingAsync(MacLinkOpener.TerminalAppSetting) is { Length: > 0 } app ? app : MacTerminalLauncher.DefaultTerminalApp,
            await settings.GetSettingAsync("Mac.Hotkey.Search") is { Length: > 0 } search ? search : MacPreferences.DefaultSearchShortcut);
    });

    public async Task SavePreferencesAsync(MacPreferences value)
    {
        if (!MacShortcut.TryParse(value.SearchShortcut, out var search))
            throw new ArgumentException("Use a valid search shortcut such as Cmd+Shift+Space.");
        if (MacShortcut.TryParse(value.Shortcut, out var notes) && notes == search)
            throw new ArgumentException("Quick Notes and Search need different shortcuts.");
        if (value.Opacity is < MacAppearance.MinOpacity or > MacAppearance.MaxOpacity || !MacShortcut.TryParse(value.Shortcut, out _) ||
            value.Unit is not ("C" or "F") ||
            !MacAppearance.TryNormalizeColor(value.BackgroundColor, out var backgroundColor))
            throw new ArgumentException("Check opacity (10–100), background hex color, shortcut and temperature unit.");
        if (!IsValidTerminalApp(value.TerminalApp))
            throw new ArgumentException("Enter a terminal app name such as Terminal, iTerm or Ghostty, or the full path of the .app.");
        value = value with { BackgroundColor = backgroundColor };
        await WithScope(async provider =>
        {
            var db = provider.GetRequiredService<WinWorkDbContext>();
            await using var transaction = await db.Database.BeginTransactionAsync();
            var settings = provider.GetRequiredService<ISettingsService>();
            if (!await settings.SetBackgroundOpacityAsync(value.Opacity) ||
                !await settings.SetBackgroundColorAsync(value.BackgroundColor) ||
                !await settings.SetSettingAsync("Mac.Hotkey.QuickNotes", value.Shortcut) ||
                !await settings.SetSettingAsync("Mac.Hotkey.Search", value.SearchShortcut) ||
                !await settings.SetSettingAsync("Weather.City", value.City.Trim()) ||
                !await settings.SetSettingAsync("Weather.Unit", value.Unit) ||
                !await settings.SetSettingAsync("RecentItems.IncludeWebsites", value.IncludeWebsites) ||
                !await settings.SetSettingAsync("Mac.Tray.Enabled", value.TrayEnabled) ||
                !await settings.SetSettingAsync("Mac.Weather.Enabled", value.WeatherEnabled) ||
                !await settings.SetSettingAsync("Mac.RecentItems.Enabled", value.RecentEnabled) ||
                !await settings.SetSettingAsync(MacLinkOpener.TerminalAppSetting, value.TerminalApp.Trim()))
                throw new IOException("Settings could not be saved.");
            await transaction.CommitAsync();
            return true;
        });
    }

    /// <summary>
    /// Saves only window transparency and background colour (the shared BackgroundOpacity/BackgroundColor
    /// keys Windows uses), atomically. Called by the live Settings controls.
    /// </summary>
    public async Task SaveAppearanceAsync(int opacity, string color)
    {
        if (opacity is < MacAppearance.MinOpacity or > MacAppearance.MaxOpacity)
            throw new ArgumentOutOfRangeException(nameof(opacity), "Transparency must be 10–100%.");
        if (!MacAppearance.TryNormalizeColor(color, out var normalized))
            throw new ArgumentException("Use a #RRGGBB or #AARRGGBB background color.", nameof(color));
        await WithScope(async provider =>
        {
            var db = provider.GetRequiredService<WinWorkDbContext>();
            await using var transaction = await db.Database.BeginTransactionAsync();
            var settings = provider.GetRequiredService<ISettingsService>();
            if (!await settings.SetBackgroundOpacityAsync(opacity) || !await settings.SetBackgroundColorAsync(normalized))
                throw new IOException("Appearance could not be saved.");
            await transaction.CommitAsync();
            return true;
        });
    }

    public Task<string> ReadSettingAsync(string key) => WithScope(async provider =>
        await provider.GetRequiredService<ISettingsService>().GetSettingAsync(key) ?? "");
    public Task SetSettingAsync(string key, string value) => WithScope(async provider =>
    {
        if (!await provider.GetRequiredService<ISettingsService>().SetSettingAsync(key, value))
            throw new IOException("Setting could not be saved.");
        return true;
    });
    public Task<WeatherForecast?> ReadWeatherAsync(string city) => WithScope(provider =>
        new WeatherService(_http, provider.GetRequiredService<ISettingsService>()).GetForecastAsync(city));
    public Task<IReadOnlyList<HotNav>> ReadHotNavsAsync() => WithScope(async provider =>
        (IReadOnlyList<HotNav>)(await provider.GetRequiredService<IHotNavService>().GetAllAsync()).ToArray());

    public async Task AddHotNavAsync(string path)
    {
        if (!Path.IsPathFullyQualified(path) || !Directory.Exists(path))
            throw new ArgumentException("Choose an existing absolute folder path.");
        await WithScope(async provider =>
        {
            await provider.GetRequiredService<IHotNavService>().CreateAsync(new HotNav
            {
                Name = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar)),
                MaxDepth = 8, Roots = [new HotNavRoot { Path = path, SortOrder = 0 }]
            });
            return true;
        });
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>An app name for <c>open -a</c> (letters, digits, spaces, dots, dashes) or an absolute path to a .app.</summary>
    public static bool IsValidTerminalApp(string? value)
    {
        var app = value?.Trim() ?? "";
        if (app.Length is 0 or > 200 || app.StartsWith('-')) return false;
        if (app.StartsWith('/')) return app.EndsWith(".app", StringComparison.OrdinalIgnoreCase) && !app.Contains("..");
        return app.All(ch => char.IsLetterOrDigit(ch) || ch is ' ' or '.' or '-' or '_');
    }

    public static string[] ParseTags(string input)
    {
        var tags = input.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (tags.Any(tag => tag.Length > 100)) throw new ArgumentException("Tags must be 100 characters or fewer.");
        return tags;
    }
    public static bool IsRichNote(string? content) => content?.TrimStart().StartsWith("UEsDB", StringComparison.Ordinal) == true;
    public void Dispose() { _reminders.Stop(); Files.Dispose(); PeerSync.Dispose(); _http.Dispose(); _services.Dispose(); _gate.Dispose(); }
}
