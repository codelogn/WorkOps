using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace WinWork.Core.PeerSync;

/// <summary>Private profile storage; never accepts a caller-controlled relative filename.</summary>
public static class PeerLocalPaths
{
    public static string GetDefaultDirectory()
    {
        var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(root))
            throw new IOException("Local application data is unavailable.");
        return Path.Combine(root, "WorkOps", "PeerSync");
    }

    public static string GetCertificatePath(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        if (!Path.IsPathFullyQualified(directory))
            throw new ArgumentException("Peer certificate directory must be an absolute local profile path.", nameof(directory));
        directory = Path.GetFullPath(directory);
        if (OperatingSystem.IsWindows() && directory.StartsWith(@"\\", StringComparison.Ordinal))
            throw new ArgumentException("Peer certificates must be stored on a local disk, not a network share.", nameof(directory));
        for (var current = new DirectoryInfo(directory); current != null; current = current.Parent)
            if (current.Exists && (current.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Peer certificate storage must not contain symbolic links or reparse points.");
        Directory.CreateDirectory(directory);
        // Do not follow a redirected profile subdirectory to an attacker-selected certificate.
        for (var current = new DirectoryInfo(directory); current != null; current = current.Parent)
            if ((current.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Peer certificate storage must not contain symbolic links or reparse points.");
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var path = Path.Combine(directory, "host.pfx");
        if (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Peer certificate storage must not be a symbolic link.");
        return path;
    }
}

/// <summary>
/// Only call when hosting is enabled. Invalid/missing-key/expired existing files fail closed:
/// silently replacing a certificate would invalidate every client's saved pin.
/// </summary>
public sealed class PeerCertificateStore(string directory)
{
    public X509Certificate2 LoadOrCreate()
    {
        var path = PeerLocalPaths.GetCertificatePath(directory);
        if (File.Exists(path))
            return Load(path);

        using var rsa = RSA.Create(3072);
        var request = new CertificateRequest("CN=WorkOps LAN Peer", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(
            new OidCollection { new("1.3.6.1.5.5.7.3.1") }, true));
        var san = new SubjectAlternativeNameBuilder();
        san.AddDnsName("localhost");
        san.AddIpAddress(System.Net.IPAddress.Loopback);
        request.CertificateExtensions.Add(san.Build());
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddYears(5));
        var bytes = certificate.Export(X509ContentType.Pfx);
        var temp = Path.Combine(Path.GetDirectoryName(path)!, $".host-{Guid.NewGuid():N}.tmp");
        try
        {
            var options = new FileStreamOptions
            {
                Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None
            };
            if (!OperatingSystem.IsWindows())
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            using (var stream = new FileStream(temp, options))
            {
                stream.Write(bytes);
                stream.Flush(true);
            }
            try { File.Move(temp, path, overwrite: false); }
            catch (IOException) when (File.Exists(path)) { /* Another first-enable won the race. */ }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
            if (File.Exists(temp)) File.Delete(temp);
        }
        return Load(path);
    }

    // Schannel cannot use an ephemeral private-key import for TLS server credentials.
    // UserKeySet lets Windows materialize the key for Schannel for the certificate's
    // lifetime; omitting PersistKeySet leaves cleanup to certificate disposal.
    // Apple's keychain backend does not support EphemeralKeySet. DefaultKeySet
    // creates a temporary keychain import managed by certificate disposal.
    // Linux supports a truly ephemeral key, so keep it off disk there.
    internal static X509KeyStorageFlags StorageFlags(bool isWindows, bool isMacOS = false) =>
        isWindows ? X509KeyStorageFlags.UserKeySet :
        isMacOS ? X509KeyStorageFlags.DefaultKeySet : X509KeyStorageFlags.EphemeralKeySet;

    private static X509Certificate2 Load(string path)
    {
        // Re-check after creation/races; the profile directory must be trusted by the local user.
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Peer certificate file must not be a symbolic link.");
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        var cert = X509CertificateLoader.LoadPkcs12FromFile(path, null, StorageFlags(OperatingSystem.IsWindows(), OperatingSystem.IsMacOS()));
        if (!cert.HasPrivateKey || cert.NotAfter.ToUniversalTime() <= DateTime.UtcNow ||
            cert.NotBefore.ToUniversalTime() > DateTime.UtcNow)
        {
            cert.Dispose();
            throw new CryptographicException("The saved peer certificate is invalid or expired. Explicit re-pairing is required.");
        }
        return cert;
    }
}

public sealed class PeerCertificateChangedException() : AuthenticationException(
    "The peer certificate changed. Connection refused; verify the host and explicitly pair again.");

public static class PeerCertificatePin
{
    public static string GetFingerprint(X509Certificate2 certificate) =>
        Convert.ToHexString(SHA256.HashData(certificate.RawData));

    public static string Normalize(string fingerprint)
    {
        ArgumentNullException.ThrowIfNull(fingerprint);
        var value = fingerprint.Replace(":", "", StringComparison.Ordinal).ToUpperInvariant();
        if (value.Length != 64 || !value.All(Uri.IsHexDigit))
            throw new ArgumentException("Expected a SHA-256 certificate fingerprint (64 hex digits).", nameof(fingerprint));
        return value;
    }

    public static bool Matches(X509Certificate2 certificate, string expectedFingerprint) =>
        CryptographicOperations.FixedTimeEquals(SHA256.HashData(certificate.RawData),
            Convert.FromHexString(Normalize(expectedFingerprint)));

    public static HttpClientHandler CreateHandler(string expectedFingerprint)
    {
        var normalized = Normalize(expectedFingerprint);
        return new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseProxy = false,
            CheckCertificateRevocationList = false,
            ServerCertificateCustomValidationCallback = (_, cert, _, _) =>
                cert != null && (Matches(cert, normalized) ? true : throw new PeerCertificateChangedException())
        };
    }

    internal static Uri ValidateBaseUrl(string baseUrl)
    {
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
            uri.UserInfo.Length != 0 || uri.AbsolutePath != "/" || uri.Query.Length != 0 || uri.Fragment.Length != 0)
            throw new ArgumentException("A peer URL must be an HTTPS origin without credentials, path, query or fragment.", nameof(baseUrl));
        return uri;
    }
}
