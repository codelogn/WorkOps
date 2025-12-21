using System;

namespace WinWork.Models;

/// <summary>
/// Defines a type of component that can be used in apps (e.g., HTTP Request, Display Modal, etc.)
/// </summary>
public class ComponentType
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty; // DataSource, Action, Logic, Custom
    public string DisplayName { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Icon { get; set; } = string.Empty;
    public string ConfigSchema { get; set; } = string.Empty; // JSON schema defining inputs/outputs/settings
    public bool IsBuiltIn { get; set; } = true;
    public bool IsEnabled { get; set; } = true;
    public string ExecutorClass { get; set; } = string.Empty; // C# class name for execution
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
