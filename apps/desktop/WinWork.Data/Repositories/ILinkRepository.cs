using System.Collections.Generic;
using WinWork.Models;

namespace WinWork.Data.Repositories;

/// <summary>
/// Repository interface for Link entities
/// </summary>
public interface ILinkRepository
{
    Task<IEnumerable<Link>> GetAllAsync();
    /// <summary>All links with tags, without eager-loading the Children graph.</summary>
    Task<IReadOnlyList<Link>> GetAllFlatAsync();
    Task<IReadOnlyList<Link>> GetStartupEnabledAsync();
    Task<IReadOnlyList<Link>> GetCronEnabledAsync();
    Task<IReadOnlyList<Link>> GetReminderCandidatesAsync();
    Task<IReadOnlyList<Link>> GetPinnedStickyNotesAsync();
    Task<IReadOnlyList<Link>> GetByTrayMenuPlacementAsync(string placement);
    Task<Link?> GetByIdAsync(int id);
    Task<IEnumerable<Link>> GetRootLinksAsync();
    Task<IEnumerable<Link>> GetChildrenAsync(int parentId);
    Task<IEnumerable<Link>> SearchAsync(string searchTerm);
    Task<IEnumerable<Link>> SearchByNameAsync(string searchTerm);
    Task<IEnumerable<Link>> SearchByUrlAsync(string searchTerm, HashSet<int>? excludeIds = null);
    Task<IEnumerable<Link>> GetByTagAsync(int tagId);
    Task<IEnumerable<Link>> GetMostAccessedAsync(int count = 10);
    Task<IEnumerable<Link>> GetRecentlyAccessedAsync(int count = 10);
    Task<IEnumerable<Link>> GetFavoritesAsync();
    Task<IEnumerable<Link>> GetByMenuPlacementAsync(string placement);
    Task ToggleFavoriteAsync(int id);
    Task<Link> CreateAsync(Link link);
    Task<Link> UpdateAsync(Link link);
    Task<bool> DeleteAsync(int id);
    Task UpdateAccessInfoAsync(int id);
    Task<bool> MoveAsync(int linkId, int? newParentId, int newSortOrder);
    Task<int> GetMaxSortOrderAsync(int? parentId);
}
