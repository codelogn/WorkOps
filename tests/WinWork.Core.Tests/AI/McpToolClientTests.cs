using System.Net;
using System.Text;
using System.Text.Json;
using WinWork.Core.AI;

namespace WinWork.Core.Tests.AI;

public class McpToolClientTests
{
    [Fact]
    public async Task ExecuteAsync_SendsJsonRpcPayload()
    {
        string? capturedBody = null;
        var handler = new StubHandler(req =>
        {
            capturedBody = req.Content!.ReadAsStringAsync().Result;
            var response = """{"jsonrpc":"2.0","result":{"success":true},"id":"1"}""";
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(response, Encoding.UTF8, "application/json")
            };
        });

        var client = new McpToolClient(new HttpClient(handler));
        using var args = JsonDocument.Parse("""{"id":1}""");
        var result = await client.ExecuteAsync("http://127.0.0.1:5837", "secret", "delete_link", args.RootElement);

        Assert.True(result.Success);
        Assert.NotNull(capturedBody);
        using var doc = JsonDocument.Parse(capturedBody!);
        Assert.Equal("delete_link", doc.RootElement.GetProperty("method").GetString());
        Assert.Equal("secret", reqAuth(handler.LastRequest));
    }

    private static string? reqAuth(HttpRequestMessage? req)
        => req?.Headers.Authorization?.Parameter;

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _handler;
        public HttpRequestMessage? LastRequest { get; private set; }

        public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> handler) => _handler = handler;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequest = request;
            return Task.FromResult(_handler(request));
        }
    }
}
