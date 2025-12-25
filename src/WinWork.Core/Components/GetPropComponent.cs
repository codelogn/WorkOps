using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Components;

/// <summary>
/// Get a property from an object using dot notation.
/// </summary>
public class GetPropComponent : IAppComponent
{
    private class Config
    {
        public string? Path { get; set; }
        public string? DefaultValue { get; set; }
    }

    public Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default)
    {
        var config = JsonSerializer.Deserialize<Config>(configuration) ?? new Config();
        var target = inputs.TryGetValue("object", out var obj) ? obj : null;
        var path = config.Path ?? string.Empty;

        var value = ResolvePath(target, path) ?? (object?)(config.DefaultValue ?? string.Empty);

        return Task.FromResult(new Dictionary<string, object>
        {
            ["value"] = value ?? string.Empty
        });
    }

    private static object? ResolvePath(object? source, string path)
    {
        if (source == null || string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        var parts = path.Split('.', StringSplitOptions.RemoveEmptyEntries);
        object? current = source;

        foreach (var part in parts)
        {
            if (current is JsonElement element)
            {
                if (element.ValueKind == JsonValueKind.Object && element.TryGetProperty(part, out var child))
                {
                    current = child;
                    continue;
                }
                return null;
            }

            if (current is IDictionary<string, object> dict)
            {
                if (dict.TryGetValue(part, out var val))
                {
                    current = val;
                    continue;
                }
                return null;
            }

            // Attempt to bridge JsonElement by serializing other objects
            try
            {
                var json = JsonSerializer.Serialize(current);
                var elementObj = JsonSerializer.Deserialize<JsonElement>(json);
                current = elementObj;
                if (elementObj.ValueKind == JsonValueKind.Object && elementObj.TryGetProperty(part, out var inner))
                {
                    current = inner;
                    continue;
                }
            }
            catch
            {
                return null;
            }

            return null;
        }

        return current is JsonElement je ? JsonElementToValue(je) : current;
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
