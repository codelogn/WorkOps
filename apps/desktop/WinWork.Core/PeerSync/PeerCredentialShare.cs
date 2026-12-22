using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using WinWork.Models;

namespace WinWork.Core.PeerSync;

/// <summary>
/// Opt-in copy of saved server and terminal passwords from a LAN sync host to a paired device.
/// Off unless the host turns on <see cref="SettingKey"/>. The payload travels over the pinned TLS connection
/// and is also sealed with AES-256-GCM under a key derived (HKDF-SHA256) from the pairing API key, so only a
/// device that holds that key can read it. Only credential keys that the host's own Server and Terminal
/// items reference are sent, and a receiving device stores only keys that its own synced items reference.
/// </summary>
public static class PeerCredentialShare
{
    public const string SettingKey = "PeerSync.ShareServerPasswords";
    public const string Route = "/api/peer/credentials";
    public const int MaxEntries = 500;
    private const int MaxSecretLength = 8192;
    private static readonly byte[] Info = Encoding.UTF8.GetBytes("WorkOps peer credentials v1");
    private static readonly string[] Prefixes = ["WinWork:server:", "WinWork:terminal:", "WorkOps:Server:", "WorkOps:Terminal:"];

    /// <summary>Server and terminal password/passphrase keys only; never the LAN pairing key or anything else.</summary>
    public static bool IsShareableKey(string? key) =>
        !string.IsNullOrWhiteSpace(key) && key.Length <= 256 && !key.Any(char.IsControl) &&
        Prefixes.Any(p => key.StartsWith(p, StringComparison.Ordinal));

    /// <summary>Every credential key referenced by Server items and Terminal Workspace SSH profiles.</summary>
    public static IReadOnlyList<string> CollectKeys(IEnumerable<Link> links)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var link in links)
        {
            if (link.Type == LinkType.Server && ServerConfig.FromJson(link.ServerConfigJson)?.CredentialKey is { } serverKey)
                keys.Add(serverKey);
            if (link.Type == LinkType.Terminals && TerminalsConfig.FromJson(link.TerminalsConfigJson) is { } terminals)
                foreach (var profile in terminals.Profiles)
                {
                    if (profile.CredentialKey is { } k) keys.Add(k);
                    if (profile.Ssh?.CredentialKey is { } s) keys.Add(s);
                }
        }
        return keys.Where(IsShareableKey).OrderBy(k => k, StringComparer.Ordinal).ToArray();
    }

    public static string Seal(IReadOnlyDictionary<string, string> secrets, string apiKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);
        if (secrets.Count > MaxEntries) throw new ArgumentException("Too many saved passwords to copy at once.");
        var plain = JsonSerializer.SerializeToUtf8Bytes(secrets);
        var salt = RandomNumberGenerator.GetBytes(16);
        var nonce = RandomNumberGenerator.GetBytes(12);
        var tag = new byte[16];
        var cipher = new byte[plain.Length];
        using (var aes = new AesGcm(DeriveKey(apiKey, salt), tag.Length))
            aes.Encrypt(nonce, plain, cipher, tag, Info);
        CryptographicOperations.ZeroMemory(plain);
        return JsonSerializer.Serialize(new Envelope(1, Convert.ToBase64String(salt), Convert.ToBase64String(nonce),
            Convert.ToBase64String(tag), Convert.ToBase64String(cipher)));
    }

    /// <summary>Opens a sealed payload; throws <see cref="CryptographicException"/> if it was changed or sealed with another key.</summary>
    public static IReadOnlyDictionary<string, string> Open(string sealedJson, string apiKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);
        var envelope = JsonSerializer.Deserialize<Envelope>(sealedJson) ?? throw new InvalidDataException("Empty password payload.");
        if (envelope.v != 1) throw new InvalidDataException("This WorkOps version can't read the other device's password payload.");
        var salt = Convert.FromBase64String(envelope.salt);
        var nonce = Convert.FromBase64String(envelope.nonce);
        var tag = Convert.FromBase64String(envelope.tag);
        var cipher = Convert.FromBase64String(envelope.data);
        if (salt.Length != 16 || nonce.Length != 12 || tag.Length != 16) throw new InvalidDataException("Malformed password payload.");
        var plain = new byte[cipher.Length];
        try
        {
            using (var aes = new AesGcm(DeriveKey(apiKey, salt), tag.Length))
                aes.Decrypt(nonce, cipher, tag, plain, Info);
            var secrets = JsonSerializer.Deserialize<Dictionary<string, string>>(plain) ?? [];
            if (secrets.Count > MaxEntries || secrets.Any(p => !IsShareableKey(p.Key) || p.Value is null || p.Value.Length > MaxSecretLength))
                throw new InvalidDataException("The password payload holds entries WorkOps does not accept.");
            return secrets;
        }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }

    private static byte[] DeriveKey(string apiKey, byte[] salt) =>
        HKDF.DeriveKey(HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(apiKey), 32, salt, Info);

    /// <summary>
    /// What a receiving device keeps: only shareable keys its own items reference. Returns the entries to store
    /// and how many referenced keys the host did not have.
    /// </summary>
    public static (IReadOnlyDictionary<string, string> Store, int Missing) Select(
        IReadOnlyDictionary<string, string> received, IEnumerable<string> localKeys)
    {
        var wanted = localKeys.Where(IsShareableKey).ToHashSet(StringComparer.Ordinal);
        var store = received.Where(p => wanted.Contains(p.Key) && p.Value.Length > 0)
            .ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        return (store, wanted.Count(k => !store.ContainsKey(k)));
    }

    // Lower-case names keep the wire format stable and independent of serializer options.
    private sealed record Envelope(int v, string salt, string nonce, string tag, string data);
}

public sealed record PeerCredentialImportResult(int Copied, int Missing);
