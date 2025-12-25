using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using WinWork.Core.Interfaces;
using WinWork.Data;
using WinWork.Models;

namespace WinWork.Core.Services;

public class AppService : IAppService
{
    private readonly WinWorkDbContext _context;
    private readonly IComponentTypeService _componentTypeService;
    private readonly IWorkflowExecutor _workflowExecutor;
    private readonly ILogger<AppService> _logger;
    private readonly HashSet<int> _executionStack = new();

    public AppService(
        WinWorkDbContext context, 
        IComponentTypeService componentTypeService,
        IWorkflowExecutor workflowExecutor,
        ILogger<AppService> logger)
    {
        _context = context;
        _componentTypeService = componentTypeService;
        _workflowExecutor = workflowExecutor;
        _logger = logger;
    }

    public async Task<App> GetAppAsync(int id)
    {
        var app = await _context.Set<App>()
            .Include(a => a.Steps).ThenInclude(s => s.ComponentType)
            .Include(a => a.Triggers)
            .FirstOrDefaultAsync(a => a.Id == id);
            
        if (app == null)
            throw new KeyNotFoundException($"App with ID {id} not found");
            
        return app;
    }

    public async Task<IEnumerable<App>> GetAllAppsAsync()
    {
        return await _context.Set<App>()
            .Where(a => a.IsActive)
            .OrderBy(a => a.Name)
            .ToListAsync();
    }

    public async Task<IEnumerable<App>> GetMenuAppsAsync()
    {
        return await _context.Set<App>()
            .Where(a => a.IsActive && a.ShowInMenu)
            .OrderBy(a => a.Name)
            .ToListAsync();
    }

    public async Task<IEnumerable<App>> GetServiceAppsAsync()
    {
        return await _context.Set<App>()
            .Where(a => a.IsActive && a.RunAsService)
            .Include(a => a.Triggers)
            .OrderBy(a => a.Name)
            .ToListAsync();
    }

    public async Task<App> CreateAppAsync(App app)
    {
        app.CreatedAt = DateTime.UtcNow;
        app.UpdatedAt = DateTime.UtcNow;
        
        _context.Set<App>().Add(app);
        await _context.SaveChangesAsync();
        
        return app;
    }

    public async Task<App> UpdateAppAsync(App app)
    {
        app.UpdatedAt = DateTime.UtcNow;
        
        _context.Set<App>().Update(app);
        await _context.SaveChangesAsync();
        
        return app;
    }

    public async Task DeleteAppAsync(int id)
    {
        var app = await _context.Set<App>().FindAsync(id);
        if (app != null)
        {
            _context.Set<App>().Remove(app);
            await _context.SaveChangesAsync();
        }
    }

