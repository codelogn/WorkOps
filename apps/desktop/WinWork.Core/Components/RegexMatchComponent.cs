using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Components;

/// <summary>
/// Perform regex match on text.
/// </summary>
public class RegexMatchComponent : IAppComponent
{
    private class Config
    {
        public string? Pattern { get; set; }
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

        if (string.IsNullOrWhiteSpace(pattern))
        {
            return Task.FromResult(new Dictionary<string, object>
            {
                ["isMatch"] = false,
                ["matches"] = Array.Empty<string>(),
                ["firstMatch"] = string.Empty
            });
        }

        var options = config.IgnoreCase ? RegexOptions.IgnoreCase : RegexOptions.None;
        var matches = Regex.Matches(text, pattern, options);
        var results = matches.Select(m => m.Value).ToArray();

        return Task.FromResult(new Dictionary<string, object>
        {
            ["isMatch"] = matches.Count > 0,
            ["matches"] = results,
            ["firstMatch"] = results.FirstOrDefault() ?? string.Empty
        });
    }
}
