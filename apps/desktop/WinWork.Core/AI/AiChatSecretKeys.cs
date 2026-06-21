using WinWork.Core.AI.Providers;
using WinWork.Core.Interfaces;

namespace WinWork.Core.AI;

public static class AiChatSecretKeys
{
    public static string ApiKeyTarget(AiChatProviderKind provider) =>
        provider switch
        {
            AiChatProviderKind.OpenAI => "WinWork:AiChat:OpenAI:ApiKey",
            AiChatProviderKind.Anthropic => "WinWork:AiChat:Anthropic:ApiKey",
            _ => $"WinWork:AiChat:{provider}:ApiKey"
        };

    public static async Task StoreApiKeyAsync(ISecretStorage storage, AiChatProviderKind provider, string apiKey)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
            await storage.DeleteAsync(ApiKeyTarget(provider));
        else
            await storage.StoreAsync(ApiKeyTarget(provider), apiKey);
    }

    public static Task<string?> RetrieveApiKeyAsync(ISecretStorage storage, AiChatProviderKind provider)
        => storage.RetrieveAsync(ApiKeyTarget(provider));
}
