using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WinWork.Core.AI.Providers;

public class OpenAiLlmProvider : ILlmProvider
{
    private readonly HttpClient _httpClient;
    private readonly string _apiKey;

    public OpenAiLlmProvider(HttpClient httpClient, string apiKey)
    {
        _httpClient = httpClient;
        _apiKey = apiKey;
    }

    public AiChatProviderKind ProviderKind => AiChatProviderKind.OpenAI;

    public async Task<ChatCompletionResult> CompleteAsync(ChatCompletionRequest request, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_apiKey))
            return new ChatCompletionResult { Error = "OpenAI API key is not configured." };

        var baseUrl = string.IsNullOrWhiteSpace(request.BaseUrl)
            ? "https://api.openai.com/v1"
            : request.BaseUrl.TrimEnd('/');

        var payload = new
        {
            model = request.Model,
            messages = request.Messages.Select(MapMessage).ToArray(),
            tools = request.Tools.Select(t => new
            {
                type = "function",
                function = new
                {
                    name = t.Name,
                    description = t.Description,
                    parameters = t.ParametersSchema
                }
            }).ToArray()
        };

        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/chat/completions")
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };
        httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);

        using var response = await _httpClient.SendAsync(httpRequest, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
            return new ChatCompletionResult { Error = $"OpenAI HTTP {(int)response.StatusCode}: {body}" };

        using var doc = JsonDocument.Parse(body);
        var choice = doc.RootElement.GetProperty("choices")[0];
        var message = choice.GetProperty("message");
        var finishReason = choice.TryGetProperty("finish_reason", out var fr) ? fr.GetString() : null;

        var toolCalls = new List<LlmToolCall>();
        if (message.TryGetProperty("tool_calls", out var toolCallsEl))
        {
            foreach (var tc in toolCallsEl.EnumerateArray())
            {
                var fn = tc.GetProperty("function");
                toolCalls.Add(new LlmToolCall
                {
                    Id = tc.GetProperty("id").GetString() ?? Guid.NewGuid().ToString("N"),
                    Name = fn.GetProperty("name").GetString() ?? "",
                    ArgumentsJson = fn.GetProperty("arguments").GetRawText()
                });
            }
        }

        var content = message.TryGetProperty("content", out var contentEl) && contentEl.ValueKind == JsonValueKind.String
            ? contentEl.GetString()
            : null;

        return new ChatCompletionResult
        {
            AssistantText = content,
            ToolCalls = toolCalls,
            FinishReason = finishReason
        };
    }

    public Task<bool> TestConnectionAsync(string model, string? baseUrl, CancellationToken cancellationToken = default)
    {
        return CompleteAsync(new ChatCompletionRequest
        {
            Model = model,
            BaseUrl = baseUrl,
            Messages = new[] { new ChatMessage { Role = ChatMessageRole.User, Content = "Reply with OK." } },
            Tools = Array.Empty<ToolDefinition>()
        }, cancellationToken).ContinueWith(t => string.IsNullOrEmpty(t.Result.Error), cancellationToken);
    }

    private static object MapMessage(ChatMessage message)
    {
        if (message.Role == ChatMessageRole.Tool)
        {
            return new
            {
                role = "tool",
                tool_call_id = message.ToolCallId,
                content = message.Content
            };
        }

        if (message.Role == ChatMessageRole.Assistant && message.ToolCalls is { Count: > 0 })
        {
            return new
            {
                role = "assistant",
                content = string.IsNullOrEmpty(message.Content) ? (string?)null : message.Content,
                tool_calls = message.ToolCalls.Select(tc => new
                {
                    id = tc.Id,
                    type = "function",
                    function = new { name = tc.Name, arguments = tc.ArgumentsJson }
                }).ToArray()
            };
        }

        return new
        {
            role = message.Role switch
            {
                ChatMessageRole.System => "system",
                ChatMessageRole.User => "user",
                ChatMessageRole.Assistant => "assistant",
                _ => "user"
            },
            content = message.Content
        };
    }
}
