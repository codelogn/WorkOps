using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using WinWork.Core.PeerSync;

namespace WinWork.Core.Tests.PeerSync;

public sealed class PeerCertificateTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "workops-peer-tests", Guid.NewGuid().ToString("N"));

    [Theory]
    [InlineData(true, false, X509KeyStorageFlags.UserKeySet)]
    [InlineData(false, false, X509KeyStorageFlags.EphemeralKeySet)]
    [InlineData(false, true, X509KeyStorageFlags.DefaultKeySet)]
    public void StorageFlags_Platform_UsesTlsServerCompatibleKeyLifetime(bool isWindows, bool isMacOS, X509KeyStorageFlags expected)
    {
        var flags = PeerCertificateStore.StorageFlags(isWindows, isMacOS);
        Assert.Equal(expected, flags);
        Assert.False(flags.HasFlag(X509KeyStorageFlags.PersistKeySet));
    }

    [Fact]
    public void LoadOrCreate_Restart_ReusesPrivateCertificateAndFingerprint()
    {
        using var first = new PeerCertificateStore(_directory).LoadOrCreate();
        using var second = new PeerCertificateStore(_directory).LoadOrCreate();
        Assert.True(first.HasPrivateKey);
        Assert.True(second.HasPrivateKey);
        Assert.Equal(first.RawData, second.RawData);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(first.RawData)), PeerCertificatePin.GetFingerprint(first));
        Assert.True(first.NotAfter.ToUniversalTime() > DateTime.UtcNow.AddYears(4));
        Assert.Single(Directory.GetFiles(_directory));
        if (!OperatingSystem.IsWindows())
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite,
                File.GetUnixFileMode(Path.Combine(_directory, "host.pfx")));
    }

    [Fact]
    public void LoadOrCreate_CorruptExistingFile_FailsWithoutRotatingPin()
    {
        Directory.CreateDirectory(_directory);
        var path = Path.Combine(_directory, "host.pfx");
        File.WriteAllText(path, "corrupt");
        Assert.ThrowsAny<CryptographicException>(() => new PeerCertificateStore(_directory).LoadOrCreate());
        Assert.Equal("corrupt", File.ReadAllText(path));
    }

    [Fact]
    public void LoadOrCreate_CertificateWithoutPrivateKey_FailsClosed()
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=test", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var cert = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        using var publicOnly = X509CertificateLoader.LoadCertificate(cert.Export(X509ContentType.Cert));
        Directory.CreateDirectory(_directory);
        File.WriteAllBytes(Path.Combine(_directory, "host.pfx"), publicOnly.Export(X509ContentType.Pfx));
        Assert.Throws<CryptographicException>(() => new PeerCertificateStore(_directory).LoadOrCreate());
    }

    [Fact]
    public void LoadOrCreate_SymbolicLinkDirectory_RefusesRedirectedStorage()
    {
        if (OperatingSystem.IsWindows()) return; // Windows symlinks require developer mode/admin.
        Directory.CreateDirectory(_directory);
        var target = Path.Combine(_directory, "target");
        Directory.CreateDirectory(target);
        var link = Path.Combine(_directory, "link");
        Directory.CreateSymbolicLink(link, target);
        Assert.Throws<IOException>(() => new PeerCertificateStore(link).LoadOrCreate());
    }

    [Fact]
    public void LocalPaths_RelativeDirectory_RejectsCwdDependentStorage() =>
        Assert.Throws<ArgumentException>(() => PeerLocalPaths.GetCertificatePath("relative-directory"));

    [Fact]
    public void Pin_CorrectWrongAndColonFingerprints_StrictMatch()
    {
        using var cert = new PeerCertificateStore(_directory).LoadOrCreate();
        var fingerprint = PeerCertificatePin.GetFingerprint(cert);
        var colon = string.Join(":", Enumerable.Range(0, 32).Select(i => fingerprint.Substring(i * 2, 2))).ToLowerInvariant();
        Assert.True(PeerCertificatePin.Matches(cert, colon));
        Assert.False(PeerCertificatePin.Matches(cert, new string('0', 64)));
        Assert.Throws<ArgumentException>(() => PeerCertificatePin.CreateHandler("invalid"));
        using var handler = PeerCertificatePin.CreateHandler(fingerprint);
        Assert.False(handler.AllowAutoRedirect);
        Assert.False(handler.UseProxy);
        Assert.True(handler.ServerCertificateCustomValidationCallback!(new(), cert, null,
            System.Net.Security.SslPolicyErrors.RemoteCertificateChainErrors));
        Assert.False(handler.ServerCertificateCustomValidationCallback!(new(), null, null,
            System.Net.Security.SslPolicyErrors.RemoteCertificateNotAvailable));
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
    }
}
