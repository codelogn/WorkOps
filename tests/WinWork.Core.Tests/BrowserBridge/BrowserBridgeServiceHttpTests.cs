using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using WinWork.Core.BrowserBridge;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;
using WinWork.Core.Tests.Helpers;
using WinWork.Models;
using Xunit;

namespace WinWork.Core.Tests.BrowserBridge;

/// <summary>
/// Exercises the real Kestrel pipeline on a free loopback port: request guards, CORS
/// preflight, routing and error mapping. Link storage is mocked.
/// </summary>
public sealed class BrowserBridgeServiceHttpTests : IAsyncLifetime
{
    private const string Key = "test-pairing-key";
    private readonly List<Link> _store = new()
    {
        new LinkBuilder().WithId(1).WithName("Work").WithType(LinkType.Folder).WithUrl(null).Build(),
        new LinkBuilder().WithId(2).WithName("GitHub").WithUrl("https://github.com").WithParentId(1).Build(),
    };
    private readonly Mock<ILinkService> _links = new();
    private readonly Mock<ISettingsService> _settings = new();
    private BrowserBridgeService _sut = null!;
    private HttpClient _http = null!;
    private int _port;

    public async Task InitializeAsync()
    {
        _links.Setup(l => l.GetAllLinksFlatAsync()).ReturnsAsync(() => _store.ToList());
        _links.Setup(l => l.GetLinkAsync(It.IsAny<int>())).ReturnsAsync((int id) => _store.FirstOrDefault(l => l.Id == id));
        _links.Setup(l => l.GetMaxSortOrderAsync(It.IsAny<int?>())).ReturnsAsync(0);
        _links.Setup(l => l.CreateLinkAsync(It.IsAny<Link>())).ReturnsAsync((Link l) => { l.Id = 50 + _store.Count; _store.Add(l); return l; });
        _links.Setup(l => l.UpdateAccessInfoAsync(It.IsAny<int>())).Returns(Task.CompletedTask);

        _settings.Setup(st => st.GetBackgroundOpacityAsync()).ReturnsAsync(63);
        _settings.Setup(st => st.GetThemeAsync()).ReturnsAsync("Dark");
        _settings.Setup(st => st.GetBackgroundColorAsync()).ReturnsAsync("#FF2B2D30");

        var services = new ServiceCollection();
        services.AddScoped(_ => _links.Object);
        services.AddSingleton(_settings.Object);
        _sut = new BrowserBridgeService(services.BuildServiceProvider());

        _port = FreePort();
        await _sut.StartAsync(_port, Key);
        _http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{_port}") };
    }

    public async Task DisposeAsync()
    {
        _http.Dispose();
        await _sut.StopAsync();
    }

    [Fact]
    public void StartAsync_ReportsRunningOnPort()
    {
        Assert.True(_sut.IsRunning);
        Assert.Equal(_port, _sut.Port);
        Assert.Null(_sut.LastError);
    }

    [Fact]
    public async Task Health_NeedsNoKey()
    {
        var res = await _http.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
    }

    [Fact]
    public async Task Api_WithoutKey_Is401()
    {
        var res = await _http.GetAsync("/api/v1/ping");
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }

    [Fact]
    public async Task Api_WithWrongKey_Is401()
    {
        var res = await _http.SendAsync(Request(HttpMethod.Get, "/api/v1/ping", key: "nope"));
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }

    [Fact]
    public async Task Api_FromWebPageOrigin_Is403EvenWithKey()
    {
        var req = Request(HttpMethod.Get, "/api/v1/ping");
        req.Headers.Add("Origin", "https://evil.example.com");
        var res = await _http.SendAsync(req);
        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
    }

    [Fact]
    public async Task Api_WithRebindingHostHeader_Is403()
    {
        var req = Request(HttpMethod.Get, "/api/v1/ping");
        req.Headers.Host = $"attacker.example.com:{_port}";
        var res = await _http.SendAsync(req);
        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
    }

