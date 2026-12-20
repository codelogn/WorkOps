using System.Net;
using System.Text.Json;
using WinWork.Core.PeerSync;

namespace WinWork.Core.Tests.PeerSync;

public sealed class PeerDiscoveryTests
{
    private static PeerHello Hello(string id = "id") => new("Office", id, "1.0.0", "Windows", new string('A', 64));

    [Fact]
    public void Hello_Serialization_ExactlyFiveExplicitSnakeCaseFields()
    {
        var json = JsonSerializer.Serialize(Hello());
        using var document = JsonDocument.Parse(json);
        Assert.Equal(new[] { "instance_name", "instance_id", "app_version", "platform", "cert_fingerprint" },
            document.RootElement.EnumerateObject().Select(p => p.Name));
        Assert.Equal(Hello(), JsonSerializer.Deserialize<PeerHello>(json));
        var discovered = new DiscoveredPeer("https://192.168.0.2:47820", Hello());
        Assert.Contains("\"base_url\"", JsonSerializer.Serialize(discovered));
    }

    [Fact]
    public void Hello_MissingIdentityOrInvalidFingerprint_RejectsPayload()
    {
        Assert.True(Hello().IsValid());
        Assert.False((Hello() with { InstanceId = null! }).IsValid());
        Assert.False((Hello() with { InstanceName = "line\nbreak" }).IsValid());
        Assert.False((Hello() with { Platform = new string('a', 65) }).IsValid());
        Assert.False((Hello() with { CertFingerprint = new string('z', 64) }).IsValid());
    }

    [Fact]
    public void SubnetCandidates_MultipleAddresses_ScansEach24OnceWithoutSelfOrBroadcast()
    {
        var candidates = PeerLanNetwork.SubnetCandidates(new[]
        {
            IPAddress.Parse("192.168.10.2"), IPAddress.Parse("192.168.10.3"),
            IPAddress.Parse("192.168.11.5"), IPAddress.IPv6Loopback
        }, 47821);
        Assert.Equal(505, candidates.Count);
        Assert.All(candidates, uri =>
        {
            Assert.Equal("https", uri.Scheme);
            Assert.Equal(47821, uri.Port);
            Assert.DoesNotContain(uri.Host.Split('.').Last(), new[] { "0", "255" });
        });
        Assert.DoesNotContain(candidates, x => x.Host == "192.168.10.2" || x.Host == "192.168.10.3" || x.Host == "192.168.11.5");
    }

    [Fact]
    public async Task Find_BrowserAndFallback_DeduplicatesAndBoundsCombinedConcurrency()
    {
        var active = 0;
        var maximum = 0;
        var probes = 0;
        var candidates = Enumerable.Range(1, 100).Select(i => new Uri($"https://192.168.0.{i}:47820")).ToArray();
        var discovery = new PeerDiscoveryService(_ => Task.FromResult<IReadOnlyList<Uri>>(candidates),
            _ => candidates, async (uri, ct) =>
            {
                Interlocked.Increment(ref probes);
                var current = Interlocked.Increment(ref active);
                lock (candidates) maximum = Math.Max(maximum, current);
                // Only need an async scheduling point to exercise overlap. A wall-clock
                // delay can outlive the real 500ms probe timeout on busy CI runners,
                // turning this concurrency/dedup test into an accidental timeout test.
                try { await Task.Yield(); }
                finally { Interlocked.Decrement(ref active); }
                return new(uri.GetLeftPart(UriPartial.Authority), Hello(uri.Host));
            });
        var result = await discovery.FindAsync();
        Assert.Equal(100, probes);
        Assert.Equal(100, result.Count);
        Assert.InRange(maximum, 1, 32);
    }

    [Fact]
    public async Task Find_MulticastUnavailable_StillUsesFallbackAndDeduplicatesIdentity()
    {
        var discovery = new PeerDiscoveryService(
            _ => throw new System.Net.Sockets.SocketException(),
            _ => new[] { new Uri("https://192.168.0.1:47820"), new Uri("https://192.168.0.2:47820") },
            (uri, _) => Task.FromResult<DiscoveredPeer?>(new(uri.AbsoluteUri, Hello())));
        Assert.Single(await discovery.FindAsync());
    }

