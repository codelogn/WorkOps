using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Components;

/// <summary>
/// Replace occurrences in text.
/// </summary>
public class StringReplaceComponent : IAppComponent
{
    private class Config
    {
        public string? Search { get; set; }
        public string? Replace { get; set; }
    }

    public Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default)
    {
        var config = JsonSerializer.Deserialize<Config>(configuration) ?? new Config();
        var search = config.Search ?? string.Empty;
        var replace = config.Replace ?? string.Empty;
        var text = inputs.TryGetValue("text", out var value) ? value?.ToString() ?? string.Empty : string.Empty;

        int count = 0;
        if (!string.IsNullOrEmpty(search))
        {
            var result = text.Replace(search, replace);
            count = text.Split(search).Length - 1;
            return Task.FromResult(new Dictionary<string, object>
            {
                ["result"] = result,
                ["count"] = count
            });
        }

        return Task.FromResult(new Dictionary<string, object>
        {
            ["result"] = text,
            ["count"] = count
        });
    }
}
