using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace WinWork.Core.AI.Providers;

public class AnthropicLlmProvider : ILlmProvider
{
    private readonly HttpClient _httpClient;
    private readonly string _apiKey;

    public AnthropicLlmProvider(HttpClient httpClient, string apiKey)
    {
        _httpClient = httpClient;
        _apiKey = apiKey;
    }

    public AiChatProviderKind ProviderKind => AiChatProviderKind.Anthropic;

    public async Task<ChatCompletionResult> CompleteAsync(ChatCompletionRequest request, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_apiKey))
            return new ChatCompletionResult { Error = "Anthropic API key is not configured." };

        var baseUrl = string.IsNullOrWhiteSpace(request.BaseUrl)
            ? "https://api.anthropic.com/v1"
            : request.BaseUrl.TrimEnd('/');

        var system = string.Join("\n\n", request.Messages
            .Where(m => m.Role == ChatMessageRole.System)
            .Select(m => m.Content));

        var messages = request.Messages
            .Where(m => m.Role != ChatMessageRole.System)
            .Select(MapMessage)
            .ToArray();

        var payload = new Dictionary<string, object>
        {
            ["model"] = request.Model,
            ["max_tokens"] = 4096,
            ["messages"] = messages
        };

        if (!string.IsNullOrWhiteSpace(system))
            payload["system"] = system;

        if (request.Tools.Count > 0)
        {
            payload["tools"] = request.Tools.Select(t => new
            {
                name = t.Name,
                description = t.Description,
                input_schema = t.ParametersSchema
            }).ToArray();
        }

        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/messages")
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };
        httpRequest.Headers.Add("x-api-key", _apiKey);
        httpRequest.Headers.Add("anthropic-version", "2023-06-01");

        using var response = await _httpClient.SendAsync(httpRequest, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
            return new ChatCompletionResult { Error = $"Anthropic HTTP {(int)response.StatusCode}: {body}" };

        using var doc = JsonDocument.Parse(body);
        var contentBlocks = doc.RootElement.GetProperty("content");
        var textParts = new List<string>();
        var toolCalls = new List<LlmToolCall>();

        foreach (var block in contentBlocks.EnumerateArray())
        {
            var type = block.GetProperty("type").GetString();
            if (type == "text")
                textParts.Add(block.GetProperty("text").GetString() ?? "");
            else if (type == "tool_use")
            {
                toolCalls.Add(new LlmToolCall
                {
                    Id = block.GetProperty("id").GetString() ?? Guid.NewGuid().ToString("N"),
                    Name = block.GetProperty("name").GetString() ?? "",
                    ArgumentsJson = block.GetProperty("input").GetRawText()
                });
            }
        }

        var stopReason = doc.RootElement.TryGetProperty("stop_reason", out var sr) ? sr.GetString() : null;
        return new ChatCompletionResult
        {
            AssistantText = textParts.Count > 0 ? string.Join("\n", textParts) : null,
            ToolCalls = toolCalls,
            FinishReason = stopReason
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
                role = "user",
                content = new[]
                {
                    new
                    {
                        type = "tool_result",
                        tool_use_id = message.ToolCallId,
                        content = message.Content
                    }
                }
            };
        }

        if (message.Role == ChatMessageRole.Assistant && message.ToolCalls is { Count: > 0 })
        {
            var blocks = new List<object>();
            if (!string.IsNullOrWhiteSpace(message.Content))
                blocks.Add(new { type = "text", text = message.Content });

            foreach (var tc in message.ToolCalls)
            {
                using var inputDoc = JsonDocument.Parse(tc.ArgumentsJson);
                blocks.Add(new
                {
                    type = "tool_use",
                    id = tc.Id,
                    name = tc.Name,
                    input = inputDoc.RootElement.Clone()
                });
            }

            return new { role = "assistant", content = blocks.ToArray() };
        }

        return new
        {
            role = message.Role == ChatMessageRole.Assistant ? "assistant" : "user",
            content = message.Content
        };
    }
}
