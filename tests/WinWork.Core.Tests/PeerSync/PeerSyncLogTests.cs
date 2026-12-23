using System.Net;
using System.Net.Sockets;
using WinWork.Core.PeerSync;

namespace WinWork.Core.Tests.PeerSync;

[CollectionDefinition("PeerSyncLog", DisableParallelization = true)]
public sealed class PeerSyncLogCollection;

/// <summary>The log is process-wide, so these tests run on their own and switch it off afterwards.</summary>
[Collection("PeerSyncLog")]
public sealed class PeerSyncLogTests : IDisposable
{
    public PeerSyncLogTests() { PeerSyncLog.Configure(false); PeerSyncLog.Clear(); }
    public void Dispose() { PeerSyncLog.Configure(false); PeerSyncLog.Clear(); }

    private static PeerHello Hello() => new("Office PC", "id", "1.0.0", "win-x64", new string('A', 64));

    [Fact]
    public void Write_WhenOff_KeepsNothing()
    {
        PeerSyncLog.Write("find", "hidden");
        Assert.Empty(PeerSyncLog.Lines());
        Assert.StartsWith("The LAN sync log is empty", PeerSyncLog.Text());
    }

    [Fact]
    public void Write_WhenOn_KeepsFormattedLines()
    {
        PeerSyncLog.Configure(true);
        PeerSyncLog.Write("find", "Search started.");
        Assert.Contains(PeerSyncLog.Lines(), l => l.EndsWith("[find] Search started.", StringComparison.Ordinal));
        Assert.Contains(PeerSyncLog.Lines(), l => l.Contains("[log] Troubleshooting mode on.", StringComparison.Ordinal));
        Assert.Contains("[find] Search started.", PeerSyncLog.Text());
    }

    [Fact]
    public void Format_PutsTimeAreaAndOneLineMessage()
    {
        var at = new DateTimeOffset(2026, 12, 23, 9, 5, 7, 42, TimeSpan.FromHours(-6));
        Assert.Equal("2026-12-23 09:05:07.042 -06:00 [pair] step one step two", PeerSyncLog.Format(at, "pair", "step one\r\nstep two"));
    }

    [Fact]
    public void Format_CutsLongMessages()
    {
        var line = PeerSyncLog.Format(DateTimeOffset.UnixEpoch, "x", new string('a', 700));
        Assert.EndsWith(new string('a', 600) + "…", line);
    }

    [Fact]
    public void Format_NullMessage_IsEmpty() =>
        Assert.EndsWith("[x] ", PeerSyncLog.Format(DateTimeOffset.UnixEpoch, "x", null!));

    [Theory]
    [InlineData("X-WorkOps-Api-Key: abc123secret", "X-WorkOps-Api-Key: [redacted]")]
    [InlineData("apiKey=abc123secret&x=1", "apiKey=[redacted]&x=1")]
    [InlineData("api_key = abc123", "api_key = [redacted]")]
    [InlineData("{\"password\":\"hunter2\"}", "{\"password\":\"[redacted]\"}")]
    [InlineData("Authorization: Bearer eyJabc", "Authorization: [redacted]")]
    [InlineData("token=t0k3n; next", "token=[redacted]; next")]
    [InlineData("pairing with https://192.168.1.20:47820 fingerprint AB:CD", "pairing with https://192.168.1.20:47820 fingerprint AB:CD")]
    public void Redact_HidesCredentialValues(string input, string expected) => Assert.Equal(expected, PeerSyncLog.Redact(input));

    [Fact]
    public void AddSecret_IsReplacedEverywhere()
    {
        PeerSyncLog.Configure(true);
        PeerSyncLog.AddSecret("Sup3rS3cretKeyValue");
        PeerSyncLog.Write("pair", "the server said Sup3rS3cretKeyValue was wrong");
        Assert.DoesNotContain("Sup3rS3cretKeyValue", PeerSyncLog.Text());
        Assert.Contains("the server said [redacted] was wrong", PeerSyncLog.Text());
    }

    [Fact]
    public void AddSecret_IgnoresShortOrEmptyValues()
    {
        PeerSyncLog.Configure(true);
        PeerSyncLog.AddSecret(""); PeerSyncLog.AddSecret(null); PeerSyncLog.AddSecret("abc");
        PeerSyncLog.Write("x", "abc stays");
        Assert.Contains("abc stays", PeerSyncLog.Text());
    }

    [Fact]
    public void Write_KeepsAtMostMaxLines()
    {
        PeerSyncLog.Configure(true);
        for (var i = 0; i < PeerSyncLog.MaxLines + 50; i++) PeerSyncLog.Write("x", "line " + i);
        var lines = PeerSyncLog.Lines();
        Assert.Equal(PeerSyncLog.MaxLines, lines.Count);
        Assert.EndsWith("line " + (PeerSyncLog.MaxLines + 49), lines[^1]);
    }

