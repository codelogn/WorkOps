using System.Collections.Generic;
using WinWork.Models;
using WinWork.Data.Repositories;

namespace WinWork.Core.Services;

/// <summary>
/// Service implementation for link management operations
/// </summary>
public class LinkService : WinWork.Core.Interfaces.ILinkService
{
    // Legacy method to satisfy interface; use DeleteLinkRecursiveAsync instead
    public async Task<bool> DeleteLinkAsync(int id)
    {
        var deleted = await DeleteLinkRecursiveAsync(id);
        return deleted.Count > 0;
    }
    private readonly ILinkRepository _linkRepository;
    private readonly ILinkOpenerService _linkOpenerService;
    private readonly IDataChangeNotifier? _changeNotifier;

    public LinkService(ILinkRepository linkRepository, ILinkOpenerService linkOpenerService, IDataChangeNotifier? changeNotifier = null)
    {
        _linkRepository = linkRepository;
        _linkOpenerService = linkOpenerService;
        _changeNotifier = changeNotifier;
    }

    public async Task<IEnumerable<Link>> GetAllLinksAsync()
    {
        return await _linkRepository.GetAllAsync();
    }

    public async Task<IReadOnlyList<Link>> GetAllLinksFlatAsync()
    {
        return await _linkRepository.GetAllFlatAsync();
    }

    public async Task<IReadOnlyList<Link>> GetReminderCandidateLinksAsync()
    {
        return await _linkRepository.GetReminderCandidatesAsync();
    }

    public async Task<IReadOnlyList<Link>> GetCronEnabledLinksAsync()
    {
        return await _linkRepository.GetCronEnabledAsync();
    }

    public async Task<IReadOnlyList<Link>> GetPinnedStickyNotesAsync()
    {
        return await _linkRepository.GetPinnedStickyNotesAsync();
    }

    public async Task<IReadOnlyList<Link>> GetByTrayMenuPlacementAsync(string placement)
    {
        return await _linkRepository.GetByTrayMenuPlacementAsync(placement);
    }

    public async Task<Link?> GetLinkAsync(int id)
    {
        return await _linkRepository.GetByIdAsync(id);
    }

    public async Task<IEnumerable<Link>> GetRootLinksAsync()
    {
        return await _linkRepository.GetRootLinksAsync();
    }

    public async Task<IEnumerable<Link>> GetChildLinksAsync(int parentId)
    {
        return await _linkRepository.GetChildrenAsync(parentId);
    }

    public async Task<IEnumerable<Link>> SearchLinksAsync(string searchTerm)
    {
        if (string.IsNullOrWhiteSpace(searchTerm))
            return Enumerable.Empty<Link>();

        return await _linkRepository.SearchAsync(searchTerm.Trim());
    }

    public async Task<IEnumerable<Link>> SearchByNameAsync(string searchTerm)
    {
        if (string.IsNullOrWhiteSpace(searchTerm))
            return Enumerable.Empty<Link>();

        return await _linkRepository.SearchByNameAsync(searchTerm.Trim());
    }

    public async Task<IEnumerable<Link>> SearchByUrlAsync(string searchTerm, HashSet<int>? excludeIds = null)
    {
        if (string.IsNullOrWhiteSpace(searchTerm))
            return Enumerable.Empty<Link>();

        return await _linkRepository.SearchByUrlAsync(searchTerm.Trim(), excludeIds);
    }

    public async Task<IEnumerable<Link>> GetLinksByTagAsync(int tagId)
    {
        return await _linkRepository.GetByTagAsync(tagId);
    }

    public async Task<IEnumerable<Link>> GetMostAccessedLinksAsync(int count = 10)
    {
        return await _linkRepository.GetMostAccessedAsync(count);
    }

    public async Task<IEnumerable<Link>> GetRecentLinksAsync(int count = 10)
    {
        return await _linkRepository.GetRecentlyAccessedAsync(count);
    }

    public async Task<Link> CreateLinkAsync(Link link)
    {
        if (!await ValidateLinkAsync(link))
            throw new ArgumentException("Invalid link data", nameof(link));

        // Set default values
        if (string.IsNullOrWhiteSpace(link.Name))
            throw new ArgumentException("Link name is required", nameof(link));

        // For terminal links, Command is required. For other non-folder/notes/time/todo types, Url is required.
        if (link.Type == LinkType.Terminal)
        {
            if (string.IsNullOrWhiteSpace(link.Command))
                throw new ArgumentException("Command is required for Terminal links", nameof(link));
        }
        else if (link.Type != LinkType.Folder && link.Type != LinkType.Notes && link.Type != LinkType.ToDo && link.Type != LinkType.Slideshow && link.Type != LinkType.StickyNote && link.Type != LinkType.EventAutomation && link.Type != LinkType.WebService && link.Type != LinkType.Terminals && link.Type != LinkType.Server && link.Type != LinkType.Whiteboard && link.Type != LinkType.Spreadsheet && string.IsNullOrWhiteSpace(link.Url))
        {
            throw new ArgumentException("URL is required for link types (except folders, notes, todos, slideshows, sticky notes, and whiteboards)", nameof(link));
        }

        var created = await _linkRepository.CreateAsync(link);
        _changeNotifier?.NotifyLinkChanged(created.Id, DataChangeKind.Created, created);
        return created;
    }

