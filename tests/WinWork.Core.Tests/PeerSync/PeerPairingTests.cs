using System.Net;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WinWork.Core.PeerSync;

namespace WinWork.Core.Tests.PeerSync;

public sealed class PeerPairingTests
{
    [Fact]
    public async Task Pair_FirstUse_ValidatesAuthenticatedStatusWithoutSendingKeyToHello()
    {
        await using var host = await Host.StartAsync();
        var result = await new PeerPairingClient().PairAsync(host.Url, host.Key);
        Assert.Equal(host.Hello, result);
        Assert.Equal(1, host.PublicRequests);
        Assert.Equal(1, host.AuthenticatedRequests);
        Assert.False(host.HelloHadKey);
        Assert.Single(Directory.GetFiles(host.Directory));
    }

    [Fact]
    public async Task Pair_WrongKey_FailsWithoutProducingTrustedIdentity()
    {
        await using var host = await Host.StartAsync();
        var error = await Assert.ThrowsAsync<HttpRequestException>(() =>
            new PeerPairingClient().PairAsync(host.Url, "wrong"));
        Assert.Equal(HttpStatusCode.Unauthorized, error.StatusCode);
        Assert.False(host.HelloHadKey);
    }

    [Fact]
    public async Task Pair_ChangedSavedCertificate_ExplicitRefusalBeforeKeyIsSent()
    {
        await using var host = await Host.StartAsync();
        var error = await Assert.ThrowsAsync<PeerCertificateChangedException>(() =>
            new PeerPairingClient().PairAsync(host.Url, host.Key, new string('0', 64)));
        Assert.Contains("changed", error.Message);
        Assert.Equal(0, host.PublicRequests);
        Assert.Equal(0, host.AuthenticatedRequests);
    }

    [Fact]
    public async Task Pair_ValidSavedPin_UsesAuthenticatedStatus()
    {
        await using var host = await Host.StartAsync();
        Assert.Equal(host.Hello, await new PeerPairingClient().PairAsync(host.Url, host.Key, host.Hello.CertFingerprint));
    }

    [Fact]
    public async Task Pair_CertificateChangedBetweenHelloAndStatus_RejectsBeforeKey()
    {
        await using var host = await Host.StartAsync();
        using var replacement = new PeerCertificateStore(Path.Combine(host.Directory, "replacement")).LoadOrCreate();
        host.AfterHello = () => host.ActiveCertificate = replacement;
        await Assert.ThrowsAsync<PeerCertificateChangedException>(() => new PeerPairingClient().PairAsync(host.Url, host.Key));
        Assert.Equal(0, host.AuthenticatedRequests);
    }

    [Theory]
    [InlineData("fingerprint")]
    [InlineData("identity")]
    [InlineData("oversize")]
    [InlineData("invalid")]
    public async Task Pair_InvalidAuthenticatedStatus_DoesNotReturnPin(string mode)
    {
        await using var host = await Host.StartAsync();
        host.Mode = mode;
        await Assert.ThrowsAsync<InvalidDataException>(() => new PeerPairingClient().PairAsync(host.Url, host.Key));
    }

    [Fact]
    public async Task Pair_Redirect_DoesNotFollowOrLeakKey()
    {
        await using var host = await Host.StartAsync();
        host.Mode = "redirect";
        var error = await Assert.ThrowsAsync<HttpRequestException>(() => new PeerPairingClient().PairAsync(host.Url, host.Key));
        Assert.Equal(HttpStatusCode.Redirect, error.StatusCode);
        Assert.Equal(0, host.AuthenticatedRequests);
    }

    [Fact]
    public async Task Pair_PreCanceled_PropagatesCancellation()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new PeerPairingClient().PairAsync("https://127.0.0.1:1", "key", cancellationToken: cancellation.Token));
    }

    [Theory]
    [InlineData("http://127.0.0.1:47820")]
    [InlineData("https://key@host:47820")]
    [InlineData("https://host:47820/other")]
    [InlineData("https://host:47820/?x=1")]
    [InlineData("https://host:47820/#fragment")]
    public async Task Pair_InvalidOrigin_Throws(string url) =>
        await Assert.ThrowsAsync<ArgumentException>(() => new PeerPairingClient().PairAsync(url, "key"));

    private sealed class Host : IAsyncDisposable
    {
        private readonly WebApplication _app;
        private readonly X509Certificate2 _certificate;
        internal string Directory { get; } = Path.Combine(Path.GetTempPath(), "workops-pairing", Guid.NewGuid().ToString("N"));
        internal string Key { get; } = PeerApiKey.Generate();
        internal PeerHello Hello { get; }
        internal string Url { get; private set; } = "";
        internal string Mode { get; set; } = "";
        internal int PublicRequests;
        internal int AuthenticatedRequests;
        internal bool HelloHadKey;
        internal Action? AfterHello;
        internal X509Certificate2 ActiveCertificate;

        private Host()
        {
            _certificate = new PeerCertificateStore(Directory).LoadOrCreate();
            ActiveCertificate = _certificate;
            Hello = new("Test Host", "test-instance", "1.0.0", "test", PeerCertificatePin.GetFingerprint(_certificate));
            var builder = WebApplication.CreateBuilder();
            builder.Logging.ClearProviders();
            builder.WebHost.ConfigureKestrel(options =>
                options.Listen(IPAddress.Loopback, 0, listen =>
                    listen.UseHttps(https => https.ServerCertificateSelector = (_, _) => ActiveCertificate)));
            _app = builder.Build();
            _app.MapGet("/api/peer/hello", async context =>
            {
                Interlocked.Increment(ref PublicRequests);
                HelloHadKey |= context.Request.Headers.ContainsKey("X-WorkOps-Api-Key");
                if (Mode == "redirect") { context.Response.Redirect("https://127.0.0.1:1/api/peer/status"); return; }
                await context.Response.WriteAsJsonAsync(Hello);
                AfterHello?.Invoke();
            });
            _app.MapGet("/api/peer/status", async context =>
            {
                Interlocked.Increment(ref AuthenticatedRequests);
                if (context.Request.Headers["X-WorkOps-Api-Key"] != Key)
                {
                    context.Response.StatusCode = 401;
                    return;
                }
                if (Mode == "oversize") { await context.Response.WriteAsync(new string(' ', 8193)); return; }
                if (Mode == "invalid") { await context.Response.WriteAsync("{}"); return; }
                var hello = Mode switch
                {
                    "fingerprint" => Hello with { CertFingerprint = new string('0', 64) },
                    "identity" => Hello with { InstanceId = "different-instance" },
                    _ => Hello
                };
                await context.Response.WriteAsJsonAsync(hello);
            });
        }

        internal static async Task<Host> StartAsync()
        {
            var host = new Host();
            await host._app.StartAsync();
            host.Url = host._app.Services.GetRequiredService<IServer>().Features
                .Get<IServerAddressesFeature>()!.Addresses.Single();
            return host;
        }

        public async ValueTask DisposeAsync()
        {
            await _app.StopAsync();
            await _app.DisposeAsync();
            _certificate.Dispose();
            System.IO.Directory.Delete(Directory, true);
        }
    }
}
