using System.Text.Json;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;
using WinWork.Models;

namespace WinWork.Core.AI;

public class WinWorkToolRegistry : IWinWorkToolRegistry
{
    private readonly ILinkService _linkService;
    private readonly ITagService _tagService;
    private readonly IImportExportService _importExportService;

    public WinWorkToolRegistry(
        ILinkService linkService,
        ITagService tagService,
        IImportExportService importExportService)
    {
        _linkService = linkService;
        _tagService = tagService;
        _importExportService = importExportService;
    }

    public IReadOnlyList<ToolDefinition> GetToolDefinitions() => WinWorkToolDefinitions.All;

    public async Task<ToolExecutionResult> ExecuteAsync(string toolName, JsonElement args, CancellationToken cancellationToken = default)
    {
        try
        {
            var result = toolName switch
            {
                "list_links" => await HandleListLinks(),
                "list_folders" => await HandleListFolders(),
                "get_link" => await HandleGetLink(args),
                "search_links" => await HandleSearchLinks(args),
                "create_link" => await HandleCreateLink(args),
                "update_link" => await HandleUpdateLink(args),
                "delete_link" => await HandleDeleteLink(args),
                "move_link" => await HandleMoveLink(args),
                "toggle_favorite" => await HandleToggleFavorite(args),
                "list_tags" => await HandleListTags(),
                "get_tags_for_link" => await HandleGetTagsForLink(args),
                "create_tag" => await HandleCreateTag(args),
                "update_tag" => await HandleUpdateTag(args),
                "delete_tag" => await HandleDeleteTag(args),
                "add_tag_to_link" => await HandleAddTagToLink(args),
                "remove_tag_from_link" => await HandleRemoveTagFromLink(args),
                "export_data" => await HandleExportData(),
                _ => throw new InvalidOperationException($"Unknown tool: {toolName}")
            };

            return ToolExecutionResult.Ok(result);
        }
        catch (Exception ex)
        {
            return ToolExecutionResult.Fail(ex.Message);
        }
    }

    private async Task<object> HandleListLinks()
    {
        var links = await _linkService.GetAllLinksAsync();
        return new { links = links.Select(LinkToolMapper.ToSummary) };
    }

    private async Task<object> HandleListFolders()
    {
        var links = await _linkService.GetAllLinksAsync();
        return new
        {
            folders = links
                .Where(l => l.Type == LinkType.Folder)
                .Select(l => new { l.Id, l.Name, l.ParentId, l.SortOrder })
        };
    }

    private async Task<object> HandleGetLink(JsonElement args)
    {
        var id = RequireInt(args, "id");
        var link = await _linkService.GetLinkAsync(id)
            ?? throw new InvalidOperationException($"Link with ID {id} not found");
        return LinkToolMapper.ToSummary(link);
    }

    private async Task<object> HandleSearchLinks(JsonElement args)
    {
        var query = RequireString(args, "query");
        var links = await _linkService.SearchLinksAsync(query);
        return new { query, links = links.Select(LinkToolMapper.ToSummary) };
    }

    private async Task<object> HandleCreateLink(JsonElement args)
    {
        var link = LinkToolMapper.CreateFromArgs(args);
        if (string.IsNullOrWhiteSpace(link.Name))
            throw new ArgumentException("name is required");

        var created = await _linkService.CreateLinkAsync(link);
        return new { success = true, id = created.Id, link = LinkToolMapper.ToSummary(created) };
    }

    private async Task<object> HandleUpdateLink(JsonElement args)
    {
        var id = RequireInt(args, "id");
        var link = await _linkService.GetLinkAsync(id)
            ?? throw new InvalidOperationException($"Link with ID {id} not found");

        LinkToolMapper.ApplyArgs(link, args);
        var updated = await _linkService.UpdateLinkAsync(link);
        return new { success = true, link = LinkToolMapper.ToSummary(updated) };
    }

    private async Task<object> HandleDeleteLink(JsonElement args)
    {
        var id = RequireInt(args, "id");
        var link = await _linkService.GetLinkAsync(id);
        if (link == null)
            throw new InvalidOperationException($"Link with ID {id} not found");

        var childCount = link.Type == LinkType.Folder
            ? (await _linkService.GetAllLinksAsync()).Count(l => l.ParentId == id)
            : 0;

        var deleted = await _linkService.DeleteLinkRecursiveAsync(id);
        return new
        {
            success = true,
            deletedCount = deleted.Count,
            deleted = deleted.Select(d => new { d.Name, type = d.Type.ToString() }),
            message = childCount > 0
                ? $"Deleted {deleted.Count} item(s) including {childCount} direct child(ren)"
                : "Link deleted successfully"
        };
    }