    public async Task<AppExecutionResult> ExecuteAppAsync(
        int appId,
        Dictionary<string, object>? initialVariables = null,
        int? parentExecutionId = null,
        CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("ExecuteAppAsync: Starting execution for AppId={AppId}", appId);
        
        // Circular dependency check
        if (_executionStack.Contains(appId))
        {
            _logger.LogError("ExecuteAppAsync: Circular dependency detected for AppId={AppId}", appId);
            throw new InvalidOperationException($"Circular dependency detected: App {appId} is already executing");
        }

        var startTime = DateTime.UtcNow;
        var executionLog = new AppExecutionLog
        {
            AppId = appId,
            TriggeredBy = parentExecutionId.HasValue ? $"App {parentExecutionId.Value}" : "Manual",
            StartedAt = startTime,
            Status = "Running",
            ParentExecutionId = parentExecutionId
        };

        _context.Set<AppExecutionLog>().Add(executionLog);
        await _context.SaveChangesAsync();
        _logger.LogDebug("ExecuteAppAsync: Created execution log Id={ExecutionLogId}", executionLog.Id);

        _executionStack.Add(appId);
        _logger.LogDebug("ExecuteAppAsync: Added AppId={AppId} to execution stack", appId);

        try
        {
            _logger.LogDebug("ExecuteAppAsync: Loading app with steps, connections, and component instances");
            
            // Load app with all necessary data for execution
            var app = await _context.Set<App>()
                .Include(a => a.Steps).ThenInclude(s => s.ComponentType)
                .Include(a => a.Steps).ThenInclude(s => s.ComponentInstance)
                .Include(a => a.Steps).ThenInclude(s => s.OutgoingConnections)
                .Include(a => a.Steps).ThenInclude(s => s.IncomingConnections)
                .Include(a => a.Triggers)
                .FirstOrDefaultAsync(a => a.Id == appId, cancellationToken);
                
            if (app == null)
                throw new KeyNotFoundException($"App with ID {appId} not found");
                
            _logger.LogInformation("ExecuteAppAsync: Loaded app '{AppName}' with {StepCount} steps", app.Name, app.Steps.Count);
            
            // Convert initial variables to nullable dictionary for WorkflowExecutor
            var variables = initialVariables?.ToDictionary(
                kvp => kvp.Key, 
                kvp => (object?)kvp.Value) ?? new Dictionary<string, object?>();

            // Execute using the new graph-based WorkflowExecutor
            var result = await _workflowExecutor.ExecuteAsync(app, variables, cancellationToken);

            // Update execution log
            executionLog.Status = result.Success ? "Success" : "Failed";
            executionLog.ErrorMessage = result.ErrorMessage;
            executionLog.CompletedAt = DateTime.UtcNow;
            executionLog.ExecutionData = JsonSerializer.Serialize(new
            {
                Variables = result.Variables,
                StepResults = result.StepResults.Select(kvp => new
                {
                    StepName = kvp.Key,
                    Success = kvp.Value.Success,
                    Duration = kvp.Value.Duration.TotalMilliseconds,
                    Status = kvp.Value.Status.ToString()
                })
            });
            await _context.SaveChangesAsync();
            
            _logger.LogInformation("ExecuteAppAsync: Execution completed in {ElapsedMs}ms, Success={Success}", 
                result.Duration.TotalMilliseconds, result.Success);

            // Convert back to non-nullable for return type compatibility
            var returnVariables = result.Variables.ToDictionary(
                kvp => kvp.Key,
                kvp => kvp.Value ?? new object());

            return new AppExecutionResult
            {
                ExecutionLogId = executionLog.Id,
                Success = result.Success,
                ErrorMessage = result.ErrorMessage,
                Variables = returnVariables,
                StartedAt = startTime,
                CompletedAt = DateTime.UtcNow
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "ExecuteAppAsync: Execution failed for AppId={AppId}", appId);
            
            executionLog.Status = "Failed";
            executionLog.ErrorMessage = ex.Message;
            executionLog.CompletedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            return new AppExecutionResult
            {
                ExecutionLogId = executionLog.Id,
                Success = false,
                ErrorMessage = ex.Message,
                Variables = initialVariables ?? new Dictionary<string, object>(),
                StartedAt = startTime,
                CompletedAt = DateTime.UtcNow
            };
        }
        finally
        {
            _executionStack.Remove(appId);
            _logger.LogDebug("ExecuteAppAsync: Removed AppId={AppId} from execution stack", appId);
        }
    }

    public async Task<IEnumerable<AppExecutionLog>> GetExecutionHistoryAsync(int appId, int limit = 100)
    {
        return await _context.Set<AppExecutionLog>()
            .Where(log => log.AppId == appId)
            .OrderByDescending(log => log.StartedAt)
            .Take(limit)
            .ToListAsync();
    }

