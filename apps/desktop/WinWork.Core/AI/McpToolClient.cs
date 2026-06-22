using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WinWork.Core.AI;

public class McpToolClient
{
    private readonly HttpClient _httpClient;

    public McpToolClient() : this(new HttpClient())
    {
    }

    public McpToolClient(HttpClient httpClient)
    {
        _httpClient = httpClient;
        _httpClient.Timeout = TimeSpan.FromMinutes(2);
    }

    public async Task<ToolExecutionResult> ExecuteAsync(
        string baseUrl,
        string apiKey,
        string toolName,
        JsonElement args,
        CancellationToken cancellationToken = default)
    {
        var request = new JsonRpcRequest
        {
            Jsonrpc = "2.0",
            Method = toolName,
            Params = args,
            Id = Guid.NewGuid().ToString("N")
        };

        var json = JsonSerializer.Serialize(request);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl.TrimEnd('/')}/mcp")
        {
            Content = content
        };
        httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

        using var response = await _httpClient.SendAsync(httpRequest, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
            return ToolExecutionResult.Fail($"MCP HTTP {(int)response.StatusCode}: {body}");

        JsonRpcResponse? rpcResponse;
        try
        {
            rpcResponse = JsonSerializer.Deserialize<JsonRpcResponse>(body);
        }
        catch (JsonException ex)
        {
            return ToolExecutionResult.Fail($"Invalid MCP response: {ex.Message}");
        }

        if (rpcResponse?.Error != null)
            return ToolExecutionResult.Fail(rpcResponse.Error.Message);

        return ToolExecutionResult.Ok(rpcResponse?.Result ?? new { });
    }

    public async Task<IReadOnlyList<ToolDefinition>> GetToolDefinitionsAsync(
        string baseUrl,
        string apiKey,
        CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{baseUrl.TrimEnd('/')}/mcp/tools");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
            return WinWorkToolDefinitions.All;

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        using var doc = JsonDocument.Parse(body);
        if (!doc.RootElement.TryGetProperty("tools", out var toolsEl))
            return WinWorkToolDefinitions.All;

        var tools = new List<ToolDefinition>();
        foreach (var tool in toolsEl.EnumerateArray())
        {
            var name = tool.GetProperty("name").GetString() ?? "";
            var description = tool.TryGetProperty("description", out var descEl) ? descEl.GetString() ?? "" : "";
            var parameters = tool.TryGetProperty("parameters", out var paramsEl)
                ? paramsEl
                : JsonSerializer.SerializeToElement(new { type = "object", properties = new { } });

            tools.Add(new ToolDefinition { Name = name, Description = description, ParametersSchema = parameters.Clone() });
        }

        return tools.Count > 0 ? tools : WinWorkToolDefinitions.All;
    }
}

public class JsonRpcRequest
{
    [JsonPropertyName("jsonrpc")]
    public string Jsonrpc { get; set; } = "2.0";

    [JsonPropertyName("method")]
    public string Method { get; set; } = string.Empty;

    [JsonPropertyName("params")]
    public JsonElement Params { get; set; }

    [JsonPropertyName("id")]
    public object? Id { get; set; }
}

public class JsonRpcResponse
{
    [JsonPropertyName("jsonrpc")]
    public string Jsonrpc { get; set; } = "2.0";

    [JsonPropertyName("result")]
    public object? Result { get; set; }

    [JsonPropertyName("error")]
    public JsonRpcError? Error { get; set; }

    [JsonPropertyName("id")]
    public object? Id { get; set; }
}

public class JsonRpcError
{
    [JsonPropertyName("code")]
    public int Code { get; set; }

    [JsonPropertyName("message")]
    public string Message { get; set; } = string.Empty;
}
