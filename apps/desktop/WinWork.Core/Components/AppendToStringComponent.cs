using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Components;

/// <summary>
/// Append text to a string variable
/// </summary>
public class AppendToStringComponent : IAppComponent
{
    public Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default)
    {
        var config = JsonSerializer.Deserialize<AppendToStringConfig>(configuration)
            ?? throw new InvalidOperationException("Invalid configuration");

        // Get current string value from inputs
        string currentValue = string.Empty;
        if (inputs.TryGetValue(config.VariableName, out var inputValue))
        {
            currentValue = inputValue?.ToString() ?? string.Empty;
        }

        // Get value to append
        string appendValue = string.Empty;
        if (inputs.TryGetValue("value", out var inValue))
        {
            appendValue = inValue?.ToString() ?? string.Empty;
        }
        else if (!string.IsNullOrEmpty(config.Value))
        {
            appendValue = config.Value;
        }

        // Append with optional separator
        string newValue;
        if (!string.IsNullOrEmpty(currentValue) && !string.IsNullOrEmpty(config.Separator))
        {
            newValue = currentValue + config.Separator + appendValue;
        }
        else
        {
            newValue = currentValue + appendValue;
        }

        return Task.FromResult(new Dictionary<string, object>
        {
            [config.VariableName] = newValue,
            ["value"] = newValue,
            ["length"] = newValue.Length
        });
    }

    private class AppendToStringConfig
    {
        public string VariableName { get; set; } = "text";
        public string? Value { get; set; }
        public string? Separator { get; set; }
    }
}
