namespace WinWork.Core.PeerSync;

/// <summary>A device asking to pair, for the question on this device's screen.</summary>
public sealed record PeerPairingRequest(string Id, string DeviceId, string DeviceName, string Platform, string Address, string Code);

public enum PeerPairingState { Unknown, Waiting, Approved, Denied }

/// <summary>
/// The sharing device's side of pairing: holds at most one request at a time, in memory only. Nothing here is
/// trusted until a person presses Allow. A request that stops halfway or gets no answer expires, and a refused
/// device must wait before it can ask again, so nobody can flood the screen with questions.
/// </summary>
public sealed class PeerPairingDesk(TimeProvider? clock = null)
{
    public static readonly TimeSpan RevealTimeout = TimeSpan.FromSeconds(15);
    public static readonly TimeSpan AnswerTimeout = TimeSpan.FromMinutes(2);
    public static readonly TimeSpan RefusedPause = TimeSpan.FromSeconds(30);
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly object _gate = new();
    private readonly Dictionary<string, DateTimeOffset> _refused = new(StringComparer.Ordinal);
    private Entry? _entry;

    private sealed class Entry
    {
        public required string Id, DeviceId, Name, Platform, Address, Commitment, HostNonce;
        public string? Code, ApiKey;
        public PeerPairingState State = PeerPairingState.Waiting;
        public DateTimeOffset Expires;
    }

    /// <summary>Raised (on any thread) when a request appears, is answered, is cancelled or expires.</summary>
    public event Action? Changed;

    /// <summary>The request to show now: only once its code is known and until it is answered.</summary>
    public PeerPairingRequest? Current
    {
        get
        {
            lock (_gate)
                return Live() is { Code: not null, State: PeerPairingState.Waiting } e
                    ? new(e.Id, e.DeviceId, e.Name, e.Platform, e.Address, e.Code!) : null;
        }
    }

    /// <summary>First message. Null when another device is pairing right now or this one was just refused.</summary>
    public (string Id, string HostNonce)? Start(string deviceId, string name, string platform, string commitment, string address)
    {
        if (!Valid(deviceId, 128) || !Valid(name, 80) || !Valid(platform, 64) || !PeerPairingCode.IsNonce(commitment))
            throw new ArgumentException("Invalid pairing request.");
        (string, string) started;
        lock (_gate)
        {
            var now = _clock.GetUtcNow();
            foreach (var old in _refused.Where(r => r.Value <= now).Select(r => r.Key).ToArray()) _refused.Remove(old);
            if (_refused.ContainsKey(address)) return null;
            if (Live() is { State: PeerPairingState.Waiting } busy && busy.Address != address) return null;
            _entry = new()
            {
                Id = PeerPairingCode.NewNonce(), HostNonce = PeerPairingCode.NewNonce(), Commitment = commitment,
                DeviceId = deviceId, Name = name.Trim(), Platform = platform, Address = address, Expires = now + RevealTimeout
            };
            started = (_entry.Id, _entry.HostNonce);
        }
        Changed?.Invoke();
        return started;
    }

    /// <summary>Second message: the joining device's random value. Now both sides can compute the code.</summary>
    public bool Reveal(string id, string nonce, string hostFingerprint)
    {
        lock (_gate)
        {
            if (Live() is not { Code: null } e || e.Id != id) return false;
            if (!PeerPairingCode.Matches(e.Commitment, nonce)) { _entry = null; return false; }
            e.Code = PeerPairingCode.Compute(hostFingerprint, nonce, e.HostNonce);
            e.Expires = _clock.GetUtcNow() + AnswerTimeout;
        }
        Changed?.Invoke();
        return true;
    }

    /// <summary>Hands the new device key to the waiting device. False when the request is gone.</summary>
    public bool Approve(string id, string apiKey) => Answer(id, PeerPairingState.Approved, apiKey);

    public bool Deny(string id) => Answer(id, PeerPairingState.Denied, null);

    private bool Answer(string id, PeerPairingState state, string? apiKey)
    {
        lock (_gate)
        {
            if (Live() is not { Code: not null, State: PeerPairingState.Waiting } e || e.Id != id) return false;
            e.State = state; e.ApiKey = apiKey;
            e.Expires = _clock.GetUtcNow() + AnswerTimeout;
            if (state == PeerPairingState.Denied) _refused[e.Address] = _clock.GetUtcNow() + RefusedPause;
        }
        Changed?.Invoke();
        return true;
    }

    /// <summary>The joining device asks for the answer. The key is handed out once, then forgotten.</summary>
    public (PeerPairingState State, string? ApiKey) Poll(string id)
    {
        lock (_gate)
        {
            if (Live() is not { } e || e.Id != id) return (PeerPairingState.Unknown, null);
            if (e.State == PeerPairingState.Waiting) return (PeerPairingState.Waiting, null);
            _entry = null;
            return (e.State, e.ApiKey);
        }
    }

    /// <summary>The joining device gave up.</summary>
    public void Cancel(string id)
    {
        lock (_gate) { if (_entry?.Id != id) return; _entry = null; }
        Changed?.Invoke();
    }

    public void Clear()
    {
        lock (_gate) { if (_entry == null) return; _entry = null; }
        Changed?.Invoke();
    }

    private Entry? Live()
    {
        if (_entry != null && _entry.Expires <= _clock.GetUtcNow()) _entry = null;
        return _entry;
    }

    private static bool Valid(string? value, int maximum) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= maximum && !value.Any(char.IsControl);
}
