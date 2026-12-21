using System.Net;
using WinWork.Core.Services;
using WinWork.Models;

namespace WinWork.Core.Tests.Services;

public class WebServiceRunnerTests
{
    private sealed class Capture(HttpStatusCode code, string body) : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }
        public string? Body { get; private set; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Request = request;
            Body = request.Content == null ? null : await request.Content.ReadAsStringAsync(ct);
            var response = new HttpResponseMessage(code) { Content = new StringContent(body) };
            response.Headers.Add("X-Served-By", "test");
            return response;
        }
    }

    [Fact]
    public void BuildRequest_EmptyUrl_Throws() =>
        Assert.Throws<ArgumentException>(() => WebServiceRunner.BuildRequest(new WebServiceConfig()));

    [Theory]
    [InlineData(HttpAuthType.Bearer, "tok", null, "Authorization", "Bearer tok")]
    [InlineData(HttpAuthType.Basic, "u:p", null, "Authorization", "Basic dTpw")]
    [InlineData(HttpAuthType.ApiKey, "k", null, "X-API-Key", "k")]
    [InlineData(HttpAuthType.ApiKey, "k", "X-Custom", "X-Custom", "k")]
    public void BuildRequest_AddsAuthHeader(HttpAuthType auth, string value, string? header, string expectedName, string expectedValue)
    {
        using var request = WebServiceRunner.BuildRequest(new WebServiceConfig
            { Url = "https://api.example", AuthType = auth, AuthValue = value, ApiKeyHeader = header });
        Assert.Equal(expectedValue, Assert.Single(request.Headers.GetValues(expectedName)));
    }

    [Fact]
    public void BuildRequest_GetNeverSendsBody_FormDataIsUrlEncoded()
    {
        using var get = WebServiceRunner.BuildRequest(new WebServiceConfig { Url = "https://a.example", BodyType = HttpBodyType.Json, Body = "{}" });
        Assert.Null(get.Content);
        using var form = WebServiceRunner.BuildRequest(new WebServiceConfig
        {
            Method = "POST", Url = "https://a.example", BodyType = HttpBodyType.FormData,
            FormFields = [new() { Key = "a", Value = "1 2" }]
        });
        Assert.Equal("application/x-www-form-urlencoded", form.Content!.Headers.ContentType!.MediaType);
    }

    [Fact]
    public async Task ExecuteAsync_StoresStatusBodyHeadersAndTime()
    {
        var config = new WebServiceConfig
        {
            Method = "PUT", Url = "https://a.example/x", BodyType = HttpBodyType.Xml, Body = "<a/>",
            Headers = [new() { Key = "X-Trace", Value = "7" }]
        };
        var handler = new Capture(HttpStatusCode.Accepted, "done");
        await WebServiceRunner.ExecuteAsync(config, handler);
        Assert.Equal("202 Accepted", config.LastResponseStatus);
        Assert.Equal("done", config.LastResponseBody);
        Assert.Contains("X-Served-By: test", config.LastResponseHeaders);
        Assert.NotNull(config.LastExecutedAt);
        Assert.Equal("<a/>", handler.Body);
        Assert.Equal("7", Assert.Single(handler.Request!.Headers.GetValues("X-Trace")));
    }
}
