using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Components;

/// <summary>
/// Initialize a variable with a value and type
/// </summary>
public class InitializeVariableComponent : IAppComponent
{
    public Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default)
    {
        var config = JsonSerializer.Deserialize<InitializeVariableConfig>(configuration)
            ?? throw new InvalidOperationException("Invalid configuration");

        object? value = config.Value;

        // Convert value based on type
        switch (config.Type?.ToLower())
        {
            case "integer":
            case "number":
                value = Convert.ToInt32(config.Value ?? "0");
                break;
            case "float":
                value = Convert.ToDouble(config.Value ?? "0.0");
                break;
            case "boolean":
                value = Convert.ToBoolean(config.Value ?? "false");
                break;
            case "array":
                value = config.Value is string str && !string.IsNullOrWhiteSpace(str)
                    ? JsonSerializer.Deserialize<List<object>>(str)
                    : new List<object>();
                break;
            case "object":
                value = config.Value is string objStr && !string.IsNullOrWhiteSpace(objStr)
                    ? JsonSerializer.Deserialize<Dictionary<string, object>>(objStr)
                    : new Dictionary<string, object>();
                break;
            case "string":
            default:
                value = config.Value?.ToString() ?? string.Empty;
                break;
        }

        return Task.FromResult(new Dictionary<string, object>
        {
            [config.VariableName] = value!,
            ["value"] = value!
        });
    }

    private class InitializeVariableConfig
    {
        public string VariableName { get; set; } = "variable";
        public string? Type { get; set; } = "string";
        public object? Value { get; set; }
    }
}
