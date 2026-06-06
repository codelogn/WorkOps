using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Components;

/// <summary>
/// Merge two objects, secondary overrides primary.
/// </summary>
public class MergeObjectsComponent : IAppComponent
{
    private class Config
    {
        public bool DeepMerge { get; set; } = true;
    }

    public Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default)
    {
        var config = JsonSerializer.Deserialize<Config>(configuration) ?? new Config();
        var primary = NormalizeToDictionary(inputs.TryGetValue("primary", out var first) ? first : null);
        var secondary = NormalizeToDictionary(inputs.TryGetValue("secondary", out var second) ? second : null);

        var merged = Merge(primary, secondary, config.DeepMerge);

        return Task.FromResult(new Dictionary<string, object>
        {
            ["merged"] = merged
        });
    }

    private static IDictionary<string, object> Merge(IDictionary<string, object> primary, IDictionary<string, object> secondary, bool deep)
    {
        var result = new Dictionary<string, object>(primary);
        foreach (var kvp in secondary)
        {
            if (deep && result.TryGetValue(kvp.Key, out var existing) && existing is IDictionary<string, object> existingDict && kvp.Value is IDictionary<string, object> newDict)
            {
                result[kvp.Key] = Merge(existingDict, newDict, deep);
            }
            else
            {
                result[kvp.Key] = kvp.Value;
            }
        }
        return result;
    }

    private static IDictionary<string, object> NormalizeToDictionary(object? value)
    {
        if (value is IDictionary<string, object> dict)
        {
            return new Dictionary<string, object>(dict);
        }

        if (value is JsonElement element && element.ValueKind == JsonValueKind.Object)
        {
            return element.EnumerateObject().ToDictionary(p => p.Name, p => JsonElementToValue(p.Value) ?? string.Empty);
        }

        try
        {
            var json = JsonSerializer.Serialize(value);
            var obj = JsonSerializer.Deserialize<Dictionary<string, object>>(json);
            if (obj != null)
            {
                return obj;
            }
        }
        catch
        {
            // ignore
        }

        return new Dictionary<string, object>();
    }

    private static object? JsonElementToValue(JsonElement element)
    {
        return element.ValueKind switch
        {
            JsonValueKind.String => element.GetString(),
            JsonValueKind.Number => element.TryGetInt64(out var l) ? l : element.TryGetDouble(out var d) ? d : null,
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Array => element.EnumerateArray().Select(JsonElementToValue).ToArray(),
            JsonValueKind.Object => element.EnumerateObject().ToDictionary(p => p.Name, p => JsonElementToValue(p.Value) ?? string.Empty),
            _ => null
        };
    }
}
