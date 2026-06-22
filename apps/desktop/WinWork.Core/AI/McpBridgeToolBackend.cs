using System.Text.Json;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;

namespace WinWork.Core.AI;

public class McpBridgeToolBackend : IChatToolBackend
{
    private readonly McpToolClient _mcpClient;
    private readonly IMcpServerService _mcpServerService;
    private readonly ISettingsService _settingsService;

    public McpBridgeToolBackend(
        McpToolClient mcpClient,
        IMcpServerService mcpServerService,
        ISettingsService settingsService)
    {
        _mcpClient = mcpClient;
        _mcpServerService = mcpServerService;
        _settingsService = settingsService;
    }

    public async Task<IReadOnlyList<ToolDefinition>> GetToolDefinitionsAsync(CancellationToken cancellationToken = default)
    {
        var config = await GetMcpConfigAsync();
        await EnsureMcpServerRunningAsync(config, cancellationToken);
        return await _mcpClient.GetToolDefinitionsAsync(config.BaseUrl, config.ApiKey, cancellationToken);
    }

    public async Task<ToolExecutionResult> ExecuteAsync(string toolName, JsonElement args, CancellationToken cancellationToken = default)
    {
        var config = await GetMcpConfigAsync();
        await EnsureMcpServerRunningAsync(config, cancellationToken);
        return await _mcpClient.ExecuteAsync(config.BaseUrl, config.ApiKey, toolName, args, cancellationToken);
    }

    private async Task EnsureMcpServerRunningAsync(McpConnectionConfig config, CancellationToken cancellationToken)
    {
        if (_mcpServerService.IsRunning)
            return;

        var autoStart = await _settingsService.GetSettingAsync<bool>("AiChat.AutoStartMcpServer") ?? true;
        if (!autoStart)
            throw new InvalidOperationException("MCP server is not running. Enable it in MCP Server settings or turn on Auto-start MCP Server in AI Chat settings.");

        if (string.IsNullOrWhiteSpace(config.ApiKey))
            throw new InvalidOperationException("MCP API key is not configured.");

        await _mcpServerService.StartAsync(
            config.Host,
            config.Port,
            config.ApiKey,
            config.UseHttps,
            config.CertPath,
            config.CertPassword);
    }

    private async Task<McpConnectionConfig> GetMcpConfigAsync()
    {
        var host = await _settingsService.GetSettingAsync("McpServerHost") ?? "127.0.0.1";
        var port = await _settingsService.GetSettingAsync<int>("McpServerPort") ?? 5837;
        var apiKey = await _settingsService.GetSettingAsync("McpServerApiKey") ?? "";
        var useHttps = await _settingsService.GetSettingAsync<bool>("McpServerUseHttps") ?? false;
        var certPath = await _settingsService.GetSettingAsync("McpServerCertPath") ?? "";
        var certPassword = await _settingsService.GetSettingAsync("McpServerCertPassword") ?? "";
        var scheme = useHttps ? "https" : "http";

        return new McpConnectionConfig
        {
            Host = host,
            Port = port,
            ApiKey = apiKey,
            UseHttps = useHttps,
            CertPath = certPath,
            CertPassword = certPassword,
            BaseUrl = $"{scheme}://{host}:{port}"
        };
    }

    private sealed class McpConnectionConfig
    {
        public required string Host { get; init; }
        public required int Port { get; init; }
        public required string ApiKey { get; init; }
        public required bool UseHttps { get; init; }
        public required string CertPath { get; init; }
        public required string CertPassword { get; init; }
        public required string BaseUrl { get; init; }
    }
}
