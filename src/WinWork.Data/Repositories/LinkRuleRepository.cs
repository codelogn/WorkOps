using Microsoft.EntityFrameworkCore;
using WinWork.Models;

namespace WinWork.Data.Repositories;

public class LinkRuleRepository : ILinkRuleRepository
{
    private readonly WinWorkDbContext _context;

    public LinkRuleRepository(WinWorkDbContext context)
    {
        _context = context;
    }

    public async Task<IEnumerable<LinkRule>> GetAllAsync()
    {
        return await _context.LinkRules
            .Include(r => r.Actions.OrderBy(a => a.SortOrder))
            .Include(r => r.Link)
            .OrderBy(r => r.Priority)
            .ToListAsync();
    }

    public async Task<LinkRule?> GetByIdAsync(int id)
    {
        return await _context.LinkRules
            .Include(r => r.Actions.OrderBy(a => a.SortOrder))
            .Include(r => r.Link)
            .FirstOrDefaultAsync(r => r.Id == id);
    }

    public async Task<IEnumerable<LinkRule>> GetByLinkIdAsync(int linkId)
    {
        return await _context.LinkRules
            .Include(r => r.Actions.OrderBy(a => a.SortOrder))
            .Where(r => r.LinkId == linkId)
            .OrderBy(r => r.Priority)
            .ToListAsync();
    }

    public async Task<IEnumerable<LinkRule>> GetEnabledByLinkAndTriggerAsync(int linkId, RuleTriggerEvent trigger)
    {
        return await _context.LinkRules
            .Include(r => r.Actions.OrderBy(a => a.SortOrder))
            .Where(r => r.LinkId == linkId && r.IsEnabled && r.TriggerEvent == trigger)
            .OrderBy(r => r.Priority)
            .ToListAsync();
    }

    public async Task<LinkRule> CreateAsync(LinkRule rule)
    {
        _context.LinkRules.Add(rule);
        await _context.SaveChangesAsync();
        return rule;
    }

    public async Task<LinkRule> UpdateAsync(LinkRule rule)
    {
        rule.UpdatedAt = DateTime.UtcNow;
        _context.LinkRules.Update(rule);
        await _context.SaveChangesAsync();
        return rule;
    }

    public async Task<bool> DeleteAsync(int id)
    {
        var rule = await _context.LinkRules.FindAsync(id);
        if (rule == null) return false;
        _context.LinkRules.Remove(rule);
        await _context.SaveChangesAsync();
        return true;
    }
}
