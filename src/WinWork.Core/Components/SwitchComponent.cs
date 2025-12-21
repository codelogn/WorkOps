using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Components;

/// <summary>
/// Component that routes execution based on a value (switch/case logic)
/// </summary>
public class SwitchComponent : IAppComponent
{
    private readonly ILogger<SwitchComponent>? _logger;

    public SwitchComponent(ILogger<SwitchComponent>? logger = null)
    {
        _logger = logger;
    }

    public Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default)
    {
        var config = JsonSerializer.Deserialize<SwitchConfig>(configuration)
            ?? throw new InvalidOperationException("Invalid configuration");

        var inputValue = inputs.ContainsKey("value") ? inputs["value"]?.ToString() ?? "" : "";
        var cases = config.Cases ?? new Dictionary<string, string>();

        string? matchedCase = null;
        string? matchedOutput = null;

        foreach (var kvp in cases)
        {
            if (kvp.Key.Equals(inputValue, StringComparison.OrdinalIgnoreCase))
            {
                matchedCase = kvp.Key;
                matchedOutput = kvp.Value;
                break;
            }
        }

        // Use default if no match found
        if (matchedCase == null)
        {
            matchedCase = "default";
            matchedOutput = config.DefaultOutput ?? "";
        }

        _logger?.LogDebug("SwitchComponent: Input '{Input}' matched case '{Case}'", inputValue, matchedCase);

        return Task.FromResult(new Dictionary<string, object>
        {
            ["output"] = matchedOutput ?? "",
            ["matchedCase"] = matchedCase,
            ["inputValue"] = inputValue
        });
    }

    private class SwitchConfig
    {
        public Dictionary<string, string>? Cases { get; set; }
        public string? DefaultOutput { get; set; }
    }
}
