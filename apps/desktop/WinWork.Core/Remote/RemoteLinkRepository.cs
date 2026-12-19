using System.Collections.Generic;
using System.Text.Json;
using WinWork.Core.Interfaces;
using WinWork.Data.Repositories;
using WinWork.Models;

namespace WinWork.Core.Remote;

/// <summary>
/// Remote API implementation of ILinkRepository.
/// Translates repository calls into HTTP requests to the Flask backend.
/// </summary>
public class RemoteLinkRepository : ILinkRepository
{
    private readonly IRemoteApiClient _api;

    public RemoteLinkRepository(IRemoteApiClient api) => _api = api;

    public async Task<IEnumerable<Link>> GetAllAsync()
    {
        var resp = await _api.GetJsonAsync("api/links");
        return resp.Success ? DeserializeLinks(resp.Data!.GetProperty("links")) : Enumerable.Empty<Link>();
    }

    public async Task<IReadOnlyList<Link>> GetAllFlatAsync()
    {
        var all = await GetAllAsync();
        return all.OrderBy(l => l.ParentId).ThenBy(l => l.SortOrder).ThenBy(l => l.Name).ToList();
    }

    public async Task<IReadOnlyList<Link>> GetStartupEnabledAsync()
    {
        var all = await GetAllAsync();
        return all.Where(l => l.IsWinStartEnabled && l.Type != LinkType.Folder).ToList();
    }

    public async Task<IReadOnlyList<Link>> GetCronEnabledAsync()
    {
        var all = await GetAllAsync();
        return all.Where(l => l.EnableCronSchedule
            && !string.IsNullOrWhiteSpace(l.CronSchedule)
            && (l.Type == LinkType.Terminal || l.Type == LinkType.EventAutomation)).ToList();
    }

    public async Task<IReadOnlyList<Link>> GetReminderCandidatesAsync()
    {
        var all = await GetAllAsync();
        return all.Where(l => l.Type == LinkType.ToDo && l.StartAt != null).ToList();
    }

    public async Task<IReadOnlyList<Link>> GetPinnedStickyNotesAsync()
    {
        var all = await GetAllAsync();
        return all.Where(l => l.Type == LinkType.StickyNote && l.StickyNotePinned).ToList();
    }

