using System.Security.Cryptography;
using System.Text;

namespace WinWork.Core.PeerSync;

/// <summary>
/// The six digits both devices show while pairing ("numeric comparison", as in Bluetooth pairing).
/// The code depends on the TLS certificate the joining device actually saw, so a device in the middle, which must
/// present its own certificate, makes the two screens differ. The joining device commits to its random value before
/// it learns the other one, so nobody can try values until the codes happen to match: one guess in a million.
/// </summary>
public static class PeerPairingCode
{
    public static string NewNonce() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    public static bool IsNonce(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);

    /// <summary>What the joining device sends first; it reveals the random value itself only afterwards.</summary>
    public static string Commit(string nonce) => Hash("workops-pair-commit", nonce.ToUpperInvariant());

    public static bool Matches(string commitment, string nonce) => IsNonce(commitment) && IsNonce(nonce) &&
        CryptographicOperations.FixedTimeEquals(Convert.FromHexString(commitment), Convert.FromHexString(Commit(nonce)));

    /// <summary>Six digits, always with leading zeros.</summary>
    public static string Compute(string hostFingerprint, string joinNonce, string hostNonce)
    {
        var hash = Convert.FromHexString(Hash("workops-pair-code", PeerCertificatePin.Normalize(hostFingerprint),
            joinNonce.ToUpperInvariant(), hostNonce.ToUpperInvariant()));
        return (BitConverter.ToUInt64(hash, 0) % 1_000_000).ToString("D6");
    }

    /// <summary>"123 456", easier to compare across two screens.</summary>
    public static string Display(string code) => code.Length == 6 ? code[..3] + " " + code[3..] : code;

    private static string Hash(params string[] parts) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', parts))));
}
