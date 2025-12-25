using System;

namespace WinWork.Models;

/// <summary>
/// Represents a single output-to-input mapping within a connection.
/// Supports multiple mappings per connection with optional conditions and transforms.
/// </summary>
public class OutputMapping
{
    /// <summary>
    /// The output port name from the source step (e.g., "formData", "statusCode").
    /// </summary>
    public string FromOutput { get; set; } = string.Empty;

    /// <summary>
    /// The input port name on the target step (e.g., "data", "value").
    /// </summary>
    public string ToInput { get; set; } = string.Empty;

    /// <summary>
    /// Optional condition expression that must evaluate to true for this mapping to apply.
    /// Supports expressions like "@{outputs.statusCode == 200}" or "@{variables.count > 0}".
    /// </summary>
    public string? Condition { get; set; }

    /// <summary>
    /// Optional transform expression to modify the value before passing.
    /// Supports expressions like "@{outputs.price * 1.1}" or "@{outputs.name.ToUpper()}".
    /// </summary>
    public string? Transform { get; set; }
}
