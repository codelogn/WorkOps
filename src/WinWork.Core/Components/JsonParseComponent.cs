using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Components;

/// <summary>
/// Component that parses JSON strings into objects
/// </summary>
public class JsonParseComponent : IAppComponent
{
    private readonly ILogger<JsonParseComponent>? _logger;

    public JsonParseComponent(ILogger<JsonParseComponent>? logger = null)
    {
        _logger = logger;
    }

    public Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default)
    {
        var config = JsonSerializer.Deserialize<JsonParseConfig>(configuration)
            ?? throw new InvalidOperationException("Invalid configuration");

        // Get the JSON string from inputs
        string? jsonString = null;
        if (inputs.TryGetValue("json_string", out var inputValue))
        {
            jsonString = inputValue?.ToString();
        }

        _logger?.LogDebug("JsonParseComponent: Parsing JSON string of length {Length}", jsonString?.Length ?? 0);

        object? result = null;
        bool success = false;

        if (!string.IsNullOrEmpty(jsonString))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<JsonElement>(jsonString);
                
                // Apply JSON path if specified
                if (!string.IsNullOrEmpty(config.Path))
                {
                    result = GetJsonPath(parsed, config.Path);
                }
                else
                {
                    result = parsed;
                }
                
                success = true;
                _logger?.LogDebug("JsonParseComponent: Successfully parsed JSON");
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "JsonParseComponent: Failed to parse JSON");
                result = null;
                success = false;
            }
        }

        return Task.FromResult(new Dictionary<string, object>
        {
            ["object"] = result ?? new Dictionary<string, object>(),
            ["success"] = success
        });
    }

    private object? GetJsonPath(JsonElement element, string path)
    {
        // Simple JSON path implementation (e.g., "data.items[0].name")
        var parts = path.Split('.');
        JsonElement current = element;

        foreach (var part in parts)
        {
            if (string.IsNullOrEmpty(part))
                continue;

            // Check for array index
            var match = System.Text.RegularExpressions.Regex.Match(part, @"^(\w+)\[(\d+)\]$");
            if (match.Success)
            {
                var propName = match.Groups[1].Value;
                var index = int.Parse(match.Groups[2].Value);

                if (current.TryGetProperty(propName, out var propValue) && 
                    propValue.ValueKind == JsonValueKind.Array &&
                    propValue.GetArrayLength() > index)
                {
                    current = propValue[index];
                }
                else
                {
                    return null;
                }
            }
            else if (current.TryGetProperty(part, out var propValue))
            {
                current = propValue;
            }
            else
            {
                return null;
            }
        }

        return current;
    }

    private class JsonParseConfig
    {
        public string? Path { get; set; }
    }
}
