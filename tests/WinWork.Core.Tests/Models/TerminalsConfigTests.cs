using WinWork.Models;

namespace WinWork.Core.Tests.Models;

/// <summary>
/// Tests for TerminalsConfig JSON serialization round-trips and factory methods.
/// These are pure data tests — no external dependencies.
/// </summary>
public class TerminalsConfigTests
{
    // ── CreateDefault ────────────────────────────────────────────────────────

    [Fact]
    public void CreateDefault_ReturnsVersion1()
    {
        var config = TerminalsConfig.CreateDefault();
        Assert.Equal(1, config.Version);
    }

    [Fact]
    public void CreateDefault_HasEmptyProfiles()
    {
        var config = TerminalsConfig.CreateDefault();
        Assert.Empty(config.Profiles);
    }

    [Fact]
    public void CreateDefault_MaxAutoOpenTabsIs10()
    {
        var config = TerminalsConfig.CreateDefault();
        Assert.Equal(10, config.MaxAutoOpenTabs);
    }

    // ── ToJson / FromJson round-trip ─────────────────────────────────────────

    [Fact]
    public void RoundTrip_EmptyConfig_Stable()
    {
        var original = TerminalsConfig.CreateDefault();
        var json = original.ToJson();
        var restored = TerminalsConfig.FromJson(json);

        Assert.NotNull(restored);
        Assert.Equal(original.Version, restored.Version);
        Assert.Equal(original.MaxAutoOpenTabs, restored.MaxAutoOpenTabs);
        Assert.Empty(restored.Profiles);
    }

    [Fact]
    public void RoundTrip_LocalProfile_PreservesAllFields()
    {
        var original = new TerminalsConfig
        {
            Version = 1,
            MaxAutoOpenTabs = 5,
            Profiles =
            {
                new TerminalProfile
                {
                    Id = "abc-123",
                    Name = "My PowerShell",
                    Mode = TerminalProfileMode.Local,
                    Order = 0,
                    StartupCommand = "cd C:\\Projects",
                    Local = new LocalProfileConfig
                    {
                        Shell = LocalShell.PowerShell,
                        StartupDirectory = @"C:\Projects",
                        StartupCommand = "cd C:\\Projects"
                    }
                }
            }
        };

        var restored = TerminalsConfig.FromJson(original.ToJson())!;

        Assert.Single(restored.Profiles);
        var p = restored.Profiles[0];
        Assert.Equal("abc-123", p.Id);
        Assert.Equal("My PowerShell", p.Name);
        Assert.Equal(TerminalProfileMode.Local, p.Mode);
        Assert.Equal(0, p.Order);
        Assert.Equal("cd C:\\Projects", p.StartupCommand);
        Assert.NotNull(p.Local);
        Assert.Equal(LocalShell.PowerShell, p.Local!.Shell);
        Assert.Equal(@"C:\Projects", p.Local.StartupDirectory);
    }

    [Fact]
    public void RoundTrip_SshProfile_PreservesAllFields()
    {
        var original = new TerminalsConfig
        {
            Profiles =
            {
                new TerminalProfile
                {
                    Id = "ssh-001",
                    Name = "Dev Server",
                    Mode = TerminalProfileMode.SSH,
                    Order = 1,
                    CredentialKey = "key-guid-123",
                    Ssh = new SshProfileConfig
                    {
                        Host = "192.168.1.10",
                        Port = 2222,
                        Username = "admin",
                        AuthType = SshAuthType.OpenSSHKey,
                        KeyPath = @"C:\Users\user\.ssh\id_rsa",
                        CredentialKey = "key-guid-123"
                    }
                }
            }
        };

        var restored = TerminalsConfig.FromJson(original.ToJson())!;

        var p = restored.Profiles[0];
        Assert.Equal(TerminalProfileMode.SSH, p.Mode);
        Assert.Equal("key-guid-123", p.CredentialKey);
        Assert.NotNull(p.Ssh);
        Assert.Equal("192.168.1.10", p.Ssh!.Host);
        Assert.Equal(2222, p.Ssh.Port);
        Assert.Equal("admin", p.Ssh.Username);
        Assert.Equal(SshAuthType.OpenSSHKey, p.Ssh.AuthType);
        Assert.Equal(@"C:\Users\user\.ssh\id_rsa", p.Ssh.KeyPath);
    }

    [Fact]
    public void RoundTrip_MultipleProfiles_PreservesOrder()
    {
        var original = TerminalsConfig.CreateDefault();
        for (int i = 0; i < 3; i++)
            original.Profiles.Add(new TerminalProfile { Name = $"Profile {i}", Order = i });

        var restored = TerminalsConfig.FromJson(original.ToJson())!;

        Assert.Equal(3, restored.Profiles.Count);
        Assert.Equal("Profile 0", restored.Profiles[0].Name);
        Assert.Equal("Profile 2", restored.Profiles[2].Name);
    }

    // ── FromJson edge cases ──────────────────────────────────────────────────

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void FromJson_NullOrWhitespace_ReturnsNull(string? input)
    {
        Assert.Null(TerminalsConfig.FromJson(input));
    }

    [Fact]
    public void FromJson_InvalidJson_ReturnsNull()
    {
        Assert.Null(TerminalsConfig.FromJson("{ not valid json !!!"));
    }

    // ── Profile IDs ─────────────────────────────────────────────────────────

    [Fact]
    public void NewProfile_HasNonEmptyId()
    {
        var profile = new TerminalProfile();
        Assert.False(string.IsNullOrEmpty(profile.Id));
    }

    [Fact]
    public void TwoNewProfiles_HaveDifferentIds()
    {
        var a = new TerminalProfile();
        var b = new TerminalProfile();
        Assert.NotEqual(a.Id, b.Id);
    }
}
