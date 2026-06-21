using WinWork.Models;

namespace WinWork.Core.Tests.Models;

/// <summary>
/// Tests for ServerConfig JSON serialization round-trips and factory methods.
/// These are pure data tests — no external dependencies.
/// </summary>
public class ServerConfigTests
{
    // ── CreateDefault ────────────────────────────────────────────────────────

    [Fact]
    public void CreateDefault_DefaultsToLinux()
    {
        var config = ServerConfig.CreateDefault();
        Assert.Equal(ServerOS.Linux, config.OS);
    }

    [Fact]
    public void CreateDefault_PortIs22()
    {
        var config = ServerConfig.CreateDefault();
        Assert.Equal(22, config.Port);
    }

    [Fact]
    public void NewServerConfig_DefaultsToLinuxAndOpenSshKey()
    {
        var config = new ServerConfig();
        Assert.Equal(ServerOS.Linux, config.OS);
        Assert.Equal(SshAuthType.OpenSSHKey, config.AuthType);
    }

    // ── ToJson / FromJson round-trip ─────────────────────────────────────────

    [Fact]
    public void RoundTrip_LinuxKeyAuth_PreservesAllFields()
    {
        var original = new ServerConfig
        {
            OS = ServerOS.Linux,
            Host = "192.168.1.10",
            Port = 2222,
            Username = "admin",
            AuthType = SshAuthType.OpenSSHKey,
            KeyPath = @"C:\Users\user\.ssh\id_rsa",
            CredentialKey = "WinWork:server:5:passphrase"
        };

        var restored = ServerConfig.FromJson(original.ToJson())!;

        Assert.Equal(ServerOS.Linux, restored.OS);
        Assert.Equal("192.168.1.10", restored.Host);
        Assert.Equal(2222, restored.Port);
        Assert.Equal("admin", restored.Username);
        Assert.Equal(SshAuthType.OpenSSHKey, restored.AuthType);
        Assert.Equal(@"C:\Users\user\.ssh\id_rsa", restored.KeyPath);
        Assert.Equal("WinWork:server:5:passphrase", restored.CredentialKey);
    }

    [Fact]
    public void RoundTrip_WindowsServer_PreservesAllFields()
    {
        var original = new ServerConfig
        {
            OS = ServerOS.Windows,
            Host = "10.0.0.5",
            Port = 3389,
            Username = "Administrator",
            CredentialKey = "WinWork:server:7:password"
        };

        var restored = ServerConfig.FromJson(original.ToJson())!;

        Assert.Equal(ServerOS.Windows, restored.OS);
        Assert.Equal("10.0.0.5", restored.Host);
        Assert.Equal(3389, restored.Port);
        Assert.Equal("Administrator", restored.Username);
        Assert.Equal("WinWork:server:7:password", restored.CredentialKey);
    }

    [Fact]
    public void RoundTrip_LinuxPasswordAuth_PreservesAuthType()
    {
        var original = new ServerConfig
        {
            OS = ServerOS.Linux,
            Host = "host",
            AuthType = SshAuthType.Password,
            CredentialKey = "key"
        };

        var restored = ServerConfig.FromJson(original.ToJson())!;

        Assert.Equal(SshAuthType.Password, restored.AuthType);
        Assert.Null(restored.KeyPath);
    }

    // ── FromJson edge cases ──────────────────────────────────────────────────

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void FromJson_NullOrWhitespace_ReturnsNull(string? input)
    {
        Assert.Null(ServerConfig.FromJson(input));
    }

    [Fact]
    public void FromJson_InvalidJson_ReturnsNull()
    {
        Assert.Null(ServerConfig.FromJson("{ not valid json !!!"));
    }
}
