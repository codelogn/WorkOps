using System.Text.Json;

namespace WinWork.Core.PeerSync;

/// <summary>
/// Deliberate TOFU: the first unauthenticated hello captures the presented TLS certificate.
/// The API key is sent only in a second, strictly pinned authenticated request.
/// The caller must persist the returned pin only after this method succeeds.
/// TOFU cannot protect against an active attacker on the very first connection:
/// compare the displayed fingerprint with the host over a trusted channel.
/// </summary>
public sealed class PeerPairingClient
{
    public async Task<PeerHello> PairAsync(string baseUrl, string apiKey, string? knownFingerprint = null,
        CancellationToken cancellationToken = default)
    {
        var origin = PeerCertificatePin.ValidateBaseUrl(baseUrl);
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);
        if (apiKey.Length > 1024 || apiKey.Any(char.IsControl))
            throw new ArgumentException("Invalid peer API key.", nameof(apiKey));
        var expected = knownFingerprint == null ? null : PeerCertificatePin.Normalize(knownFingerprint);
        string? observed = null;
        var changed = false;
        using var helloHandler = new HttpClientHandler
        {
            AllowAutoRedirect = false, UseProxy = false,
            ServerCertificateCustomValidationCallback = (_, cert, _, _) =>
            {
                if (cert == null) return false;
                observed = PeerCertificatePin.GetFingerprint(cert);
                if (expected == null) return true; // Only public hello; never an API key.
                changed = !PeerCertificatePin.Matches(cert, expected);
                return !changed;
            }
        };
        using var helloClient = new HttpClient(helloHandler) { Timeout = TimeSpan.FromSeconds(5) };
        PeerHello hello;
        try
        {
            hello = await ReadHelloAsync(helloClient, new HttpRequestMessage(HttpMethod.Get,
                new Uri(origin, "api/peer/hello")), cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException) when (changed) { throw new PeerCertificateChangedException(); }
        if (observed == null || !string.Equals(hello.CertFingerprint, observed, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The peer hello fingerprint does not match its TLS certificate.");

        // Use a fresh, pinned handler so a changed server cannot receive the credential.
        using var pinned = PeerCertificatePin.CreateHandler(observed);
        var statusChanged = false;
        pinned.ServerCertificateCustomValidationCallback = (_, cert, _, _) =>
        {
            statusChanged = cert == null || !PeerCertificatePin.Matches(cert, observed);
            return !statusChanged;
        };
        using var statusClient = new HttpClient(pinned) { Timeout = TimeSpan.FromSeconds(5) };
        var request = new HttpRequestMessage(HttpMethod.Get, new Uri(origin, "api/peer/status"));
        request.Headers.Add("X-WorkOps-Api-Key", apiKey);
        PeerHello status;
        try { status = await ReadHelloAsync(statusClient, request, cancellationToken).ConfigureAwait(false); }
        catch (HttpRequestException) when (statusChanged) { throw new PeerCertificateChangedException(); }
        if (status.InstanceId != hello.InstanceId ||
            !string.Equals(status.CertFingerprint, observed, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Authenticated peer status does not match the discovered peer identity.");
        return status with { CertFingerprint = observed };
    }

    internal static async Task<PeerHello> ReadHelloAsync(HttpClient client, HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        using (request)
        using (var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                   .ConfigureAwait(false))
        {
            response.EnsureSuccessStatusCode();
            using var bodyTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            bodyTimeout.CancelAfter(TimeSpan.FromSeconds(3));
            await using var stream = await response.Content.ReadAsStreamAsync(bodyTimeout.Token).ConfigureAwait(false);
            // Bound unauthenticated network payloads, including chunked responses.
            var buffer = new byte[8193];
            var length = 0;
            while (length < buffer.Length)
            {
                var count = await stream.ReadAsync(buffer.AsMemory(length), bodyTimeout.Token).ConfigureAwait(false);
                if (count == 0) break;
                length += count;
            }
            if (length > 8192) throw new InvalidDataException("Peer hello is too large.");
            var hello = JsonSerializer.Deserialize<PeerHello>(buffer.AsSpan(0, length));
            if (hello == null || !hello.IsValid()) throw new InvalidDataException("Peer returned an invalid hello payload.");
            return hello;
        }
    }
}