    [Fact]
    public async Task Preflight_FromExtension_AllowsAuthorizationHeader()
    {
        var req = new HttpRequestMessage(HttpMethod.Options, "/api/v1/links");
        req.Headers.Add("Origin", "chrome-extension://abc");
        req.Headers.Add("Access-Control-Request-Method", "POST");
        var res = await _http.SendAsync(req);

        Assert.Equal(HttpStatusCode.NoContent, res.StatusCode);
        Assert.Equal("chrome-extension://abc", res.Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.Contains("Authorization", res.Headers.GetValues("Access-Control-Allow-Headers").Single());
    }

    [Fact]
    public async Task Search_FromExtension_ReturnsResultsWithCorsHeader()
    {
        var req = Request(HttpMethod.Get, "/api/v1/links/search?q=git");
        req.Headers.Add("Origin", "chrome-extension://abc");
        var res = await _http.SendAsync(req);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("chrome-extension://abc", res.Headers.GetValues("Access-Control-Allow-Origin").Single());
        var json = JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement;
        var first = json.GetProperty("results")[0];
        Assert.Equal("GitHub", first.GetProperty("name").GetString());
        Assert.Equal("Work", first.GetProperty("folderPath").GetString());
    }

    [Fact]
    public async Task Recent_FromExtension_ReturnsResultsWithCorsHeader()
    {
        var req = Request(HttpMethod.Get, "/api/v1/links/recent?limit=1");
        req.Headers.Add("Origin", "chrome-extension://abc");
        var res = await _http.SendAsync(req);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("chrome-extension://abc", res.Headers.GetValues("Access-Control-Allow-Origin").Single());
        var json = JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(2, Assert.Single(json.GetProperty("results").EnumerateArray()).GetProperty("id").GetInt32());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("wrong-key")]
    public async Task Recent_MissingOrWrongKey_Is401(string? key)
    {
        var res = key == null
            ? await _http.GetAsync("/api/v1/links/recent")
            : await _http.SendAsync(Request(HttpMethod.Get, "/api/v1/links/recent", key: key));
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }

    [Fact]
    public async Task Recent_WebOriginEvenWithKey_Is403()
    {
        var req = Request(HttpMethod.Get, "/api/v1/links/recent");
        req.Headers.Add("Origin", "https://evil.example.com");
        Assert.Equal(HttpStatusCode.Forbidden, (await _http.SendAsync(req)).StatusCode);
    }

    [Fact]
    public async Task Folders_ReturnsPathsAndDefaultFolderName()
    {
        var json = await GetJson("/api/v1/folders");
        Assert.Equal("Work", json.GetProperty("folders")[0].GetProperty("path").GetString());
        Assert.Equal("Browser", json.GetProperty("defaultFolder").GetString());
    }

    [Fact]
    public async Task Lookup_UnknownUrl_ReturnsNullLink()
    {
        var json = await GetJson("/api/v1/links/lookup?url=https%3A%2F%2Fnope.com");
        Assert.Equal(JsonValueKind.Null, json.GetProperty("link").ValueKind);
    }

    [Fact]
    public async Task CreateLink_PersistsAndReturnsDto()
    {
        var req = Request(HttpMethod.Post, "/api/v1/links");
        req.Content = JsonContent.Create(new { name = "Docs", url = "https://docs.example.com", folderId = 1 });
        var res = await _http.SendAsync(req);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Contains(_store, l => l.Name == "Docs" && l.ParentId == 1 && l.Type == LinkType.WebUrl);
    }

    [Fact]
    public async Task CreateLink_InvalidUrl_Is400WithMessage()
    {
        var req = Request(HttpMethod.Post, "/api/v1/links");
        req.Content = JsonContent.Create(new { name = "x", url = "javascript:alert(1)" });
        var res = await _http.SendAsync(req);

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Contains("http", await res.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task CreateLink_MalformedJson_Is400()
    {
        var req = Request(HttpMethod.Post, "/api/v1/links");
        req.Content = new StringContent("{not json", System.Text.Encoding.UTF8, "application/json");
        var res = await _http.SendAsync(req);
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task Opened_UnknownLink_Is404()
    {
        var res = await _http.SendAsync(Request(HttpMethod.Post, "/api/v1/links/999/opened"));
        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
    }

    [Fact]
    public async Task Opened_KnownLink_UpdatesAccessInfo()
    {
        var res = await _http.SendAsync(Request(HttpMethod.Post, "/api/v1/links/2/opened"));
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        _links.Verify(l => l.UpdateAccessInfoAsync(2), Times.Once);
    }

    [Fact]
    public async Task Export_ReturnsCsvOfWebLinks()
    {
        var json = await GetJson("/api/v1/links/export");

        Assert.Equal(1, json.GetProperty("count").GetInt32());
        Assert.Matches(@"^workops-bookmarks-\d{4}-\d{2}-\d{2}\.csv$", json.GetProperty("fileName").GetString());
        Assert.Contains("GitHub,https://github.com,,Work,", json.GetProperty("csv").GetString());
    }

    [Fact]
    public async Task Export_WithoutKey_Is401()
    {
        var res = await _http.GetAsync("/api/v1/links/export");
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }

    [Fact]
    public async Task Appearance_ReturnsWorkOpsColours()
    {
        var json = await GetJson("/api/v1/appearance");

        Assert.Equal("dark", json.GetProperty("theme").GetString());
        Assert.Equal("#2B2D30", json.GetProperty("background").GetString());
        Assert.Equal("dark", json.GetProperty("palette").GetString());
        Assert.Equal(63, json.GetProperty("opacity").GetInt32());
    }

    [Fact]
    public async Task UnexpectedError_Is500WithoutLeakingDetails()
    {
        _links.Setup(l => l.GetAllLinksFlatAsync()).ThrowsAsync(new InvalidOperationException("db path C:\\secret"));
        var res = await _http.SendAsync(Request(HttpMethod.Get, "/api/v1/folders"));

        Assert.Equal(HttpStatusCode.InternalServerError, res.StatusCode);
        Assert.DoesNotContain("secret", await res.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task StartAsync_PortInUse_SetsLastErrorAndThrows()
    {
        var other = new BrowserBridgeService(new ServiceCollection().BuildServiceProvider());
        await Assert.ThrowsAnyAsync<Exception>(() => other.StartAsync(_port, Key));
        Assert.False(other.IsRunning);
        Assert.Contains(_port.ToString(), other.LastError);
    }

    [Fact]
    public async Task StartAsync_BlankKey_Throws()
    {
        var other = new BrowserBridgeService(new ServiceCollection().BuildServiceProvider());
        await Assert.ThrowsAsync<ArgumentException>(() => other.StartAsync(FreePort(), " "));
    }

    [Fact]
    public async Task StopAsync_ReleasesPort()
    {
        await _sut.StopAsync();
        Assert.False(_sut.IsRunning);
        Assert.Equal(0, _sut.Port);

        using var listener = new TcpListener(IPAddress.Loopback, _port);
        listener.Start(); // would throw if the port were still bound
    }

    // ---------------------------------------------------------------- helpers

    private static HttpRequestMessage Request(HttpMethod method, string path, string key = Key)
    {
        var req = new HttpRequestMessage(method, path);
        req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", key);
        return req;
    }

    private async Task<JsonElement> GetJson(string path)
    {
        var res = await _http.SendAsync(Request(HttpMethod.Get, path));
        res.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement;
    }

    private static int FreePort()
    {
        using var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        return ((IPEndPoint)l.LocalEndpoint).Port;
    }
}
