using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using WinWork.Core.Interfaces;
using WinWork.Data;
using WinWork.Models;

namespace WinWork.Core.Services;

public class AppStepService : IAppStepService
{
    private readonly WinWorkDbContext _context;
    private readonly ILogger<AppStepService>? _logger;

    public AppStepService(WinWorkDbContext context, ILogger<AppStepService>? logger = null)
    {
        _context = context;
        _logger = logger;
    }

    public async Task<AppStep> GetStepAsync(int id)
    {
        var step = await _context.Set<AppStep>()
            .Include(s => s.ComponentType)
            .Include(s => s.InvokedApp)
            .FirstOrDefaultAsync(s => s.Id == id);
            
        if (step == null)
            throw new KeyNotFoundException($"AppStep with ID {id} not found");
            
        return step;
    }

    public async Task<IEnumerable<AppStep>> GetAppStepsAsync(int appId)
    {
        _logger?.LogDebug("GetAppStepsAsync: Loading steps for AppId={AppId}", appId);
        var steps = await _context.Set<AppStep>()
            .Include(s => s.ComponentType)
            .Include(s => s.InvokedApp)
            .Where(s => s.AppId == appId)
            .OrderBy(s => s.StepOrder)
            .ToListAsync();
        _logger?.LogDebug("GetAppStepsAsync: Loaded {Count} steps for AppId={AppId}", steps.Count, appId);
        return steps;
    }

    public async Task<AppStep> CreateStepAsync(AppStep step)
    {
        _logger?.LogDebug("CreateStepAsync: Creating step '{StepName}' for AppId={AppId}, ComponentTypeId={ComponentTypeId}, Position=({X},{Y})", 
            step.StepName, step.AppId, step.ComponentTypeId, step.PositionX, step.PositionY);
        _context.Set<AppStep>().Add(step);
        await _context.SaveChangesAsync();
        _logger?.LogInformation("CreateStepAsync: Created step ID={Id} '{StepName}' for AppId={AppId}", step.Id, step.StepName, step.AppId);
        return step;
    }

    public async Task<AppStep> UpdateStepAsync(AppStep step)
    {
        _logger?.LogDebug("UpdateStepAsync: Updating step ID={Id} '{StepName}', Position=({X},{Y}), Config length={ConfigLen}", 
            step.Id, step.StepName, step.PositionX, step.PositionY, step.Configuration?.Length ?? 0);
        _context.Set<AppStep>().Update(step);
        await _context.SaveChangesAsync();
        _logger?.LogInformation("UpdateStepAsync: Updated step ID={Id} '{StepName}'", step.Id, step.StepName);
        return step;
    }

    public async Task DeleteStepAsync(int id)
    {
        _logger?.LogDebug("DeleteStepAsync: Deleting step ID={Id}", id);
        var step = await _context.Set<AppStep>().FindAsync(id);
        if (step != null)
        {
            _context.Set<AppStep>().Remove(step);
            await _context.SaveChangesAsync();
            _logger?.LogInformation("DeleteStepAsync: Deleted step ID={Id} '{StepName}'", id, step.StepName);
        }
        else
        {
            _logger?.LogWarning("DeleteStepAsync: Step ID={Id} not found", id);
        }
    }

    public async Task<StepConnection> CreateConnectionAsync(StepConnection connection)
    {
        _context.Set<StepConnection>().Add(connection);
        await _context.SaveChangesAsync();
        return connection;
    }

    public async Task DeleteConnectionAsync(int id)
    {
        var connection = await _context.Set<StepConnection>().FindAsync(id);
        if (connection != null)
        {
            _context.Set<StepConnection>().Remove(connection);
            await _context.SaveChangesAsync();
        }
    }

    public async Task<IEnumerable<StepConnection>> GetAppConnectionsAsync(int appId)
    {
        return await _context.Set<StepConnection>()
            .Include(c => c.FromStep)
            .Include(c => c.ToStep)
            .Where(c => c.AppId == appId)
            .ToListAsync();
    }
}
