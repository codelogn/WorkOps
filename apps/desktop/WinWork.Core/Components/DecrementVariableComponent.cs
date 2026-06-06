using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Components;

/// <summary>
/// Decrement a numeric variable
/// </summary>
public class DecrementVariableComponent : IAppComponent
{
    public Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default)
    {
        var config = JsonSerializer.Deserialize<DecrementVariableConfig>(configuration)
            ?? throw new InvalidOperationException("Invalid configuration");

        // Get current value from inputs
        object? currentValue = null;
        if (inputs.TryGetValue(config.VariableName, out var inputValue))
        {
            currentValue = inputValue;
        }

        // Convert to number and decrement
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

        double newValue = current - config.DecrementBy;

        return Task.FromResult(new Dictionary<string, object>
        {
            [config.VariableName] = newValue,
            ["value"] = newValue
        });
    }

    private class DecrementVariableConfig
    {
        public string VariableName { get; set; } = "counter";
        public double DecrementBy { get; set; } = 1;
    }
}
