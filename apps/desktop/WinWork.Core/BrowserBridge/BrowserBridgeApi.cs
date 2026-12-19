using WinWork.Core.Interfaces;
using WinWork.Models;

namespace WinWork.Core.BrowserBridge;

/// <summary>
/// Request handlers behind the Browser Bridge HTTP endpoints. Transport-agnostic so it can be
/// unit-tested with a mocked <see cref="ILinkService"/>; <see cref="BrowserBridgeService"/> maps
/// HTTP routes onto these methods. Create one per request (ILinkService is scoped).
/// </summary>
public sealed class BrowserBridgeApi
{
    private readonly ILinkService _links;
    private readonly string _defaultFolderName;

    public BrowserBridgeApi(ILinkService links, string? defaultFolderName = null)
    {
        _links = links;
        _defaultFolderName = string.IsNullOrWhiteSpace(defaultFolderName)
            ? BrowserBridgeRules.DefaultFolderName
            : defaultFolderName.Trim();
    }

    public string DefaultFolderName => _defaultFolderName;

    /// <summary>GET /api/v1/folders</summary>
    public async Task<IReadOnlyList<BridgeFolder>> GetFoldersAsync()
    {
        var all = await _links.GetAllLinksFlatAsync();
        return BrowserBridgeRules.BuildFolderPaths(all);
    }

    /// <summary>GET /api/v1/links/search?q=&amp;limit=</summary>
    public async Task<IReadOnlyList<BridgeLink>> SearchAsync(string? query, int? limit)
    {
        var all = await _links.GetAllLinksFlatAsync();
        var folders = FolderMap(all);
        return BrowserBridgeRules
            .RankWebLinks(all, query, BrowserBridgeRules.ClampLimit(limit))
            .Select(l => ToDto(l, folders))
            .ToList();
    }

    /// <summary>GET /api/v1/links/recent?limit= — newest saved web links, not recently opened.</summary>
    public async Task<IReadOnlyList<BridgeLink>> GetRecentAsync(int? limit)
    {
        var all = await _links.GetAllLinksFlatAsync();
        var folders = FolderMap(all);
        return all.Where(BrowserBridgeRules.IsSearchableWebLink)
            .OrderByDescending(l => l.CreatedAt)
            .ThenByDescending(l => l.Id)
            .Take(BrowserBridgeRules.ClampLimit(limit))
            .Select(l => ToDto(l, folders))
            .ToList();
    }

    /// <summary>GET /api/v1/links/lookup?url= — the saved link matching this page, if any.</summary>
    public async Task<BridgeLink?> LookupAsync(string? url)
    {
        if (!BrowserBridgeRules.IsWebUrl(url)) return null;
        var target = BrowserBridgeRules.NormalizeUrl(url);
        var all = await _links.GetAllLinksFlatAsync();
        var match = all
            .Where(BrowserBridgeRules.IsSearchableWebLink)
            .Where(l => BrowserBridgeRules.NormalizeUrl(l.Url) == target)
            .OrderByDescending(l => l.UpdatedAt)
            .FirstOrDefault();
        return match == null ? null : ToDto(match, FolderMap(all));
    }

    /// <summary>GET /api/v1/links/export: all web links as CSV (see <see cref="BrowserBridgeCsv"/>).</summary>
    public async Task<BridgeExport> ExportAsync(DateTime? localNow = null)
    {
        var all = await _links.GetAllLinksFlatAsync();
        var csv = BrowserBridgeCsv.Build(all, out var count);
        return new BridgeExport(BrowserBridgeCsv.FileName(localNow ?? DateTime.Now), count, csv);
    }

    /// <summary>POST /api/v1/links — creates a WebUrl link.</summary>
    public async Task<BridgeLink> CreateAsync(BridgeSaveRequest request)
    {
        var (name, url, description) = Validate(request);
        var all = await _links.GetAllLinksFlatAsync();
        var parentId = await ResolveFolderAsync(request.FolderId, all);

        var link = new Link
        {
            Name = name,
            Url = url,
            Description = string.IsNullOrEmpty(description) ? null : description,
            Type = LinkType.WebUrl,
            ParentId = parentId,
            IsFavorite = request.IsFavorite,
            SortOrder = await _links.GetMaxSortOrderAsync(parentId) + 1,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };

        var created = await _links.CreateLinkAsync(link);
        return ToDto(created, FolderMap(await _links.GetAllLinksFlatAsync()));
    }

