using System.Text.Json;
using System.Text.Json.Serialization;

namespace WinWork.Models;

public enum ServerOS
{
    Linux = 0,
    Windows = 1
}

/// <summary>
/// Connection configuration for a Server link: SSH (Linux) or RDP (Windows).
/// </summary>
public class ServerConfig
{
    [JsonPropertyName("os")]
    public ServerOS OS { get; set; } = ServerOS.Linux;

    [JsonPropertyName("host")]
    public string Host { get; set; } = string.Empty;

    [JsonPropertyName("port")]
    public int Port { get; set; } = 22;

    [JsonPropertyName("username")]
    public string Username { get; set; } = string.Empty;

    /// <summary>Linux only.</summary>
    [JsonPropertyName("authType")]
    public SshAuthType AuthType { get; set; } = SshAuthType.OpenSSHKey;

    /// <summary>Linux only — path to an existing key file; the key itself is never copied.</summary>
    [JsonPropertyName("keyPath")]
    public string? KeyPath { get; set; }

    /// <summary>ISecretStorage key referencing the stored password or SSH key passphrase.</summary>
    [JsonPropertyName("credentialKey")]
    public string? CredentialKey { get; set; }

    private static readonly JsonSerializerOptions _serializeOptions = new()
    {
        WriteIndented = false,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private static readonly JsonSerializerOptions _deserializeOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public string ToJson() => JsonSerializer.Serialize(this, _serializeOptions);

    public static ServerConfig? FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;
        try
        {
            return JsonSerializer.Deserialize<ServerConfig>(json, _deserializeOptions);
        }
        catch
        {
            return null;
        }
    }

    public static ServerConfig CreateDefault() => new()
    {
        OS = ServerOS.Linux,
        Port = 22
    };
}