    /// <summary>
    /// Publishes the current draft version of the app as a new version.
    /// </summary>
    public async Task<AppVersion> PublishAppAsync(int appId, string? releaseNotes = null)
    {
        var app = await _context.Set<App>()
            .Include(a => a.Steps).ThenInclude(s => s.OutgoingConnections)
            .Include(a => a.Steps).ThenInclude(s => s.IncomingConnections)
            .Include(a => a.Steps).ThenInclude(s => s.ComponentType)
            .Include(a => a.Versions)
            .FirstOrDefaultAsync(a => a.Id == appId);

        if (app == null)
            throw new KeyNotFoundException($"App with ID {appId} not found");

        // Calculate new version number
        var newVersionNumber = (app.Versions?.Max(v => (int?)v.VersionNumber) ?? 0) + 1;

        // Serialize the current workflow state
        var workflowData = new
        {
            Steps = app.Steps.Select(s => new
            {
                s.Id,
                s.StepName,
                s.StepOrder,
                s.ComponentTypeId,
                ComponentTypeName = s.ComponentType?.Name,
                s.ComponentInstanceId,
                s.Configuration,
                s.PositionX,
                s.PositionY,
                s.IsSharedInstance,
                OutgoingConnections = s.OutgoingConnections?.Select(c => new
                {
                    c.Id,
                    c.FromStepId,
                    c.ToStepId,
                    c.OutputMappingsJson,
                    c.ConnectionCondition,
                    c.Priority
                })
            }),
            app.Name,
            app.Description,
            app.Icon
        };

        var workflowJson = JsonSerializer.Serialize(workflowData, new JsonSerializerOptions 
        { 
            WriteIndented = true 
        });

        // Deactivate previous active versions
        var activeVersions = app.Versions?.Where(v => v.IsActive).ToList() ?? new List<AppVersion>();
        foreach (var version in activeVersions)
        {
            version.IsActive = false;
        }

        // Create new version
        var newVersion = new AppVersion
        {
            AppId = appId,
            VersionNumber = newVersionNumber,
            WorkflowJson = workflowJson,
            ReleaseNotes = releaseNotes,
            IsActive = true,
            PublishedBy = Environment.UserName,
            PublishedAt = DateTime.UtcNow
        };

        _context.Set<AppVersion>().Add(newVersion);

        // Update app's published version
        app.PublishedVersion = newVersionNumber;
        app.DraftVersion = newVersionNumber;
        app.UpdatedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync();

        _logger.LogInformation("Published app {AppId} '{AppName}' as version {Version}", appId, app.Name, newVersionNumber);

        return newVersion;
    }

    /// <summary>
    /// Gets all published versions of an app.
    /// </summary>
    public async Task<IEnumerable<AppVersion>> GetAppVersionsAsync(int appId)
    {
        return await _context.Set<AppVersion>()
            .Where(v => v.AppId == appId)
            .OrderByDescending(v => v.VersionNumber)
            .ToListAsync();
    }

    /// <summary>
    /// Restores an app to a specific published version.
    /// </summary>
    public async Task RestoreAppVersionAsync(int appId, int versionNumber)
    {
        var version = await _context.Set<AppVersion>()
            .FirstOrDefaultAsync(v => v.AppId == appId && v.VersionNumber == versionNumber);

        if (version == null)
            throw new KeyNotFoundException($"Version {versionNumber} not found for app {appId}");

        // Parse the workflow JSON and restore steps
        var workflowData = JsonSerializer.Deserialize<JsonElement>(version.WorkflowJson);
        
        // Delete existing steps (cascade deletes connections)
        var existingSteps = await _context.Set<AppStep>()
            .Where(s => s.AppId == appId)
            .ToListAsync();
        _context.Set<AppStep>().RemoveRange(existingSteps);

        // Recreate steps from version
        if (workflowData.TryGetProperty("Steps", out var stepsElement))
        {
            foreach (var stepElement in stepsElement.EnumerateArray())
            {
                var step = new AppStep
                {
                    AppId = appId,
                    StepName = stepElement.GetProperty("StepName").GetString() ?? "",
                    StepOrder = stepElement.GetProperty("StepOrder").GetInt32(),
                    ComponentTypeId = stepElement.GetProperty("ComponentTypeId").GetInt32(),
                    Configuration = stepElement.GetProperty("Configuration").GetString() ?? "{}",
                    PositionX = stepElement.TryGetProperty("PositionX", out var px) ? px.GetDouble() : 0,
                    PositionY = stepElement.TryGetProperty("PositionY", out var py) ? py.GetDouble() : 0
                };
                
                // Set ComponentInstanceId if present (this will make IsSharedInstance return true)
                if (stepElement.TryGetProperty("ComponentInstanceId", out var instanceId) && 
                    instanceId.ValueKind != JsonValueKind.Null)
                {
                    step.ComponentInstanceId = instanceId.GetInt32();
                    
                    if (stepElement.TryGetProperty("InstanceVersion", out var instVer) && 
                        instVer.ValueKind != JsonValueKind.Null)
                    {
                        step.InstanceVersion = instVer.GetInt32();
                    }
                }

                _context.Set<AppStep>().Add(step);
            }
        }

        // Update app version numbers
        var app = await _context.Set<App>().FindAsync(appId);
        if (app != null)
        {
            app.DraftVersion = versionNumber;
            app.UpdatedAt = DateTime.UtcNow;
        }

        await _context.SaveChangesAsync();
        
        _logger.LogInformation("Restored app {AppId} to version {Version}", appId, versionNumber);
    }
}
