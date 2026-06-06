using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Components;

/// <summary>
/// Increment a numeric variable
/// </summary>
public class IncrementVariableComponent : IAppComponent
{
    public Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default)
    {
        var config = JsonSerializer.Deserialize<IncrementVariableConfig>(configuration)
            ?? throw new InvalidOperationException("Invalid configuration");

        // Get current value from inputs
        object? currentValue = null;
        if (inputs.TryGetValue(config.VariableName, out var inputValue))
        {
            currentValue = inputValue;
        }

        // Convert to number and increment
        double current = 0;
        if (currentValue != null)
        {
            if (currentValue is JsonElement jsonElement)
            {
                current = jsonElement.ValueKind switch
                {
                    JsonValueKind.Number => jsonElement.GetDouble(),
                    JsonValueKind.String when double.TryParse(jsonElement.GetString(), out var d) => d,
                    _ => 0
                };
            }
            else
            {
                current = Convert.ToDouble(currentValue);
            }
        }

        double newValue = current + config.IncrementBy;

        return Task.FromResult(new Dictionary<string, object>
        {
            [config.VariableName] = newValue,
            ["value"] = newValue
        });
    }

    private class IncrementVariableConfig
    {
        public string VariableName { get; set; } = "counter";
        public double IncrementBy { get; set; } = 1;
    }
}
