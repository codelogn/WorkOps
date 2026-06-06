using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Components;

/// <summary>
/// Remove duplicate array items.
/// </summary>
public class ArrayUniqueComponent : IAppComponent
{
    private class Config
    {
        public bool Stringify { get; set; } = true;
    }

    public Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default)
    {
        var config = JsonSerializer.Deserialize<Config>(configuration) ?? new Config();
        var items = ExtractArray(inputs, config.Stringify);
        var unique = items.Distinct().ToArray();

        return Task.FromResult(new Dictionary<string, object>
        {
            ["unique"] = unique,
            ["count"] = unique.Length
        });
    }

    private static IEnumerable<string> ExtractArray(Dictionary<string, object> inputs, bool stringify)
    {
        if (inputs.TryGetValue("items", out var value))
        {
            if (value is JsonElement element && element.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in element.EnumerateArray())
                {
                    yield return stringify ? item.ToString() : item.GetRawText();
                }
                yield break;
            }

            if (value is IEnumerable<object> enumerable)
            {
                foreach (var item in enumerable)
                {
                    yield return stringify ? item?.ToString() ?? string.Empty : (item as string ?? item?.ToString() ?? string.Empty);
                }
                yield break;
            }
        }
    }
}
