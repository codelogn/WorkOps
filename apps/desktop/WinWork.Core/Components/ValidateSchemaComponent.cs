using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Components;

/// <summary>
/// Validate object for required fields.
/// </summary>
public class ValidateSchemaComponent : IAppComponent
{
    private class Config
    {
        public string? RequiredFields { get; set; }
    }

    public Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default)
    {
        var config = JsonSerializer.Deserialize<Config>(configuration) ?? new Config();
        var obj = inputs.TryGetValue("object", out var value) ? value : null;
        var required = (config.RequiredFields ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToArray();

        var map = NormalizeToDictionary(obj);
        var errors = new List<string>();
        foreach (var field in required)
        {
            if (!map.ContainsKey(field))
            {
                errors.Add($"Missing field: {field}");
            }
        }

        return Task.FromResult(new Dictionary<string, object>
        {
            ["isValid"] = errors.Count == 0,
            ["errors"] = errors
        });
    }

    private static IDictionary<string, object> NormalizeToDictionary(object? value)
    {
        if (value is IDictionary<string, object> dict)
        {
            return dict;
        }

        if (value is JsonElement element && element.ValueKind == JsonValueKind.Object)
        {
            return element.EnumerateObject().ToDictionary(p => p.Name, p => (object?)p.Value.ToString() ?? string.Empty);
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
}
