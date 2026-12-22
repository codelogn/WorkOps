using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Text.Json;

[assembly: InternalsVisibleTo("WinWork.Core.Tests")]

namespace WinWork.Core.PeerSync;

/// <summary>What checking one typed address found: the device, or a plain reason it wasn't reached.</summary>
public sealed record PeerAddressCheck(DiscoveredPeer? Peer, string Message);

/// <summary>
/// Unauthenticated local discovery only. Results are untrusted hints, not paired peers.
/// Browser and /24 fallback run together; at most 32 probes at once and four local /24s.
/// A probe first opens a TCP connection (at most 700 ms, so empty addresses are skipped quickly), then
/// reads the HTTPS hello with up to 4 seconds in all: a host whose LAN server is still starting up
/// (first TLS handshake, JIT) is not missed. The whole search is limited to 12 seconds. Cancellation propagates.
/// No key, pin, or discovery result is ever persisted.
/// </summary>
public sealed class PeerDiscoveryService
{
    private readonly Func<CancellationToken, Task<IReadOnlyList<Uri>>> _browse;
    private readonly Func<int, IReadOnlyList<Uri>> _subnets;
    private readonly Func<Uri, CancellationToken, Task<DiscoveredPeer?>> _probe;

    public PeerDiscoveryService()
    {
        _browse = new PeerMdnsBrowser().FindAsync;
        _subnets = port => PeerLanNetwork.SubnetCandidates(PeerLanNetwork.Addresses(), port);
        _probe = ProbeAsync;
    }

    internal PeerDiscoveryService(Func<CancellationToken, Task<IReadOnlyList<Uri>>> browse,
        Func<int, IReadOnlyList<Uri>> subnets, Func<Uri, CancellationToken, Task<DiscoveredPeer?>> probe)
    {
        _browse = browse; _subnets = subnets; _probe = probe;
    }

