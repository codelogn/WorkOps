using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Components;

/// <summary>
/// Convert input text to uppercase.
/// </summary>
public class StringToUpperComponent : IAppComponent
{
    private class Config
    {
        public string? Fallback { get; set; }
    }

    public Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default)
    {
        var config = JsonSerializer.Deserialize<Config>(configuration) ?? new Config();
        var text = inputs.TryGetValue("text", out var value) ? value?.ToString() : null;
        text ??= config.Fallback ?? string.Empty;
        var result = text.ToUpperInvariant();

        var output = new Dictionary<string, object>
        {
            ["result"] = result,
            ["length"] = result.Length
        };

        return Task.FromResult(output);
    }
}
