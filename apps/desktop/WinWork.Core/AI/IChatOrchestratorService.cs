using WinWork.Core.AI.Providers;

namespace WinWork.Core.AI;

public sealed class ChatContext
{
    public int? SelectedLinkId { get; init; }
    public string? SelectedLinkName { get; init; }
    public string? ConfirmationToken { get; init; }
}

public sealed class ChatToolAuditEntry
{
    public required string ToolName { get; init; }
    public required string ArgumentsJson { get; init; }
    public bool Success { get; init; }
    public string? ResultSummary { get; init; }
    public string? Error { get; init; }
}

public sealed class PendingConfirmation
{
    public required string Token { get; init; }
    public required string ToolName { get; init; }
    public required string ArgumentsJson { get; init; }
    public required string Summary { get; init; }
}

public sealed class ChatTurnResult
{
    public string? AssistantText { get; init; }
    public IReadOnlyList<ChatToolAuditEntry> ToolAudit { get; init; } = Array.Empty<ChatToolAuditEntry>();
    public PendingConfirmation? PendingConfirmation { get; init; }
    public string? Error { get; init; }
    public bool IsSuccess => string.IsNullOrEmpty(Error) && PendingConfirmation == null;
}

public interface IChatOrchestratorService
{
    Task<ChatTurnResult> SendAsync(
        IReadOnlyList<ChatMessage> history,
        string userMessage,
        ChatContext? context = null,
        CancellationToken cancellationToken = default);
}