    public async Task<IReadOnlyList<DiscoveredPeer>> FindAsync(int port = 47820,
        CancellationToken cancellationToken = default)
    {
        if (port is < 1 or > 65535) throw new ArgumentOutOfRangeException(nameof(port));
        cancellationToken.ThrowIfCancellationRequested();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(12));
        var found = new ConcurrentDictionary<string, DiscoveredPeer>(StringComparer.Ordinal);
        var seen = new ConcurrentDictionary<string, byte>(StringComparer.Ordinal);
        using var slots = new SemaphoreSlim(32);
        async Task ProbeCandidatesAsync(IReadOnlyList<Uri> candidates)
        {
            await Parallel.ForEachAsync(candidates.Take(1024),
                new ParallelOptions { MaxDegreeOfParallelism = 32, CancellationToken = deadline.Token },
                async (uri, ct) =>
                {
                    if (!seen.TryAdd(uri.AbsoluteUri, 0)) return;
                    await slots.WaitAsync(ct).ConfigureAwait(false);
                    try
                    {
                        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                        timeout.CancelAfter(ProbeTimeout);
                        var peer = await _probe(uri, timeout.Token).ConfigureAwait(false);
                        // Do not collapse two different certs sharing a spoofed instance ID.
                        if (peer != null && peer.Hello.IsValid())
                            found.TryAdd($"{peer.Hello.InstanceId}/{peer.Hello.CertFingerprint.ToUpperInvariant()}", peer);
                    }
                    catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or JsonException or
                        OperationCanceledException or SocketException) { }
                    finally { slots.Release(); }
                }).ConfigureAwait(false);
        }
        async Task BrowseAsync()
        {
            try { await ProbeCandidatesAsync(await _browse(deadline.Token).ConfigureAwait(false)).ConfigureAwait(false); }
            catch (Exception ex) when (ex is SocketException or NetworkInformationException or IOException) { }
        }
        try
        {
            // Start independent network work before waiting for either path.
            var browse = BrowseAsync();
            var fallback = ProbeCandidatesAsync(_subnets(port));
            await Task.WhenAll(browse, fallback).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { }
        cancellationToken.ThrowIfCancellationRequested();
        return found.Values.OrderBy(p => p.Hello.InstanceName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(p => p.BaseUrl, StringComparer.Ordinal).ToArray();
    }

    internal static readonly TimeSpan ConnectTimeout = TimeSpan.FromMilliseconds(700);
    internal static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(4);

    /// <summary>This device's LAN IPv4 addresses, for showing in Settings so the other device can type one in.</summary>
    public static IReadOnlyList<string> LocalAddresses() =>
        PeerLanNetwork.Addresses().Where(a => !a.ToString().StartsWith("169.254.", StringComparison.Ordinal))
            .Select(a => a.ToString()).ToArray();

    /// <summary>
    /// Parses what someone typed to reach a device directly: an IPv4 address, address:port or an https URL.
    /// Only private LAN addresses are accepted, as for the LAN host itself.
    /// </summary>
    public static Uri? ParseAddress(string? input, int defaultPort = 47820)
    {
        var text = (input ?? "").Trim();
        if (text.Length == 0 || text.Length > 200) return null;
        if (!text.Contains("://", StringComparison.Ordinal)) text = "https://" + text;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
            !IPAddress.TryParse(uri.Host, out var ip) || ip.AddressFamily != AddressFamily.InterNetwork ||
            !PeerSyncHost.IsLocalNetwork(ip) || IPAddress.IsLoopback(ip) || uri.AbsolutePath != "/" || uri.Query.Length > 0)
            return null;
        var port = uri.IsDefaultPort ? defaultPort : uri.Port;
        return port is < 1 or > 65535 ? null : new Uri($"https://{ip}:{port}/");
    }

    /// <summary>
    /// Checks one typed address, for when discovery doesn't list a device (multicast blocked, another subnet).
    /// Like discovery, the result is an untrusted hint: verify its fingerprint before pairing.
    /// </summary>
    public async Task<PeerAddressCheck> CheckAddressAsync(string? input, int defaultPort = 47820, CancellationToken cancellationToken = default)
    {
        if (ParseAddress(input, defaultPort) is not { } origin)
            return new(null, "Enter the other device's local network address, such as 192.168.1.20 or 192.168.1.20:47820.");
        var where = $"{origin.Host} port {origin.Port}";
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(8));
            var peer = await _probe(origin, timeout.Token).ConfigureAwait(false);
            return peer != null && peer.Hello.IsValid()
                ? new(peer, $"Found {peer.Hello.InstanceName} at {where}. Verify its fingerprint, then pair.")
                : new(null, $"Something answered at {where}, but it isn't WorkOps LAN sharing.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex) { return new(null, Explain(ex, where)); }
    }

    /// <summary>Turns a failed check into what to look at, without technical detail.</summary>
    internal static string Explain(Exception ex, string where)
    {
        var socket = ex as SocketException ?? ex.InnerException as SocketException ?? (ex.InnerException?.InnerException as SocketException);
        return socket?.SocketErrorCode switch
        {
            SocketError.ConnectionRefused =>
                $"Nothing is listening at {where}. Turn on Share on local network on that device and check its port.",
            SocketError.HostUnreachable or SocketError.NetworkUnreachable or SocketError.HostDown =>
                $"This device can't reach {where}. Check both are on the same network. On a Mac, allow WorkOps in " +
                "System Settings → Privacy & Security → Local Network.",
            SocketError.TimedOut => TimedOut(where),
            _ when ex is OperationCanceledException or TimeoutException => TimedOut(where),
            _ when ex is HttpRequestException or IOException or System.Security.Authentication.AuthenticationException =>
                $"Something answered at {where}, but it isn't WorkOps LAN sharing.",
            _ when ex is InvalidDataException or JsonException => $"Something answered at {where}, but it isn't WorkOps LAN sharing.",
            _ => $"Could not reach {where}."
        };
        static string TimedOut(string where) =>
            $"No answer from {where}. On Windows, allow WorkOps through Windows Firewall for Private networks and make sure " +
            "the network is set to Private, not Public. Also check the address.";
    }

    /// <summary>Opens a TCP connection first, so an address with nothing on it costs at most 700 ms.</summary>
    private static async Task ConnectAsync(IPAddress address, int port, CancellationToken cancellationToken)
    {
        using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        using var connect = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        connect.CancelAfter(ConnectTimeout);
        try { await socket.ConnectAsync(new IPEndPoint(address, port), connect.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        { throw new SocketException((int)SocketError.TimedOut); }
    }

    internal static Task<DiscoveredPeer?> ProbeOnceAsync(Uri origin, CancellationToken cancellationToken) => ProbeAsync(origin, cancellationToken);

    private static async Task<DiscoveredPeer?> ProbeAsync(Uri origin, CancellationToken cancellationToken)
    {
        if (origin.Scheme != "https" || !IPAddress.TryParse(origin.Host, out var address) ||
            address.AddressFamily != AddressFamily.InterNetwork)
            return null;
        await ConnectAsync(address, origin.Port, cancellationToken).ConfigureAwait(false);
        string? observed = null;
        using var handler = new HttpClientHandler
        {
            AllowAutoRedirect = false, UseProxy = false,
            // Public hello only. This handler is never exposed or used for authenticated requests.
            ServerCertificateCustomValidationCallback = (_, cert, _, _) =>
            {
                if (cert == null) return false;
                observed = PeerCertificatePin.GetFingerprint(cert);
                return true;
            }
        };
        using var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        var hello = await PeerPairingClient.ReadHelloAsync(client,
            new HttpRequestMessage(HttpMethod.Get, new Uri(origin, "api/peer/hello")), cancellationToken).ConfigureAwait(false);
        return observed != null && string.Equals(hello.CertFingerprint, observed, StringComparison.OrdinalIgnoreCase)
            ? new(origin.GetLeftPart(UriPartial.Authority), hello) : null;
    }
}
