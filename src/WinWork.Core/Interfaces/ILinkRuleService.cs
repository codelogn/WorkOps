using WinWork.Models;

namespace WinWork.Core.Interfaces;

public interface ILinkRuleService
{
    Task<IEnumerable<LinkRule>> GetAllAsync();
    Task<LinkRule?> GetByIdAsync(int id);
    Task<IEnumerable<LinkRule>> GetByLinkIdAsync(int linkId);
    Task<LinkRule> CreateAsync(LinkRule rule);
    Task<LinkRule> UpdateAsync(LinkRule rule);
    Task<bool> DeleteAsync(int id);
}
