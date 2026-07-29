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

public enum TerminalCursorStyle
{
    Block = 0,
    Underline = 1,
    Bar = 2
}

/// <summary>
/// Mac-style terminal appearance. Every field is optional: a profile only overrides what its
/// user actually changed, falling back to the workspace default and then the built-in scheme,
/// so an untouched profile serializes to almost nothing.
/// </summary>
public class TerminalAppearanceConfig
{
    /// <summary>Named built-in scheme, e.g. "Pro", "Solarized Dark". See TerminalColorSchemes.</summary>
    [JsonPropertyName("scheme")]
    public string? Scheme { get; set; }

    /// <summary>Hex override of the scheme's background.</summary>
    [JsonPropertyName("background")]
    public string? Background { get; set; }

    /// <summary>Hex override of the scheme's foreground.</summary>
    [JsonPropertyName("foreground")]
    public string? Foreground { get; set; }

    [JsonPropertyName("fontFamily")]
    public string? FontFamily { get; set; }

    [JsonPropertyName("fontSize")]
    public double? FontSize { get; set; }

    /// <summary>Line spacing multiplier, Terminal.app-style.</summary>
    [JsonPropertyName("lineHeight")]
    public double? LineHeight { get; set; }

    /// <summary>Pane background opacity, 0.3–1.0.</summary>
    [JsonPropertyName("opacity")]
    public double? Opacity { get; set; }

    [JsonPropertyName("cursorStyle")]
    public TerminalCursorStyle? CursorStyle { get; set; }

    [JsonPropertyName("cursorBlink")]
    public bool? CursorBlink { get; set; }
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

    /// <summary>Per-profile appearance override. Null means "use the workspace default".</summary>
    [JsonPropertyName("appearance")]
    public TerminalAppearanceConfig? Appearance { get; set; }
}

public class TerminalsConfig
{
    [JsonPropertyName("version")]
    public int Version { get; set; } = 1;

    [JsonPropertyName("maxAutoOpenTabs")]
    public int MaxAutoOpenTabs { get; set; } = 10;

    [JsonPropertyName("profiles")]
    public List<TerminalProfile> Profiles { get; set; } = new();

    /// <summary>Appearance every profile in this workspace falls back to when it has no override.</summary>
    [JsonPropertyName("defaultAppearance")]
    public TerminalAppearanceConfig? DefaultAppearance { get; set; }

    private static readonly JsonSerializerOptions _serializeOptions = new()
    {
        WriteIndented = false,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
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
