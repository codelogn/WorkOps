namespace WinWork.Core.Interfaces;

/// <summary>
/// Service for managing the MCP (Model Context Protocol) server
/// </summary>
public interface IMcpServerService
{
    /// <summary>
    /// Whether the MCP server is currently running
    /// </summary>
    bool IsRunning { get; }

    /// <summary>
    /// Start the MCP server with the given configuration
    /// </summary>
    Task StartAsync(string host, int port, string apiKey, bool useHttps = false, string? certPath = null, string? certPassword = null);

    /// <summary>
    /// Stop the MCP server
    /// </summary>
    Task StopAsync();

    /// <summary>
    /// Generate a new API key
    /// </summary>
    string GenerateApiKey();
}
