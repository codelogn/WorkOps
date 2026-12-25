using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.DependencyInjection;
using WinWork.Core.PeerSync;

namespace WinWork.Core.Tests.PeerSync;

public sealed class PeerAddressCheckTests
{
    private static PeerHello Hello() => new("Office PC", "id", "1.0.0", "win-x64", new string('A', 64));

    [Theory]
    [InlineData("192.168.1.20", "https://192.168.1.20:47820/")]
    [InlineData(" 192.168.1.20:47821 ", "https://192.168.1.20:47821/")]
    [InlineData("https://10.0.0.5:50000", "https://10.0.0.5:50000/")]
    [InlineData("https://10.0.0.5:50000/", "https://10.0.0.5:50000/")]
    [InlineData("172.16.4.2", "https://172.16.4.2:47820/")]
    [InlineData("8.8.8.8", null)]                 // Not a private LAN address.
    [InlineData("127.0.0.1", null)]               // Not another device.
    [InlineData("http://192.168.1.20", null)]     // LAN sync is HTTPS only.
    [InlineData("office-pc.local", null)]
    [InlineData("192.168.1.20/api", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void ParseAddress_AcceptsOnlyLanIpv4(string? input, string? expected) =>
        Assert.Equal(expected, PeerDiscoveryService.ParseAddress(input)?.AbsoluteUri);

    private static PeerDiscoveryService With(Func<Uri, CancellationToken, Task<DiscoveredPeer?>> probe) =>
        new(_ => Task.FromResult<IReadOnlyList<Uri>>([]), _ => [], probe);

    [Fact]
    public async Task CheckAddress_Found_ReturnsThePeer()
    {
        var check = await With((uri, _) => Task.FromResult<DiscoveredPeer?>(new(uri.GetLeftPart(UriPartial.Authority), Hello())))
            .CheckAddressAsync("192.168.1.20");
        Assert.Equal("https://192.168.1.20:47820", check.Peer?.BaseUrl);
        Assert.StartsWith("Found Office PC at 192.168.1.20 port 47820", check.Message);
    }

    [Theory]
    [InlineData(SocketError.ConnectionRefused, "Nothing is listening")]
    [InlineData(SocketError.TimedOut, "Windows Firewall")]
    [InlineData(SocketError.HostUnreachable, "Local Network")]
    [InlineData(SocketError.NetworkUnreachable, "same network")]
    public async Task CheckAddress_Failure_SaysWhatToCheck(SocketError error, string hint)
    {
        var check = await With((_, _) => throw new SocketException((int)error)).CheckAddressAsync("192.168.1.20");
        Assert.Null(check.Peer);
        Assert.Contains(hint, check.Message);
    }

    [Fact]
    public async Task CheckAddress_WrappedOrTlsFailures_AreExplained()
    {
        var wrapped = await With((_, _) => throw new HttpRequestException("x", new SocketException((int)SocketError.ConnectionRefused)))
            .CheckAddressAsync("192.168.1.20");
        Assert.Contains("Nothing is listening", wrapped.Message);
        var tls = await With((_, _) => throw new HttpRequestException("ssl")).CheckAddressAsync("192.168.1.20");
        Assert.Contains("isn't WorkOps LAN sharing", tls.Message);
        var none = await With((_, _) => Task.FromResult<DiscoveredPeer?>(null)).CheckAddressAsync("192.168.1.20");
        Assert.Contains("isn't WorkOps LAN sharing", none.Message);
        var bad = await With((_, _) => throw new InvalidOperationException()).CheckAddressAsync("not an address");
        Assert.StartsWith("Enter the other device's", bad.Message);
    }

    [Fact]
    public async Task Probe_RealHost_ConnectsThenReadsHello_AndRefusedPortIsExplained()
    {
        var directory = Path.Combine(Path.GetTempPath(), "workops-probe-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        using var cert = new PeerCertificateStore(Path.Combine(directory, "cert")).LoadOrCreate();
        var collection = new ServiceCollection();
        collection.AddDbContext<WinWork.Data.WinWorkDbContext>(o => Microsoft.EntityFrameworkCore.SqliteDbContextOptionsBuilderExtensions
            .UseSqlite(o, "Data Source=" + Path.Combine(directory, "host.db")));
        await using var services = collection.BuildServiceProvider();
        using (var scope = services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<WinWork.Data.WinWorkDbContext>();
            await db.Database.EnsureCreatedAsync();
            await WinWork.Data.PeerSyncSchema.EnsureAsync(db);
        }
        await using var host = new PeerSyncHost(new PeerSyncStore(services.GetRequiredService<IServiceScopeFactory>()));
        try
        {
            var fingerprint = PeerCertificatePin.GetFingerprint(cert);
            await host.StartAsync(0, PeerApiKey.Hash(PeerApiKey.Generate()), new PeerHello("Loopback", "loop", "t", "portable", fingerprint), cert, loopbackOnly: true);
            var peer = await PeerDiscoveryService.ProbeOnceAsync(new Uri(host.BaseUrl!), CancellationToken.None);
            Assert.Equal("Loopback", peer?.Hello.InstanceName);

            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var closedPort = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            var refused = await Assert.ThrowsAnyAsync<SocketException>(() =>
                PeerDiscoveryService.ProbeOnceAsync(new Uri($"https://127.0.0.1:{closedPort}/"), CancellationToken.None));
            // Windows retries a refused connection for about two seconds before reporting it, so within the
            // 700 ms connect limit it reads as no answer there; macOS and Linux report the refusal at once.
            var expected = OperatingSystem.IsWindows() && refused.SocketErrorCode == SocketError.TimedOut
                ? "No answer" : "Nothing is listening";
            Assert.Contains(expected, PeerDiscoveryService.Explain(refused, "x"));
        }
        finally
        {
            await host.StopAsync();
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(directory, true); } catch (IOException) { }
        }
    }

    [Fact]
    public void Addresses_RankRealLanBeforeVirtualAndLinkLocal()
    {
        Assert.Equal(0, PeerLanNetwork.Rank(IPAddress.Parse("192.168.1.20"), hasGateway: true));
        Assert.Equal(1, PeerLanNetwork.Rank(IPAddress.Parse("10.211.55.2"), hasGateway: false));
        Assert.Equal(2, PeerLanNetwork.Rank(IPAddress.Parse("169.254.3.4"), hasGateway: true));
        (System.Net.IPAddress, int) At(string address, int rank) => (System.Net.IPAddress.Parse(address), rank);
        string[] Shown(params (System.Net.IPAddress, int)[] all) => PeerLanNetwork.Reachable(all).Select(a => a.ToString()).ToArray();
        Assert.Equal(["192.168.0.127"], Shown(At("192.168.0.127", 0), At("192.168.56.1", 1), At("169.254.1.1", 2)));
        Assert.Equal(["192.168.56.1"], Shown(At("192.168.56.1", 1), At("169.254.1.1", 2))); // Nothing better.
        Assert.Empty(Shown(At("169.254.1.1", 2)));
        Assert.DoesNotContain(PeerDiscoveryService.LocalAddresses(), a => a.StartsWith("169.254.") || a == "127.0.0.1");
    }

    [Fact]
    public void FirewallRules_AllowOnlyThisAppOnPrivateNetworks()
    {
        var command = WindowsFirewallRules.CommandLine(@"C:\Program Files\WorkOps\WorkOps.exe", 47820);
        Assert.StartsWith("/c ", command);
        Assert.Contains("name=\"WorkOps LAN sync (HTTPS)\" dir=in action=allow protocol=TCP localport=47820 profile=private program=\"C:\\Program Files\\WorkOps\\WorkOps.exe\"", command);
        Assert.Contains("protocol=UDP localport=5353 profile=private", command);
        Assert.Equal(2, command.Split("delete rule").Length - 1); // Replaces, never duplicates, the rules.
        Assert.DoesNotContain("profile=public", command);
        Assert.Throws<ArgumentException>(() => WindowsFirewallRules.CommandLine("C:\\a\" & calc & \".exe", 47820));
        Assert.Throws<ArgumentException>(() => WindowsFirewallRules.CommandLine("WorkOps.exe", 47820));
        Assert.Throws<ArgumentOutOfRangeException>(() => WindowsFirewallRules.CommandLine(@"C:\w.exe", 80));
    }
}
