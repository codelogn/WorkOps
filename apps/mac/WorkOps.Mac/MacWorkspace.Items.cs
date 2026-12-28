using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;
using WinWork.Data;
using WinWork.Models;
using WorkOps.Mac.Platform;

namespace WorkOps.Mac;

/// <summary>
/// Every field the Mac editor can change on an item. Fields the Mac form does not show are left as they
/// are on the stored row, so editing on the Mac never drops data the Windows app wrote.
/// </summary>
public sealed class ItemEdit
{
    public int Id { get; set; }
    public int? ParentId { get; set; }
    public string Name { get; set; } = "";
    public LinkType Type { get; set; } = LinkType.WebUrl;
    public string Url { get; set; } = "";
    public string Description { get; set; } = "";
    public string Notes { get; set; } = "";
    public string Tags { get; set; } = "";
    public string? Command { get; set; }
    public string? TerminalType { get; set; }
    public bool IsFavorite { get; set; }
    public bool IsHotclick { get; set; }
    /// <summary>Shared "start with Windows" flag; the Mac app opens these items when it starts.</summary>
    public bool OpenAtLaunch { get; set; }
    public string? FolderOpenTargets { get; set; }
    public string? StickyNoteColor { get; set; }
    public string? StickyNoteFontColor { get; set; }
    public double? StickyNoteFontSize { get; set; }
    public bool StickyNotePinned { get; set; }
    public string? SlideshowConfigJson { get; set; }
    public string? WebServiceConfigJson { get; set; }
    public string? TerminalsConfigJson { get; set; }
    public string? ServerConfigJson { get; set; }
    /// <summary>New password for a Server item; null keeps the stored one, "" removes it.</summary>
    public string? ServerPassword { get; set; }
    // To-do fields (the To-dos window edits these too).
    public string? Status { get; set; }
    public DateTime? StartAtUtc { get; set; }
    public int? Priority { get; set; }
    public bool EnableReminder { get; set; }
    public int MinutesInterval { get; set; } = 30;
    public int NotificationType { get; set; }

    public static ItemEdit From(Link link) => new()
    {
        Id = link.Id, ParentId = link.ParentId, Name = link.Name, Type = link.Type, Url = link.Url ?? "",
        Description = link.Description ?? "", Notes = MacWorkspace.IsRichNote(link.Notes) ? link.NotesSearchText ?? "" : link.Notes ?? "",
        Tags = string.Join(", ", link.LinkTags.Select(t => t.Tag?.Name).Where(n => !string.IsNullOrEmpty(n))),
        Command = link.Command, TerminalType = link.TerminalType, IsFavorite = link.IsFavorite, IsHotclick = link.IsHotclick,
        OpenAtLaunch = link.IsWinStartEnabled, FolderOpenTargets = link.FolderOpenTargets,
        StickyNoteColor = link.StickyNoteColor, StickyNoteFontColor = link.StickyNoteFontColor,
        StickyNoteFontSize = link.StickyNoteFontSize, StickyNotePinned = link.StickyNotePinned,
        SlideshowConfigJson = link.SlideshowConfigJson, WebServiceConfigJson = link.WebServiceConfigJson,
        TerminalsConfigJson = link.TerminalsConfigJson, ServerConfigJson = link.ServerConfigJson,
        Status = link.Status, StartAtUtc = link.StartAt, Priority = link.Priority, EnableReminder = link.EnableReminder,
        MinutesInterval = link.MinutesInterval, NotificationType = link.NotificationType
    };
}

/// <summary>What a cut or copy put on the WorkOps item clipboard.</summary>
public sealed record ItemClipboard(int Id, bool IsCut);

