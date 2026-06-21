using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WinWork.Models;

public enum TerminalProfileMode
{
    Local = 0,
    SSH = 1,
    /// <summary>Tab connects using a saved Server item's connection details (live reference).</summary>
    ServerRef = 2
}

public enum SshAuthType
{
    OpenSSHKey = 0,
    Password = 1
}

public enum LocalShell
{
    PowerShell = 0,
    Cmd = 1,
    Pwsh = 2,
    Wsl = 3
}

public class LocalProfileConfig
{
    [JsonPropertyName("shell")]
    public LocalShell Shell { get; set; } = LocalShell.PowerShell;

    [JsonPropertyName("startupDirectory")]
    public string? StartupDirectory { get; set; }

    [JsonPropertyName("startupCommand")]
    public string? StartupCommand { get; set; }
}

public class SshProfileConfig
{
    [JsonPropertyName("host")]
    public string Host { get; set; } = string.Empty;

    [JsonPropertyName("port")]
    public int Port { get; set; } = 22;

    [JsonPropertyName("username")]
    public string Username { get; set; } = string.Empty;

    [JsonPropertyName("authType")]
    public SshAuthType AuthType { get; set; } = SshAuthType.OpenSSHKey;

    [JsonPropertyName("keyPath")]
    public string? KeyPath { get; set; }

    [JsonPropertyName("credentialKey")]
    public string? CredentialKey { get; set; }
}

public class TerminalProfile
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = Guid.NewGuid().ToString();

    [JsonPropertyName("name")]
    public string Name { get; set; } = "New Profile";

    [JsonPropertyName("mode")]
    public TerminalProfileMode Mode { get; set; } = TerminalProfileMode.Local;

    [JsonPropertyName("order")]
    public int Order { get; set; }

    [JsonPropertyName("ssh")]
    public SshProfileConfig? Ssh { get; set; }

    [JsonPropertyName("local")]
    public LocalProfileConfig? Local { get; set; }

    /// <summary>When Mode == ServerRef, the Id of the LinkType.Server Link to connect through.</summary>
    [JsonPropertyName("serverLinkId")]
    public int? ServerLinkId { get; set; }

    [JsonPropertyName("startupCommand")]
    public string? StartupCommand { get; set; }

    [JsonPropertyName("credentialKey")]
    public string? CredentialKey { get; set; }
}

public class TerminalsConfig
{
    [JsonPropertyName("version")]
    public int Version { get; set; } = 1;

    [JsonPropertyName("maxAutoOpenTabs")]
    public int MaxAutoOpenTabs { get; set; } = 10;

    [JsonPropertyName("profiles")]
    public List<TerminalProfile> Profiles { get; set; } = new();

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

    public static TerminalsConfig? FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;
        try
        {
            return JsonSerializer.Deserialize<TerminalsConfig>(json, _deserializeOptions);
        }
        catch
        {
            return null;
        }
    }

    public static TerminalsConfig CreateDefault() => new()
    {
        Version = 1,
        MaxAutoOpenTabs = 10,
        Profiles = new List<TerminalProfile>()
    };
}
