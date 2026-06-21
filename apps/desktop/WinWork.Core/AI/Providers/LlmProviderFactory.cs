using WinWork.Core.Interfaces;
using WinWork.Core.Services;

namespace WinWork.Core.AI.Providers;

public class LlmProviderFactory : ILlmProviderFactory
{
    private readonly ISettingsService _settingsService;
    private readonly ISecretStorage _secretStorage;
    private readonly HttpClient _httpClient;

    public LlmProviderFactory(
        ISettingsService settingsService,
        ISecretStorage secretStorage)
    {
        _settingsService = settingsService;
        _secretStorage = secretStorage;
        _httpClient = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
    }

    public async Task<ILlmProvider> CreateAsync(CancellationToken cancellationToken = default)
    {
        var providerName = await _settingsService.GetSettingAsync("AiChat.Provider") ?? "OpenAI";
        if (!Enum.TryParse<AiChatProviderKind>(providerName, true, out var kind))
            kind = AiChatProviderKind.OpenAI;

        var httpClient = _httpClient;

        if (kind == AiChatProviderKind.Ollama)
            return new OllamaLlmProvider(httpClient);

        var apiKey = await AiChatSecretKeys.RetrieveApiKeyAsync(_secretStorage, kind) ?? "";
        return kind switch
        {
            AiChatProviderKind.Anthropic => new AnthropicLlmProvider(httpClient, apiKey),
            _ => new OpenAiLlmProvider(httpClient, apiKey)
        };
    }
}
