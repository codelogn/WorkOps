using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace WinWork.Core.PeerSync;

public static class PeerApiKey
{
    public static string Generate() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static string Hash(string apiKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(apiKey)));
    }

    public static bool Verify(string? apiKey, string? storedHash)
    {
        if (string.IsNullOrEmpty(apiKey) || apiKey.Length > 1024 || storedHash?.Length != 64)
            return false;
        if (!storedHash.All(Uri.IsHexDigit))
            return false;
        var expected = Convert.FromHexString(storedHash);
        var actual = SHA256.HashData(Encoding.UTF8.GetBytes(apiKey));
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }
}

/// <summary>
/// A bounded, thread-safe fixed-window failure budget per normalized remote IP.
/// Call IsAllowed before authentication, RecordFailure on a bad key, RecordSuccess on success.
/// A full table denies unknown addresses until a window expires rather than evicting blocked IPs.
/// </summary>
public sealed class PeerFailedAttemptThrottle
{
    private readonly object _gate = new();
    private readonly Dictionary<IPAddress, Attempt> _attempts = new();
    private readonly TimeProvider _clock;
    private readonly int _failureLimit;
    private readonly int _capacity;
    private readonly TimeSpan _window;
    private sealed record Attempt(long Started, int Failures);

    public PeerFailedAttemptThrottle(TimeProvider? timeProvider = null, int failureLimit = 5,
        TimeSpan? window = null, int capacity = 1024)
    {
        _clock = timeProvider ?? TimeProvider.System;
        _window = window ?? TimeSpan.FromMinutes(1);
        if (failureLimit < 1 || capacity < 1 || _window <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(failureLimit));
        _failureLimit = failureLimit;
        _capacity = capacity;
    }

    public bool IsAllowed(IPAddress remoteAddress)
    {
        lock (_gate)
        {
            RemoveExpired();
            return _attempts.TryGetValue(Normalize(remoteAddress), out var attempt)
                ? attempt.Failures < _failureLimit : _attempts.Count < _capacity;
        }
    }

    public void RecordFailure(IPAddress remoteAddress)
    {
        lock (_gate)
        {
            RemoveExpired();
            var address = Normalize(remoteAddress);
            if (_attempts.TryGetValue(address, out var attempt))
                _attempts[address] = attempt with { Failures = Math.Min(_failureLimit, attempt.Failures + 1) };
            else if (_attempts.Count < _capacity)
                _attempts.Add(address, new(_clock.GetTimestamp(), 1));
        }
    }

    public void RecordSuccess(IPAddress remoteAddress)
    {
        lock (_gate) _attempts.Remove(Normalize(remoteAddress));
    }

    private static IPAddress Normalize(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        return address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
    }

    private void RemoveExpired()
    {
        var now = _clock.GetTimestamp();
        foreach (var pair in _attempts.Where(p => _clock.GetElapsedTime(p.Value.Started, now) >= _window).ToArray())
            _attempts.Remove(pair.Key);
    }
}