    /// <summary>PUT /api/v1/links/{id} — updates an existing WebUrl link (e.g. a duplicate).</summary>
    public async Task<BridgeLink> UpdateAsync(int id, BridgeSaveRequest request)
    {
        var (name, url, description) = Validate(request);
        var existing = await _links.GetLinkAsync(id);
        if (existing == null || existing.Type != LinkType.WebUrl)
            throw new BridgeRequestException($"Web link {id} was not found.", notFound: true);

        var all = await _links.GetAllLinksFlatAsync();
        var parentId = await ResolveFolderAsync(request.FolderId, all);

        if (existing.ParentId != parentId)
            existing.SortOrder = await _links.GetMaxSortOrderAsync(parentId) + 1;

        existing.Name = name;
        existing.Url = url;
        existing.Description = string.IsNullOrEmpty(description) ? null : description;
        existing.ParentId = parentId;
        existing.IsFavorite = request.IsFavorite;
        existing.UpdatedAt = DateTime.UtcNow;

        var updated = await _links.UpdateLinkAsync(existing);
        return ToDto(updated, FolderMap(await _links.GetAllLinksFlatAsync()));
    }

    /// <summary>POST /api/v1/links/{id}/opened — bumps AccessCount / LastAccessedAt.</summary>
    public async Task MarkOpenedAsync(int id)
    {
        var existing = await _links.GetLinkAsync(id);
        if (existing == null)
            throw new BridgeRequestException($"Link {id} was not found.", notFound: true);
        await _links.UpdateAccessInfoAsync(id);
    }

    // ---------------------------------------------------------------- helpers

    private static (string Name, string Url, string Description) Validate(BridgeSaveRequest? request)
    {
        if (request == null)
            throw new BridgeRequestException("Request body is required.");
        if (!BrowserBridgeRules.IsWebUrl(request.Url))
            throw new BridgeRequestException("Only http and https URLs can be saved.");

        var url = request.Url!.Trim();
        var name = BrowserBridgeRules.Clip(request.Name, BrowserBridgeRules.MaxNameLength);
        if (string.IsNullOrEmpty(name)) name = BrowserBridgeRules.HostOf(url);
        var description = BrowserBridgeRules.Clip(request.Description, BrowserBridgeRules.MaxDescriptionLength);
        return (name, url, description);
    }

    /// <summary>
    /// Returns the folder id to save into: the requested folder (must exist and be a folder),
    /// or the root-level default folder, which is created the first time it is needed.
    /// </summary>
    private async Task<int?> ResolveFolderAsync(int? folderId, IReadOnlyList<Link> all)
    {
        if (folderId is int id)
        {
            if (!all.Any(l => l.Id == id && l.Type == LinkType.Folder))
                throw new BridgeRequestException($"Folder {id} was not found.");
            return id;
        }

        var existing = all
            .Where(l => l.Type == LinkType.Folder && l.ParentId == null)
            .FirstOrDefault(l => string.Equals(l.Name?.Trim(), _defaultFolderName, StringComparison.OrdinalIgnoreCase));
        if (existing != null) return existing.Id;

        var folder = await _links.CreateLinkAsync(new Link
        {
            Name = _defaultFolderName,
            Type = LinkType.Folder,
            ParentId = null,
            Description = "Pages saved from the WorkOps browser extension",
            SortOrder = await _links.GetMaxSortOrderAsync(null) + 1,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        });
        return folder.Id;
    }

    private static Dictionary<int, Link> FolderMap(IEnumerable<Link> all) =>
        all.Where(l => l.Type == LinkType.Folder)
           .GroupBy(l => l.Id)
           .ToDictionary(g => g.Key, g => g.First());

    private static BridgeLink ToDto(Link link, IReadOnlyDictionary<int, Link> folders) => new(
        link.Id,
        link.Name,
        link.Url ?? string.Empty,
        link.Description ?? string.Empty,
        link.ParentId,
        BrowserBridgeRules.FolderPath(link.ParentId, folders),
        link.IsFavorite);
}