public sealed partial class MacWorkspace
{
    /// <summary>Checks an edit before it is saved; the message is shown to the user.</summary>
    public static void Validate(ItemEdit edit)
    {
        if (string.IsNullOrWhiteSpace(edit.Name)) throw new ArgumentException("Enter a name.");
        if (!MacLinkOpener.SupportedTypes.Contains(edit.Type)) throw new ArgumentException("This item type is not available on Mac.");
        var url = edit.Url.Trim();
        switch (edit.Type)
        {
            case LinkType.WebUrl or LinkType.WebView when !(Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https"):
                throw new ArgumentException("Enter a full web address that starts with http:// or https://.");
            case LinkType.FilePath or LinkType.FolderPath or LinkType.Application when !Path.IsPathFullyQualified(url):
                throw new ArgumentException("Enter an absolute path, such as /Users/you/Documents.");
            case LinkType.Terminal when string.IsNullOrWhiteSpace(edit.Command):
                throw new ArgumentException("Enter the command to run (Terminal items need one, as on Windows).");
            case LinkType.Server:
                var server = ServerConfig.FromJson(edit.ServerConfigJson);
                if (server == null || string.IsNullOrWhiteSpace(server.Host)) throw new ArgumentException("Enter the server host name.");
                if (server.Port is < 1 or > 65535) throw new ArgumentException("Enter a port between 1 and 65535.");
                break;
            case LinkType.WebService:
                var service = WebServiceConfig.FromJson(edit.WebServiceConfigJson);
                if (service == null || !Uri.TryCreate(service.Url, UriKind.Absolute, out var endpoint) || endpoint.Scheme is not ("http" or "https"))
                    throw new ArgumentException("Enter the web service URL (http:// or https://).");
                break;
        }
        if (edit.Type == LinkType.ToDo && (edit.Priority is < 1 || edit.MinutesInterval < 1 || edit.NotificationType is < 0 or > 3))
            throw new ArgumentException("Priority and reminder interval must be positive.");
    }

    /// <summary>Creates or updates any item type with its tags, in one transaction.</summary>
    public async Task<Link> SaveItemAsync(ItemEdit edit)
    {
        Validate(edit);
        var names = ParseTags(edit.Tags);
        var saved = await WithScope(async provider =>
        {
            var db = provider.GetRequiredService<WinWorkDbContext>();
            await using var transaction = await db.Database.BeginTransactionAsync();
            var links = provider.GetRequiredService<ILinkService>();
            var tags = provider.GetRequiredService<ITagService>();
            var link = edit.Id == 0 ? new Link { ParentId = edit.ParentId, SortOrder = await links.GetMaxSortOrderAsync(edit.ParentId) + 1 }
                : await links.GetLinkAsync(edit.Id) ?? throw new KeyNotFoundException("This item no longer exists.");
            link.Name = edit.Name.Trim();
            link.Type = edit.Type;
            link.Url = edit.Url.Trim();
            link.Description = string.IsNullOrWhiteSpace(edit.Description) ? null : edit.Description;
            if (!IsRichNote(link.Notes)) { link.Notes = edit.Notes; link.NotesSearchText = edit.Notes; }
            link.Command = edit.Command; link.TerminalType = edit.TerminalType;
            link.IsFavorite = edit.IsFavorite; link.IsHotclick = edit.IsHotclick; link.IsWinStartEnabled = edit.OpenAtLaunch;
            link.FolderOpenTargets = edit.FolderOpenTargets;
            link.StickyNoteColor = edit.StickyNoteColor; link.StickyNoteFontColor = edit.StickyNoteFontColor;
            link.StickyNoteFontSize = edit.StickyNoteFontSize; link.StickyNotePinned = edit.StickyNotePinned;
            link.SlideshowConfigJson = edit.SlideshowConfigJson; link.WebServiceConfigJson = edit.WebServiceConfigJson;
            link.TerminalsConfigJson = edit.TerminalsConfigJson;
            if (edit.Type == LinkType.Server)
            {
                var server = ServerConfig.FromJson(edit.ServerConfigJson)!;
                if (edit.ServerPassword != null)
                {
                    var secrets = provider.GetRequiredService<ISecretStorage>();
                    server.CredentialKey ??= "WorkOps:Server:" + Guid.NewGuid().ToString("N");
                    if (edit.ServerPassword.Length == 0) { await secrets.DeleteAsync(server.CredentialKey); server.CredentialKey = null; }
                    else await secrets.StoreAsync(server.CredentialKey, edit.ServerPassword);
                }
                link.ServerConfigJson = server.ToJson();
            }
            else link.ServerConfigJson = edit.ServerConfigJson;
            if (edit.Type == LinkType.ToDo)
            {
                link.Status = ToDoStatusText(edit.Status); link.StartAt = edit.StartAtUtc; link.Priority = edit.Priority;
                link.EnableReminder = edit.EnableReminder; link.MinutesInterval = edit.MinutesInterval;
                link.NotificationType = edit.NotificationType;
            }
            link = edit.Id == 0 ? await links.CreateLinkAsync(link) : await links.UpdateLinkAsync(link);
            await ApplyTagsAsync(tags, link.Id, names);
            await transaction.CommitAsync();
            return link;
        });
        Changed?.Invoke(this, EventArgs.Empty);
        return saved;
    }

    private static string ToDoStatusText(string? status) => WinWork.Core.Utils.ToDoStatus.Normalize(status);

    private static async Task ApplyTagsAsync(ITagService tags, int linkId, IReadOnlyCollection<string> names)
    {
        foreach (var old in (await tags.GetTagsForLinkAsync(linkId)).ToArray())
            if (!names.Contains(old.Name, StringComparer.OrdinalIgnoreCase))
                await tags.RemoveTagFromLinkAsync(linkId, old.Id);
        foreach (var name in names)
        {
            var tag = await tags.GetTagByNameAsync(name) ?? await tags.CreateTagAsync(new Tag { Name = name, Color = "#60A5FA" });
            await tags.AddTagToLinkAsync(linkId, tag.Id);
        }
    }

    public Task<Link?> ReadItemAsync(int id) => WithScope(provider => provider.GetRequiredService<ILinkService>().GetLinkAsync(id));

    /// <summary>Renames an item in place (the tree's Rename command).</summary>
    public async Task RenameAsync(int id, string name)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Enter a name.");
        await WithScope(async provider =>
        {
            var links = provider.GetRequiredService<ILinkService>();
            var link = await links.GetLinkAsync(id) ?? throw new KeyNotFoundException("This item no longer exists.");
            link.Name = name.Trim();
            return await links.UpdateLinkAsync(link);
        });
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Deep copy (folders copy their whole subtree), like Windows' Duplicate and Copy/Paste.</summary>
    public async Task<Link> DuplicateAsync(int id, int? parentId)
    {
        var copy = await WithScope(async provider =>
        {
            var db = provider.GetRequiredService<WinWorkDbContext>();
            await using var transaction = await db.Database.BeginTransactionAsync();
            var links = provider.GetRequiredService<ILinkService>();
            var tags = provider.GetRequiredService<ITagService>();
            var source = await links.GetLinkAsync(id) ?? throw new KeyNotFoundException("This item no longer exists.");
            if (parentId != null && source.Type == LinkType.Folder && IsSelfOrDescendant(await links.GetAllLinksFlatAsync(), id, parentId.Value))
                throw new InvalidOperationException("A folder can't be pasted into itself or one of its subfolders.");
            var created = await links.DuplicateLinkAsync(id, parentId);
            // Keep the copy's tags too (the shared deep copy only copies the row fields).
            foreach (var tag in await tags.GetTagsForLinkAsync(id)) await tags.AddTagToLinkAsync(created.Id, tag.Id);
            await transaction.CommitAsync();
            return created;
        });
        Changed?.Invoke(this, EventArgs.Empty);
        return copy;
    }

    public static bool IsSelfOrDescendant(IReadOnlyList<Link> all, int ancestorId, int candidateId)
    {
        var byId = all.ToDictionary(l => l.Id);
        for (int? current = candidateId; current is { } value; current = byId.GetValueOrDefault(value)?.ParentId)
            if (value == ancestorId) return true;
        return false;
    }

    /// <summary>Pastes a cut (move) or copy (deep copy) into a folder, or the top level when null.</summary>
    public async Task<Link?> PasteAsync(ItemClipboard clip, int? targetFolder)
    {
        if (clip.IsCut)
        {
            if (targetFolder is { } folder && IsSelfOrDescendant(await ReadLibraryAsync(), clip.Id, folder))
                throw new InvalidOperationException("A folder can't be moved into itself or one of its subfolders.");
            await MoveAsync(clip.Id, targetFolder);
            return null;
        }
        return await DuplicateAsync(clip.Id, targetFolder);
    }

    public async Task SetFavoriteAsync(int id, bool favorite)
    {
        await WithScope(async provider =>
            await provider.GetRequiredService<WinWorkDbContext>().Links.Where(l => l.Id == id)
                .ExecuteUpdateAsync(set => set.SetProperty(l => l.IsFavorite, favorite)));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Sends a Web Service item's request and saves the response on the item, like Windows.</summary>
    public async Task<WebServiceConfig> RunWebServiceAsync(int id, HttpMessageHandler? handler = null)
    {
        var link = await ReadItemAsync(id) ?? throw new KeyNotFoundException("This item no longer exists.");
        var config = WebServiceConfig.FromJson(link.WebServiceConfigJson)
            ?? throw new InvalidOperationException("This web service has no request yet. Edit it first.");
        await WebServiceRunner.ExecuteAsync(config, handler);
        await WithScope(async provider =>
            await provider.GetRequiredService<WinWorkDbContext>().Links.Where(l => l.Id == id)
                .ExecuteUpdateAsync(set => set.SetProperty(l => l.WebServiceConfigJson, config.ToJson())));
        return config;
    }

    /// <summary>The stored password of a Server item (Keychain), for "Copy password".</summary>
    public Task<string?> ReadServerPasswordAsync(Link link) => WithScope(async provider =>
        ServerConfig.FromJson(link.ServerConfigJson)?.CredentialKey is { } key
            ? await provider.GetRequiredService<ISecretStorage>().RetrieveAsync(key) : null);

    /// <summary>Saves only a note's text (Notes or Sticky note), as the note windows autosave it.</summary>
    public async Task SaveNoteTextAsync(int id, string text)
    {
        await WithScope(async provider =>
        {
            var links = provider.GetRequiredService<ILinkService>();
            var link = await links.GetLinkAsync(id) ?? throw new KeyNotFoundException("This note no longer exists.");
            if (IsRichNote(link.Notes)) throw new InvalidOperationException("This Windows rich-text note is read-only on Mac.");
            if (link.Notes == text) return link;
            link.Notes = text; link.NotesSearchText = text;
            return await links.UpdateLinkAsync(link);
        });
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Saves what a sticky note's own toolbar changes (name, colours, font, size, keep on top), the same
    /// shared columns the Windows note writes. Returns the stored row.
    /// </summary>
    public async Task<Link> SaveStickyAsync(int id, StickyNoteState state)
    {
        state = StickyNotes.Validate(state);
        var saved = await WithScope(async provider =>
        {
            var links = provider.GetRequiredService<ILinkService>();
            var link = await links.GetLinkAsync(id) ?? throw new KeyNotFoundException("This sticky note no longer exists.");
            if (link.Type != LinkType.StickyNote) throw new ArgumentException("This item is not a sticky note.");
            link.Name = state.Name; link.StickyNoteColor = state.Color; link.StickyNoteFontColor = state.FontColor;
            link.StickyNoteFontFamily = state.FontFamily; link.StickyNoteFontSize = state.FontSize; link.StickyNotePinned = state.Pinned;
            return await links.UpdateLinkAsync(link);
        });
        Changed?.Invoke(this, EventArgs.Empty);
        return saved;
    }

    /// <summary>Shows a file or folder in Finder (<c>open -R</c>).</summary>
    public async Task RevealAsync(string path)
    {
        if (!Path.IsPathFullyQualified(path) || (!File.Exists(path) && !Directory.Exists(path)))
            throw new FileNotFoundException("This path is not available on this Mac.", path);
        var result = await _process.RunAsync("/usr/bin/open", ["-R", path]);
        if (result.ExitCode != 0) throw new IOException("Finder could not show this item.");
    }

    /// <summary>Opens a received file in its usual app. Only after a press on Open, and only kinds that can't run anything.</summary>
    public async Task OpenReceivedAsync(string path)
    {
        if (!Path.IsPathFullyQualified(path) || !File.Exists(path) || !WinWork.Core.FileSharing.ChatText.CanOpen(path)) throw new FileNotFoundException("This file can't be opened from here.", path);
        var result = await _process.RunAsync("/usr/bin/open", [path]);
        if (result.ExitCode != 0) throw new IOException("macOS could not open this file.");
    }

    /// <summary>Records an open for items that open inside WorkOps (Recently opened list, access count).</summary>
    public Task MarkOpenedAsync(int id) => WithScope(async provider =>
    {
        await provider.GetRequiredService<ILinkService>().UpdateAccessInfoAsync(id);
        return true;
    });

    // ---- Whiteboards -------------------------------------------------------------------------------
    public async Task<WhiteboardConfig> ReadWhiteboardAsync(int id)
    {
        var link = await ReadItemAsync(id);
        if (link?.Type != LinkType.Whiteboard) throw new KeyNotFoundException("This whiteboard no longer exists.");
        return WhiteboardConfig.FromJson(link.WhiteboardConfigJson) ?? WhiteboardConfig.CreateDefault();
    }

    /// <summary>Saves the Excalidraw scene, checklist and background exactly as the Windows whiteboard bridge does.</summary>
    public async Task SaveWhiteboardAsync(int id, string sceneJson, List<WhiteboardChecklistItem>? checklist, string? pattern, string? color)
    {
        using (System.Text.Json.JsonDocument.Parse(sceneJson)) { } // Reject anything that is not JSON.
        await WithScope(async provider =>
        {
            var links = provider.GetRequiredService<ILinkService>();
            var link = await links.GetLinkAsync(id);
            if (link?.Type != LinkType.Whiteboard) throw new KeyNotFoundException("This whiteboard no longer exists.");
            var config = WhiteboardConfig.FromJson(link.WhiteboardConfigJson) ?? WhiteboardConfig.CreateDefault();
            config.ExcalidrawData = sceneJson;
            if (checklist != null) config.ChecklistItems = checklist;
            if (!string.IsNullOrWhiteSpace(pattern) && pattern is "grid" or "dots" or "none" or "transparent") config.BackgroundPattern = pattern;
            if (!string.IsNullOrWhiteSpace(color)) config.BackgroundColor = color;
            link.WhiteboardConfigJson = config.ToJson();
            link.WhiteboardSearchText = config.GetSearchText();
            return await links.UpdateLinkAsync(link);
        });
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public Task<IReadOnlyList<WhiteboardSnapshot>> ReadSnapshotsAsync(int id) => WithScope(provider =>
        provider.GetRequiredService<WinWork.Data.Repositories.IWhiteboardSnapshotRepository>().GetByLinkIdAsync(id));
    public Task<WhiteboardSnapshot> SaveSnapshotAsync(int id, string name, string sceneJson) => WithScope(provider =>
        provider.GetRequiredService<WinWork.Data.Repositories.IWhiteboardSnapshotRepository>().CreateAsync(new WhiteboardSnapshot
        {
            LinkId = id, Name = string.IsNullOrWhiteSpace(name) ? "Snapshot" : name.Trim(), SceneJson = sceneJson, CreatedAt = DateTime.UtcNow
        }));
    public Task DeleteSnapshotAsync(int snapshotId) => WithScope(async provider =>
    {
        await provider.GetRequiredService<WinWork.Data.Repositories.IWhiteboardSnapshotRepository>().DeleteAsync(snapshotId);
        return true;
    });

    // ---- Spreadsheets ------------------------------------------------------------------------------
    public async Task<SpreadsheetConfig> ReadSpreadsheetAsync(int id)
    {
        var link = await ReadItemAsync(id);
        if (link?.Type != LinkType.Spreadsheet) throw new KeyNotFoundException("This spreadsheet no longer exists.");
        return SpreadsheetConfig.FromJson(link.SpreadsheetConfigJson) ?? SpreadsheetConfig.CreateDefault();
    }

    public async Task SaveSpreadsheetAsync(int id, SpreadsheetConfig config)
    {
        await WithScope(async provider =>
        {
            var links = provider.GetRequiredService<ILinkService>();
            var link = await links.GetLinkAsync(id);
            if (link?.Type != LinkType.Spreadsheet) throw new KeyNotFoundException("This spreadsheet no longer exists.");
            link.SpreadsheetConfigJson = config.ToJson();
            link.SpreadsheetSearchText = config.GetSearchText();
            return await links.UpdateLinkAsync(link);
        });
        Changed?.Invoke(this, EventArgs.Empty);
    }

    // ---- Tags --------------------------------------------------------------------------------------
    public Task<IReadOnlyList<(Tag Tag, int Uses)>> ReadTagsAsync() => WithScope(async provider =>
    {
        var db = provider.GetRequiredService<WinWorkDbContext>();
        var rows = await db.Tags.AsNoTracking().OrderBy(t => t.Name)
            .Select(t => new { Tag = t, Uses = t.LinkTags.Count }).ToListAsync();
        return (IReadOnlyList<(Tag, int)>)rows.Select(r => (r.Tag, r.Uses)).ToArray();
    });

    public async Task SaveTagAsync(int id, string name, string color, string? description)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 100) throw new ArgumentException("Enter a tag name of up to 100 characters.");
        if (!MacAppearance.TryNormalizeColor(color, out _)) throw new ArgumentException("Use a #RRGGBB tag color.");
        await WithScope(async provider =>
        {
            var tags = provider.GetRequiredService<ITagService>();
            if (id == 0) return await tags.CreateTagAsync(new Tag { Name = name.Trim(), Color = color.Trim(), Description = description });
            var tag = await tags.GetTagAsync(id) ?? throw new KeyNotFoundException("This tag no longer exists.");
            tag.Name = name.Trim(); tag.Color = color.Trim(); tag.Description = description;
            return await tags.UpdateTagAsync(tag);
        });
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Deletes a tag; it is removed from its items first, which never deletes the items.</summary>
    public async Task DeleteTagAsync(int id)
    {
        await WithScope(async provider =>
        {
            var db = provider.GetRequiredService<WinWorkDbContext>();
            await using var transaction = await db.Database.BeginTransactionAsync();
            var tags = provider.GetRequiredService<ITagService>();
            var linkIds = await db.LinkTags.Where(lt => lt.TagId == id).Select(lt => lt.LinkId).ToListAsync();
            foreach (var linkId in linkIds) await tags.RemoveTagFromLinkAsync(linkId, id);
            db.ChangeTracker.Clear();
            var deleted = await tags.DeleteTagAsync(id);
            await transaction.CommitAsync();
            return deleted;
        });
        Changed?.Invoke(this, EventArgs.Empty);
    }

    // ---- Hot Navs ----------------------------------------------------------------------------------
    public async Task SaveHotNavAsync(int id, string name, IEnumerable<string> roots, int? maxDepth, bool includeFiles)
    {
        var paths = roots.Select(r => r.Trim()).Where(r => r.Length > 0).Distinct().ToArray();
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Enter a Hot Nav name.");
        if (paths.Length == 0) throw new ArgumentException("Add at least one folder.");
        if (paths.Any(p => !Path.IsPathFullyQualified(p))) throw new ArgumentException("Use absolute folder paths.");
        if (maxDepth is < 1 or > 20) throw new ArgumentException("Depth must be between 1 and 20 levels.");
        await WithScope(async provider =>
        {
            var service = provider.GetRequiredService<IHotNavService>();
            var hotNav = id == 0 ? new HotNav() : await service.GetByIdAsync(id) ?? throw new KeyNotFoundException("This Hot Nav no longer exists.");
            hotNav.Name = name.Trim(); hotNav.MaxDepth = maxDepth; hotNav.IncludeFiles = includeFiles; hotNav.UpdatedAt = DateTime.UtcNow;
            var kept = hotNav.Roots.Where(r => paths.Contains(r.Path)).ToList();
            hotNav.Roots.Clear();
            for (var i = 0; i < paths.Length; i++)
            {
                var root = kept.FirstOrDefault(r => r.Path == paths[i]) ?? new HotNavRoot { Path = paths[i] };
                root.SortOrder = i; root.UpdatedAt = DateTime.UtcNow;
                hotNav.Roots.Add(root);
            }
            return id == 0 ? await service.CreateAsync(hotNav) : await service.UpdateAsync(hotNav);
        });
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public async Task DeleteHotNavAsync(int id)
    {
        await WithScope(provider => provider.GetRequiredService<IHotNavService>().DeleteAsync(id));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    // ---- Import / export / backup ------------------------------------------------------------------
    public Task<WorkOpsTransferResult> ExportAsync(string path) => WithScope(provider =>
        WorkOpsDataExchange.ExportAsync(path, provider.GetRequiredService<ILinkService>(), provider.GetRequiredService<ITagService>(),
            provider.GetRequiredService<IHotNavService>(), provider.GetRequiredService<ISettingsService>()));

    /// <summary>Exports the items alone as browser bookmarks HTML or CSV, with the shared exporter.</summary>
    public async Task ExportItemsAsync(string path, string format)
    {
        var links = await ReadLibraryAsync();
        var exporter = new ImportExportService();
        var ok = format switch
        {
            "html" => await exporter.ExportToHtmlAsync(links, path),
            "csv" => await exporter.ExportToCsvAsync(links, path),
            _ => throw new ArgumentException("Unknown export format.")
        };
        if (!ok) throw new IOException("The export file could not be written.");
    }

    /// <summary>
    /// Imports a WorkOps export (.json) or browser bookmarks: Chrome/Edge "Bookmarks" JSON files and
    /// Firefox/Safari bookmark HTML exports. A backup of the database is made first.
    /// </summary>
    public async Task<WorkOpsTransferResult> ImportAsync(string path, WorkOpsImportOptions options)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("Choose a file to import.", path);
        var text = await File.ReadAllTextAsync(path);
        await BackupAsync(null);
        var name = Path.GetFileNameWithoutExtension(path);
        WorkOpsTransferResult result;
        if (LooksLikeWorkOpsExport(text))
            result = await WithScope(provider => WorkOpsDataExchange.ImportAsync(text, name, options,
                provider.GetRequiredService<ILinkService>(), provider.GetRequiredService<ITagService>(),
                provider.GetRequiredService<IHotNavService>(), provider.GetRequiredService<ISettingsService>()));
        else
        {
            var exporter = new ImportExportService();
            var bookmarks = text.TrimStart().StartsWith('{')
                ? await exporter.ImportChromeBookmarksAsync(path) : await exporter.ImportFirefoxBookmarksAsync(path);
            result = await ImportBookmarksAsync(bookmarks.ToList(), name);
        }
        Changed?.Invoke(this, EventArgs.Empty);
        return result;
    }

    public static bool LooksLikeWorkOpsExport(string text)
    {
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(text);
            return doc.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object &&
                doc.RootElement.TryGetProperty("links", out _) && doc.RootElement.TryGetProperty("tags", out _);
        }
        catch (System.Text.Json.JsonException) { return false; }
    }

    /// <summary>
    /// The shared bookmark parsers number folders by their position in the returned list (1-based);
    /// this maps those positions to real ids under one "Import" folder.
    /// </summary>
    private Task<WorkOpsTransferResult> ImportBookmarksAsync(IReadOnlyList<Link> bookmarks, string name) => WithScope(async provider =>
    {
        var db = provider.GetRequiredService<WinWorkDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var links = provider.GetRequiredService<ILinkService>();
        var container = await links.CreateLinkAsync(new Link
        {
            Name = $"📁 Import: {name} ({DateTime.Now:yyyy-MM-dd HH-mm})", Type = LinkType.Folder,
            SortOrder = await links.GetMaxSortOrderAsync(null) + 1
        });
        var ids = new int[bookmarks.Count];
        for (var i = 0; i < bookmarks.Count; i++)
        {
            var source = bookmarks[i];
            var isFolder = source.Type == LinkType.Folder;
            if (!isFolder && !(Uri.TryCreate(source.Url, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https"))
                continue; // javascript:, place: and file bookmarks are skipped.
            var parent = source.ParentId is { } p && p >= 1 && p <= i ? ids[p - 1] : container.Id;
            var created = await links.CreateLinkAsync(new Link
            {
                Name = string.IsNullOrWhiteSpace(source.Name) ? source.Url ?? "Bookmark" : System.Net.WebUtility.HtmlDecode(source.Name),
                Url = isFolder ? "" : source.Url!, Type = isFolder ? LinkType.Folder : LinkType.WebUrl,
                ParentId = parent, SortOrder = i
            });
            ids[i] = created.Id;
        }
        await transaction.CommitAsync();
        return new WorkOpsTransferResult(ids.Count(id => id != 0), 0, 0, 0, container.Name);
    });

    public static string DefaultBackupFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "WorkOps", "Backups");

    /// <summary>Online SQLite backup (safe while WorkOps is open) with the shared backup service.</summary>
    public async Task<string> BackupAsync(string? folder)
    {
        var target = string.IsNullOrWhiteSpace(folder) ? await ReadSettingAsync("BackupFolder") : folder;
        if (string.IsNullOrWhiteSpace(target) || !Path.IsPathFullyQualified(target)) target = DefaultBackupFolder;
        return await DatabaseBackupService.CreateBackupAsync(DatabasePath, target)
            ?? throw new IOException("The backup could not be created. Check the backup folder.");
    }
}
