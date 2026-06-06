using Microsoft.EntityFrameworkCore;
using WinWork.Core.Interfaces;
using WinWork.Data;
using WinWork.Models;

namespace WinWork.Core.Services;

public class AppTriggerService : IAppTriggerService
{
    private readonly IDbContextFactory<WinWorkDbContext> _contextFactory;

    public AppTriggerService(IDbContextFactory<WinWorkDbContext> contextFactory)
    {
        _contextFactory = contextFactory;
    }

    public async Task<List<AppTrigger>> GetTriggersAsync(int appId)
    {
        using var context = await _contextFactory.CreateDbContextAsync();
        return await context.AppTriggers
            .Where(t => t.AppId == appId)
            .OrderBy(t => t.TriggerType)
            .ToListAsync();
    }

    public async Task<List<AppTrigger>> GetActiveCronTriggersAsync()
    {
        using var context = await _contextFactory.CreateDbContextAsync();
        return await context.AppTriggers
            .Where(t => t.TriggerType == "Cron" && t.IsEnabled)
            .ToListAsync();
    }

    public async Task<List<AppTrigger>> GetStartupTriggersAsync()
    {
        using var context = await _contextFactory.CreateDbContextAsync();
        return await context.AppTriggers
            .Where(t => t.TriggerType == "Startup" && t.IsEnabled)
            .ToListAsync();
    }

    public async Task<AppTrigger?> GetTriggerAsync(int triggerId)
    {
        using var context = await _contextFactory.CreateDbContextAsync();
        return await context.AppTriggers.FindAsync(triggerId);
    }

    public async Task<AppTrigger> CreateTriggerAsync(AppTrigger trigger)
    {
        using var context = await _contextFactory.CreateDbContextAsync();
        trigger.CreatedAt = DateTime.UtcNow;
        context.AppTriggers.Add(trigger);
        await context.SaveChangesAsync();
        return trigger;
    }

    public async Task<bool> UpdateTriggerAsync(AppTrigger trigger)
    {
        using var context = await _contextFactory.CreateDbContextAsync();
        context.AppTriggers.Update(trigger);
        return await context.SaveChangesAsync() > 0;
    }

    public async Task<bool> DeleteTriggerAsync(int triggerId)
    {
        using var context = await _contextFactory.CreateDbContextAsync();
        var trigger = await context.AppTriggers.FindAsync(triggerId);
        if (trigger == null) return false;

        context.AppTriggers.Remove(trigger);
        return await context.SaveChangesAsync() > 0;
    }

    public async Task<bool> EnableTriggerAsync(int triggerId, bool enabled)
    {
        using var context = await _contextFactory.CreateDbContextAsync();
        var trigger = await context.AppTriggers.FindAsync(triggerId);
        if (trigger == null) return false;

        trigger.IsEnabled = enabled;
        return await context.SaveChangesAsync() > 0;
    }
}
