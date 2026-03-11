using WinWork.Core.Interfaces;
using WinWork.Data.Repositories;
using WinWork.Models;

namespace WinWork.Core.Services;

public class LinkRuleService : ILinkRuleService
{
    private readonly ILinkRuleRepository _repository;

    public LinkRuleService(ILinkRuleRepository repository)
    {
        _repository = repository;
    }

    public async Task<IEnumerable<LinkRule>> GetAllAsync()
        => await _repository.GetAllAsync();

    public async Task<LinkRule?> GetByIdAsync(int id)
        => await _repository.GetByIdAsync(id);

    public async Task<IEnumerable<LinkRule>> GetByLinkIdAsync(int linkId)
        => await _repository.GetByLinkIdAsync(linkId);

    public async Task<LinkRule> CreateAsync(LinkRule rule)
        => await _repository.CreateAsync(rule);

    public async Task<LinkRule> UpdateAsync(LinkRule rule)
        => await _repository.UpdateAsync(rule);

    public async Task<bool> DeleteAsync(int id)
        => await _repository.DeleteAsync(id);
}
