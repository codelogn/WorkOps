using System.Text;
using WinWork.Models;

namespace WinWork.Core.Services;

/// <summary>
/// Sends a Web Service item's HTTP request and records the response on its config. Shared by the
/// Windows link opener and the Mac app so both send the same headers, auth and body.
/// </summary>
public static class WebServiceRunner
{
    /// <summary>Builds the request exactly as the Windows Web Service item always has.</summary>
    public static HttpRequestMessage BuildRequest(WebServiceConfig config)
    {
        if (string.IsNullOrWhiteSpace(config.Url))
            throw new ArgumentException("Enter the web service URL.", nameof(config));
        var request = new HttpRequestMessage(new HttpMethod(config.Method), config.Url);
        foreach (var h in config.Headers)
            request.Headers.TryAddWithoutValidation(h.Key, h.Value);
        switch (config.AuthType)
        {
            case HttpAuthType.Bearer:
                request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {config.AuthValue}");
                break;
            case HttpAuthType.Basic:
                var basicBytes = Encoding.UTF8.GetBytes(config.AuthValue ?? "");
                request.Headers.TryAddWithoutValidation("Authorization", $"Basic {Convert.ToBase64String(basicBytes)}");
                break;
            case HttpAuthType.ApiKey:
                request.Headers.TryAddWithoutValidation(config.ApiKeyHeader ?? "X-API-Key", config.AuthValue ?? "");
                break;
        }
        if (config.BodyType != HttpBodyType.None && config.Method != "GET" && config.Method != "HEAD")
        {
            request.Content = config.BodyType switch
            {
                HttpBodyType.Json => new StringContent(config.Body ?? "", Encoding.UTF8, "application/json"),
                HttpBodyType.Xml => new StringContent(config.Body ?? "", Encoding.UTF8, "application/xml"),
                HttpBodyType.RawText => new StringContent(config.Body ?? "", Encoding.UTF8, "text/plain"),
                HttpBodyType.FormData => new FormUrlEncodedContent(
                    config.FormFields.Select(f => new KeyValuePair<string, string>(f.Key, f.Value))),
                _ => null
            };
        }
        return request;
    }

    /// <summary>Sends the request and stores status, body, headers and time on <paramref name="config"/>.</summary>
    public static async Task ExecuteAsync(WebServiceConfig config, HttpMessageHandler? handler = null,
        CancellationToken cancellationToken = default)
    {
        using var request = BuildRequest(config);
        var ownHandler = handler == null;
        handler ??= new HttpClientHandler { AllowAutoRedirect = config.FollowRedirects };
        using var client = new HttpClient(handler, disposeHandler: ownHandler)
            { Timeout = TimeSpan.FromSeconds(Math.Max(1, config.TimeoutSeconds)) };
        using var response = await client.SendAsync(request, cancellationToken);
        config.LastResponseStatus = $"{(int)response.StatusCode} {response.ReasonPhrase}";
        config.LastResponseBody = await response.Content.ReadAsStringAsync(cancellationToken);
        config.LastResponseHeaders = string.Join("\n", response.Headers.Select(h => $"{h.Key}: {string.Join(", ", h.Value)}"));
        config.LastExecutedAt = DateTime.UtcNow;
    }
}
