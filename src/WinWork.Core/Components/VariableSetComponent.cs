using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Components;

/// <summary>
/// Component that sets a variable to a static value
/// </summary>
public class VariableSetComponent : IAppComponent
{
    public Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default)
    {
        var config = JsonSerializer.Deserialize<VariableSetConfig>(configuration) 
            ?? throw new InvalidOperationException("Invalid configuration");

        var outputs = new Dictionary<string, object>
        {
            [config.VariableName] = config.Value ?? string.Empty
        };

        return Task.FromResult(outputs);
    }

    private class VariableSetConfig
    {
        public string VariableName { get; set; } = "result";
        public object? Value { get; set; }
    }
}
