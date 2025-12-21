using WinWork.Models;

namespace WinWork.Core.Interfaces;

public interface IAppTriggerService
{
    Task<List<AppTrigger>> GetTriggersAsync(int appId);
    Task<List<AppTrigger>> GetActiveCronTriggersAsync();
    Task<List<AppTrigger>> GetStartupTriggersAsync();
    Task<AppTrigger?> GetTriggerAsync(int triggerId);
    Task<AppTrigger> CreateTriggerAsync(AppTrigger trigger);
    Task<bool> UpdateTriggerAsync(AppTrigger trigger);
    Task<bool> DeleteTriggerAsync(int triggerId);
    Task<bool> EnableTriggerAsync(int triggerId, bool enabled);
}
