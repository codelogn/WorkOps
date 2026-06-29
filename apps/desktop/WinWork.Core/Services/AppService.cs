using System;
using System.Collections.Generic;
using System.Linq;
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
    private readonly ILogger<AppService> _logger;
    private readonly IDataChangeNotifier? _changeNotifier;
    private readonly HashSet<int> _executionStack = new();

    public AppService(WinWorkDbContext context, IComponentTypeService componentTypeService, ILogger<AppService> logger, IDataChangeNotifier? changeNotifier = null)
    {
        _context = context;
        _componentTypeService = componentTypeService;
        _logger = logger;
        _changeNotifier = changeNotifier;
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
        _changeNotifier?.NotifyAppChanged(app.Id, DataChangeKind.Created);

        return app;
    }

    public async Task<App> UpdateAppAsync(App app)
    {
        app.UpdatedAt = DateTime.UtcNow;

        _context.Set<App>().Update(app);
        await _context.SaveChangesAsync();
        _changeNotifier?.NotifyAppChanged(app.Id, DataChangeKind.Updated);

        return app;
    }

    public async Task DeleteAppAsync(int id)
    {
        var app = await _context.Set<App>().FindAsync(id);
        if (app != null)
        {
            _context.Set<App>().Remove(app);
            await _context.SaveChangesAsync();
            _changeNotifier?.NotifyAppChanged(id, DataChangeKind.Deleted);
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
            _logger.LogDebug("ExecuteAppAsync: Loading app with steps and connections");
            
            // Load app with steps and connections
            var app = await GetAppAsync(appId);
            _logger.LogInformation("ExecuteAppAsync: Loaded app '{AppName}' with {StepCount} steps", app.Name, app.Steps.Count);
            
            var steps = app.Steps.OrderBy(s => s.StepOrder).ToList();
            _logger.LogDebug("ExecuteAppAsync: Ordered {StepCount} steps for execution", steps.Count);
            
            var connections = await _context.Set<StepConnection>()
                .Where(c => c.AppId == appId)
                .ToListAsync();
            _logger.LogDebug("ExecuteAppAsync: Loaded {ConnectionCount} connections", connections.Count);

            // Initialize variables
            var variables = initialVariables ?? new Dictionary<string, object>();
            _logger.LogDebug("ExecuteAppAsync: Initialized with {VariableCount} initial variables", variables.Count);

            // Execute steps sequentially
            _logger.LogInformation("ExecuteAppAsync: Beginning sequential step execution");
            foreach (var step in steps)
            {
                _logger.LogDebug("ExecuteAppAsync: Processing step {StepId} '{StepName}' (ComponentType={ComponentType})", step.Id, step.StepName, step.ComponentType?.Name ?? "NULL");
                
                if (cancellationToken.IsCancellationRequested)
                {
                    _logger.LogWarning("ExecuteAppAsync: Cancellation requested, stopping execution");
                    executionLog.Status = "Cancelled";
                    executionLog.CompletedAt = DateTime.UtcNow;
                    await _context.SaveChangesAsync();
                    break;
                }

                // Check if ComponentType is loaded
                if (step.ComponentType == null)
                {
                    _logger.LogError("ExecuteAppAsync: Step {StepId} '{StepName}' has NULL ComponentType (ComponentTypeId={ComponentTypeId})", step.Id, step.StepName, step.ComponentTypeId);
                    throw new InvalidOperationException($"Step {step.Id} '{step.StepName}' has no ComponentType (ComponentTypeId={step.ComponentTypeId})");
                }

                _logger.LogDebug("ExecuteAppAsync: Getting executor for ExecutorClass='{ExecutorClass}'", step.ComponentType.ExecutorClass);
                
                // Get component executor
                var executor = _componentTypeService.GetComponentExecutor(step.ComponentType.ExecutorClass);
                
                if (executor == null)
                {
                    _logger.LogError("ExecuteAppAsync: No executor found for ExecutorClass='{ExecutorClass}'", step.ComponentType.ExecutorClass);
                    throw new InvalidOperationException($"No executor found for ExecutorClass '{step.ComponentType.ExecutorClass}'");
                }
                
                _logger.LogDebug("ExecuteAppAsync: Executor found: {ExecutorType}", executor.GetType().Name);

                // Get inputs for this step from connections
                var stepInputs = new Dictionary<string, object>();
                var incomingConnections = connections.Where(c => c.ToStepId == step.Id).ToList();
                _logger.LogDebug("ExecuteAppAsync: Step {StepId} has {ConnectionCount} incoming connections", step.Id, incomingConnections.Count);
                
                foreach (var connection in incomingConnections)
                {
                    if (variables.ContainsKey(connection.FromOutput))
                    {
                        // TODO: Add condition checking here
                        stepInputs[connection.ToInput] = variables[connection.FromOutput];
                        _logger.LogDebug("ExecuteAppAsync: Mapped connection: {FromOutput} -> {ToInput}", connection.FromOutput, connection.ToInput);
                    }
                    else
                    {
                        _logger.LogWarning("ExecuteAppAsync: Variable '{FromOutput}' not found for connection", connection.FromOutput);
                    }
                }

                // Execute component
                _logger.LogInformation("ExecuteAppAsync: Executing step {StepId} '{StepName}' with {InputCount} inputs and configuration length={ConfigLength}", step.Id, step.StepName, stepInputs.Count, step.Configuration?.Length ?? 0);
                var outputs = await executor.ExecuteAsync(stepInputs, step.Configuration, cancellationToken);
                _logger.LogDebug("ExecuteAppAsync: Step {StepId} completed, produced {OutputCount} outputs", step.Id, outputs.Count);

                // Merge outputs into variables
                foreach (var (key, value) in outputs)
                {
                    variables[key] = value;
                    _logger.LogDebug("ExecuteAppAsync: Added variable '{Key}' = {ValueType}", key, value?.GetType().Name ?? "NULL");
                }
            }

            // Success
            _logger.LogInformation("ExecuteAppAsync: All steps completed successfully, total variables={VariableCount}", variables.Count);
            executionLog.Status = "Success";
            executionLog.CompletedAt = DateTime.UtcNow;
            executionLog.ExecutionData = System.Text.Json.JsonSerializer.Serialize(variables);
            await _context.SaveChangesAsync();
            
            _logger.LogInformation("ExecuteAppAsync: Execution completed successfully in {ElapsedMs}ms", (DateTime.UtcNow - startTime).TotalMilliseconds);

            return new AppExecutionResult
            {
                ExecutionLogId = executionLog.Id,
                Success = true,
                Variables = variables,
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

    public async Task<AppVersion> PublishAppAsync(int appId, string? releaseNotes = null)
    {
        var app = await _context.Set<App>().FindAsync(appId)
            ?? throw new InvalidOperationException($"App {appId} not found");

        var maxVersion = await _context.Set<AppVersion>()
            .Where(v => v.AppId == appId)
            .MaxAsync(v => (int?)v.VersionNumber) ?? 0;

        var newVersionNumber = maxVersion + 1;
        var version = new AppVersion
        {
            AppId = appId,
            VersionNumber = newVersionNumber,
            WorkflowJson = "{}",
            ReleaseNotes = releaseNotes,
            IsActive = true,
            PublishedAt = DateTime.UtcNow
        };

        await _context.Set<AppVersion>()
            .Where(v => v.AppId == appId && v.IsActive)
            .ExecuteUpdateAsync(s => s.SetProperty(v => v.IsActive, false));

        app.PublishedVersion = newVersionNumber;
        _context.Set<AppVersion>().Add(version);
        await _context.SaveChangesAsync();
        return version;
    }

    public async Task<IEnumerable<AppVersion>> GetAppVersionsAsync(int appId)
    {
        return await _context.Set<AppVersion>()
            .Where(v => v.AppId == appId)
            .OrderByDescending(v => v.VersionNumber)
            .ToListAsync();
    }

    public async Task RestoreAppVersionAsync(int appId, int versionNumber)
    {
        var version = await _context.Set<AppVersion>()
            .FirstOrDefaultAsync(v => v.AppId == appId && v.VersionNumber == versionNumber)
            ?? throw new InvalidOperationException($"Version {versionNumber} not found for app {appId}");

        var app = await _context.Set<App>().FindAsync(appId)
            ?? throw new InvalidOperationException($"App {appId} not found");

        app.PublishedVersion = version.VersionNumber;
        app.DraftVersion = version.VersionNumber;
        await _context.SaveChangesAsync();
    }
}