    public async Task<Link> UpdateLinkAsync(Link link)
    {
        if (!await ValidateLinkAsync(link))
            throw new ArgumentException("Invalid link data", nameof(link));

        var existingLink = await _linkRepository.GetByIdAsync(link.Id);
        if (existingLink == null)
            throw new InvalidOperationException($"Link with ID {link.Id} not found");

        var updated = await _linkRepository.UpdateAsync(link);
        _changeNotifier?.NotifyLinkChanged(updated.Id, DataChangeKind.Updated, updated);
        return updated;
    }

    public async Task<List<(string Name, LinkType Type)>> DeleteLinkRecursiveAsync(int id)
    {
        var deletedItems = new List<(string Name, LinkType Type)>();
        var link = await _linkRepository.GetByIdAsync(id);
        if (link == null)
            return deletedItems;

        // Recursively delete children first
        if (link.Children != null && link.Children.Any())
        {
            foreach (var child in link.Children.ToList())
            {
                var childDeleted = await DeleteLinkRecursiveAsync(child.Id);
                deletedItems.AddRange(childDeleted);
            }
        }

        // Delete this link
        await _linkRepository.DeleteAsync(id);
        deletedItems.Add((link.Name, link.Type));
        _changeNotifier?.NotifyLinkChanged(id, DataChangeKind.Deleted);
        return deletedItems;
    }

    public async Task<bool> MoveLinkAsync(int linkId, int? newParentId, int newSortOrder)
    {
        // Validate that we're not creating a circular reference
        if (newParentId.HasValue)
        {
            var targetParent = await _linkRepository.GetByIdAsync(newParentId.Value);
            if (targetParent == null)
                throw new ArgumentException($"Parent link with ID {newParentId} not found");

            // Check for circular reference (moving a folder into one of its descendants)
            var movingLink = await _linkRepository.GetByIdAsync(linkId);
            if (movingLink?.Type == LinkType.Folder)
            {
                if (await IsDescendant(newParentId.Value, linkId))
                    throw new InvalidOperationException("Cannot move folder into one of its descendants");
            }
        }

        var moved = await _linkRepository.MoveAsync(linkId, newParentId, newSortOrder);
        if (moved)
            _changeNotifier?.NotifyLinkChanged(linkId, DataChangeKind.Updated);
        return moved;
    }

    public async Task<int> GetMaxSortOrderAsync(int? parentId)
    {
        return await _linkRepository.GetMaxSortOrderAsync(parentId);
    }

    /// <summary>
    /// Deep-copies a link (and, for folders, its entire subtree) under <paramref name="newParentId"/>.
    /// The top-level copy's name gets a " (Copy)" suffix; descendants keep their names.
    /// Returns the newly created top-level link.
    /// </summary>
    public async Task<Link> DuplicateLinkAsync(int linkId, int? newParentId)
    {
        var source = await _linkRepository.GetByIdAsync(linkId);
        if (source == null)
            throw new ArgumentException($"Link with ID {linkId} not found", nameof(linkId));

        if (newParentId.HasValue)
        {
            var targetParent = await _linkRepository.GetByIdAsync(newParentId.Value);
            if (targetParent == null)
                throw new ArgumentException($"Parent link with ID {newParentId} not found", nameof(newParentId));
        }

        var maxOrder = await _linkRepository.GetMaxSortOrderAsync(newParentId);
        var topCopy = await CloneSubtreeAsync(source, newParentId, maxOrder + 1, source.Name + " (Copy)");
        return topCopy;
    }

    /// <summary>
    /// Recursively clones <paramref name="source"/> and its children under the given parent.
    /// </summary>
    private async Task<Link> CloneSubtreeAsync(Link source, int? newParentId, int sortOrder, string name)
    {
        var copy = CloneLinkFields(source);
        copy.Name = name;
        copy.ParentId = newParentId;
        copy.SortOrder = sortOrder;
        copy.CreatedAt = DateTime.UtcNow;
        copy.UpdatedAt = DateTime.UtcNow;

        var created = await _linkRepository.CreateAsync(copy);
        _changeNotifier?.NotifyLinkChanged(created.Id, DataChangeKind.Created, created);

        var children = await _linkRepository.GetChildrenAsync(source.Id);
        var childOrder = 0;
        foreach (var child in children.OrderBy(c => c.SortOrder))
        {
            await CloneSubtreeAsync(child, created.Id, childOrder++, child.Name);
        }

        return created;
    }

