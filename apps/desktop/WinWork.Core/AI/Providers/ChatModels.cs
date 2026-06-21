namespace WinWork.Core.AI.Providers;

public enum ChatMessageRole
{
    System,
    User,
    Assistant,
    Tool
}

public sealed class ChatMessage
{
    public ChatMessageRole Role { get; init; }
    public string Content { get; init; } = string.Empty;
    public string? ToolCallId { get; init; }
    public string? Name { get; init; }
    public IReadOnlyList<LlmToolCall>? ToolCalls { get; init; }
}

public sealed class LlmToolCall
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string ArgumentsJson { get; init; }
}

public sealed class ChatCompletionRequest
{
    public required string Model { get; init; }
    public required IReadOnlyList<ChatMessage> Messages { get; init; }
    public required IReadOnlyList<ToolDefinition> Tools { get; init; }
    public string? BaseUrl { get; init; }
}

public sealed class ChatCompletionResult
{
    public string? AssistantText { get; init; }
    public IReadOnlyList<LlmToolCall> ToolCalls { get; init; } = Array.Empty<LlmToolCall>();
    public bool HasToolCalls => ToolCalls.Count > 0;
    public string? FinishReason { get; init; }
    public string? Error { get; init; }
}

public enum AiChatProviderKind
{
    OpenAI,
    Anthropic,
    Ollama
}
