using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Components;

/// <summary>
/// Append a value to an array variable
/// </summary>
public class AppendToArrayComponent : IAppComponent
{
    public Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default)
    {
        var config = JsonSerializer.Deserialize<AppendToArrayConfig>(configuration)
            ?? throw new InvalidOperationException("Invalid configuration");

        // Get current array from inputs
        List<object>? currentArray = null;
        if (inputs.TryGetValue(config.VariableName, out var inputValue))
        {
            if (inputValue is JsonElement jsonElement && jsonElement.ValueKind == JsonValueKind.Array)
            {
                currentArray = jsonElement.EnumerateArray()
                    .Select(e => (object)e)
                    .ToList();
            }
            else if (inputValue is List<object> list)
            {
                currentArray = new List<object>(list);
            }
            else if (inputValue is IEnumerable<object> enumerable)
            {
                currentArray = enumerable.ToList();
            }
        }

        // Initialize if null
        currentArray ??= new List<object>();

        // Append value
        object? valueToAppend = null;
        if (inputs.TryGetValue("value", out var inValue))
        {
            valueToAppend = inValue;
        }
        else if (!string.IsNullOrEmpty(config.Value))
        {
            valueToAppend = config.Value;
        }

        if (valueToAppend != null)
        {
            currentArray.Add(valueToAppend);
        }

        return Task.FromResult(new Dictionary<string, object>
        {
            [config.VariableName] = currentArray,
            ["array"] = currentArray,
            ["length"] = currentArray.Count
        });
    }

    private class AppendToArrayConfig
    {
        public string VariableName { get; set; } = "array";
        public string? Value { get; set; }
    }
}
