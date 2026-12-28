using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace WinWork.Core.PeerSync;

internal static class PeerLanNetwork
{
    internal static readonly IPAddress Group = IPAddress.Parse("224.0.0.251");
    internal static readonly IPEndPoint Multicast = new(Group, 5353);

    /// <summary>
    /// Up, non-loopback IPv4 addresses, real LAN first: interfaces with a default gateway (Wi-Fi, Ethernet)
    /// come before virtual ones (VM, container and VPN bridges) and link-local 169.254 addresses, so they are
    /// never pushed out of the 8-address and four-/24 limits.
    /// </summary>
    internal static IReadOnlyList<IPAddress> Addresses() => Ranked().Select(a => a.Address).Distinct().Take(8).ToArray();

    /// <summary>
    /// Addresses worth showing to a person. Virtual adapters (VirtualBox, WSL, Hyper-V) have no gateway and other
    /// devices can't reach them, so they are listed only when there is nothing better.
    /// </summary>
    internal static IReadOnlyList<IPAddress> Reachable(IEnumerable<(IPAddress Address, int Rank)> ranked)
    {
        var usable = ranked.Where(a => a.Rank < 2).ToArray();
        return usable.Where(a => a.Rank == usable.Min(u => u.Rank)).Select(a => a.Address).Distinct().ToArray();
    }

    internal static IEnumerable<(IPAddress Address, int Rank)> Ranked() =>
        NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up &&
                n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel))
            .Select(n => (Props: n.GetIPProperties(), Interface: n))
            .SelectMany(n => n.Props.UnicastAddresses.Select(a => (a.Address, Gateway: HasGateway(n.Props))))
            .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a.Address))
            .Select(a => (a.Address, Rank: Rank(a.Address, a.Gateway)))
            .OrderBy(a => a.Rank);

    internal static int Rank(IPAddress address, bool hasGateway) =>
        address.ToString().StartsWith("169.254.", StringComparison.Ordinal) ? 2 : hasGateway ? 0 : 1;

    private static bool HasGateway(IPInterfaceProperties props)
    {
        try
        {
            return props.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork &&
                !g.Address.Equals(IPAddress.Any));
        }
        catch (Exception ex) when (ex is NetworkInformationException or PlatformNotSupportedException) { return false; }
    }

    internal static IReadOnlyList<Uri> SubnetCandidates(IEnumerable<IPAddress> addresses, int port)
    {
        var own = addresses.Where(a => a.AddressFamily == AddressFamily.InterNetwork).ToHashSet();
        var prefixes = own.Select(a => string.Join('.', a.GetAddressBytes().Take(3))).Distinct().Take(4);
        return prefixes.SelectMany(prefix => Enumerable.Range(1, 254)
                .Select(last => IPAddress.Parse($"{prefix}.{last}")))
            .Where(a => !own.Contains(a) && !IPAddress.IsLoopback(a))
            .Select(a => new Uri($"https://{a}:{port}/")).ToArray();
    }

    internal static UdpClient Open(IReadOnlyList<IPAddress> addresses)
    {
        var client = new UdpClient(AddressFamily.InterNetwork);
        try
        {
            client.ExclusiveAddressUse = false;
            client.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            // macOS: mDNSResponder already holds UDP 5353 with SO_REUSEPORT, and BSD only shares the port with
            // sockets that set it too. Without it the Mac can't listen for answers and finds no devices by mDNS.
            if (OperatingSystem.IsMacOS() || OperatingSystem.IsFreeBSD())
                try { client.Client.SetRawSocketOption(0xffff /* SOL_SOCKET */, 0x0200 /* SO_REUSEPORT */, BitConverter.GetBytes(1)); }
                catch (SocketException) { }
            client.Client.Bind(new IPEndPoint(IPAddress.Any, 5353));
            client.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastTimeToLive, 255);
            var joined = new List<string>();
            foreach (var address in addresses)
                try { client.JoinMulticastGroup(Group, address); joined.Add(address.ToString()); }
                catch (SocketException ex) { PeerSyncLog.Error("mdns", $"Joining the mDNS group on {address}", ex); }
            if (joined.Count == 0) throw new SocketException((int)SocketError.NetworkUnreachable);
            PeerSyncLog.Write("mdns", "Listening on UDP 5353, joined the mDNS group on " + string.Join(", ", joined) + ".");
            return client;
        }
        catch { client.Dispose(); throw; }
    }

    internal static async Task MulticastAsync(UdpClient client, byte[] packet, IReadOnlyList<IPAddress> addresses,
        CancellationToken cancellationToken)
    {
        foreach (var address in addresses)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                client.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, address.GetAddressBytes());
                await client.SendAsync(packet, Multicast, cancellationToken).ConfigureAwait(false);
            }
            catch (SocketException ex) { PeerSyncLog.Error("mdns", $"Sending mDNS on {address}", ex); }
        }
    }
}

