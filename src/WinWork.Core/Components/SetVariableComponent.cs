using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Components;

/// <summary>
/// Component that sets a variable value that can be used later in the workflow
/// </summary>
public class SetVariableComponent : IAppComponent
{
    private readonly ILogger<SetVariableComponent>? _logger;

    public SetVariableComponent(ILogger<SetVariableComponent>? logger = null)
    {
        _logger = logger;
    }

    public Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default)
    {
        var config = JsonSerializer.Deserialize<SetVariableConfig>(configuration)
            ?? throw new InvalidOperationException("Invalid configuration");

        // Get the value from inputs or use the default value from config
        object value = config.Value ?? string.Empty;
        
        if (inputs.ContainsKey("value"))
        {
            value = inputs["value"];
        }

        _logger?.LogDebug("SetVariableComponent: Setting variable '{Name}' = '{Value}'", config.VariableName, value);

        return Task.FromResult(new Dictionary<string, object>
        {
            ["variableName"] = config.VariableName ?? "variable",
            ["value"] = value
        });
    }

    private class SetVariableConfig
    {
        public string? VariableName { get; set; }
        public object? Value { get; set; }
    }
}
