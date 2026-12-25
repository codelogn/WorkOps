using System.Buffers.Binary;
using System.Net.Sockets;
using WinWork.Core.PeerSync;

namespace WinWork.Core.Tests.PeerSync;

/// <summary>The macOS Local Network privacy hint and the Mach-O UUID reader behind it.</summary>
[Collection("PeerSyncLog")]
public sealed class PeerSyncLogLocalNetworkTests : IDisposable
{
    public PeerSyncLogLocalNetworkTests() { PeerSyncLog.Configure(false); PeerSyncLog.Clear(); }
    public void Dispose() { PeerSyncLog.Configure(false); PeerSyncLog.Clear(); }

    private static SocketException NoRoute() => new((int)SocketError.HostUnreachable);
    private static int Hints() => PeerSyncLog.Lines().Count(l => l.Contains("[hint]", StringComparison.Ordinal));

    [Fact]
    public void IsLocalNetworkBlock_HostUnreachableOnMac_IsTrue() =>
        Assert.True(PeerSyncLog.IsLocalNetworkBlock(NoRoute(), isMacOS: true));

    [Fact]
    public void IsLocalNetworkBlock_FindsItInsideOtherExceptions() =>
        Assert.True(PeerSyncLog.IsLocalNetworkBlock(new HttpRequestException("x", NoRoute()), isMacOS: true));

    [Fact]
    public void IsLocalNetworkBlock_OnOtherSystems_IsFalse() =>
        Assert.False(PeerSyncLog.IsLocalNetworkBlock(NoRoute(), isMacOS: false));

    [Fact]
    public void IsLocalNetworkBlock_OtherSocketErrors_IsFalse() =>
        Assert.False(PeerSyncLog.IsLocalNetworkBlock(new SocketException((int)SocketError.ConnectionRefused), isMacOS: true));

    [Fact]
    public void IsLocalNetworkBlock_NotASocketError_IsFalse() =>
        Assert.False(PeerSyncLog.IsLocalNetworkBlock(new IOException("x"), isMacOS: true));

    [Fact]
    public void Error_NoRouteOnMac_AddsTheHintOncePerRun()
    {
        PeerSyncLog.Configure(true);
        PeerSyncLog.Error("check", "192.168.0.127 port 47820", NoRoute(), isMacOS: true);
        PeerSyncLog.Error("check", "192.168.0.127 port 47820", NoRoute(), isMacOS: true);
        Assert.Equal(1, Hints());
        Assert.Contains(PeerSyncLog.Lines(), l => l.Contains("Privacy & Security > Local Network", StringComparison.Ordinal));
        Assert.Equal(2, PeerSyncLog.Lines().Count(l => l.Contains("[check] 192.168.0.127 port 47820 failed: SocketException(HostUnreachable", StringComparison.Ordinal)));
    }

    [Fact]
    public void Error_HintComesBackAfterClear()
    {
        PeerSyncLog.Configure(true);
        PeerSyncLog.Error("find", "scan", NoRoute(), isMacOS: true);
        PeerSyncLog.Clear();
        PeerSyncLog.Error("find", "scan", NoRoute(), isMacOS: true);
        Assert.Equal(1, Hints());
    }

    [Fact]
    public void Error_OnWindows_HasNoHint()
    {
        PeerSyncLog.Configure(true);
        PeerSyncLog.Error("check", "x", NoRoute(), isMacOS: false);
        Assert.Equal(0, Hints());
    }

    [Fact]
    public void Error_WhenOff_KeepsNothingAndHintStaysAvailable()
    {
        PeerSyncLog.Error("check", "x", NoRoute(), isMacOS: true);
        Assert.Empty(PeerSyncLog.Lines());
        PeerSyncLog.Configure(true);
        PeerSyncLog.Error("check", "x", NoRoute(), isMacOS: true);
        Assert.Equal(1, Hints());
    }

