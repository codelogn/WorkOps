using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations.Schema;

namespace WinWork.Models;

/// <summary>
/// Represents a single step (component instance) within an app workflow
/// </summary>
public class AppStep
{
    public int Id { get; set; }
    public int AppId { get; set; }
    public int ComponentTypeId { get; set; }
    public string StepName { get; set; } = string.Empty;
    public int StepOrder { get; set; }
    
    /// <summary>
    /// Configuration JSON for this step.
    /// - If ComponentInstanceId is null: This contains the step's own configuration (independent copy)
    /// - If ComponentInstanceId is set: This is ignored; the ComponentInstance.Configuration is used (shared reference)
    /// </summary>
    public string Configuration { get; set; } = string.Empty;
    
    public double PositionX { get; set; }
    public double PositionY { get; set; }
    
    /// <summary>
    /// Optional reference to a shared ComponentInstance.
    /// When set, this step uses the instance's configuration (shared mode).
    /// When null, this step has its own independent configuration.
    /// </summary>
    public int? ComponentInstanceId { get; set; }
    
    /// <summary>
    /// Snapshot of the ComponentInstance version when this step was added/last updated.
    /// Used to track if the shared instance has been modified since.
    /// </summary>
    public int? InstanceVersion { get; set; }
    
    // For Invoke App component
    public int? InvokedAppId { get; set; }

    /// <summary>
    /// Indicates whether this step is using a shared ComponentInstance (true) or independent configuration (false).
    /// </summary>
    [NotMapped]
    public bool IsSharedInstance => ComponentInstanceId.HasValue;

    public virtual App App { get; set; } = null!;
    public virtual ComponentType ComponentType { get; set; } = null!;
    public virtual ComponentInstance? ComponentInstance { get; set; }
    public virtual App? InvokedApp { get; set; }
    
    public virtual ICollection<StepConnection> OutgoingConnections { get; set; } = new List<StepConnection>();
    public virtual ICollection<StepConnection> IncomingConnections { get; set; } = new List<StepConnection>();
}
