using System.Text.Json;
using WinWork.Core.AI.Providers;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;

namespace WinWork.Core.AI;

public class ChatOrchestratorService : IChatOrchestratorService
{
    private const string ConfirmationPrefix = "CONFIRM:";

    private readonly ISettingsService _settingsService;
    private readonly ILlmProviderFactory _llmProviderFactory;
    private readonly IChatToolBackendFactory _toolBackendFactory;
    private readonly ILinkService _linkService;

    public ChatOrchestratorService(
        ISettingsService settingsService,
        ILlmProviderFactory llmProviderFactory,
        IChatToolBackendFactory toolBackendFactory,
        ILinkService linkService)
    {
        _settingsService = settingsService;
        _llmProviderFactory = llmProviderFactory;
        _toolBackendFactory = toolBackendFactory;
        _linkService = linkService;
    }

    public async Task<ChatTurnResult> SendAsync(
        IReadOnlyList<ChatMessage> history,
        string userMessage,
        ChatContext? context = null,
        CancellationToken cancellationToken = default)
    {
        var enabled = await _settingsService.GetSettingAsync<bool>("AiChat.Enabled") ?? false;
        if (!enabled)
            return new ChatTurnResult { Error = "AI Chat is disabled. Enable it in Settings > Advanced > AI Chat." };

        if (!string.IsNullOrEmpty(context?.ConfirmationToken))
        {
            var confirmedBackend = await _toolBackendFactory.CreateAsync();
            return await ExecuteConfirmedToolAsync(context.ConfirmationToken, confirmedBackend, cancellationToken);
        }

        var model = await _settingsService.GetSettingAsync("AiChat.Model") ?? "gpt-4o-mini";
        var baseUrl = await _settingsService.GetSettingAsync("AiChat.BaseUrl");
        var maxIterations = await _settingsService.GetSettingAsync<int>("AiChat.MaxToolIterations") ?? 8;
        var confirmDestructive = await _settingsService.GetSettingAsync<bool>("AiChat.ConfirmDestructiveActions") ?? true;
        var extraPrompt = await _settingsService.GetSettingAsync("AiChat.SystemPromptExtra") ?? "";

        var llm = await _llmProviderFactory.CreateAsync(cancellationToken);
        var toolBackend = await _toolBackendFactory.CreateAsync();
        var tools = await toolBackend.GetToolDefinitionsAsync(cancellationToken);

        var messages = new List<ChatMessage>
        {
            new() { Role = ChatMessageRole.System, Content = BuildSystemPrompt(context, extraPrompt) }
        };
        messages.AddRange(history);
        messages.Add(new ChatMessage { Role = ChatMessageRole.User, Content = userMessage });

        var audit = new List<ChatToolAuditEntry>();
        ChatCompletionResult? lastResult = null;

        for (var iteration = 0; iteration < maxIterations; iteration++)
        {
            lastResult = await llm.CompleteAsync(new ChatCompletionRequest
            {
                Model = model,
                BaseUrl = baseUrl,
                Messages = messages,
                Tools = tools
            }, cancellationToken);

            if (!string.IsNullOrEmpty(lastResult.Error))
                return new ChatTurnResult { Error = lastResult.Error, ToolAudit = audit };

            if (!lastResult.HasToolCalls)
            {
                return new ChatTurnResult
                {
                    AssistantText = lastResult.AssistantText ?? "Done.",
                    ToolAudit = audit
                };
            }

            messages.Add(new ChatMessage
            {
                Role = ChatMessageRole.Assistant,
                Content = lastResult.AssistantText ?? string.Empty,
                ToolCalls = lastResult.ToolCalls
            });

            foreach (var toolCall in lastResult.ToolCalls)
            {
                if (confirmDestructive
                    && toolCall.Name == "delete_link"
                    && !IsConfirmed(context, toolCall))
                {
                    var pending = await BuildDeleteConfirmationAsync(toolCall, cancellationToken);
                    return new ChatTurnResult
                    {
                        AssistantText = pending.Summary,
                        PendingConfirmation = pending,
                        ToolAudit = audit
                    };
                }

                using var argsDoc = JsonDocument.Parse(toolCall.ArgumentsJson);
                var execution = await toolBackend.ExecuteAsync(toolCall.Name, argsDoc.RootElement, cancellationToken);
                var resultJson = execution.Success
                    ? JsonSerializer.Serialize(execution.Result)
                    : JsonSerializer.Serialize(new { error = execution.Error });

                audit.Add(new ChatToolAuditEntry
                {
                    ToolName = toolCall.Name,
                    ArgumentsJson = toolCall.ArgumentsJson,
                    Success = execution.Success,
                    ResultSummary = execution.Success ? Truncate(resultJson, 500) : null,
                    Error = execution.Error
                });

                messages.Add(new ChatMessage
                {
                    Role = ChatMessageRole.Tool,
                    ToolCallId = toolCall.Id,
                    Name = toolCall.Name,
                    Content = resultJson
                });
            }
        }

        return new ChatTurnResult
        {
            AssistantText = lastResult?.AssistantText ?? "Reached maximum tool iterations.",
            ToolAudit = audit,
            Error = lastResult?.HasToolCalls == true ? "Maximum tool iterations reached." : null
        };
    }