    [Fact]
    public async Task Find_Cancellation_PropagatesAndStopsProbes()
    {
        using var cancellation = new CancellationTokenSource();
        var discovery = new PeerDiscoveryService(_ => Task.FromResult<IReadOnlyList<Uri>>(Array.Empty<Uri>()),
            _ => new[] { new Uri("https://192.168.0.1:47820") },
            async (_, ct) =>
            {
                cancellation.Cancel();
                await Task.Delay(Timeout.Infinite, ct);
                return null;
            });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => discovery.FindAsync(cancellationToken: cancellation.Token));
    }

    [Fact]
    public async Task Find_ProbeTimeoutAndInvalidPayload_OmitsFailedCandidates()
    {
        var discovery = new PeerDiscoveryService(_ => Task.FromResult<IReadOnlyList<Uri>>(Array.Empty<Uri>()),
            _ => new[] { new Uri("https://192.168.0.1:47820"), new Uri("https://192.168.0.2:47820") },
            async (uri, ct) =>
            {
                if (uri.Host.EndsWith(".1", StringComparison.Ordinal)) throw new InvalidDataException("bad hello");
                await Task.Delay(Timeout.Infinite, ct);
                return null;
            });
        Assert.Empty(await discovery.FindAsync());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(65536)]
    public async Task Find_InvalidPort_Throws(int port) =>
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => new PeerDiscoveryService().FindAsync(port));

    [Fact]
    public void Mdns_AnnouncementAndQuery_RoundTripDnsSdRecords()
    {
        var query = PeerMdnsProtocol.Parse(PeerMdnsProtocol.Query());
        Assert.NotNull(query);
        Assert.False(query.IsResponse);
        Assert.Equal(PeerMdnsProtocol.Service, Assert.Single(query.Questions));
        var packet = PeerMdnsProtocol.Parse(PeerMdnsProtocol.Announcement("instance", "host", 47821,
            new[] { IPAddress.Parse("192.168.1.2"), IPAddress.Parse("10.0.0.2") }));
        Assert.NotNull(packet);
        Assert.True(packet.IsResponse);
        var candidates = PeerMdnsBrowser.Candidates(packet.Records);
        Assert.Equal(2, candidates.Count);
        Assert.Contains(new Uri("https://192.168.1.2:47821"), candidates);
        var goodbye = PeerMdnsProtocol.Parse(PeerMdnsProtocol.Announcement("instance", "host", 47821,
            new[] { IPAddress.Parse("192.168.1.2") }, ttl: 0));
        Assert.Empty(PeerMdnsBrowser.Candidates(goodbye!.Records));
    }

    [Fact]
    public void Mdns_CompressedRecordName_ParsesBackwardsPointer()
    {
        // Response with question "a.local" and A answer whose name points at the question.
        byte[] data = { 0,0,0x84,0, 0,1,0,1, 0,0,0,0,
            1,(byte)'a',5,(byte)'l',(byte)'o',(byte)'c',(byte)'a',(byte)'l',0, 0,1,0,1,
            0xc0,0x0c,0,1,0,1,0,0,0,120,0,4,192,168,1,2 };
        var packet = PeerMdnsProtocol.Parse(data);
        Assert.NotNull(packet);
        Assert.Equal("a.local", Assert.Single(packet.Records).Name);
        Assert.Equal(IPAddress.Parse("192.168.1.2"), packet.Records[0].Address);
    }

    [Fact]
    public void Mdns_MalformedCyclesTruncationAndRandomDatagrams_DoNotThrow()
    {
        Assert.Null(PeerMdnsProtocol.Parse(new byte[11]));
        Assert.Null(PeerMdnsProtocol.Parse(new byte[9001]));
        byte[] cycle = { 0,0,0,0,0,1,0,0,0,0,0,0,0xc0,0x0c,0,12,0,1 };
        Assert.Null(PeerMdnsProtocol.Parse(cycle));
        var announcement = PeerMdnsProtocol.Announcement("instance", "host", 47820, new[] { IPAddress.Parse("10.0.0.2") });
        for (var i = 0; i < announcement.Length; i++)
            Assert.Null(PeerMdnsProtocol.Parse(announcement[..i]));
        var random = new Random(42);
        for (var i = 0; i < 1000; i++)
        {
            var bytes = new byte[random.Next(12, 2048)];
            random.NextBytes(bytes);
            _ = PeerMdnsProtocol.Parse(bytes);
        }
    }
}
