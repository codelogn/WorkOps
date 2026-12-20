using System.Net;
using System.Security.Cryptography;
using WinWork.Core.PeerSync;

namespace WinWork.Core.Tests.PeerSync;

public sealed class PeerSecurityTests
{
    [Fact]
    public void Generate_RepeatedCalls_UniqueBase64UrlWith256Bits()
    {
        var keys = Enumerable.Range(0, 100).Select(_ => PeerApiKey.Generate()).ToArray();
        Assert.Equal(100, keys.Distinct().Count());
        Assert.All(keys, key =>
        {
            Assert.Matches("^[A-Za-z0-9_-]{43}$", key);
            Assert.Equal(32, Convert.FromBase64String(key.Replace('-', '+').Replace('_', '/') + "=").Length);
        });
    }

    [Fact]
    public void Verify_RightAndWrongKeys_ValidatesHashNotPlaintext()
    {
        var key = PeerApiKey.Generate();
        var hash = PeerApiKey.Hash(key);
        Assert.Equal(64, hash.Length);
        Assert.DoesNotContain(key, hash);
        Assert.True(PeerApiKey.Verify(key, hash));
        Assert.True(PeerApiKey.Verify(key, hash.ToLowerInvariant()));
        Assert.False(PeerApiKey.Verify(key + "a", hash));
        Assert.False(PeerApiKey.Verify(PeerApiKey.Generate(), hash));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", "")]
    [InlineData("key", "not a hash")]
    [InlineData("key", "zzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzz")]
    public void Verify_MalformedInput_ReturnsFalse(string? key, string? hash) =>
        Assert.False(PeerApiKey.Verify(key, hash));

    [Fact]
    public void Verify_OverlongKey_ReturnsFalse() =>
        Assert.False(PeerApiKey.Verify(new string('a', 1025), PeerApiKey.Hash("key")));

    [Fact]
    public void Hash_EmptyKey_Throws() => Assert.Throws<ArgumentException>(() => PeerApiKey.Hash(""));

    [Fact]
    public void Throttle_Failures_BlockOnlyRemoteIpUntilWindowExpires()
    {
        var clock = new ManualClock();
        var limiter = new PeerFailedAttemptThrottle(clock, failureLimit: 2, window: TimeSpan.FromSeconds(10));
        var first = IPAddress.Parse("192.168.1.2");
        var second = IPAddress.Parse("192.168.1.3");
        limiter.RecordFailure(first);
        Assert.True(limiter.IsAllowed(first));
        limiter.RecordFailure(first.MapToIPv6());
        Assert.False(limiter.IsAllowed(first));
        Assert.True(limiter.IsAllowed(second));
        clock.Advance(TimeSpan.FromSeconds(9));
        Assert.False(limiter.IsAllowed(first));
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.True(limiter.IsAllowed(first));
    }

    [Fact]
    public void Throttle_FullTable_DeniesUnknownWithoutEvictingBlockedAddresses()
    {
        var clock = new ManualClock();
        var limiter = new PeerFailedAttemptThrottle(clock, failureLimit: 1, capacity: 1);
        var first = IPAddress.Parse("10.0.0.1");
        var second = IPAddress.Parse("10.0.0.2");
        limiter.RecordFailure(first);
        limiter.RecordFailure(second);
        Assert.False(limiter.IsAllowed(first));
        Assert.False(limiter.IsAllowed(second));
        limiter.RecordSuccess(first);
        Assert.True(limiter.IsAllowed(first));
        Assert.True(limiter.IsAllowed(second));
        limiter.RecordFailure(first);
        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.True(limiter.IsAllowed(second));
    }

    [Fact]
    public void Throttle_ParallelFailures_RemainsBlockedAndThreadSafe()
    {
        var limiter = new PeerFailedAttemptThrottle(failureLimit: 5);
        var address = IPAddress.Parse("10.0.0.2");
        Parallel.For(0, 1000, _ => limiter.RecordFailure(address));
        Assert.False(limiter.IsAllowed(address));
        limiter.RecordSuccess(address);
        Assert.True(limiter.IsAllowed(address));
    }

    [Theory]
    [InlineData(0, 10, 1000)]
    [InlineData(2, 0, 1000)]
    [InlineData(2, 10, 0)]
    public void Throttle_InvalidConfiguration_Throws(int failures, int capacity, int windowMs) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new PeerFailedAttemptThrottle(
            failureLimit: failures, capacity: capacity, window: TimeSpan.FromMilliseconds(windowMs)));

    private sealed class ManualClock : TimeProvider
    {
        private long _ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => _ticks;
        internal void Advance(TimeSpan amount) => _ticks += amount.Ticks;
    }
}
