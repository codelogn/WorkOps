using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WinWork.Core.PeerSync;

public sealed record PeerPairStart(
    [property: JsonPropertyName("device_id")] string DeviceId,
    [property: JsonPropertyName("device_name")] string DeviceName,
    [property: JsonPropertyName("platform")] string Platform,
    [property: JsonPropertyName("commitment")] string Commitment);
public sealed record PeerPairStep(
    [property: JsonPropertyName("request_id")] string RequestId,
    [property: JsonPropertyName("nonce")] string? Nonce = null);
public sealed record PeerPairAnswer(
    [property: JsonPropertyName("state")] string State,
    [property: JsonPropertyName("api_key")] string? ApiKey = null);

/// <summary>Pairing stopped for a reason the person can act on; the message is shown as is.</summary>
public sealed class PeerPairingStoppedException(string message) : InvalidOperationException(message);

/// <summary>
/// The joining device's side of pairing with a six-digit code. Every request goes over a connection pinned to the
/// certificate seen first, and the code covers that certificate (see <see cref="PeerPairingCode"/>).
/// The caller must have the person confirm that the codes match before using the key.
/// </summary>
public sealed class PeerJoinAttempt : IDisposable
{
    private readonly HttpClient _http;
    private readonly string _requestId;
    private bool _finished;
    public DiscoveredPeer Peer { get; }
    public string Code { get; }
    internal TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(1);

    private PeerJoinAttempt(HttpClient http, DiscoveredPeer peer, string requestId, string code)
    { _http = http; Peer = peer; _requestId = requestId; Code = code; }

    /// <param name="peer">From a connection test: its fingerprint is the certificate that test really saw.</param>
    public static async Task<PeerJoinAttempt> StartAsync(DiscoveredPeer peer, string deviceId, string deviceName, string platform,
        CancellationToken ct = default)
    {
        var fingerprint = PeerCertificatePin.Normalize(peer.Hello.CertFingerprint);
        var http = new HttpClient(PeerCertificatePin.CreateHandler(fingerprint))
            { BaseAddress = PeerCertificatePin.ValidateBaseUrl(peer.BaseUrl), Timeout = TimeSpan.FromSeconds(10) };
        try
        {
            PeerSyncLog.Write("pair", $"Asking {peer.Hello.InstanceName} at {peer.BaseUrl} to pair.");
            var nonce = PeerPairingCode.NewNonce();
            using var response = await http.PostAsJsonAsync("api/peer/pair/start",
                new PeerPairStart(deviceId, deviceName, platform, PeerPairingCode.Commit(nonce)), ct);
            PeerSyncLog.Write("pair", $"Pairing request: HTTP {(int)response.StatusCode}.");
            // A version without code pairing treats the route as private and asks for a key.
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.NotFound)
                throw new PeerPairingStoppedException($"{peer.Hello.InstanceName} runs an older WorkOps. Update WorkOps there, then pair again.");
            if (response.StatusCode is HttpStatusCode.Conflict)
                throw new PeerPairingStoppedException($"{peer.Hello.InstanceName} is busy with another pairing request, or just refused one. Wait 30 seconds, then try again.");
            response.EnsureSuccessStatusCode();
            var started = await ReadAsync<PeerPairStep>(response, ct);
            if (!PeerPairingCode.IsNonce(started.Nonce) || !PeerPairingCode.IsNonce(started.RequestId))
                throw new InvalidDataException("Invalid pairing answer.");
            using var revealed = await http.PostAsJsonAsync("api/peer/pair/reveal", new PeerPairStep(started.RequestId, nonce), ct);
            revealed.EnsureSuccessStatusCode();
            return new(http, peer, started.RequestId, PeerPairingCode.Compute(fingerprint, nonce, started.Nonce!));
        }
        catch (Exception ex) { http.Dispose(); PeerSyncLog.Error("pair", "Pairing request", ex); throw; }
    }

    /// <summary>Waits until someone answers on the other device. Returns the key for this device.</summary>
    public async Task<string> WaitForApprovalAsync(CancellationToken ct = default)
    {
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            using var response = await _http.PostAsJsonAsync("api/peer/pair/result", new PeerPairStep(_requestId), ct);
            response.EnsureSuccessStatusCode();
            var answer = await ReadAsync<PeerPairAnswer>(response, ct);
            if (answer.State == "approved" && answer.ApiKey is { Length: > 20 and < 200 } key)
            {
                _finished = true; PeerSyncLog.AddSecret(key);
                PeerSyncLog.Write("pair", "The other device allowed the pairing.");
                return key;
            }
            if (answer.State != "waiting")
            {
                _finished = true; PeerSyncLog.Write("pair", $"Pairing ended: {answer.State}.");
                throw new PeerPairingStoppedException(answer.State == "denied"
                    ? $"{Peer.Hello.InstanceName} didn't allow the pairing."
                    : "Pairing timed out. Start again and press Allow on the other device within 2 minutes.");
            }
            await Task.Delay(PollInterval, ct);
        }
    }

    /// <summary>Takes the question off the other device's screen. Best effort.</summary>
    public async Task CancelAsync()
    {
        if (_finished) return;
        _finished = true;
        try
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            using var _ = await _http.PostAsJsonAsync("api/peer/pair/cancel", new PeerPairStep(_requestId), limit.Token);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException) { }
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, CancellationToken ct)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        var buffer = new byte[4097]; var length = 0;
        while (length < buffer.Length && await stream.ReadAsync(buffer.AsMemory(length), ct) is var count and > 0) length += count;
        if (length > 4096) throw new InvalidDataException("The pairing answer is too large.");
        return JsonSerializer.Deserialize<T>(buffer.AsSpan(0, length)) ?? throw new InvalidDataException("Invalid pairing answer.");
    }

    public void Dispose() => _http.Dispose();
}