    private async Task<ChatTurnResult> ExecuteConfirmedToolAsync(
        string confirmationToken,
        IChatToolBackend toolBackend,
        CancellationToken cancellationToken)
    {
        if (!confirmationToken.StartsWith(ConfirmationPrefix, StringComparison.Ordinal))
            return new ChatTurnResult { Error = "Invalid confirmation token." };

        var payload = confirmationToken[ConfirmationPrefix.Length..];
        var separator = payload.IndexOf(':');
        if (separator <= 0)
            return new ChatTurnResult { Error = "Invalid confirmation token format." };

        var toolName = payload[..separator];
        var argsJson = payload[(separator + 1)..];

        using var argsDoc = JsonDocument.Parse(argsJson);
        var execution = await toolBackend.ExecuteAsync(toolName, argsDoc.RootElement, cancellationToken);
        var audit = new List<ChatToolAuditEntry>
        {
            new()
            {
                ToolName = toolName,
                ArgumentsJson = argsJson,
                Success = execution.Success,
                ResultSummary = execution.Success ? Truncate(JsonSerializer.Serialize(execution.Result), 500) : null,
                Error = execution.Error
            }
        };

        if (!execution.Success)
            return new ChatTurnResult { Error = execution.Error, ToolAudit = audit };

        return new ChatTurnResult
        {
            AssistantText = "Deletion completed successfully.",
            ToolAudit = audit
        };
    }

    private static bool IsConfirmed(ChatContext? context, LlmToolCall toolCall)
    {
        if (context?.ConfirmationToken == null)
            return false;

        var expected = $"{ConfirmationPrefix}{toolCall.Name}:{toolCall.ArgumentsJson}";
        return string.Equals(context.ConfirmationToken, expected, StringComparison.Ordinal);
    }

    private async Task<PendingConfirmation> BuildDeleteConfirmationAsync(LlmToolCall toolCall, CancellationToken cancellationToken)
    {
        using var argsDoc = JsonDocument.Parse(toolCall.ArgumentsJson);
        var id = argsDoc.RootElement.GetProperty("id").GetInt32();
        var link = await _linkService.GetLinkAsync(id);
        var name = link?.Name ?? $"ID {id}";
        var type = link?.Type.ToString() ?? "Unknown";
        var childCount = 0;
        if (link?.Type == Models.LinkType.Folder)
        {
            var all = await _linkService.GetAllLinksAsync();
            childCount = all.Count(l => l.ParentId == id);
        }

        var summary = childCount > 0
            ? $"Delete folder '{name}' ({type}) and {childCount} direct child item(s)? This cannot be undone."
            : $"Delete '{name}' ({type})? This cannot be undone.";

        return new PendingConfirmation
        {
            Token = $"{ConfirmationPrefix}{toolCall.Name}:{toolCall.ArgumentsJson}",
            ToolName = toolCall.Name,
            ArgumentsJson = toolCall.ArgumentsJson,
            Summary = summary
        };
    }

    private static string BuildSystemPrompt(ChatContext? context, string extraPrompt)
    {
        var prompt = """
            You are WinWork AI assistant. Help users manage links, folders, todos, tags, and other WinWork items.
            Rules:
            - Use tools to read or mutate data; do not invent item IDs.
            - Search before updating or deleting when the user refers to items by name.
            - If multiple matches exist, ask the user to clarify.
            - Respect link type requirements (Terminal needs command, most URL types need url, JSON configs for EventAutomation/WebService/Terminals/Server/Slideshow).
            - For destructive actions, explain what will be deleted.
            """;

        if (context?.SelectedLinkId != null)
            prompt += $"\nCurrent UI selection: link #{context.SelectedLinkId} '{context.SelectedLinkName}'.";

        if (!string.IsNullOrWhiteSpace(extraPrompt))
            prompt += $"\n\nUser instructions:\n{extraPrompt}";

        return prompt;
    }

    private static string Truncate(string value, int maxLength)
        => value.Length <= maxLength ? value : value[..maxLength] + "...";
}
