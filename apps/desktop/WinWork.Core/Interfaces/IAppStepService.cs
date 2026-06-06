using System.Collections.Generic;
using System.Threading.Tasks;
using WinWork.Models;

namespace WinWork.Core.Interfaces;

/// <summary>
/// Service for managing app steps and connections
/// </summary>
public interface IAppStepService
{
    Task<AppStep> GetStepAsync(int id);
    Task<IEnumerable<AppStep>> GetAppStepsAsync(int appId);
    Task<AppStep> CreateStepAsync(AppStep step);
    Task<AppStep> UpdateStepAsync(AppStep step);
    Task DeleteStepAsync(int id);
    
    // Connections
    Task<StepConnection> CreateConnectionAsync(StepConnection connection);
    Task DeleteConnectionAsync(int id);
    Task<IEnumerable<StepConnection>> GetAppConnectionsAsync(int appId);
}
