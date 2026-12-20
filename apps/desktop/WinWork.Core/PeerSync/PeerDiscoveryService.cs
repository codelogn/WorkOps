using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Text.Json;

[assembly: InternalsVisibleTo("WinWork.Core.Tests")]

namespace WinWork.Core.PeerSync;

/// <summary>
/// Unauthenticated local discovery only. Results are untrusted hints, not paired peers.
/// Browser and /24 fallback run together; at most 32 HTTPS probes and four local /24s.
/// Each probe is limited to 500 ms, the whole search to 12 seconds. Cancellation propagates.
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
                        timeout.CancelAfter(TimeSpan.FromMilliseconds(500));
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

    private static async Task<DiscoveredPeer?> ProbeAsync(Uri origin, CancellationToken cancellationToken)
    {
        if (origin.Scheme != "https" || !IPAddress.TryParse(origin.Host, out var address) ||
            address.AddressFamily != AddressFamily.InterNetwork)
            return null;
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
