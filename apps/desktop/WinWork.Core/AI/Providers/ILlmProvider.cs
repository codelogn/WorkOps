using WinWork.Core.AI.Providers;

namespace WinWork.Core.AI.Providers;

public interface ILlmProvider
{
    AiChatProviderKind ProviderKind { get; }
    Task<ChatCompletionResult> CompleteAsync(ChatCompletionRequest request, CancellationToken cancellationToken = default);
    Task<bool> TestConnectionAsync(string model, string? baseUrl, CancellationToken cancellationToken = default);
}

public interface ILlmProviderFactory
{
    Task<ILlmProvider> CreateAsync(CancellationToken cancellationToken = default);
}
