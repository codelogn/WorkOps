using System.Text.Json;

namespace WinWork.Core.Interfaces;

/// <summary>
/// HTTP client for communicating with the WinWork remote API.
/// Handles authentication, token refresh, and JSON serialization.
/// </summary>
public interface IRemoteApiClient
{
    bool IsAuthenticated { get; }
    
    /// <summary>Authenticate with username/password, obtain JWT tokens.</summary>
    Task<bool> LoginAsync(string username, string password);
    
    /// <summary>Test connection to the remote API.</summary>
    Task<ApiConnectionResult> TestConnectionAsync(string baseUrl, string? username = null, string? password = null);
    
    /// <summary>GET request to the API.</summary>
    Task<ApiResponse<T>> GetAsync<T>(string endpoint);
    
    /// <summary>POST request to the API.</summary>
    Task<ApiResponse<T>> PostAsync<T>(string endpoint, object? body = null);
    
    /// <summary>PUT request to the API.</summary>
    Task<ApiResponse<T>> PutAsync<T>(string endpoint, object? body = null);
    
    /// <summary>DELETE request to the API.</summary>
    Task<ApiResponse<T>> DeleteAsync<T>(string endpoint);
    
    /// <summary>POST for raw JSON response (for sync operations).</summary>
    Task<ApiResponse<JsonElement>> PostJsonAsync(string endpoint, object? body = null);
    
    /// <summary>GET for raw JSON response.</summary>
    Task<ApiResponse<JsonElement>> GetJsonAsync(string endpoint);

    /// <summary>
    /// Configure the base URL for the API.
    /// </summary>
    void SetBaseUrl(string baseUrl);
}

public class ApiResponse<T>
{
    public bool Success { get; set; }
    public T? Data { get; set; }
    public string? Error { get; set; }
    public int StatusCode { get; set; }
}

public class ApiConnectionResult
{
    public bool Connected { get; set; }
    public bool Authenticated { get; set; }
    public string? ServerVersion { get; set; }
    public string? Error { get; set; }
}
