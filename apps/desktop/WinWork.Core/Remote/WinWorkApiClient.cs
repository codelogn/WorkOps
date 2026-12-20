using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using WinWork.Core.Interfaces;

namespace WinWork.Core.Remote;

/// <summary>
/// HTTP client for the WinWork Flask API.
/// Manages JWT authentication with automatic token refresh.
/// </summary>
public class WinWorkApiClient : IRemoteApiClient
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<WinWorkApiClient> _logger;
    private readonly JsonSerializerOptions _jsonOptions;
    
    private string? _accessToken;
    private string? _refreshToken;
    private DateTime _tokenExpiry = DateTime.MinValue;
    
    // Stored credentials for automatic re-authentication
    private string? _storedUsername;
    private string? _storedPassword;
    
    private Func<Task<string?>>? _apiKeyProvider;
    public bool IsAuthenticated => _apiKeyProvider != null || (_accessToken != null && _tokenExpiry > DateTime.UtcNow);

    public void SetApiKey(string key) => SetApiKeyProvider(() => Task.FromResult<string?>(key));
    public void SetApiKeyProvider(Func<Task<string?>> provider)
    {
        _apiKeyProvider = provider;
        _accessToken = null; _refreshToken = null;
        _storedUsername = null; _storedPassword = null;
    }
    
    public WinWorkApiClient(HttpClient httpClient, ILogger<WinWorkApiClient> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
        _jsonOptions = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
            PropertyNameCaseInsensitive = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower) }
        };
    }
    
    public void SetBaseUrl(string baseUrl)
    {
        _httpClient.BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/");
    }
    
    public async Task<bool> LoginAsync(string username, string password)
    {
        _apiKeyProvider = null;
        // Always store credentials so EnsureAuthenticatedAsync can retry later
        // even if this attempt fails (e.g. server was down at startup)
        _storedUsername = username;
        _storedPassword = password;
        
        try
        {
            var response = await _httpClient.PostAsJsonAsync("api/auth/login",
                new { username, password }, _jsonOptions);
            
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Login failed with status {Status}", response.StatusCode);
                return false;
            }
            
            var result = await response.Content.ReadFromJsonAsync<JsonElement>(_jsonOptions);
            _accessToken = result.GetProperty("access_token").GetString();
            _refreshToken = result.GetProperty("refresh_token").GetString();
            
            // JWT tokens from the server last 24h, but refresh proactively at 23h
            _tokenExpiry = DateTime.UtcNow.AddHours(23);
            
            _logger.LogInformation("Successfully authenticated with remote API");
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Login failed");
            return false;
        }
    }
    
    public async Task<ApiConnectionResult> TestConnectionAsync(string baseUrl, string? username = null, string? password = null)
    {
        try
        {
            var client = new HttpClient { BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/") };
            client.Timeout = TimeSpan.FromSeconds(10);
            
            // Test health endpoint
            var healthResponse = await client.GetAsync("api/health");
            if (!healthResponse.IsSuccessStatusCode)
            {
                return new ApiConnectionResult
                {
                    Connected = false,
                    Error = $"Health check failed: {healthResponse.StatusCode}"
                };
            }
            
            var healthData = await healthResponse.Content.ReadFromJsonAsync<JsonElement>(_jsonOptions);
            var serverVersion = healthData.TryGetProperty("version", out var v) ? v.GetString() : null;
            
            // Test auth if credentials provided
            bool authenticated = false;
            if (!string.IsNullOrEmpty(username) && !string.IsNullOrEmpty(password))
            {
                var authResponse = await client.PostAsJsonAsync("api/auth/test-connection",
                    new { username, password }, _jsonOptions);
                if (authResponse.IsSuccessStatusCode)
                {
                    var authData = await authResponse.Content.ReadFromJsonAsync<JsonElement>(_jsonOptions);
                    authenticated = authData.TryGetProperty("authenticated", out var authProp) && authProp.GetBoolean();
                }
            }
            
            return new ApiConnectionResult
            {
                Connected = true,
                Authenticated = authenticated,
                ServerVersion = serverVersion
            };
        }
        catch (Exception ex)
        {
            return new ApiConnectionResult
            {
                Connected = false,
                Error = ex.Message
            };
        }
    }
    
    public async Task<ApiResponse<T>> GetAsync<T>(string endpoint)
    {
        return await SendAsync<T>(HttpMethod.Get, endpoint);
    }
    
    public async Task<ApiResponse<T>> PostAsync<T>(string endpoint, object? body = null)
    {
        return await SendAsync<T>(HttpMethod.Post, endpoint, body);
    }
    
    public async Task<ApiResponse<T>> PutAsync<T>(string endpoint, object? body = null)
    {
        return await SendAsync<T>(HttpMethod.Put, endpoint, body);
    }
    
    public async Task<ApiResponse<T>> DeleteAsync<T>(string endpoint)
    {
        return await SendAsync<T>(HttpMethod.Delete, endpoint);
    }
    
    public async Task<ApiResponse<JsonElement>> PostJsonAsync(string endpoint, object? body = null)
    {
        return await SendAsync<JsonElement>(HttpMethod.Post, endpoint, body);
    }
    
    public async Task<ApiResponse<JsonElement>> GetJsonAsync(string endpoint)
    {
        return await SendAsync<JsonElement>(HttpMethod.Get, endpoint);
    }
    
    private async Task<ApiResponse<T>> SendAsync<T>(HttpMethod method, string endpoint, object? body = null)
    {
        try
        {
            await EnsureAuthenticatedAsync();
            
            var request = new HttpRequestMessage(method, endpoint);
            
            if (_apiKeyProvider != null)
            {
                if (_httpClient.BaseAddress?.Scheme != "https") throw new InvalidOperationException("LAN API keys may only be sent over pinned HTTPS.");
                var key = await _apiKeyProvider();
                if (string.IsNullOrEmpty(key)) throw new InvalidOperationException("Peer API key is missing. Pair again in Settings.");
                request.Headers.Add("X-WorkOps-Api-Key", key);
            }
            else if (_accessToken != null)
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _accessToken);
            }
            
            if (body != null)
            {
                var json = JsonSerializer.Serialize(body, _jsonOptions);
                request.Content = new StringContent(json, Encoding.UTF8, "application/json");
            }
            
            var response = await _httpClient.SendAsync(request);
            
            // Handle 401 - try token refresh, then re-login
            if (_apiKeyProvider == null && response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
            {
                if (await RefreshTokenAsync() || (_storedUsername != null && await LoginAsync(_storedUsername!, _storedPassword!)))
                {
                    request = new HttpRequestMessage(method, endpoint);
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _accessToken);
                    if (body != null)
                    {
                        var json = JsonSerializer.Serialize(body, _jsonOptions);
                        request.Content = new StringContent(json, Encoding.UTF8, "application/json");
                    }
                    response = await _httpClient.SendAsync(request);
                }
            }
            
            var statusCode = (int)response.StatusCode;
            
            if (!response.IsSuccessStatusCode)
            {
                var errorBody = await response.Content.ReadAsStringAsync();
                string errorMsg;
                try
                {
                    var errorJson = JsonSerializer.Deserialize<JsonElement>(errorBody);
                    errorMsg = errorJson.TryGetProperty("error", out var e) ? e.GetString() ?? errorBody : errorBody;
                }
                catch
                {
                    errorMsg = errorBody;
                }
                return new ApiResponse<T> { Success = false, Error = errorMsg, StatusCode = statusCode };
            }
            
            var content = await response.Content.ReadAsStringAsync();
            if (string.IsNullOrWhiteSpace(content))
            {
                return new ApiResponse<T> { Success = true, StatusCode = statusCode };
            }
            
            var data = JsonSerializer.Deserialize<T>(content, _jsonOptions);
            return new ApiResponse<T> { Success = true, Data = data, StatusCode = statusCode };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "API request failed: {Method} {Endpoint}", method, endpoint);
            var error = ex.Message;
            for (Exception? cause = ex; cause != null; cause = cause.InnerException)
                if (cause is WinWork.Core.PeerSync.PeerCertificateChangedException) error = cause.Message;
            return new ApiResponse<T> { Success = false, Error = error, StatusCode = 0 };
        }
    }
    
    private async Task EnsureAuthenticatedAsync()
    {
        if (_apiKeyProvider != null) return;
        // If we have a token that's about to expire, try refreshing it first
        if (_accessToken != null && _tokenExpiry <= DateTime.UtcNow.AddMinutes(5))
        {
            if (!await RefreshTokenAsync())
            {
                // Refresh failed — try a fresh login with stored credentials
                await ReLoginAsync();
            }
        }
        // If we have no token at all, attempt login with stored credentials
        else if (_accessToken == null && _storedUsername != null)
        {
            await ReLoginAsync();
        }
    }
    
    private async Task ReLoginAsync()
    {
        if (_storedUsername != null && _storedPassword != null)
        {
            _logger.LogInformation("Attempting automatic re-authentication...");
            await LoginAsync(_storedUsername, _storedPassword);
        }
    }
    
    private async Task<bool> RefreshTokenAsync()
    {
        if (_refreshToken == null) return false;
        
        try
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "api/auth/refresh");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _refreshToken);
            
            var response = await _httpClient.SendAsync(request);
            if (!response.IsSuccessStatusCode) return false;
            
            var result = await response.Content.ReadFromJsonAsync<JsonElement>(_jsonOptions);
            _accessToken = result.GetProperty("access_token").GetString();
            _tokenExpiry = DateTime.UtcNow.AddHours(23);
            
            _logger.LogDebug("JWT token refreshed successfully");
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Token refresh failed");
            return false;
        }
    }
}
