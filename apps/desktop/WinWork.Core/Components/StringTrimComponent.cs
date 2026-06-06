using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Components;

/// <summary>
/// Trim whitespace from text.
/// </summary>
public class StringTrimComponent : IAppComponent
{
    private class Config
    {
        public string? Mode { get; set; }
    }

    public Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default)
    {
        var config = JsonSerializer.Deserialize<Config>(configuration) ?? new Config();
        var text = inputs.TryGetValue("text", out var value) ? value?.ToString() : string.Empty;
        var mode = (config.Mode ?? "both").ToLowerInvariant();

        string result = mode switch
        {
            "start" => text.TrimStart(),
            "end" => text.TrimEnd(),
            _ => text.Trim()
        };

        var output = new Dictionary<string, object>
        {
            ["result"] = result,
            ["length"] = result.Length
        };

        return Task.FromResult(output);
    }
}
