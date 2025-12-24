using System;
using System.Collections.Generic;
using System.Text.Json;

namespace WinWork.Models;

/// <summary>
/// Represents a connection between two app steps, showing how data flows.
/// Supports multiple output-to-input mappings with conditions and transforms.
/// </summary>
public class StepConnection
{
    public int Id { get; set; }
    public int AppId { get; set; }
    public int FromStepId { get; set; }
    public int ToStepId { get; set; }
    
    /// <summary>
    /// JSON array of OutputMapping objects for multi-port data flow.
    /// Example: [{"fromOutput":"formData","toInput":"data"},{"fromOutput":"submitted","toInput":"trigger"}]
    /// </summary>
    public string OutputMappingsJson { get; set; } = "[]";
    
    /// <summary>
    /// Connection-level condition that must be true for ANY data to flow.
    /// Supports expressions like "@{variables.proceed == true}".
    /// </summary>
    public string? ConnectionCondition { get; set; }
    
    /// <summary>
    /// Connection priority for ordering when multiple connections target the same input.
    /// Lower number = higher priority.
    /// </summary>
    public int Priority { get; set; } = 0;

    // Legacy fields - kept for backward compatibility during migration
    [Obsolete("Use OutputMappingsJson instead")]
    public string FromOutput { get; set; } = string.Empty;
    [Obsolete("Use OutputMappingsJson instead")]
    public string ToInput { get; set; } = string.Empty;
    [Obsolete("Use ConnectionCondition or OutputMapping.Condition instead")]
    public string? Condition { get; set; }

    /// <summary>
    /// Gets the output mappings as a list of OutputMapping objects.
    /// </summary>
    public List<OutputMapping> GetOutputMappings()
    {
        if (string.IsNullOrWhiteSpace(OutputMappingsJson) || OutputMappingsJson == "[]")
        {
            // Migrate from legacy fields if present
            if (!string.IsNullOrEmpty(FromOutput) && !string.IsNullOrEmpty(ToInput))
            {
                return new List<OutputMapping>
                {
                    new OutputMapping
                    {
                        FromOutput = FromOutput,
                        ToInput = ToInput,
                        Condition = Condition
                    }
                };
            }
            return new List<OutputMapping>();
        }
        
        try
        {
            return JsonSerializer.Deserialize<List<OutputMapping>>(OutputMappingsJson) ?? new List<OutputMapping>();
        }
        catch
        {
            return new List<OutputMapping>();
        }
    }

    /// <summary>
    /// Sets the output mappings from a list of OutputMapping objects.
    /// </summary>
    public void SetOutputMappings(List<OutputMapping> mappings)
    {
        OutputMappingsJson = JsonSerializer.Serialize(mappings);
    }

    public virtual App App { get; set; } = null!;
    public virtual AppStep FromStep { get; set; } = null!;
    public virtual AppStep ToStep { get; set; } = null!;
}
