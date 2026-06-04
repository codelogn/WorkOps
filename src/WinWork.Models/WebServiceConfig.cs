using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WinWork.Models;

/// <summary>
/// HTTP body content type for Web Service requests
/// </summary>
public enum HttpBodyType
{
    None = 0,
    Json = 1,
    FormData = 2,
    RawText = 3,
    Xml = 4
}

/// <summary>
/// Authentication type for Web Service requests
/// </summary>
public enum HttpAuthType
{
    None = 0,
    Bearer = 1,
    Basic = 2,
    ApiKey = 3
}

/// <summary>
/// A single HTTP header key-value pair
/// </summary>
public class HttpHeaderItem
{
    [JsonPropertyName("key")]
    public string Key { get; set; } = string.Empty;

    [JsonPropertyName("value")]
    public string Value { get; set; } = string.Empty;

    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; } = true;
}

/// <summary>
/// A single form field for form-data body type
/// </summary>
public class HttpFormField
{
    [JsonPropertyName("key")]
    public string Key { get; set; } = string.Empty;

    [JsonPropertyName("value")]
    public string Value { get; set; } = string.Empty;

    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; } = true;
}

/// <summary>
/// Full Web Service configuration stored as JSON on the Link entity.
/// </summary>
public class WebServiceConfig
{
    [JsonPropertyName("method")]
    public string Method { get; set; } = "GET";

    [JsonPropertyName("url")]
    public string? Url { get; set; }

    [JsonPropertyName("headers")]
    public List<HttpHeaderItem> Headers { get; set; } = new();

    [JsonPropertyName("bodyType")]
    public HttpBodyType BodyType { get; set; } = HttpBodyType.None;

    [JsonPropertyName("body")]
    public string? Body { get; set; }

    [JsonPropertyName("formFields")]
    public List<HttpFormField> FormFields { get; set; } = new();

    [JsonPropertyName("authType")]
    public HttpAuthType AuthType { get; set; } = HttpAuthType.None;

    [JsonPropertyName("authValue")]
    public string? AuthValue { get; set; }

    [JsonPropertyName("apiKeyHeader")]
    public string? ApiKeyHeader { get; set; }

    [JsonPropertyName("timeout")]
    public int TimeoutSeconds { get; set; } = 30;

    [JsonPropertyName("followRedirects")]
    public bool FollowRedirects { get; set; } = true;

    [JsonPropertyName("lastResponseStatus")]
    public string? LastResponseStatus { get; set; }

    [JsonPropertyName("lastResponseBody")]
    public string? LastResponseBody { get; set; }

    [JsonPropertyName("lastResponseHeaders")]
    public string? LastResponseHeaders { get; set; }

    [JsonPropertyName("lastExecutedAt")]
    public DateTime? LastExecutedAt { get; set; }

    private static readonly JsonSerializerOptions _serializeOptions = new()
    {
        WriteIndented = false,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private static readonly JsonSerializerOptions _deserializeOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public string ToJson()
    {
        return JsonSerializer.Serialize(this, _serializeOptions);
    }

    public static WebServiceConfig? FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;
        try
        {
            return JsonSerializer.Deserialize<WebServiceConfig>(json, _deserializeOptions);
        }
        catch
        {
            return null;
        }
    }

    public static WebServiceConfig CreateDefault()
    {
        return new WebServiceConfig
        {
            Method = "GET",
            Headers = new List<HttpHeaderItem>(),
            BodyType = HttpBodyType.None,
            AuthType = HttpAuthType.None,
            TimeoutSeconds = 30,
            FollowRedirects = true
        };
    }
}
