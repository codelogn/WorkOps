using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using WinWork.Core.Interfaces;
using WinWork.Data;
using WinWork.Models;

namespace WinWork.Core.Services;

/// <summary>
/// Service for managing reusable component instances
/// </summary>
public class ComponentInstanceService : IComponentInstanceService
{
    private readonly WinWorkDbContext _context;

    public ComponentInstanceService(WinWorkDbContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
    }

    public async Task<List<ComponentInstance>> GetAllAsync()
    {
        return await _context.ComponentInstances
            .Include(ci => ci.ComponentType)
            .OrderBy(ci => ci.Name)
            .ToListAsync();
    }

    public async Task<ComponentInstance?> GetByIdAsync(int id)
    {
        return await _context.ComponentInstances
            .Include(ci => ci.ComponentType)
            .FirstOrDefaultAsync(ci => ci.Id == id);
    }

    public async Task<ComponentInstance> CreateAsync(int componentTypeId, string name, string description, string configuration, string icon, string color)
    {
        // Validate component type exists
        var componentType = await _context.ComponentTypes.FindAsync(componentTypeId);
        if (componentType == null)
            throw new ArgumentException($"ComponentType with ID {componentTypeId} not found", nameof(componentTypeId));

        // Validate name is unique
        if (!await IsNameUniqueAsync(name))
            throw new ArgumentException($"A component instance with the name '{name}' already exists", nameof(name));

        var instance = new ComponentInstance
        {
            ComponentTypeId = componentTypeId,
            Name = name,
            Description = description,
            Configuration = configuration,
            Icon = icon,
            Color = color,
            Version = 1,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };

        _context.ComponentInstances.Add(instance);
        await _context.SaveChangesAsync();

        // Reload to include ComponentType navigation
        return await GetByIdAsync(instance.Id) ?? instance;
    }

    public async Task<ComponentInstance> UpdateAsync(int id, string name, string description, string configuration)
    {
        var instance = await _context.ComponentInstances.FindAsync(id);
        if (instance == null)
            throw new ArgumentException($"ComponentInstance with ID {id} not found", nameof(id));

        // Validate name is unique (excluding current instance)
        if (!await IsNameUniqueAsync(name, id))
            throw new ArgumentException($"A component instance with the name '{name}' already exists", nameof(name));

        instance.Name = name;
        instance.Description = description;
        instance.Configuration = configuration;
        instance.Version += 1;
        instance.UpdatedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync();

        // Reload to include ComponentType navigation
        return await GetByIdAsync(instance.Id) ?? instance;
    }

    public async Task<ComponentInstance> DuplicateAsync(int id, string newName)
    {
        var original = await GetByIdAsync(id);
        if (original == null)
            throw new ArgumentException($"ComponentInstance with ID {id} not found", nameof(id));

        // Validate new name is unique
        if (!await IsNameUniqueAsync(newName))
            throw new ArgumentException($"A component instance with the name '{newName}' already exists", nameof(newName));

        var duplicate = new ComponentInstance
        {
            ComponentTypeId = original.ComponentTypeId,
            Name = newName,
            Description = original.Description,
            Configuration = original.Configuration,
            Icon = original.Icon,
            Color = original.Color,
            Version = 1,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };

        _context.ComponentInstances.Add(duplicate);
        await _context.SaveChangesAsync();

        // Reload to include ComponentType navigation
        return await GetByIdAsync(duplicate.Id) ?? duplicate;
    }

    public async Task<bool> IsNameUniqueAsync(string name, int? excludeId = null)
    {
        var query = _context.ComponentInstances.Where(ci => ci.Name == name);
        
        if (excludeId.HasValue)
            query = query.Where(ci => ci.Id != excludeId.Value);

        return !await query.AnyAsync();
    }

    public async Task<string> GetNextAvailableNameAsync(string baseName)
    {
        // Check if base name is available
        if (await IsNameUniqueAsync(baseName))
            return baseName;

        // Find all instances with names like "baseName", "baseName (2)", "baseName (3)", etc.
        var pattern = $"{baseName}%";
        var existingNames = await _context.ComponentInstances
            .Where(ci => EF.Functions.Like(ci.Name, pattern))
            .Select(ci => ci.Name)
            .ToListAsync();

        // Find the highest number suffix
        int maxNumber = 1;
        foreach (var existingName in existingNames)
        {
            if (existingName == baseName)
                continue;

            // Try to extract number from "(N)" pattern
            if (existingName.StartsWith(baseName + " (") && existingName.EndsWith(")"))
            {
                var numberPart = existingName.Substring(baseName.Length + 2, existingName.Length - baseName.Length - 3);
                if (int.TryParse(numberPart, out int number))
                {
                    maxNumber = Math.Max(maxNumber, number);
                }
            }
        }

        // Return the next available name
        return $"{baseName} ({maxNumber + 1})";
    }

    public async Task<int> GetUsageCountAsync(int id)
    {
        return await _context.AppSteps
            .Where(step => step.ComponentInstanceId == id)
            .Select(step => step.AppId)
            .Distinct()
            .CountAsync();
    }

    public async Task<int> DeleteAsync(int id, bool convertToIndependent)
    {
        var instance = await GetByIdAsync(id);
        if (instance == null)
            throw new ArgumentException($"ComponentInstance with ID {id} not found", nameof(id));

        // Get all AppSteps using this instance
        var affectedSteps = await _context.AppSteps
            .Where(step => step.ComponentInstanceId == id)
            .ToListAsync();

        if (convertToIndependent)
        {
            // Convert all steps to independent copies
            foreach (var step in affectedSteps)
            {
                step.Configuration = instance.Configuration;
                step.ComponentInstanceId = null;
                step.InstanceVersion = null;
            }
        }
        else
        {
            // Safety check - prevent deletion if in use
            if (affectedSteps.Any())
            {
                throw new InvalidOperationException(
                    $"Cannot delete component instance '{instance.Name}' because it is used in {affectedSteps.Count} workflow(s). " +
                    $"Convert to independent copies first or delete all workflows using this instance.");
            }
        }

        // Delete the instance
        _context.ComponentInstances.Remove(instance);
        await _context.SaveChangesAsync();

        return affectedSteps.Select(s => s.AppId).Distinct().Count();
    }

    public async Task ConvertToIndependentAsync(int appStepId)
    {
        var step = await _context.AppSteps
            .Include(s => s.ComponentInstance)
            .FirstOrDefaultAsync(s => s.Id == appStepId);

        if (step == null)
            throw new ArgumentException($"AppStep with ID {appStepId} not found", nameof(appStepId));

        if (step.ComponentInstance == null)
            throw new InvalidOperationException($"AppStep {appStepId} is not using a shared component instance");

        // Copy configuration from instance to step
        step.Configuration = step.ComponentInstance.Configuration;
        step.ComponentInstanceId = null;
        step.InstanceVersion = null;

        await _context.SaveChangesAsync();
    }
}
