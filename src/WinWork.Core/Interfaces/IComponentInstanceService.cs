using System.Collections.Generic;
using System.Threading.Tasks;
using WinWork.Models;

namespace WinWork.Core.Interfaces;

/// <summary>
/// Service for managing reusable component instances
/// </summary>
public interface IComponentInstanceService
{
    /// <summary>
    /// Get all component instances
    /// </summary>
    Task<List<ComponentInstance>> GetAllAsync();

    /// <summary>
    /// Get component instance by ID
    /// </summary>
    Task<ComponentInstance?> GetByIdAsync(int id);

    /// <summary>
    /// Create a new component instance
    /// </summary>
    Task<ComponentInstance> CreateAsync(int componentTypeId, string name, string description, string configuration, string icon, string color);

    /// <summary>
    /// Update an existing component instance
    /// </summary>
    Task<ComponentInstance> UpdateAsync(int id, string name, string description, string configuration);

    /// <summary>
    /// Duplicate an existing component instance with a new name
    /// </summary>
    Task<ComponentInstance> DuplicateAsync(int id, string newName);

    /// <summary>
    /// Check if a component instance name is unique
    /// </summary>
    Task<bool> IsNameUniqueAsync(string name, int? excludeId = null);

    /// <summary>
    /// Get the next available name for a component instance (e.g., "Name (2)", "Name (3)")
    /// </summary>
    Task<string> GetNextAvailableNameAsync(string baseName);

    /// <summary>
    /// Get the number of workflows using this component instance
    /// </summary>
    Task<int> GetUsageCountAsync(int id);

    /// <summary>
    /// Delete a component instance
    /// </summary>
    /// <param name="id">Component instance ID</param>
    /// <param name="convertToIndependent">If true, converts all AppSteps using this instance to independent copies</param>
    /// <returns>Number of workflows affected</returns>
    Task<int> DeleteAsync(int id, bool convertToIndependent);

    /// <summary>
    /// Convert a specific AppStep from shared instance to independent copy
    /// </summary>
    Task ConvertToIndependentAsync(int appStepId);
    
    /// <summary>
    /// Get version history for a component instance
    /// </summary>
    Task<List<InstanceVersion>> GetVersionHistoryAsync(int instanceId);
    
    /// <summary>
    /// Rollback a component instance to a specific version
    /// </summary>
    /// <param name="instanceId">Component instance ID</param>
    /// <param name="targetVersionId">InstanceVersion ID to rollback to</param>
    /// <param name="changeNotes">Optional notes for the rollback</param>
    /// <returns>The updated component instance</returns>
    Task<ComponentInstance> RollbackToVersionAsync(int instanceId, int targetVersionId, string? changeNotes = null);
    
    /// <summary>
    /// Get a specific version by ID
    /// </summary>
    Task<InstanceVersion?> GetVersionAsync(int versionId);
}