/// <summary>
/// IPv4 DNS-SD advertiser. Unique labels derive from the installation ID (not a user-controlled
/// DNS name); identity remains in HTTPS hello. Dispose sends best-effort TTL-zero goodbye.
/// If multicast cannot bind, construction fails so the host can log this and use /24 discovery.
/// </summary>
public sealed class PeerMdnsAdvertiser : IDisposable
{
    private readonly UdpClient _client;
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _loop;
    private readonly IReadOnlyList<IPAddress> _addresses;
    private readonly string _label;
    private readonly int _port;
    private int _disposed;

    public PeerMdnsAdvertiser(PeerHello hello, int port = 47820)
    {
        ArgumentNullException.ThrowIfNull(hello);
        if (!hello.IsValid()) throw new ArgumentException("Invalid peer hello.", nameof(hello));
        if (port is < 1 or > 65535) throw new ArgumentOutOfRangeException(nameof(port));
        _port = port;
        _label = "workops-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(hello.InstanceId)))[..24].ToLowerInvariant();
        _addresses = PeerLanNetwork.Addresses();
        _client = PeerLanNetwork.Open(_addresses);
        PeerSyncLog.Write("mdns", $"Advertising {_label}.{PeerMdnsProtocol.Service} on port {port} for " +
            string.Join(", ", _addresses) + ".");
        _loop = RunAsync();
    }

    private async Task RunAsync()
    {
        try
        {
            var announcement = PeerMdnsProtocol.Announcement(_label, _label, _port, _addresses);
            await PeerLanNetwork.MulticastAsync(_client, announcement, _addresses, _stop.Token).ConfigureAwait(false);
            // Two unsolicited announcements, then refresh well before the 120-second TTL.
            var refresh = Task.Delay(TimeSpan.FromSeconds(1), _stop.Token);
            var receive = _client.ReceiveAsync(_stop.Token).AsTask();
            var lastResponse = Environment.TickCount64 - 1000;
            while (!_stop.IsCancellationRequested)
            {
                if (await Task.WhenAny(receive, refresh).ConfigureAwait(false) == refresh)
                {
                    await refresh.ConfigureAwait(false);
                    await PeerLanNetwork.MulticastAsync(_client, announcement, _addresses, _stop.Token).ConfigureAwait(false);
                    refresh = Task.Delay(TimeSpan.FromSeconds(60), _stop.Token);
                    continue;
                }
                var result = await receive.ConfigureAwait(false);
                receive = _client.ReceiveAsync(_stop.Token).AsTask();
                var packet = PeerMdnsProtocol.Parse(result.Buffer);
                if (packet is not { IsResponse: false } ||
                    !packet.Questions.Any(q => q.Equals(PeerMdnsProtocol.Service, StringComparison.OrdinalIgnoreCase) ||
                        q.Equals($"{_label}.{PeerMdnsProtocol.Service}", StringComparison.OrdinalIgnoreCase) ||
                        q.Equals($"{_label}.local", StringComparison.OrdinalIgnoreCase)) ||
                    Environment.TickCount64 - lastResponse < 1000)
                    continue;
                lastResponse = Environment.TickCount64;
                PeerSyncLog.Write("mdns", $"Answering a WorkOps query from {result.RemoteEndPoint}" +
                    (packet.WantsUnicast || result.RemoteEndPoint.Port != 5353 ? " directly." : " by multicast."));
                if (packet.WantsUnicast || result.RemoteEndPoint.Port != 5353)
                {
                    var response = PeerMdnsProtocol.Announcement(_label, _label, _port, _addresses, id: packet.Id);
                    await _client.SendAsync(response, result.RemoteEndPoint, _stop.Token).ConfigureAwait(false);
                }
                else await PeerLanNetwork.MulticastAsync(_client, announcement, _addresses, _stop.Token).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException) { }
        catch (SocketException ex) { PeerSyncLog.Error("mdns", "Advertising", ex); }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _stop.Cancel();
        try { _loop.GetAwaiter().GetResult(); }
        finally
        {
            try
            {
                using var goodbye = new CancellationTokenSource(TimeSpan.FromMilliseconds(250));
                PeerLanNetwork.MulticastAsync(_client,
                    PeerMdnsProtocol.Announcement(_label, _label, _port, _addresses, ttl: 0),
                    _addresses, goodbye.Token).GetAwaiter().GetResult();
            }
            catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException) { }
            _client.Dispose();
            _stop.Dispose();
        }
    }
}

