using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Components;

/// <summary>
/// Component that splits a string into an array based on a delimiter
/// </summary>
public class StringSplitComponent : IAppComponent
{
    private readonly ILogger<StringSplitComponent>? _logger;

    public StringSplitComponent(ILogger<StringSplitComponent>? logger = null)
    {
        _logger = logger;
    }

    public Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default)
    {
        var config = JsonSerializer.Deserialize<StringSplitConfig>(configuration)
            ?? throw new InvalidOperationException("Invalid configuration");

        var inputString = inputs.ContainsKey("input") ? inputs["input"]?.ToString() ?? "" : "";
        var delimiter = config.Delimiter ?? ",";
        
        var parts = inputString.Split(new[] { delimiter }, StringSplitOptions.None);

        _logger?.LogDebug("StringSplitComponent: Split string into {Count} parts using delimiter '{Delimiter}'", parts.Length, delimiter);

        return Task.FromResult(new Dictionary<string, object>
        {
            ["parts"] = parts,
            ["count"] = parts.Length,
            ["firstPart"] = parts.Length > 0 ? parts[0] : "",
            ["lastPart"] = parts.Length > 0 ? parts[^1] : ""
        });
    }

    private class StringSplitConfig
    {
        public string? Delimiter { get; set; }
    }
}
