using WinWork.Models;

namespace WinWork.Data.Repositories;

public interface ILinkRuleRepository
{
    Task<IEnumerable<LinkRule>> GetAllAsync();
    Task<LinkRule?> GetByIdAsync(int id);
    Task<IEnumerable<LinkRule>> GetByLinkIdAsync(int linkId);
    Task<IEnumerable<LinkRule>> GetEnabledByLinkAndTriggerAsync(int linkId, RuleTriggerEvent trigger);
    Task<LinkRule> CreateAsync(LinkRule rule);
    Task<LinkRule> UpdateAsync(LinkRule rule);
    Task<bool> DeleteAsync(int id);
}
