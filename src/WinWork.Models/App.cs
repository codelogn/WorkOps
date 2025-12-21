using System;
using System.Collections.Generic;

namespace WinWork.Models;

/// <summary>
/// Represents an app - a workflow of chained components
/// </summary>
public class App
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public bool ShowInMenu { get; set; } = true; // Menu App
    public bool RunAsService { get; set; } = false; // Service App
    public string Icon { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public virtual ICollection<AppStep> Steps { get; set; } = new List<AppStep>();
    public virtual ICollection<AppTrigger> Triggers { get; set; } = new List<AppTrigger>();
}