    private async Task<object> HandleMoveLink(JsonElement args)
    {
        var linkId = RequireInt(args, "linkId");
        int? newParentId = null;
        if (args.TryGetProperty("newParentId", out var parentEl) && parentEl.ValueKind != JsonValueKind.Null)
            newParentId = parentEl.GetInt32();

        var newSortOrder = RequireInt(args, "newSortOrder");
        var moved = await _linkService.MoveLinkAsync(linkId, newParentId, newSortOrder);
        return new { success = moved, linkId, newParentId, newSortOrder };
    }

    private async Task<object> HandleToggleFavorite(JsonElement args)
    {
        var id = RequireInt(args, "id");
        await _linkService.ToggleFavoriteAsync(id);
        var link = await _linkService.GetLinkAsync(id);
        return new { success = true, id, isFavorite = link?.IsFavorite ?? false };
    }

    private async Task<object> HandleListTags()
    {
        var tags = await _tagService.GetAllTagsAsync();
        return new
        {
            tags = tags.Select(t => new { t.Id, t.Name, t.Color, t.Description })
        };
    }

    private async Task<object> HandleGetTagsForLink(JsonElement args)
    {
        var linkId = RequireInt(args, "linkId");
        var tags = await _tagService.GetTagsForLinkAsync(linkId);
        return new
        {
            linkId,
            tags = tags.Select(t => new { t.Id, t.Name, t.Color, t.Description })
        };
    }

    private async Task<object> HandleCreateTag(JsonElement args)
    {
        var name = RequireString(args, "name");
        var color = args.TryGetProperty("color", out var colorEl) ? colorEl.GetString() : "#3B82F6";
        var description = args.TryGetProperty("description", out var descEl) ? descEl.GetString() : null;

        var tag = new Tag
        {
            Name = name,
            Color = color ?? "#3B82F6",
            Description = description
        };

        var created = await _tagService.CreateTagAsync(tag);
        return new { success = true, id = created.Id, tag = new { created.Id, created.Name, created.Color, created.Description } };
    }

    private async Task<object> HandleUpdateTag(JsonElement args)
    {
        var id = RequireInt(args, "id");
        var tag = await _tagService.GetTagAsync(id)
            ?? throw new InvalidOperationException($"Tag with ID {id} not found");

        if (args.TryGetProperty("name", out var nameEl))
            tag.Name = nameEl.GetString() ?? tag.Name;
        if (args.TryGetProperty("color", out var colorEl))
            tag.Color = colorEl.GetString() ?? tag.Color;
        if (args.TryGetProperty("description", out var descEl))
            tag.Description = descEl.ValueKind == JsonValueKind.Null ? null : descEl.GetString();

        var updated = await _tagService.UpdateTagAsync(tag);
        return new { success = true, tag = new { updated.Id, updated.Name, updated.Color, updated.Description } };
    }

    private async Task<object> HandleDeleteTag(JsonElement args)
    {
        var id = RequireInt(args, "id");
        var deleted = await _tagService.DeleteTagAsync(id);
        return new { success = deleted, id };
    }

    private async Task<object> HandleAddTagToLink(JsonElement args)
    {
        var linkId = RequireInt(args, "linkId");
        var tagId = RequireInt(args, "tagId");
        var added = await _tagService.AddTagToLinkAsync(linkId, tagId);
        return new { success = added, linkId, tagId };
    }

    private async Task<object> HandleRemoveTagFromLink(JsonElement args)
    {
        var linkId = RequireInt(args, "linkId");
        var tagId = RequireInt(args, "tagId");
        var removed = await _tagService.RemoveTagFromLinkAsync(linkId, tagId);
        return new { success = removed, linkId, tagId };
    }

    private async Task<object> HandleExportData()
    {
        var links = await _linkService.GetAllLinksAsync();
        var tempPath = Path.Combine(Path.GetTempPath(), $"winwork-export-{DateTime.Now:yyyyMMdd-HHmmss}.csv");
        await _importExportService.ExportToCsvAsync(links, tempPath);
        return new { success = true, path = tempPath, message = "Data exported successfully" };
    }

    private static int RequireInt(JsonElement args, string property)
    {
        if (!args.TryGetProperty(property, out var el))
            throw new ArgumentException($"Missing '{property}' parameter");
        return el.GetInt32();
    }

    private static string RequireString(JsonElement args, string property)
    {
        if (!args.TryGetProperty(property, out var el))
            throw new ArgumentException($"Missing '{property}' parameter");
        return el.GetString() ?? string.Empty;
    }
}