internal sealed class PeerMdnsBrowser
{
    internal async Task<IReadOnlyList<Uri>> FindAsync(CancellationToken cancellationToken)
    {
        var addresses = PeerLanNetwork.Addresses();
        using var socket = PeerLanNetwork.Open(addresses);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(2));
        var records = new Dictionary<string, (PeerMdnsProtocol.Record Value, long Expires)>(StringComparer.OrdinalIgnoreCase);
        try
        {
            await PeerLanNetwork.MulticastAsync(socket, PeerMdnsProtocol.Query(), addresses, deadline.Token).ConfigureAwait(false);
            while (true)
            {
                var received = await socket.ReceiveAsync(deadline.Token).ConfigureAwait(false);
                var packet = PeerMdnsProtocol.Parse(received.Buffer);
                if (packet is not { IsResponse: true }) continue;
                if (packet.Records.Any(r => r.Name.EndsWith(PeerMdnsProtocol.Service, StringComparison.OrdinalIgnoreCase)))
                    PeerSyncLog.Write("mdns", $"WorkOps answer from {received.RemoteEndPoint} with {packet.Records.Count} record(s).");
                foreach (var record in packet.Records)
                {
                    var key = $"{record.Name}/{record.Type}/{record.Target}/{record.Address}";
                    if (record.Ttl == 0) records.Remove(key);
                    else if (records.Count < 512 || records.ContainsKey(key))
                        records[key] = (record, Environment.TickCount64 + record.Ttl * 1000L);
                }
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { }
        cancellationToken.ThrowIfCancellationRequested();
        return Candidates(records.Values.Where(r => r.Expires > Environment.TickCount64).Select(r => r.Value));
    }

    internal static IReadOnlyList<Uri> Candidates(IEnumerable<PeerMdnsProtocol.Record> records)
    {
        var all = records.ToArray();
        return (from ptr in all
                where ptr.Type == 12 && ptr.Name.Equals(PeerMdnsProtocol.Service, StringComparison.OrdinalIgnoreCase) && ptr.Ttl > 0
                from srv in all
                where srv.Type == 33 && srv.Name.Equals(ptr.Target, StringComparison.OrdinalIgnoreCase) && srv.Port is > 0 and <= 65535 && srv.Ttl > 0
                from a in all
                where a.Type == 1 && a.Address != null && a.Name.Equals(srv.Target, StringComparison.OrdinalIgnoreCase) && a.Ttl > 0
                select new Uri($"https://{a.Address}:{srv.Port}/")).Distinct().Take(256).ToArray();
    }
}
