using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using WinWork.Models;

namespace WinWork.Core.Interfaces;

/// <summary>
/// Service for managing and executing apps
/// </summary>
public interface IAppService
{
    // CRUD operations
    Task<App> GetAppAsync(int id);
    Task<IEnumerable<App>> GetAllAppsAsync();
    Task<IEnumerable<App>> GetMenuAppsAsync();
    Task<IEnumerable<App>> GetServiceAppsAsync();
    Task<App> CreateAppAsync(App app);
    Task<App> UpdateAppAsync(App app);
    Task DeleteAppAsync(int id);

    // Execution
    Task<AppExecutionResult> ExecuteAppAsync(
        int appId, 
        Dictionary<string, object>? initialVariables = null,
        int? parentExecutionId = null,
        CancellationToken cancellationToken = default);
    
    // Execution history
    Task<IEnumerable<AppExecutionLog>> GetExecutionHistoryAsync(int appId, int limit = 100);
    
    // Versioning
    Task<AppVersion> PublishAppAsync(int appId, string? releaseNotes = null);
    Task<IEnumerable<AppVersion>> GetAppVersionsAsync(int appId);
    Task RestoreAppVersionAsync(int appId, int versionNumber);
}

/// <summary>
/// Result of app execution
/// </summary>
public class AppExecutionResult
{
    public int ExecutionLogId { get; set; }
    public bool Success { get; set; }
    public string? ErrorMessage { get; set; }
    public Dictionary<string, object> Variables { get; set; } = new();
    public DateTime StartedAt { get; set; }
    public DateTime CompletedAt { get; set; }
}
