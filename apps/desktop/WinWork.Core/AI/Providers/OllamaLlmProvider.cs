using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace WinWork.Core.AI.Providers;

public class OllamaLlmProvider : ILlmProvider
{
    private readonly HttpClient _httpClient;

    public OllamaLlmProvider(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public AiChatProviderKind ProviderKind => AiChatProviderKind.Ollama;

    public async Task<ChatCompletionResult> CompleteAsync(ChatCompletionRequest request, CancellationToken cancellationToken = default)
    {
        var baseUrl = string.IsNullOrWhiteSpace(request.BaseUrl)
            ? "http://127.0.0.1:11434"
            : request.BaseUrl.TrimEnd('/');

        var payload = new
        {
            model = request.Model,
            messages = request.Messages.Select(m => new
            {
                role = m.Role switch
                {
                    ChatMessageRole.System => "system",
                    ChatMessageRole.Assistant => "assistant",
                    ChatMessageRole.Tool => "tool",
                    _ => "user"
                },
                content = m.Content
            }).ToArray(),
            stream = false,
            tools = request.Tools.Count > 0
                ? request.Tools.Select(t => new
                {
                    type = "function",
                    function = new
                    {
                        name = t.Name,
                        description = t.Description,
                        parameters = t.ParametersSchema
                    }
                }).ToArray()
                : null
        };

        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/api/chat")
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };

        using var response = await _httpClient.SendAsync(httpRequest, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
            return new ChatCompletionResult { Error = $"Ollama HTTP {(int)response.StatusCode}: {body}" };

        using var doc = JsonDocument.Parse(body);
        var message = doc.RootElement.GetProperty("message");
        var content = message.TryGetProperty("content", out var contentEl) && contentEl.ValueKind == JsonValueKind.String
            ? contentEl.GetString()
            : null;

        var toolCalls = new List<LlmToolCall>();
        if (message.TryGetProperty("tool_calls", out var toolCallsEl))
        {
            foreach (var tc in toolCallsEl.EnumerateArray())
            {
                var fn = tc.GetProperty("function");
                toolCalls.Add(new LlmToolCall
                {
                    Id = Guid.NewGuid().ToString("N"),
                    Name = fn.GetProperty("name").GetString() ?? "",
                    ArgumentsJson = fn.GetProperty("arguments").GetRawText()
                });
            }
        }

        return new ChatCompletionResult
        {
            AssistantText = content,
            ToolCalls = toolCalls,
            FinishReason = doc.RootElement.TryGetProperty("done_reason", out var dr) ? dr.GetString() : null
        };
    }

    public Task<bool> TestConnectionAsync(string model, string? baseUrl, CancellationToken cancellationToken = default)
    {
        var url = string.IsNullOrWhiteSpace(baseUrl) ? "http://127.0.0.1:11434" : baseUrl.TrimEnd('/');
        return _httpClient.GetAsync($"{url}/api/tags", cancellationToken)
            .ContinueWith(t => t.Result.IsSuccessStatusCode, cancellationToken);
    }
}
