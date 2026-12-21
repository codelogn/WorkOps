using System.Text.Json;
using WinWork.Core.Interfaces;
using WinWork.Models;

namespace WinWork.Core.Services;

/// <summary>Options for <see cref="WorkOpsDataExchange.ImportAsync"/>.</summary>
public sealed record WorkOpsImportOptions(
    bool CreateContainer = true,
    bool RenameDuplicates = false,
    bool UpdateExistingTagColors = false,
    bool ImportSettings = true);

/// <summary>Counts returned by an export or import.</summary>
public sealed record WorkOpsTransferResult(int Links, int Tags, int HotNavs, int Settings, string? ContainerName = null);

/// <summary>
/// Portable full-library export/import in the WorkOps "2.0" JSON format that the Windows app's
/// Export / Import buttons read and write (camelCase <c>links</c>, <c>tags</c>, <c>hotNavs</c>,
/// <c>settings</c>). Links carry every persisted field, including the per-type JSON configs the
/// Windows export leaves out; the Windows importer ignores the extra properties it does not know,
/// so files stay interchangeable in both directions.
/// </summary>
public static class WorkOpsDataExchange
{
    public const string FormatVersion = "2.0";

    /// <summary>Setting keys that must never travel in an export file (credentials and device identity).</summary>
    public static bool IsPrivateSettingKey(string? key)
    {
        if (string.IsNullOrWhiteSpace(key)) return true;
        string[] markers = ["password", "secret", "token", "apikey", "api_key", "api.key", "peer", "credential", "privatekey"];
        var lower = key.ToLowerInvariant();
        return markers.Any(lower.Contains);
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static string BuildExportJson(IEnumerable<Link> links, IEnumerable<Tag> tags,
        IEnumerable<HotNav> hotNavs, IEnumerable<AppSettings> settings, DateTime? nowUtc = null)
    {
        var now = nowUtc ?? DateTime.UtcNow;
        var exportLinks = links.Select(link => new
        {
            link.Id, link.Name, link.Url, Type = link.Type.ToString(), link.Command, link.TerminalType,
            link.ParentId, link.Description, link.Notes, link.NotesSearchText, link.SortOrder, link.IconPath,
            link.CreatedAt, link.UpdatedAt, link.LastAccessedAt, link.AccessCount, link.IsExpanded,
            link.IsSelected, link.IsFavorite, link.IsHotclick, link.IsWinStartEnabled,
            link.StartAt, link.PreviousStartAt, link.RecurrenceKind, link.RecurrenceRuleJson,
            link.NotifyBeforeMinutes, link.SnoozedUntil, link.EnableReminder, link.MinutesInterval,
            link.NotificationType, link.Status, link.Priority, link.CronSchedule, link.EnableCronSchedule,
            link.TrayMenuPlacement, link.MenuPlacement, link.FolderOpenTargets, link.SlideshowConfigJson,
            link.StickyNoteColor, link.StickyNoteFontColor, link.StickyNoteFontFamily, link.StickyNoteFontSize,
            link.StickyNotePinned, link.EventAutomationConfigJson, link.WebServiceConfigJson,
            link.TerminalsConfigJson, link.ServerConfigJson, link.WhiteboardConfigJson, link.WhiteboardSearchText,
            link.SpreadsheetConfigJson, link.SpreadsheetSearchText,
            TagIds = link.LinkTags?.Select(lt => lt.TagId).ToList() ?? []
        }).ToList();
        var exportTags = tags.Select(t => new { t.Id, t.Name, t.Color, t.Description }).ToList();
        var exportHotNavs = hotNavs.Select(h => new
        {
            h.Id, h.Name, h.IncludeFiles, h.MaxDepth, h.SortOrder, h.CreatedAt, h.UpdatedAt,
            Roots = h.Roots.OrderBy(r => r.SortOrder).Select(r => new { r.Id, r.Path, r.SortOrder, r.CreatedAt, r.UpdatedAt }).ToList()
        }).ToList();
        var exportSettings = settings.Where(s => !IsPrivateSettingKey(s.Key))
            .Select(s => new { s.Key, s.Value, s.Description }).ToList();
        var data = new
        {
            ExportDate = now,
            ExportDateLocal = now.ToLocalTime(),
            ExportTimezone = TimeZoneInfo.Local.DisplayName,
            Version = FormatVersion,
            Application = "WorkOps",
            Links = exportLinks,
            Tags = exportTags,
            HotNavs = exportHotNavs,
            Settings = exportSettings,
            Statistics = new
            {
                TotalLinks = exportLinks.Count, TotalTags = exportTags.Count,
                TotalHotNavs = exportHotNavs.Count, TotalSettings = exportSettings.Count
            }
        };
        return JsonSerializer.Serialize(data, JsonOptions);
    }

    public static async Task<WorkOpsTransferResult> ExportAsync(string path, ILinkService links, ITagService tags,
        IHotNavService hotNavs, ISettingsService settings)
    {
        var all = await links.GetAllLinksFlatAsync();
        var json = BuildExportJson(all, await tags.GetAllTagsAsync(), await hotNavs.GetAllAsync(),
            await settings.GetAllSettingsAsync());
        await File.WriteAllTextAsync(path, json);
        using var doc = JsonDocument.Parse(json);
        var stats = doc.RootElement.GetProperty("statistics");
        return new(stats.GetProperty("totalLinks").GetInt32(), stats.GetProperty("totalTags").GetInt32(),
            stats.GetProperty("totalHotNavs").GetInt32(), stats.GetProperty("totalSettings").GetInt32());
    }

    /// <summary>
    /// Imports a WorkOps export. Tags are matched by name, folders/parents are remapped to the new ids,
    /// HotNavs are added, and settings are only added when the key does not exist yet (never overwritten).
    /// </summary>
    public static async Task<WorkOpsTransferResult> ImportAsync(string json, string sourceName, WorkOpsImportOptions options,
        ILinkService links, ITagService tags, IHotNavService hotNavs, ISettingsService settings)
    {
        if (string.IsNullOrWhiteSpace(json)) throw new InvalidOperationException("The file is empty.");
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !TryGet(root, "links", out var linksElement) ||
            !TryGet(root, "tags", out var tagsElement))
            throw new InvalidOperationException("This is not a WorkOps export. Expected 'links' and 'tags'.");

        var tagMap = new Dictionary<int, int>();
        var tagCount = 0;
        var existingTags = (await tags.GetAllTagsAsync()).Where(t => !string.IsNullOrWhiteSpace(t.Name))
            .GroupBy(t => t.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        if (tagsElement.ValueKind == JsonValueKind.Array)
            foreach (var element in tagsElement.EnumerateArray())
            {
                var name = Str(element, "name");
                if (string.IsNullOrWhiteSpace(name)) continue;
                var color = Str(element, "color") ?? "#007ACC";
                var oldId = Int(element, "id") ?? 0;
                if (!existingTags.TryGetValue(name, out var tag))
                {
                    tag = await tags.CreateTagAsync(new Tag { Name = name, Color = color, Description = Str(element, "description") });
                    existingTags[name] = tag; tagCount++;
                }
                else if (options.UpdateExistingTagColors && tag.Color != color)
                {
                    tag.Color = color;
                    await tags.UpdateTagAsync(tag);
                }
                if (oldId > 0) tagMap[oldId] = tag.Id;
            }

        Link? container = null;
        if (options.CreateContainer)
        {
            var stamp = DateTime.Now.ToString("yyyy-MM-dd HH-mm");
            container = await links.CreateLinkAsync(new Link
            {
                Name = $"📁 Import: {sourceName} ({stamp})", Type = LinkType.Folder,
                Description = $"Imported data from {sourceName} on {DateTime.Now:yyyy-MM-dd HH:mm}",
                SortOrder = await links.GetMaxSortOrderAsync(null) + 1
            });
        }

        var existingNames = (await links.GetAllLinksFlatAsync()).Select(l => (l.Name, l.Type)).ToHashSet();
        var created = new List<(Link Link, int? OldParent)>();
        var idMap = new Dictionary<int, int>();
        if (linksElement.ValueKind == JsonValueKind.Array)
            foreach (var element in linksElement.EnumerateArray())
            {
                var link = ReadLink(element);
                if (options.RenameDuplicates) link.Name = UniqueName(link.Name, link.Type, existingNames);
                existingNames.Add((link.Name, link.Type));
                var oldId = Int(element, "id") ?? 0;
                var oldParent = Int(element, "parentId");
                if (oldParent is null or 0) { oldParent = null; link.ParentId = container?.Id; }
                link.CreatedAt = link.UpdatedAt = DateTime.UtcNow;
                var saved = await links.CreateLinkAsync(link);
                created.Add((saved, oldParent));
                if (oldId > 0) idMap[oldId] = saved.Id;
                var tagIds = new HashSet<int>();
                if (TryGet(element, "tagIds", out var ids) && ids.ValueKind == JsonValueKind.Array)
                    foreach (var id in ids.EnumerateArray())
                        if (id.ValueKind == JsonValueKind.Number && id.TryGetInt32(out var oldTag) && tagMap.TryGetValue(oldTag, out var newTag))
                            tagIds.Add(newTag);
                if (TryGet(element, "tags", out var names) && names.ValueKind == JsonValueKind.Array)
                    foreach (var name in names.EnumerateArray().Select(n => n.ValueKind == JsonValueKind.String ? n.GetString() : null))
                    {
                        if (string.IsNullOrWhiteSpace(name)) continue;
                        if (!existingTags.TryGetValue(name, out var tag))
                        {
                            tag = await tags.CreateTagAsync(new Tag { Name = name, Color = "#007ACC" });
                            existingTags[name] = tag; tagCount++;
                        }
                        tagIds.Add(tag.Id);
                    }
                foreach (var tagId in tagIds) await tags.AddTagToLinkAsync(saved.Id, tagId);
            }
        foreach (var (link, oldParent) in created)
        {
            if (oldParent is not { } parent) continue;
            // A parent missing from the file keeps the item at the import's top level.
            link.ParentId = idMap.TryGetValue(parent, out var mapped) ? mapped : container?.Id;
            await links.UpdateLinkAsync(link);
        }

        var hotNavCount = 0;
        if ((TryGet(root, "hotNavs", out var hotNavsElement) || TryGet(root, "hotnavs", out hotNavsElement)) &&
            hotNavsElement.ValueKind == JsonValueKind.Array)
            foreach (var element in hotNavsElement.EnumerateArray())
            {
                var hotNav = new HotNav
                {
                    Name = Str(element, "name") ?? "", IncludeFiles = Bool(element, "includeFiles") ?? true,
                    MaxDepth = Int(element, "maxDepth"), SortOrder = Int(element, "sortOrder") ?? 0
                };
                if (TryGet(element, "roots", out var roots) && roots.ValueKind == JsonValueKind.Array)
                    foreach (var r in roots.EnumerateArray())
                        if (Str(r, "path") is { Length: > 0 } path)
                            hotNav.Roots.Add(new HotNavRoot { Path = path, SortOrder = Int(r, "sortOrder") ?? 0 });
                await hotNavs.CreateAsync(hotNav);
                hotNavCount++;
            }

        var settingCount = 0;
        if (options.ImportSettings && TryGet(root, "settings", out var settingsElement) && settingsElement.ValueKind == JsonValueKind.Array)
        {
            var keys = (await settings.GetAllSettingsAsync()).Select(s => s.Key ?? "").ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var element in settingsElement.EnumerateArray())
            {
                var key = Str(element, "key");
                var value = Str(element, "value");
                if (IsPrivateSettingKey(key) || keys.Contains(key!) || string.IsNullOrEmpty(value)) continue;
                if (await settings.SetSettingAsync(key!, value)) { keys.Add(key!); settingCount++; }
            }
        }
        return new(created.Count, tagCount, hotNavCount, settingCount, container?.Name);
    }

