using System.Collections.Generic;
using System.Threading.Tasks;
using WinWork.Models;

namespace WinWork.Core.Interfaces;

/// <summary>
/// Service for managing component types
/// </summary>
public interface IComponentTypeService
{
    Task<ComponentType> GetComponentTypeAsync(int id);
    Task<ComponentType?> GetComponentByNameAsync(string name);
    Task<IEnumerable<ComponentType>> GetAllComponentTypesAsync();
    Task<IEnumerable<ComponentType>> GetComponentTypesByCategoryAsync(string category);
    Task<ComponentType> CreateComponentTypeAsync(ComponentType componentType);
    Task<ComponentType> UpdateComponentTypeAsync(ComponentType componentType);
    Task DeleteComponentTypeAsync(int id);
    
    // Get component executor instance
    IAppComponent GetComponentExecutor(string executorClass);
}
