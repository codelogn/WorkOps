using WinWork.Core.Services;

namespace WinWork.Core.AI;

public class ChatToolBackendFactory : IChatToolBackendFactory
{
    private readonly ISettingsService _settingsService;
    private readonly DirectToolBackend _directBackend;
    private readonly McpBridgeToolBackend _mcpBackend;

    public ChatToolBackendFactory(
        ISettingsService settingsService,
        DirectToolBackend directBackend,
        McpBridgeToolBackend mcpBackend)
    {
        _settingsService = settingsService;
        _directBackend = directBackend;
        _mcpBackend = mcpBackend;
    }

    public async Task<IChatToolBackend> CreateAsync()
    {
        var mode = await _settingsService.GetSettingAsync("AiChat.IntegrationMode") ?? "DirectTools";
        return string.Equals(mode, "McpBridge", StringComparison.OrdinalIgnoreCase)
            ? _mcpBackend
            : _directBackend;
    }
}

public interface IChatToolBackendFactory
{
    Task<IChatToolBackend> CreateAsync();
}
