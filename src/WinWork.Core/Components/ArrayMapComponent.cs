using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Components;

/// <summary>
/// Map array items using a simple string template.
/// </summary>
public class ArrayMapComponent : IAppComponent
{
    private class Config
    {
        public string? Template { get; set; }
        public bool AsString { get; set; }
    }

    public Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default)
    {
        var config = JsonSerializer.Deserialize<Config>(configuration) ?? new Config();
        var template = config.Template ?? "{{item}}";
        var items = ExtractArray(inputs);

        var mapped = items.Select(item =>
        {
            var text = template.Replace("{{item}}", item ?? string.Empty, StringComparison.OrdinalIgnoreCase);
            return config.AsString ? text : item ?? string.Empty;
        }).ToArray();

        return Task.FromResult(new Dictionary<string, object>
        {
            ["mapped"] = mapped,
            ["count"] = mapped.Length
        });
    }

    private static string[] ExtractArray(Dictionary<string, object> inputs)
    {
        if (inputs.TryGetValue("items", out var value))
        {
            if (value is JsonElement element && element.ValueKind == JsonValueKind.Array)
            {
                return element.EnumerateArray().Select(v => v.ToString()).ToArray();
            }

            if (value is IEnumerable<object> enumerable)
            {
                return enumerable.Select(v => v?.ToString() ?? string.Empty).ToArray();
            }

            if (value is IEnumerable<string> strings)
            {
                return strings.ToArray();
            }
        }

        return Array.Empty<string>();
    }
}
