using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Components;

/// <summary>
/// Component that retrieves a variable value by name
/// </summary>
public class VariableGetComponent : IAppComponent
{
    private readonly ILogger<VariableGetComponent>? _logger;

    public VariableGetComponent(ILogger<VariableGetComponent>? logger = null)
    {
        _logger = logger;
    }

    public Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default)
    {
        var config = JsonSerializer.Deserialize<VariableGetConfig>(configuration)
            ?? throw new InvalidOperationException("Invalid configuration");

        _logger?.LogDebug("VariableGetComponent: Getting variable '{VariableName}'", config.VariableName);

        object? value = null;
        
        // Check if the variable exists in inputs
        if (inputs.TryGetValue(config.VariableName, out var inputValue))
        {
            value = inputValue;
            _logger?.LogDebug("VariableGetComponent: Found variable '{VariableName}' = {Value}", 
                config.VariableName, value);
        }
        else
        {
            _logger?.LogWarning("VariableGetComponent: Variable '{VariableName}' not found", config.VariableName);
        }

        return Task.FromResult(new Dictionary<string, object>
        {
            ["value"] = value ?? config.DefaultValue ?? string.Empty
        });
    }

    private class VariableGetConfig
    {
        public string VariableName { get; set; } = string.Empty;
        public object? DefaultValue { get; set; }
    }
}
