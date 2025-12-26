using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Components;

/// <summary>
/// Replace using regex pattern.
/// </summary>
public class RegexReplaceComponent : IAppComponent
{
    private class Config
    {
        public string? Pattern { get; set; }
        public string? Replace { get; set; }
        public bool IgnoreCase { get; set; } = true;
    }

    public Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default)
    {
        var config = JsonSerializer.Deserialize<Config>(configuration) ?? new Config();
        var text = inputs.TryGetValue("text", out var value) ? value?.ToString() ?? string.Empty : string.Empty;
        var pattern = config.Pattern ?? string.Empty;
        var replace = config.Replace ?? string.Empty;

        if (string.IsNullOrWhiteSpace(pattern))
        {
            return Task.FromResult(new Dictionary<string, object>
            {
                ["result"] = text,
                ["count"] = 0
            });
        }

        var options = config.IgnoreCase ? RegexOptions.IgnoreCase : RegexOptions.None;
        var result = Regex.Replace(text, pattern, replace, options, TimeSpan.FromSeconds(2));
        // Regex does not expose count easily; approximate by difference
        int count = text == result ? 0 : 1;

        return Task.FromResult(new Dictionary<string, object>
        {
            ["result"] = result,
            ["count"] = count
        });
    }
}
