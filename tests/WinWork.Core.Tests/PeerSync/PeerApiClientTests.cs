using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using WinWork.Core.Remote;

namespace WinWork.Core.Tests.PeerSync;

public sealed class PeerApiClientTests
{
    [Fact]
    public async Task ApiKeyMode_UsesHeaderAndNeverCallsJwtLoginOrRefreshOn401()
    {
        var requests = new List<string>();
        using var http = new HttpClient(new Handler(request =>
        {
            requests.Add(request.RequestUri!.AbsolutePath);
            Assert.Null(request.Headers.Authorization);
            Assert.Equal("test-key", request.Headers.GetValues("X-WorkOps-Api-Key").Single());
            return Json(HttpStatusCode.Unauthorized, "{\"error\":\"Bad key\"}");
        }));
        var client = new WinWorkApiClient(http, NullLogger<WinWorkApiClient>.Instance); client.SetBaseUrl("https://127.0.0.1:47820"); client.SetApiKey("test-key");
        var result = await client.GetJsonAsync("api/sync/status");
        Assert.False(result.Success); Assert.Equal(401, result.StatusCode); Assert.Equal(new[] { "/api/sync/status" }, requests);
    }
    [Fact]
    public async Task ApiKeyMode_RefusesToSendKeyOverHttp()
    {
        bool sent = false;
        using var http = new HttpClient(new Handler(_ => { sent = true; return Json(HttpStatusCode.OK, "{}"); }));
        var client = new WinWorkApiClient(http, NullLogger<WinWorkApiClient>.Instance); client.SetBaseUrl("http://127.0.0.1:47820"); client.SetApiKey("test-key");
        var result = await client.GetJsonAsync("api/sync/status");
        Assert.False(result.Success); Assert.Contains("HTTPS", result.Error); Assert.False(sent);
    }
    [Fact]
    public async Task JwtMode_LoginAndBearerAuthenticationRemainAvailable()
    {
        int count = 0;
        using var http = new HttpClient(new Handler(request =>
        {
            count++;
            Assert.False(request.Headers.Contains("X-WorkOps-Api-Key"));
            if (request.RequestUri!.AbsolutePath == "/api/auth/login") return Json(HttpStatusCode.OK, "{\"access_token\":\"access\",\"refresh_token\":\"refresh\"}");
            Assert.Equal("Bearer", request.Headers.Authorization!.Scheme); Assert.Equal("access", request.Headers.Authorization.Parameter);
            return Json(HttpStatusCode.OK, "{\"sync_status\":{}}");
        }));
        var client = new WinWorkApiClient(http, NullLogger<WinWorkApiClient>.Instance); client.SetBaseUrl("http://flask.example");
        Assert.True(await client.LoginAsync("user", "password")); Assert.True((await client.GetJsonAsync("api/sync/status")).Success); Assert.Equal(2, count);
    }
    private static HttpResponseMessage Json(HttpStatusCode code, string json) => new(code) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromResult(send(request));
    }
}
