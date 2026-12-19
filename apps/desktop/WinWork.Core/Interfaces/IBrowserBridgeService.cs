namespace WinWork.Core.Interfaces;

/// <summary>
/// Local HTTP API (loopback only) used by the WorkOps browser extension to save and search links.
/// </summary>
public interface IBrowserBridgeService
{
    bool IsRunning { get; }

    /// <summary>Port the bridge is listening on, or 0 when stopped.</summary>
    int Port { get; }

    /// <summary>Message from the last failed start (e.g. port already in use), or null.</summary>
    string? LastError { get; }

    /// <summary>Starts (or restarts) the bridge on 127.0.0.1:<paramref name="port"/>.</summary>
    Task StartAsync(int port, string apiKey, string? defaultFolderName = null);

    Task StopAsync();
}