    /// <summary>Reads one exported link, accepting the Windows 1.x/2.0 property names.</summary>
    public static Link ReadLink(JsonElement e)
    {
        var link = new Link
        {
            Name = Str(e, "title") ?? Str(e, "name") ?? "",
            Url = Str(e, "url"), Description = Str(e, "description"), Notes = Str(e, "notes"),
            NotesSearchText = Str(e, "notesSearchText"), SortOrder = Int(e, "sortOrder") ?? 0,
            Command = Str(e, "command"), TerminalType = Str(e, "terminalType"), IconPath = Str(e, "iconPath"),
            IsHotclick = Bool(e, "isHotclick") ?? false, IsWinStartEnabled = Bool(e, "isWinStartEnabled") ?? false,
            IsFavorite = Bool(e, "isFavorite") ?? false, IsExpanded = Bool(e, "isExpanded") ?? false,
            StartAt = Date(e, "startAt"), PreviousStartAt = Date(e, "previousStartAt"),
            RecurrenceKind = Int(e, "recurrenceKind") ?? 0, RecurrenceRuleJson = Str(e, "recurrenceRuleJson"),
            NotifyBeforeMinutes = Int(e, "notifyBeforeMinutes") ?? 0, SnoozedUntil = Date(e, "snoozedUntil"),
            EnableReminder = Bool(e, "enableReminder") ?? false, MinutesInterval = Int(e, "minutesInterval") ?? 30,
            NotificationType = Int(e, "notificationType") ?? 0, Status = Str(e, "status"), Priority = Int(e, "priority"),
            CronSchedule = Str(e, "cronSchedule"), EnableCronSchedule = Bool(e, "enableCronSchedule") ?? false,
            TrayMenuPlacement = Str(e, "trayMenuPlacement") ?? "", MenuPlacement = Str(e, "menuPlacement") ?? "",
            FolderOpenTargets = Str(e, "folderOpenTargets"), SlideshowConfigJson = Str(e, "slideshowConfigJson"),
            StickyNoteColor = Str(e, "stickyNoteColor"), StickyNoteFontColor = Str(e, "stickyNoteFontColor"),
            StickyNoteFontFamily = Str(e, "stickyNoteFontFamily"), StickyNoteFontSize = Double(e, "stickyNoteFontSize"),
            StickyNotePinned = Bool(e, "stickyNotePinned") ?? false,
            EventAutomationConfigJson = Str(e, "eventAutomationConfigJson"), WebServiceConfigJson = Str(e, "webServiceConfigJson"),
            TerminalsConfigJson = Str(e, "terminalsConfigJson"), ServerConfigJson = Str(e, "serverConfigJson"),
            WhiteboardConfigJson = Str(e, "whiteboardConfigJson"), WhiteboardSearchText = Str(e, "whiteboardSearchText"),
            SpreadsheetConfigJson = Str(e, "spreadsheetConfigJson"), SpreadsheetSearchText = Str(e, "spreadsheetSearchText")
        };
        if (Str(e, "linkType") is { } legacy)
            link.Type = legacy.ToLowerInvariant() switch
            {
                "folder" => LinkType.Folder, "application" => LinkType.Application,
                "document" or "file" => LinkType.FilePath, _ => LinkType.WebUrl
            };
        else if (Str(e, "type") is { } type && Enum.TryParse<LinkType>(type, true, out var parsed) && Enum.IsDefined(parsed))
            link.Type = parsed;
        else if (Int(e, "type") is { } number && Enum.IsDefined(typeof(LinkType), number))
            link.Type = (LinkType)number;
        return link;
    }

    public static string UniqueName(string name, LinkType type, ISet<(string Name, LinkType Type)> taken)
    {
        if (!taken.Contains((name, type))) return name;
        for (var i = 2; ; i++)
        {
            var candidate = $"{name} ({i})";
            if (!taken.Contains((candidate, type))) return candidate;
        }
    }

    private static bool TryGet(JsonElement e, string name, out JsonElement value)
    {
        value = default;
        return e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out value);
    }
    private static string? Str(JsonElement e, string name) =>
        TryGet(e, name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    private static int? Int(JsonElement e, string name) => TryGet(e, name, out var v) ? v.ValueKind switch
    {
        JsonValueKind.Number when v.TryGetInt32(out var n) => n,
        JsonValueKind.String when int.TryParse(v.GetString(), out var n) => n,
        _ => null
    } : null;
    private static double? Double(JsonElement e, string name) =>
        TryGet(e, name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) ? d : null;
    private static bool? Bool(JsonElement e, string name) =>
        TryGet(e, name, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : null;
    private static DateTime? Date(JsonElement e, string name) =>
        TryGet(e, name, out var v) && v.ValueKind == JsonValueKind.String && v.TryGetDateTime(out var d) ? d : null;
}
