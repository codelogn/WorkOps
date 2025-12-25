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
    
    /// <summary>
    /// Current draft version number (incremented on each save).
    /// </summary>
    public int DraftVersion { get; set; } = 1;
    
    /// <summary>
    /// Currently published version number (null if never published).
    /// </summary>
    public int? PublishedVersion { get; set; }
    
    /// <summary>
    /// Indicates if there are unpublished changes (DraftVersion > PublishedVersion).
    /// </summary>
    public bool HasUnpublishedChanges => PublishedVersion == null || DraftVersion > PublishedVersion;
    
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public virtual ICollection<AppStep> Steps { get; set; } = new List<AppStep>();
    public virtual ICollection<AppTrigger> Triggers { get; set; } = new List<AppTrigger>();
    public virtual ICollection<AppVersion> Versions { get; set; } = new List<AppVersion>();
    public virtual ICollection<AppSetting> Settings { get; set; } = new List<AppSetting>();
}
