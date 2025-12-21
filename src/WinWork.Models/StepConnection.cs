using System;

namespace WinWork.Models;

/// <summary>
/// Represents a connection between two app steps, showing how data flows
/// </summary>
public class StepConnection
{
    public int Id { get; set; }
    public int AppId { get; set; }
    public int FromStepId { get; set; }
    public int ToStepId { get; set; }
    public string FromOutput { get; set; } = string.Empty; // Output variable name (e.g., "price")
    public string ToInput { get; set; } = string.Empty; // Input variable name (e.g., "value")
    public string? Condition { get; set; } // Optional: "{{price}} > 50000"

    public virtual App App { get; set; } = null!;
    public virtual AppStep FromStep { get; set; } = null!;
    public virtual AppStep ToStep { get; set; } = null!;
}
