using System.Text.Json.Serialization;

namespace WinWork.Core.PeerSync;

/// <summary>The entire public hello payload. Never add secrets, status, or database details here.</summary>
public sealed record PeerHello(
    [property: JsonPropertyName("instance_name")] string InstanceName,
    [property: JsonPropertyName("instance_id")] string InstanceId,
    [property: JsonPropertyName("app_version")] string AppVersion,
    [property: JsonPropertyName("platform")] string Platform,
    [property: JsonPropertyName("cert_fingerprint")] string CertFingerprint)
{
    public bool IsValid() =>
        ValidText(InstanceName, 256) && ValidText(InstanceId, 128) && ValidText(AppVersion, 64) &&
        ValidText(Platform, 64) && CertFingerprint is { Length: 64 } && CertFingerprint.All(Uri.IsHexDigit);

    private static bool ValidText(string? value, int maximum) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= maximum && !value.Any(char.IsControl);
}

public sealed record DiscoveredPeer(
    [property: JsonPropertyName("base_url")] string BaseUrl,
    [property: JsonPropertyName("hello")] PeerHello Hello);
