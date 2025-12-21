using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WinWork.Core.Interfaces;
using WinWork.Data;
using WinWork.Models;

namespace WinWork.Core.Services;

public class ComponentTypeService : IComponentTypeService
{
    private readonly WinWorkDbContext _context;
    private readonly IServiceProvider _serviceProvider;
    private readonly Dictionary<string, Type> _componentTypeCache = new();

    public ComponentTypeService(WinWorkDbContext context, IServiceProvider serviceProvider)
    {
        _context = context;
        _serviceProvider = serviceProvider;
    }

    public async Task<ComponentType> GetComponentTypeAsync(int id)
    {
        var componentType = await _context.Set<ComponentType>().FindAsync(id);
        if (componentType == null)
            throw new KeyNotFoundException($"ComponentType with ID {id} not found");
        return componentType;
    }

    public async Task<ComponentType?> GetComponentByNameAsync(string name)
    {
        return await _context.Set<ComponentType>()
            .FirstOrDefaultAsync(ct => ct.Name == name && ct.IsEnabled);
    }

    public async Task<IEnumerable<ComponentType>> GetAllComponentTypesAsync()
    {
        return await _context.Set<ComponentType>()
            .Where(ct => ct.IsEnabled)
            .OrderBy(ct => ct.Category)
            .ThenBy(ct => ct.DisplayName)
            .ToListAsync();
    }

    public async Task<IEnumerable<ComponentType>> GetComponentTypesByCategoryAsync(string category)
    {
        return await _context.Set<ComponentType>()
            .Where(ct => ct.IsEnabled && ct.Category == category)
            .OrderBy(ct => ct.DisplayName)
            .ToListAsync();
    }

    public async Task<ComponentType> CreateComponentTypeAsync(ComponentType componentType)
    {
        componentType.CreatedAt = DateTime.UtcNow;
        componentType.UpdatedAt = DateTime.UtcNow;
        
        _context.Set<ComponentType>().Add(componentType);
        await _context.SaveChangesAsync();
        
        return componentType;
    }

    public async Task<ComponentType> UpdateComponentTypeAsync(ComponentType componentType)
    {
        componentType.UpdatedAt = DateTime.UtcNow;
        
        _context.Set<ComponentType>().Update(componentType);
        await _context.SaveChangesAsync();
        
        // Clear cache for this component
        _componentTypeCache.Remove(componentType.ExecutorClass);
        
        return componentType;
    }

    public async Task DeleteComponentTypeAsync(int id)
    {
        var componentType = await GetComponentTypeAsync(id);
        _context.Set<ComponentType>().Remove(componentType);
        await _context.SaveChangesAsync();
        
        _componentTypeCache.Remove(componentType.ExecutorClass);
    }

    public IAppComponent GetComponentExecutor(string executorClass)
    {
        // Get or cache the component type
        if (!_componentTypeCache.TryGetValue(executorClass, out var type))
        {
            type = Type.GetType(executorClass);
            if (type == null)
                throw new InvalidOperationException($"Component executor class not found: {executorClass}");
            
            _componentTypeCache[executorClass] = type;
        }

        // Create instance using DI to resolve dependencies
        var instance = ActivatorUtilities.CreateInstance(_serviceProvider, type) as IAppComponent;
        if (instance == null)
            throw new InvalidOperationException($"Failed to create instance of: {executorClass}");

        return instance;
    }
}