    /// <summary>
    /// Copies all persisted value fields of a link into a new instance (no Id, no navigation
    /// properties, no access history). Parent/sort/name/timestamps are set by the caller.
    /// </summary>
    private static Link CloneLinkFields(Link source) => new Link
    {
        Url = source.Url,
        Type = source.Type,
        Command = source.Command,
        TerminalType = source.TerminalType,
        CronSchedule = source.CronSchedule,
        EnableCronSchedule = source.EnableCronSchedule,
        Description = source.Description,
        Notes = source.Notes,
        NotesSearchText = source.NotesSearchText,
        IconPath = source.IconPath,
        IsHotclick = source.IsHotclick,
        IsWinStartEnabled = source.IsWinStartEnabled,
        StartAt = source.StartAt,
        PreviousStartAt = source.PreviousStartAt,
        RecurrenceKind = source.RecurrenceKind,
        NotifyBeforeMinutes = source.NotifyBeforeMinutes,
        RecurrenceRuleJson = source.RecurrenceRuleJson,
        EnableReminder = source.EnableReminder,
        MinutesInterval = source.MinutesInterval,
        NotificationType = source.NotificationType,
        Status = source.Status,
        Priority = source.Priority,
        TrayMenuPlacement = source.TrayMenuPlacement,
        MenuPlacement = source.MenuPlacement,
        FolderOpenTargets = source.FolderOpenTargets,
        SlideshowConfigJson = source.SlideshowConfigJson,
        StickyNoteColor = source.StickyNoteColor,
        StickyNoteFontColor = source.StickyNoteFontColor,
        StickyNoteFontFamily = source.StickyNoteFontFamily,
        StickyNoteFontSize = source.StickyNoteFontSize,
        StickyNotePinned = source.StickyNotePinned,
        EventAutomationConfigJson = source.EventAutomationConfigJson,
        WebServiceConfigJson = source.WebServiceConfigJson,
        TerminalsConfigJson = source.TerminalsConfigJson,
        ServerConfigJson = source.ServerConfigJson,
        WhiteboardConfigJson = source.WhiteboardConfigJson,
        WhiteboardSearchText = source.WhiteboardSearchText,
        SpreadsheetConfigJson = source.SpreadsheetConfigJson,
        SpreadsheetSearchText = source.SpreadsheetSearchText,
        // Intentionally NOT copied: IsFavorite (avoid duplicate favorites),
        // LastAccessedAt / AccessCount (fresh copy), IsExpanded / IsSelected (UI state).
    };

    public async Task OpenLinkAsync(int linkId)
    {
        var link = await _linkRepository.GetByIdAsync(linkId);
        if (link == null)
            throw new ArgumentException($"Link with ID {linkId} not found");

        if (link.Type == LinkType.Folder)
            throw new InvalidOperationException("Cannot open a folder link");

        var opened = await _linkOpenerService.OpenAsync(link);
        if (opened)
        {
            await _linkRepository.UpdateAccessInfoAsync(linkId);
        }
    }

    public Task<bool> ValidateLinkAsync(Link link)
    {
        if (link == null)
            return Task.FromResult(false);

        if (string.IsNullOrWhiteSpace(link.Name))
            return Task.FromResult(false);

        // Terminal links validate by Command (not Url). Server items keep their connection in ServerConfigJson, not Url.
        // Other types (except Folder/Notes/Time/ToDo) require Url and must pass opener validation.
        if (link.Type == LinkType.Terminal)
        {
            if (string.IsNullOrWhiteSpace(link.Command))
                return Task.FromResult(false);
        }
        else if (link.Type != LinkType.Folder && link.Type != LinkType.Notes && link.Type != LinkType.ToDo && link.Type != LinkType.Slideshow && link.Type != LinkType.StickyNote && link.Type != LinkType.EventAutomation && link.Type != LinkType.WebService && link.Type != LinkType.Terminals && link.Type != LinkType.Server && link.Type != LinkType.Whiteboard && link.Type != LinkType.Spreadsheet)
        {
            if (string.IsNullOrWhiteSpace(link.Url))
                return Task.FromResult(false);

            if (!_linkOpenerService.ValidateLink(link.Url, link.Type))
                return Task.FromResult(false);
        }

        return Task.FromResult(true);
    }

    private async Task<bool> IsDescendant(int potentialDescendant, int ancestor)
    {
        var current = await _linkRepository.GetByIdAsync(potentialDescendant);
        while (current?.ParentId != null)
        {
            if (current.ParentId == ancestor)
                return true;
            current = await _linkRepository.GetByIdAsync(current.ParentId.Value);
        }
        return false;
    }

    public async Task<IEnumerable<Link>> GetStartupEnabledLinksAsync()
    {
        return await _linkRepository.GetStartupEnabledAsync();
    }

    public async Task<IEnumerable<Link>> GetFavoritesAsync()
    {
        return await _linkRepository.GetFavoritesAsync();
    }

    public async Task<IEnumerable<Link>> GetByMenuPlacementAsync(string placement)
    {
        return await _linkRepository.GetByMenuPlacementAsync(placement);
    }

    public async Task ToggleFavoriteAsync(int id)
    {
        await _linkRepository.ToggleFavoriteAsync(id);
        _changeNotifier?.NotifyLinkChanged(id, DataChangeKind.Updated);
    }

    public async Task UpdateAccessInfoAsync(int linkId)
    {
        await _linkRepository.UpdateAccessInfoAsync(linkId);
    }
}
