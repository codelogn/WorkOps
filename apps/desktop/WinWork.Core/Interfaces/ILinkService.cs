using System.Collections.Generic;
using System.Threading.Tasks;
using WinWork.Models;

namespace WinWork.Core.Interfaces
{
    public interface ILinkService
    {
    Task<IEnumerable<Link>> GetAllLinksAsync();
    Task<IReadOnlyList<Link>> GetAllLinksFlatAsync();
    Task<IReadOnlyList<Link>> GetReminderCandidateLinksAsync();
    Task<IReadOnlyList<Link>> GetCronEnabledLinksAsync();
    Task<IReadOnlyList<Link>> GetPinnedStickyNotesAsync();
    Task<IReadOnlyList<Link>> GetByTrayMenuPlacementAsync(string placement);
    Task<Link?> GetLinkAsync(int id);
    Task<IEnumerable<Link>> GetRootLinksAsync();
    Task<IEnumerable<Link>> GetChildLinksAsync(int parentId);
    Task<Link> CreateLinkAsync(Link link);
    Task<Link> UpdateLinkAsync(Link link);
    Task<bool> MoveLinkAsync(int linkId, int? newParentId, int newSortOrder);
    Task<Link> DuplicateLinkAsync(int linkId, int? newParentId);
    Task<int> GetMaxSortOrderAsync(int? parentId);
    Task<List<(string Name, LinkType Type)>> DeleteLinkRecursiveAsync(int id);
    Task<bool> ValidateLinkAsync(Link link);
    Task OpenLinkAsync(int linkId);
    Task<IEnumerable<Link>> SearchLinksAsync(string searchTerm);
    Task<IEnumerable<Link>> SearchByNameAsync(string searchTerm);
    Task<IEnumerable<Link>> SearchByUrlAsync(string searchTerm, HashSet<int>? excludeIds = null);
    Task<bool> DeleteLinkAsync(int id);
    Task<IEnumerable<Link>> GetStartupEnabledLinksAsync();
    Task<IEnumerable<Link>> GetFavoritesAsync();
    Task<IEnumerable<Link>> GetByMenuPlacementAsync(string placement);
    Task<IEnumerable<Link>> GetRecentLinksAsync(int count = 20);
    Task ToggleFavoriteAsync(int id);
    Task UpdateAccessInfoAsync(int linkId);
    }
}
