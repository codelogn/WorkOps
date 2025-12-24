using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Json.Path;
using Microsoft.Extensions.Logging;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Components;

/// <summary>
/// Component for parsing JSON responses and extracting values using JSONPath expressions.
/// Supports full JSONPath syntax including filters, wildcards, and array access.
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
        _logger?.LogDebug("JsonParseComponent.ExecuteAsync starting");

        var config = JsonSerializer.Deserialize<JsonParseConfig>(configuration, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        });

        if (config == null)
            throw new InvalidOperationException("Invalid JsonParse configuration");

        // Get JSON input - look for common input names
        string? jsonInput = null;
        foreach (var key in new[] { "json", "json_string", "body", "response", "data", "input" })
        {
            if (inputs.TryGetValue(key, out var value) && value != null)
            {
                jsonInput = value.ToString();
                _logger?.LogDebug("Found JSON input in '{Key}'", key);
                break;
            }
        }

        // Also check if there's a direct JSON string passed
        if (string.IsNullOrWhiteSpace(jsonInput) && inputs.Count > 0)
        {
            // Take the first string value that looks like JSON
            foreach (var kvp in inputs)
            {
                var strVal = kvp.Value?.ToString();
                if (!string.IsNullOrWhiteSpace(strVal) && (strVal.StartsWith("{") || strVal.StartsWith("[")))
                {
                    jsonInput = strVal;
                    _logger?.LogDebug("Found JSON input in '{Key}' (auto-detected)", kvp.Key);
                    break;
                }
            }
        }

        if (string.IsNullOrWhiteSpace(jsonInput))
        {
            _logger?.LogWarning("No JSON input provided to JsonParseComponent");
            return Task.FromResult(new Dictionary<string, object>
            {
                ["success"] = false,
                ["error"] = "No JSON input provided",
                ["object"] = new Dictionary<string, object>(),
                ["parsed"] = new Dictionary<string, object>()
            });
        }

        _logger?.LogDebug("Parsing JSON of length {Length}", jsonInput.Length);

        try
        {
            // Parse the JSON
            var jsonNode = JsonNode.Parse(jsonInput);
            if (jsonNode == null)
            {
                return Task.FromResult(new Dictionary<string, object>
                {
                    ["success"] = false,
                    ["error"] = "Failed to parse JSON: null result",
                    ["object"] = new Dictionary<string, object>(),
                    ["parsed"] = new Dictionary<string, object>()
                });
            }

            var outputs = new Dictionary<string, object>
            {
                ["success"] = true,
                ["rawJson"] = jsonInput
            };

            // Extract values using JSONPath expressions
            var parsedValues = new Dictionary<string, object>();

            if (config.Extractions != null && config.Extractions.Count > 0)
            {
                // New extraction mode: multiple JSONPath expressions
                foreach (var extraction in config.Extractions)
                {
                    if (string.IsNullOrWhiteSpace(extraction.OutputName) || 
                        string.IsNullOrWhiteSpace(extraction.JsonPath))
                    {
                        continue;
                    }

                    try
                    {
                        var path = JsonPath.Parse(extraction.JsonPath);
                        var result = path.Evaluate(jsonNode);

                        if (result.Matches != null && result.Matches.Count > 0)
                        {
                            if (result.Matches.Count == 1)
                            {
                                // Single match - extract the value directly
                                var matchValue = result.Matches[0].Value;
                                parsedValues[extraction.OutputName] = ConvertJsonNodeToObject(matchValue);
                                outputs[extraction.OutputName] = parsedValues[extraction.OutputName];
                                _logger?.LogDebug("Extracted '{OutputName}' = {Value}", 
                                    extraction.OutputName, parsedValues[extraction.OutputName]);
                            }
                            else
                            {
                                // Multiple matches - return as array
                                var values = new List<object>();
                                foreach (var match in result.Matches)
                                {
                                    values.Add(ConvertJsonNodeToObject(match.Value));
                                }
                                parsedValues[extraction.OutputName] = values;
                                outputs[extraction.OutputName] = values;
                                _logger?.LogDebug("Extracted '{OutputName}' = [{Count} items]", 
                                    extraction.OutputName, values.Count);
                            }
                        }
                        else
                        {
                            // No matches - use default value if provided
                            parsedValues[extraction.OutputName] = extraction.DefaultValue ?? "";
                            outputs[extraction.OutputName] = parsedValues[extraction.OutputName];
                            _logger?.LogDebug("No match for '{OutputName}', using default: {Default}", 
                                extraction.OutputName, extraction.DefaultValue ?? "(empty)");
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger?.LogWarning(ex, "Failed to evaluate JSONPath '{Path}' for '{OutputName}'", 
                            extraction.JsonPath, extraction.OutputName);
                        parsedValues[extraction.OutputName] = extraction.DefaultValue ?? "";
                        outputs[extraction.OutputName] = parsedValues[extraction.OutputName];
                    }
                }
            }
            else if (!string.IsNullOrEmpty(config.Path))
            {
                // Legacy mode: single path extraction
                try
                {
                    var path = JsonPath.Parse(config.Path);
                    var result = path.Evaluate(jsonNode);

                    if (result.Matches != null && result.Matches.Count > 0)
                    {
                        outputs["object"] = ConvertJsonNodeToObject(result.Matches[0].Value);
                    }
                    else
                    {
                        outputs["object"] = new Dictionary<string, object>();
                    }
                }
                catch
                {
                    outputs["object"] = new Dictionary<string, object>();
                }
            }
            else
            {
                // No extractions or path configured - flatten top-level properties
                _logger?.LogDebug("No extractions configured, flattening top-level properties");
                if (jsonNode is JsonObject jsonObj)
                {
                    foreach (var prop in jsonObj)
                    {
                        parsedValues[prop.Key] = ConvertJsonNodeToObject(prop.Value);
                        outputs[prop.Key] = parsedValues[prop.Key];
                    }
                }
                outputs["object"] = ConvertJsonNodeToObject(jsonNode);
            }

            outputs["parsed"] = parsedValues;
            
            _logger?.LogInformation("JsonParseComponent: Extracted {Count} values from JSON", parsedValues.Count);
            
            return Task.FromResult(outputs);
        }
        catch (JsonException ex)
        {
            _logger?.LogError(ex, "Failed to parse JSON input");
            return Task.FromResult(new Dictionary<string, object>
            {
                ["success"] = false,
                ["error"] = $"Invalid JSON: {ex.Message}",
                ["object"] = new Dictionary<string, object>(),
                ["parsed"] = new Dictionary<string, object>()
            });
        }
    }

    private static object ConvertJsonNodeToObject(JsonNode? node)
    {
        if (node == null) return "";

        return node switch
        {
            JsonValue value => GetJsonValueAsObject(value),
            JsonArray array => ConvertJsonArrayToList(array),
            JsonObject obj => ConvertJsonObjectToDictionary(obj),
            _ => node.ToJsonString()
        };
    }

    private static object GetJsonValueAsObject(JsonValue value)
    {
        // Try to get the actual typed value
        if (value.TryGetValue<bool>(out var boolVal)) return boolVal;
        if (value.TryGetValue<int>(out var intVal)) return intVal;
        if (value.TryGetValue<long>(out var longVal)) return longVal;
        if (value.TryGetValue<double>(out var doubleVal)) return doubleVal;
        if (value.TryGetValue<string>(out var strVal)) return strVal ?? "";
        
        // Fallback to string representation
        return value.ToJsonString().Trim('"');
    }

    private static List<object> ConvertJsonArrayToList(JsonArray array)
    {
        var list = new List<object>();
        foreach (var item in array)
        {
            list.Add(ConvertJsonNodeToObject(item));
        }
        return list;
    }

    private static Dictionary<string, object> ConvertJsonObjectToDictionary(JsonObject obj)
    {
        var dict = new Dictionary<string, object>();
        foreach (var prop in obj)
        {
            dict[prop.Key] = ConvertJsonNodeToObject(prop.Value);
        }
        return dict;
    }
}

/// <summary>
/// Configuration for JSON parsing with multiple extraction rules
/// </summary>
public class JsonParseConfig
{
    /// <summary>
    /// Legacy single path extraction
    /// </summary>
    public string? Path { get; set; }

    /// <summary>
    /// List of extraction rules to apply to the JSON input
    /// </summary>
    public List<JsonPathExtraction>? Extractions { get; set; }
}

/// <summary>
/// A single JSONPath extraction rule
/// </summary>
public class JsonPathExtraction
{
    /// <summary>
    /// The name of the output variable to create
    /// </summary>
    public string OutputName { get; set; } = "";

    /// <summary>
    /// The JSONPath expression to extract the value.
    /// Examples: $.data.ip, $.items[0].name, $.users[?(@.active==true)].email
    /// </summary>
    public string JsonPath { get; set; } = "";

    /// <summary>
    /// Default value if the JSONPath doesn't match anything
    /// </summary>
    public string? DefaultValue { get; set; }
}