    [Fact]
    public void Write_AppendsToFile_AndClearDeletesIt()
    {
        var dir = Path.Combine(Path.GetTempPath(), "workops-log-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(dir, "lan-sync.log");
        try
        {
            PeerSyncLog.Configure(true, path);
            PeerSyncLog.Write("host", "Sharing stopped.");
            Assert.Equal(path, PeerSyncLog.FilePath);
            Assert.Contains("[host] Sharing stopped.", File.ReadAllText(path));
            PeerSyncLog.Clear();
            Assert.False(File.Exists(path));
            Assert.Empty(PeerSyncLog.Lines());
        }
        finally { PeerSyncLog.Configure(false); if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    [Fact]
    public void Write_RotatesAFullFile()
    {
        var dir = Path.Combine(Path.GetTempPath(), "workops-log-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(dir, "lan-sync.log");
        try
        {
            Directory.CreateDirectory(dir);
            File.WriteAllText(path, new string('x', (int)PeerSyncLog.MaxFileBytes + 10));
            PeerSyncLog.Configure(true, path);
            Assert.True(File.Exists(path + ".old"));
            Assert.True(new FileInfo(path).Length < 1000);
        }
        finally { PeerSyncLog.Configure(false); if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    [Fact]
    public void Write_ListenerErrors_DoNotEscape()
    {
        PeerSyncLog.Configure(true);
        void Throw(string _) => throw new InvalidOperationException("listener");
        PeerSyncLog.Written += Throw;
        try { PeerSyncLog.Write("x", "still kept"); }
        finally { PeerSyncLog.Written -= Throw; }
        Assert.Contains("still kept", PeerSyncLog.Text());
    }

    [Fact]
    public void DefaultFilePath_IsTheLanSyncLog() => Assert.EndsWith("lan-sync.log", PeerSyncLog.DefaultFilePath());

    [Fact]
    public void Describe_ListsTheExceptionChainWithCodes()
    {
        var ex = new HttpRequestException("send failed", new IOException("io", new SocketException((int)SocketError.TimedOut)));
        var text = PeerSyncLog.Describe(ex);
        Assert.StartsWith("HttpRequestException: send failed <- IOException: io <- SocketException(TimedOut,", text);
    }

    [Fact]
    public void Describe_IncludesHttpStatus() =>
        Assert.Contains("HTTP 401 Unauthorized", PeerSyncLog.Describe(new HttpRequestException("no", null, HttpStatusCode.Unauthorized)));

    [Fact]
    public void Error_WritesWhatFailedAndWhy()
    {
        PeerSyncLog.Configure(true);
        PeerSyncLog.Error("check", "192.168.1.20 port 47820", new SocketException((int)SocketError.ConnectionRefused));
        Assert.Contains("[check] 192.168.1.20 port 47820 failed: SocketException(ConnectionRefused", PeerSyncLog.Text());
    }

    [Theory]
    [InlineData(SocketError.TimedOut, "no answer")]
    [InlineData(SocketError.ConnectionRefused, "refused")]
    [InlineData(SocketError.HostUnreachable, "unreachable")]
    [InlineData(SocketError.NetworkUnreachable, "unreachable")]
    [InlineData(SocketError.AccessDenied, "blocked by this device")]
    [InlineData(SocketError.ConnectionReset, "connection error")]
    public void Outcome_NamesSocketErrors(SocketError error, string expected) =>
        Assert.Equal(expected, PeerDiscoveryService.Outcome(new HttpRequestException("x", new SocketException((int)error))));

    [Fact]
    public void Outcome_NamesOtherFailures()
    {
        Assert.Equal("stopped", PeerDiscoveryService.Outcome(new OperationCanceledException()));
        Assert.Equal("TLS failed", PeerDiscoveryService.Outcome(new HttpRequestException("x", new System.Security.Authentication.AuthenticationException())));
        Assert.Equal("HTTP error", PeerDiscoveryService.Outcome(new HttpRequestException("x", null, HttpStatusCode.NotFound)));
        Assert.Equal("not WorkOps", PeerDiscoveryService.Outcome(new InvalidDataException()));
        Assert.Equal("not WorkOps", PeerDiscoveryService.Outcome(new System.Text.Json.JsonException()));
        Assert.Equal("connection error", PeerDiscoveryService.Outcome(new IOException()));
    }

    [Fact]
    public async Task Find_LogsEachStepAndATally()
    {
        PeerSyncLog.Configure(true);
        var peer = new Uri("https://192.168.1.20:47820/");
        var service = new PeerDiscoveryService(
            _ => Task.FromResult<IReadOnlyList<Uri>>([peer]),
            _ => [new Uri("https://192.168.1.21:47820/"), new Uri("https://192.168.1.22:47820/"), new Uri("https://192.168.1.23:47820/")],
            (uri, _) => uri.Host switch
            {
                "192.168.1.20" => Task.FromResult<DiscoveredPeer?>(new(uri.GetLeftPart(UriPartial.Authority), Hello())),
                "192.168.1.21" => throw new HttpRequestException("x", new SocketException((int)SocketError.TimedOut)),
                "192.168.1.22" => throw new HttpRequestException("x", new System.Security.Authentication.AuthenticationException("bad tls")),
                _ => Task.FromResult<DiscoveredPeer?>(null)
            });
        var found = await service.FindAsync(47820);
        Assert.Single(found);
        var log = PeerSyncLog.Text();
        Assert.Contains("Search started on port 47820", log);
        Assert.Contains("mDNS: devices announced at 192.168.1.20:47820.", log);
        Assert.Contains("Scanning 3 addresses in 192.168.1.x on port 47820.", log);
        Assert.Contains("mdns 192.168.1.20:47820: found Office PC (win-x64 1.0.0).", log);
        Assert.Contains("scan 192.168.1.22:47820: TLS failed.", log);
        Assert.Contains("scan 192.168.1.23:47820: answered, but its certificate and hello don't match.", log);
        Assert.DoesNotContain("192.168.1.21:47820: no answer", log); // empty addresses only count in the tally
        Assert.Contains("1 device(s). Probe results: TLS failed 1, found 1, no answer 1, not WorkOps 1.", log);
    }

    [Fact]
    public async Task Find_LogsAFailedMdnsSocket()
    {
        PeerSyncLog.Configure(true);
        var service = new PeerDiscoveryService(_ => throw new SocketException((int)SocketError.AddressAlreadyInUse), _ => [],
            (_, _) => Task.FromResult<DiscoveredPeer?>(null));
        Assert.Empty(await service.FindAsync(47820));
        Assert.Contains("mDNS search (UDP 5353) failed: SocketException(AddressAlreadyInUse", PeerSyncLog.Text());
    }

    [Fact]
    public async Task CheckAddress_LogsTheFailure()
    {
        PeerSyncLog.Configure(true);
        var service = new PeerDiscoveryService(_ => Task.FromResult<IReadOnlyList<Uri>>([]), _ => [],
            (_, _) => throw new HttpRequestException("x", new SocketException((int)SocketError.ConnectionRefused)));
        await service.CheckAddressAsync("192.168.1.20");
        var log = PeerSyncLog.Text();
        Assert.Contains("[check] Checking 192.168.1.20 port 47820…", log);
        Assert.Contains("[check] 192.168.1.20 port 47820 failed: HttpRequestException: x <- SocketException(ConnectionRefused", log);
    }

    [Fact]
    public async Task CheckAddress_LogsTheFoundDevice()
    {
        PeerSyncLog.Configure(true);
        var service = new PeerDiscoveryService(_ => Task.FromResult<IReadOnlyList<Uri>>([]), _ => [],
            (uri, _) => Task.FromResult<DiscoveredPeer?>(new(uri.GetLeftPart(UriPartial.Authority), Hello())));
        await service.CheckAddressAsync("192.168.1.20");
        Assert.Contains("192.168.1.20 port 47820: found Office PC (win-x64 1.0.0), fingerprint " + new string('A', 64), PeerSyncLog.Text());
    }

    [Fact]
    public void DescribeAddresses_NeverThrows() => Assert.False(string.IsNullOrWhiteSpace(PeerDiscoveryService.DescribeAddresses()));
}

public sealed class PeerPairingExplainTests
{
    private const string Where = "192.168.1.20:47820";

    [Fact]
    public void WrongKey_SaysToCopyTheKeyAgain() =>
        Assert.StartsWith("The other device didn't accept this API key",
            PeerPairingClient.Explain(new HttpRequestException("401", null, HttpStatusCode.Unauthorized), Where));

    [Fact]
    public void TooManyTries_SaysToWait() =>
        Assert.StartsWith("The other device paused key checks",
            PeerPairingClient.Explain(new HttpRequestException("429", null, HttpStatusCode.TooManyRequests), Where));

    [Fact]
    public void Forbidden_SaysSameNetwork() =>
        Assert.StartsWith("The other device refused this connection",
            PeerPairingClient.Explain(new HttpRequestException("403", null, HttpStatusCode.Forbidden), Where));

    [Fact]
    public void ChangedCertificate_SaysKeyWasNotSent() =>
        Assert.Contains("the key was not sent", PeerPairingClient.Explain(new PeerCertificateChangedException(), Where));

    [Fact]
    public void ManagerRule_IsShownAsIs() =>
        Assert.Equal("Disable sharing first.", PeerPairingClient.Explain(new InvalidOperationException("Disable sharing first."), Where));

    [Fact]
    public void MissingKey_AsksForTheKey() =>
        Assert.StartsWith("Enter the API key", PeerPairingClient.Explain(new ArgumentException("x"), Where));

    [Fact]
    public void IdentityMismatch_SaysFindAgain() =>
        Assert.Contains("identity didn't match", PeerPairingClient.Explain(new InvalidDataException("x"), Where));

    [Fact]
    public void NetworkFailure_UsesTheDiscoveryExplanation() =>
        Assert.StartsWith("Nothing is listening at " + Where,
            PeerPairingClient.Explain(new HttpRequestException("x", new SocketException((int)SocketError.ConnectionRefused)), Where));
}
