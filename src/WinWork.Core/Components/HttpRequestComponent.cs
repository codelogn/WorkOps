using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Components;

/// <summary>
/// Component for making HTTP requests
/// </summary>
public class HttpRequestComponent : IAppComponent
{
    private static readonly HttpClient _httpClient = new HttpClient
    {
        Timeout = TimeSpan.FromSeconds(30) // Default 30-second timeout
    };
    private readonly ILogger<HttpRequestComponent> _logger;

    public HttpRequestComponent(ILogger<HttpRequestComponent> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<Dictionary<string, object>> ExecuteAsync(
        Dictionary<string, object> inputs,
        string configuration,
        CancellationToken cancellationToken = default)
    {
        _logger.LogDebug("HttpRequestComponent.ExecuteAsync: Configuration={Configuration}", configuration);

        var config = JsonSerializer.Deserialize<HttpRequestConfig>(configuration);
        if (config == null)
            throw new InvalidOperationException("Invalid HttpRequest configuration");

        // Replace variables in URL and body
        var url = ReplaceVariables(config.Url, inputs);
        var body = !string.IsNullOrWhiteSpace(config.Body) 
            ? ReplaceVariables(config.Body, inputs) 
            : null;

        _logger.LogInformation("HttpRequestComponent: Sending {Method} request to {Url}", config.Method.ToUpper(), url);
        if (!string.IsNullOrWhiteSpace(body))
        {
            _logger.LogDebug("HttpRequestComponent: Request body={Body}", body);
        }

        HttpResponseMessage response;
        
        // Create timeout token if custom timeout is specified
        using var timeoutCts = config.Timeout.HasValue 
            ? new CancellationTokenSource(TimeSpan.FromMilliseconds(config.Timeout.Value))
            : null;
        using var linkedCts = timeoutCts != null
            ? CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token)
            : null;
        var effectiveToken = linkedCts?.Token ?? cancellationToken;
        
        try
        {
            switch (config.Method.ToUpper())
            {
                case "GET":
                    response = await _httpClient.GetAsync(url, effectiveToken);
                    break;
                    
                case "POST":
                    var postContent = new StringContent(
                        body ?? string.Empty, 
                        Encoding.UTF8, 
                        config.ContentType ?? "application/json");
                    response = await _httpClient.PostAsync(url, postContent, effectiveToken);
                    break;
                    
                case "PUT":
                    var putContent = new StringContent(
                        body ?? string.Empty, 
                        Encoding.UTF8, 
                        config.ContentType ?? "application/json");
                    response = await _httpClient.PutAsync(url, putContent, effectiveToken);
                    break;
                    
                case "DELETE":
                    response = await _httpClient.DeleteAsync(url, effectiveToken);
                    break;
                    
                default:
                    throw new NotSupportedException($"HTTP method {config.Method} is not supported");
            }

            var responseBody = await response.Content.ReadAsStringAsync(effectiveToken);
            
            _logger.LogInformation("HttpRequestComponent: Response StatusCode={StatusCode}, IsSuccess={IsSuccess}, BodyLength={BodyLength}", 
                (int)response.StatusCode, response.IsSuccessStatusCode, responseBody?.Length ?? 0);
            _logger.LogDebug("HttpRequestComponent: Response body={ResponseBody}", 
                responseBody?.Length > 500 ? responseBody.Substring(0, 500) + "..." : responseBody);
            
            var outputs = new Dictionary<string, object>
            {
                { "StatusCode", (int)response.StatusCode },
                { "IsSuccess", response.IsSuccessStatusCode },
                { "Body", responseBody },
                { "Headers", response.Headers.ToString() }
            };
            
            // Try to parse JSON response and add individual fields
            if (!string.IsNullOrWhiteSpace(responseBody) && 
                (config.ContentType?.Contains("json", StringComparison.OrdinalIgnoreCase) ?? false || 
                 responseBody.TrimStart().StartsWith("{") || 
                 responseBody.TrimStart().StartsWith("[")))
            {
                try
                {
                    using var jsonDoc = JsonDocument.Parse(responseBody);
                    var root = jsonDoc.RootElement;
                    
                    // If it's a JSON object, add each property as an output
                    if (root.ValueKind == JsonValueKind.Object)
                    {
                        foreach (var property in root.EnumerateObject())
                        {
                            // Skip if key already exists
                            if (!outputs.ContainsKey(property.Name))
                            {
                                object? value = property.Value.ValueKind switch
                                {
                                    JsonValueKind.String => property.Value.GetString(),
                                    JsonValueKind.Number => property.Value.GetDouble(),
                                    JsonValueKind.True => true,
                                    JsonValueKind.False => false,
                                    JsonValueKind.Null => null,
                                    _ => property.Value.ToString()
                                };
                                outputs[property.Name] = value ?? string.Empty;
                                _logger.LogDebug("HttpRequestComponent: Parsed JSON field {Name}={Value}", property.Name, value);
                            }
                        }
                    }
                }
                catch (JsonException ex)
                {
                    _logger.LogDebug("HttpRequestComponent: Could not parse response as JSON: {Error}", ex.Message);
                }
            }
            
            return outputs;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "HttpRequestComponent: Request failed - {ErrorMessage}", ex.Message);
            
            return new Dictionary<string, object>
            {
                { "StatusCode", 0 },
                { "IsSuccess", false },
                { "Body", string.Empty },
                { "Error", ex.Message }
            };
        }
    }

    private string ReplaceVariables(string text, Dictionary<string, object> variables)
    {
        if (string.IsNullOrWhiteSpace(text))
            return text;

        foreach (var kvp in variables)
        {
            var placeholder = $"{{{{{kvp.Key}}}}}";
            text = text.Replace(placeholder, kvp.Value?.ToString() ?? string.Empty);
        }
        
        return text;
    }
}

public class HttpRequestConfig
{
    [JsonPropertyName("url")]
    public string Url { get; set; } = string.Empty;
    
    [JsonPropertyName("method")]
    public string Method { get; set; } = "GET"; // GET, POST, PUT, DELETE
    
    [JsonPropertyName("body")]
    public string? Body { get; set; }
    
    [JsonPropertyName("contentType")]
    public string? ContentType { get; set; } = "application/json";
    
    [JsonPropertyName("headers")]
    public string? Headers { get; set; }
    
    [JsonPropertyName("timeout")]
    public int? Timeout { get; set; }
}