    [Fact]
    public void Configure_On_LogsTheProcessPath()
    {
        PeerSyncLog.Configure(true);
        Assert.Contains(PeerSyncLog.Lines(), l => l.Contains(Environment.ProcessPath ?? "§", StringComparison.Ordinal));
    }

    // --- Mach-O UUID reader ---

    private static readonly byte[] Uuid = Enumerable.Range(1, 16).Select(i => (byte)i).ToArray();

    /// <summary>A minimal 64-bit Mach-O: header, one unrelated load command, then LC_UUID.</summary>
    private static byte[] Thin(bool withUuid = true)
    {
        var image = new byte[32 + 16 + 24];
        BinaryPrimitives.WriteUInt32LittleEndian(image, 0xfeedfacf);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(16), withUuid ? 2u : 1u);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(32), 0x2); // LC_SYMTAB-ish filler
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(36), 16);
        if (withUuid)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(48), 0x1b);
            BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(52), 24);
            Uuid.CopyTo(image, 56);
        }
        return image;
    }

    [Fact]
    public void ReadMachOUuid_Thin_ReadsLcUuid() =>
        Assert.Equal("0102030405060708090A0B0C0D0E0F10", PeerSyncLog.ReadMachOUuid(Thin()));

    [Fact]
    public void ReadMachOUuid_Universal_ReadsTheFirstSlice()
    {
        var thin = Thin();
        var fat = new byte[64 + thin.Length];
        BinaryPrimitives.WriteUInt32BigEndian(fat, 0xcafebabe);
        BinaryPrimitives.WriteUInt32BigEndian(fat.AsSpan(4), 1);
        BinaryPrimitives.WriteUInt32BigEndian(fat.AsSpan(16), 64);
        thin.CopyTo(fat, 64);
        Assert.Equal("0102030405060708090A0B0C0D0E0F10", PeerSyncLog.ReadMachOUuid(fat));
    }

    [Fact]
    public void ReadMachOUuid_UniversalWithBadOffset_IsNull()
    {
        var fat = new byte[64];
        BinaryPrimitives.WriteUInt32BigEndian(fat, 0xcafebabe);
        BinaryPrimitives.WriteUInt32BigEndian(fat.AsSpan(16), 999);
        Assert.Null(PeerSyncLog.ReadMachOUuid(fat));
    }

    [Fact]
    public void ReadMachOUuid_NoLcUuid_IsNull() => Assert.Null(PeerSyncLog.ReadMachOUuid(Thin(withUuid: false)));

    [Fact]
    public void ReadMachOUuid_TooShort_IsNull() => Assert.Null(PeerSyncLog.ReadMachOUuid(new byte[10]));

    [Fact]
    public void ReadMachOUuid_NotMachO_IsNull() => Assert.Null(PeerSyncLog.ReadMachOUuid(new byte[64]));

    [Fact]
    public void ReadMachOUuid_TruncatedCommands_IsNull() => Assert.Null(PeerSyncLog.ReadMachOUuid(Thin()[..50]));

    [Fact]
    public void ReadMachOUuid_TruncatedUuid_IsNull() => Assert.Null(PeerSyncLog.ReadMachOUuid(Thin()[..60]));

    [Fact]
    public void ReadMachOUuid_ZeroSizedCommand_IsNull()
    {
        var image = Thin();
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(36), 0);
        Assert.Null(PeerSyncLog.ReadMachOUuid(image));
    }

    [Fact]
    public void ExecutableUuid_MissingOrEmptyPath_IsNull()
    {
        Assert.Null(PeerSyncLog.ExecutableUuid(null));
        Assert.Null(PeerSyncLog.ExecutableUuid(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))));
    }

    [Fact]
    public void ExecutableUuid_ReadsAFile()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        try
        {
            File.WriteAllBytes(path, Thin());
            Assert.Equal("0102030405060708090A0B0C0D0E0F10", PeerSyncLog.ExecutableUuid(path));
        }
        finally { File.Delete(path); }
    }
}