    public async Task<IReadOnlyList<Link>> GetByTrayMenuPlacementAsync(string placement)
    {
        if (string.IsNullOrWhiteSpace(placement))
            return Array.Empty<Link>();
        var normalized = placement.Trim();
        var all = await GetAllAsync();
        return all.Where(l => l.TrayMenuPlacement != null
            && l.TrayMenuPlacement.Trim().Equals(normalized, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    public async Task<Link?> GetByIdAsync(int id)
    {
        var resp = await _api.GetJsonAsync($"api/links/{id}");
        return resp.Success ? DeserializeLink(resp.Data!.GetProperty("link")) : null;
    }

    public async Task<IEnumerable<Link>> GetRootLinksAsync()
    {
        var resp = await _api.GetJsonAsync("api/links?root_only=true");
        return resp.Success ? DeserializeLinks(resp.Data!.GetProperty("links")) : Enumerable.Empty<Link>();
    }

    public async Task<IEnumerable<Link>> GetChildrenAsync(int parentId)
    {
        var resp = await _api.GetJsonAsync($"api/links?parent_id={parentId}");
        return resp.Success ? DeserializeLinks(resp.Data!.GetProperty("links")) : Enumerable.Empty<Link>();
    }

    public async Task<IEnumerable<Link>> SearchAsync(string searchTerm)
    {
        var resp = await _api.GetJsonAsync($"api/links?search={Uri.EscapeDataString(searchTerm)}");
        return resp.Success ? DeserializeLinks(resp.Data!.GetProperty("links")) : Enumerable.Empty<Link>();
    }

    public async Task<IEnumerable<Link>> SearchByNameAsync(string searchTerm)
    {
        var resp = await _api.GetJsonAsync($"api/links?search={Uri.EscapeDataString(searchTerm)}");
        return resp.Success ? DeserializeLinks(resp.Data!.GetProperty("links")) : Enumerable.Empty<Link>();
    }

    public async Task<IEnumerable<Link>> SearchByUrlAsync(string searchTerm, HashSet<int>? excludeIds = null)
    {
        var all = await GetAllAsync();
        var term = searchTerm.ToLower();
        var results = all.Where(l => l.Url != null && l.Url.Contains(term, StringComparison.OrdinalIgnoreCase));
        if (excludeIds?.Count > 0)
            results = results.Where(l => !excludeIds.Contains(l.Id));
        return results;
    }

    public async Task<IEnumerable<Link>> GetByTagAsync(int tagId)
    {
        // Search by tag - the API will need to support this.
        // For now, get all and filter client-side.
        var resp = await _api.GetJsonAsync("api/links");
        if (!resp.Success) return Enumerable.Empty<Link>();
        var links = DeserializeLinks(resp.Data!.GetProperty("links"));
        return links.Where(l => l.LinkTags?.Any(lt => lt.TagId == tagId) == true);
    }

    public async Task<IEnumerable<Link>> GetMostAccessedAsync(int count = 10)
    {
        var resp = await _api.GetJsonAsync($"api/links/most-accessed?count={count}");
        return resp.Success ? DeserializeLinks(resp.Data!.GetProperty("links")) : Enumerable.Empty<Link>();
    }

    public async Task<IEnumerable<Link>> GetRecentlyAccessedAsync(int count = 10)
    {
        var resp = await _api.GetJsonAsync($"api/links/recently-accessed?count={count}");
        return resp.Success ? DeserializeLinks(resp.Data!.GetProperty("links")) : Enumerable.Empty<Link>();
    }

    public async Task<Link> CreateAsync(Link link)
    {
        var body = LinkToDict(link);
        var resp = await _api.PostJsonAsync("api/links", body);
        if (!resp.Success) throw new InvalidOperationException($"Failed to create link: {resp.Error}");
        return DeserializeLink(resp.Data!.GetProperty("link"));
    }

    public async Task<Link> UpdateAsync(Link link)
    {
        var body = LinkToDict(link);
        var resp = await _api.PutAsync<JsonElement>($"api/links/{link.Id}", body);
        if (!resp.Success) throw new InvalidOperationException($"Failed to update link: {resp.Error}");
        return DeserializeLink(resp.Data!.GetProperty("link"));
    }

    public async Task<bool> DeleteAsync(int id)
    {
        var resp = await _api.DeleteAsync<JsonElement>($"api/links/{id}");
        return resp.Success;
    }

    public async Task UpdateAccessInfoAsync(int id)
    {
        await _api.PostAsync<JsonElement>($"api/links/{id}/access");
    }

    public async Task<IEnumerable<Link>> GetFavoritesAsync()
    {
        var resp = await _api.GetJsonAsync("api/links?favorites=true");
        return resp.Success ? DeserializeLinks(resp.Data!.GetProperty("links")) : Enumerable.Empty<Link>();
    }

    public async Task<IEnumerable<Link>> GetByMenuPlacementAsync(string placement)
    {
        var all = await GetAllAsync();
        return all.Where(l => l.MenuPlacement != null && l.MenuPlacement.Contains(placement, StringComparison.OrdinalIgnoreCase))
                  .OrderBy(l => l.SortOrder).ThenBy(l => l.Name);
    }

    public async Task ToggleFavoriteAsync(int id)
    {
        await _api.PostAsync<JsonElement>($"api/links/{id}/toggle-favorite");
    }

    public async Task<bool> MoveAsync(int linkId, int? newParentId, int newSortOrder)
    {
        var resp = await _api.PostAsync<JsonElement>($"api/links/{linkId}/move",
            new { parent_id = newParentId, sort_order = newSortOrder });
        return resp.Success;
    }

    public async Task<int> GetMaxSortOrderAsync(int? parentId)
    {
        var endpoint = parentId.HasValue
            ? $"api/links/max-sort-order?parent_id={parentId}"
            : "api/links/max-sort-order";
        var resp = await _api.GetJsonAsync(endpoint);
        return resp.Success ? resp.Data!.GetProperty("max_sort_order").GetInt32() : 0;
    }

    // ─── JSON helpers (public for unit round-trip tests) ────────────

    public static Dictionary<string, object?> LinkToDict(Link link) => new()
    {
        ["name"] = link.Name,
        ["url"] = link.Url,
        ["type"] = (int)link.Type,
        ["command"] = link.Command,
        ["terminal_type"] = link.TerminalType,
        ["cron_schedule"] = link.CronSchedule,
        ["enable_cron_schedule"] = link.EnableCronSchedule,
        ["description"] = link.Description,
        ["notes"] = link.Notes,
        ["notes_search_text"] = link.NotesSearchText,
        ["icon_path"] = link.IconPath,
        ["parent_id"] = link.ParentId,
        ["sort_order"] = link.SortOrder,
        ["is_expanded"] = link.IsExpanded,
        ["is_selected"] = link.IsSelected,
        ["is_hotclick"] = link.IsHotclick,
        ["is_win_start_enabled"] = link.IsWinStartEnabled,
        ["start_at"] = link.StartAt?.ToString("o"),
        ["previous_start_at"] = link.PreviousStartAt?.ToString("o"),
        ["recurrence_kind"] = link.RecurrenceKind,
        ["recurrence_rule_json"] = link.RecurrenceRuleJson,
        ["notify_before_minutes"] = link.NotifyBeforeMinutes,
        ["snoozed_until"] = link.SnoozedUntil?.ToString("o"),
        ["enable_reminder"] = link.EnableReminder,
        ["minutes_interval"] = link.MinutesInterval,
        ["notification_type"] = link.NotificationType,
        ["status"] = link.Status,
        ["tray_menu_placement"] = link.TrayMenuPlacement,
        ["menu_placement"] = link.MenuPlacement,
        ["folder_open_targets"] = link.FolderOpenTargets,
        ["is_favorite"] = link.IsFavorite,
        ["slideshow_config_json"] = link.SlideshowConfigJson,
        ["sticky_note_color"] = link.StickyNoteColor,
        ["sticky_note_font_color"] = link.StickyNoteFontColor,
        ["sticky_note_font_family"] = link.StickyNoteFontFamily,
        ["sticky_note_font_size"] = link.StickyNoteFontSize,
        ["sticky_note_pinned"] = link.StickyNotePinned,
        ["event_automation_config_json"] = link.EventAutomationConfigJson,
        ["web_service_config_json"] = link.WebServiceConfigJson,
        ["terminals_config_json"] = link.TerminalsConfigJson,
        ["server_config_json"] = link.ServerConfigJson,
        ["whiteboard_config_json"] = link.WhiteboardConfigJson,
        ["whiteboard_search_text"] = link.WhiteboardSearchText,
        ["spreadsheet_config_json"] = link.SpreadsheetConfigJson,
        ["spreadsheet_search_text"] = link.SpreadsheetSearchText,
        ["local_id"] = link.Id,
        ["tag_ids"] = link.LinkTags?.Select(lt => lt.TagId).ToList(),
    };

    public static Link DeserializeLink(JsonElement el)
    {
        var link = new Link
        {
            Id = el.TryGetProperty("id", out var id) ? id.GetInt32() : 0,
            Name = el.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "",
            Url = el.TryGetProperty("url", out var u) ? u.GetString() : null,
            Type = el.TryGetProperty("type", out var t) ? (LinkType)t.GetInt32() : LinkType.Folder,
            Command = el.TryGetProperty("command", out var cmd) ? cmd.GetString() : null,
            TerminalType = el.TryGetProperty("terminal_type", out var tt) ? tt.GetString() : null,
            CronSchedule = el.TryGetProperty("cron_schedule", out var cs) ? cs.GetString() : null,
            EnableCronSchedule = el.TryGetProperty("enable_cron_schedule", out var ecs) && ecs.GetBoolean(),
            Description = el.TryGetProperty("description", out var desc) ? desc.GetString() : null,
            Notes = el.TryGetProperty("notes", out var notes) ? notes.GetString() : null,
            NotesSearchText = el.TryGetProperty("notes_search_text", out var nst) ? nst.GetString() : null,
            IconPath = el.TryGetProperty("icon_path", out var ip) ? ip.GetString() : null,
            ParentId = el.TryGetProperty("parent_id", out var pid) && pid.ValueKind != JsonValueKind.Null ? pid.GetInt32() : null,
            SortOrder = el.TryGetProperty("sort_order", out var so) ? so.GetInt32() : 0,
            IsExpanded = el.TryGetProperty("is_expanded", out var ie) && ie.GetBoolean(),
            IsSelected = el.TryGetProperty("is_selected", out var isel) && isel.GetBoolean(),
            IsHotclick = el.TryGetProperty("is_hotclick", out var ih) && ih.GetBoolean(),
            IsWinStartEnabled = el.TryGetProperty("is_win_start_enabled", out var iw) && iw.GetBoolean(),
            EnableReminder = el.TryGetProperty("enable_reminder", out var er) && er.GetBoolean(),
            NotificationType = el.TryGetProperty("notification_type", out var nt) ? nt.GetInt32() : 0,
            Status = el.TryGetProperty("status", out var st) ? st.GetString() : null,
            TrayMenuPlacement = el.TryGetProperty("tray_menu_placement", out var tmp) ? tmp.GetString() ?? "" : "",
            MenuPlacement = el.TryGetProperty("menu_placement", out var mp) ? mp.GetString() ?? "" : "",
            FolderOpenTargets = el.TryGetProperty("folder_open_targets", out var fot) ? fot.GetString() : null,
            AccessCount = el.TryGetProperty("access_count", out var ac) ? ac.GetInt32() : 0,
            StickyNoteColor = el.TryGetProperty("sticky_note_color", out var snc) ? snc.GetString() : null,
            StickyNoteFontColor = el.TryGetProperty("sticky_note_font_color", out var snfc) ? snfc.GetString() : null,
            StickyNoteFontFamily = el.TryGetProperty("sticky_note_font_family", out var snff) ? snff.GetString() : null,
            StickyNoteFontSize = el.TryGetProperty("sticky_note_font_size", out var snfs) && snfs.ValueKind == JsonValueKind.Number ? snfs.GetDouble() : null,
            StickyNotePinned = el.TryGetProperty("sticky_note_pinned", out var snp) && snp.GetBoolean(),
            SlideshowConfigJson = el.TryGetProperty("slideshow_config_json", out var scj) ? scj.GetString() : null,
            EventAutomationConfigJson = el.TryGetProperty("event_automation_config_json", out var eacj) ? eacj.GetString() : null,
            WebServiceConfigJson = el.TryGetProperty("web_service_config_json", out var wscj) ? wscj.GetString() : null,
            TerminalsConfigJson = el.TryGetProperty("terminals_config_json", out var tcj) ? tcj.GetString() : null,
            ServerConfigJson = el.TryGetProperty("server_config_json", out var srv) ? srv.GetString() : null,
            WhiteboardConfigJson = el.TryGetProperty("whiteboard_config_json", out var wbc) ? wbc.GetString() : null,
            WhiteboardSearchText = el.TryGetProperty("whiteboard_search_text", out var wbst) ? wbst.GetString() : null,
            SpreadsheetConfigJson = el.TryGetProperty("spreadsheet_config_json", out var spc) ? spc.GetString() : null,
            SpreadsheetSearchText = el.TryGetProperty("spreadsheet_search_text", out var spst) ? spst.GetString() : null,
            RecurrenceRuleJson = el.TryGetProperty("recurrence_rule_json", out var rrj) ? rrj.GetString() : null,
            IsFavorite = el.TryGetProperty("is_favorite", out var ifav) && ifav.GetBoolean(),
            RecurrenceKind = el.TryGetProperty("recurrence_kind", out var rk) && rk.ValueKind == JsonValueKind.Number ? rk.GetInt32() : 0,
            NotifyBeforeMinutes = el.TryGetProperty("notify_before_minutes", out var nbm) && nbm.ValueKind == JsonValueKind.Number ? nbm.GetInt32() : 0,
            MinutesInterval = el.TryGetProperty("minutes_interval", out var mi) && mi.ValueKind == JsonValueKind.Number ? mi.GetInt32() : 0,
        };

        if (el.TryGetProperty("start_at", out var sa) && sa.ValueKind == JsonValueKind.String)
            link.StartAt = DateTime.Parse(sa.GetString()!);
        if (el.TryGetProperty("previous_start_at", out var psa) && psa.ValueKind == JsonValueKind.String)
            link.PreviousStartAt = DateTime.Parse(psa.GetString()!);
        if (el.TryGetProperty("snoozed_until", out var su) && su.ValueKind == JsonValueKind.String)
            link.SnoozedUntil = DateTime.Parse(su.GetString()!);
        if (el.TryGetProperty("last_accessed_at", out var la) && la.ValueKind == JsonValueKind.String)
            link.LastAccessedAt = DateTime.Parse(la.GetString()!);
        if (el.TryGetProperty("created_at", out var ca) && ca.ValueKind == JsonValueKind.String)
            link.CreatedAt = DateTime.Parse(ca.GetString()!);
        if (el.TryGetProperty("updated_at", out var ua) && ua.ValueKind == JsonValueKind.String)
            link.UpdatedAt = DateTime.Parse(ua.GetString()!);

        // Deserialize children if present
        if (el.TryGetProperty("children", out var children) && children.ValueKind == JsonValueKind.Array)
        {
            link.Children = children.EnumerateArray().Select(DeserializeLink).ToList();
        }

        return link;
    }

    private static List<Link> DeserializeLinks(JsonElement array)
    {
        return array.EnumerateArray().Select(DeserializeLink).ToList();
    }
}
