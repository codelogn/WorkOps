using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Components;

/// <summary>
/// Set a property on an object using dot notation.
/// </summary>
public class SetPropComponent : IAppComponent
{
    private class Config
    {
        public string? Path { get; set; }
        public bool CreateMissing { get; set; } = true;
    }

    public Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default)
    {
        var config = JsonSerializer.Deserialize<Config>(configuration) ?? new Config();
        var target = inputs.TryGetValue("object", out var obj) ? obj : new Dictionary<string, object>();
        var value = inputs.TryGetValue("value", out var val) ? val : null;
        var path = config.Path ?? string.Empty;

        var result = SetPath(target, path, value, config.CreateMissing);

        return Task.FromResult(new Dictionary<string, object>
        {
            ["result"] = result
        });
    }

    private static object SetPath(object? source, string path, object? value, bool createMissing)
    {
        var root = NormalizeToDictionary(source) ?? new Dictionary<string, object>();
        if (string.IsNullOrWhiteSpace(path))
        {
            return root;
        }

        var parts = path.Split('.', StringSplitOptions.RemoveEmptyEntries);
        IDictionary<string, object> current = root;

        for (int i = 0; i < parts.Length; i++)
        {
            var part = parts[i];
            var isLast = i == parts.Length - 1;

            if (isLast)
            {
                current[part] = value ?? string.Empty;
                break;
            }

            if (!current.TryGetValue(part, out var next) || next is not IDictionary<string, object> nextDict)
            {
                if (!createMissing)
                {
                    break;
                }
                nextDict = new Dictionary<string, object>();
                current[part] = nextDict;
            }

            current = nextDict;
        }

        return root;
    }

    private static IDictionary<string, object>? NormalizeToDictionary(object? value)
    {
        if (value is IDictionary<string, object> dict)
        {
            return new Dictionary<string, object>(dict);
        }

        if (value is JsonElement element)
        {
            if (element.ValueKind == JsonValueKind.Object)
            {
                return element.EnumerateObject().ToDictionary(p => p.Name, p => (object?)(p.Value.ValueKind == JsonValueKind.Object ? (object)p.Value : JsonElementToValue(p.Value) ?? string.Empty)!);
            }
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
