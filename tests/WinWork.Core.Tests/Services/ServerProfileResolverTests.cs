using Moq;
using WinWork.Core.Services;
using WinWork.Core.Tests.Helpers;
using WinWork.Data.Repositories;
using WinWork.Models;

namespace WinWork.Core.Tests.Services;

public class ServerProfileResolverTests
{
    private readonly Mock<ILinkRepository> _repo = new(MockBehavior.Strict);

    // ── ToSshProfileConfig ───────────────────────────────────────────────────

    [Fact]
    public void ToSshProfileConfig_KeyAuth_MapsAllFields()
    {
        var server = new ServerConfig
        {
            OS = ServerOS.Linux,
            Host = "10.0.0.1",
            Port = 2222,
            Username = "admin",
            AuthType = SshAuthType.OpenSSHKey,
            KeyPath = @"C:\keys\id_rsa",
            CredentialKey = "WinWork:server:1:passphrase"
        };

        var ssh = ServerProfileResolver.ToSshProfileConfig(server);

        Assert.Equal("10.0.0.1", ssh.Host);
        Assert.Equal(2222, ssh.Port);
        Assert.Equal("admin", ssh.Username);
        Assert.Equal(SshAuthType.OpenSSHKey, ssh.AuthType);
        Assert.Equal(@"C:\keys\id_rsa", ssh.KeyPath);
        Assert.Equal("WinWork:server:1:passphrase", ssh.CredentialKey);
    }

    [Fact]
    public void ToSshProfileConfig_PasswordAuth_MapsAuthType()
    {
        var server = new ServerConfig { AuthType = SshAuthType.Password, CredentialKey = "key" };
        var ssh = ServerProfileResolver.ToSshProfileConfig(server);
        Assert.Equal(SshAuthType.Password, ssh.AuthType);
        Assert.Equal("key", ssh.CredentialKey);
    }

    // ── ResolveAsync ─────────────────────────────────────────────────────────

    [Fact]
    public async Task ResolveAsync_LocalMode_ReturnsProfileUnchanged()
    {
        var profile = new TerminalProfile { Mode = TerminalProfileMode.Local, Local = new LocalProfileConfig() };
        var result = await ServerProfileResolver.ResolveAsync(profile, _repo.Object);
        Assert.Same(profile, result);
    }

    [Fact]
    public async Task ResolveAsync_SshMode_ReturnsProfileUnchanged()
    {
        var profile = new TerminalProfile { Mode = TerminalProfileMode.SSH, Ssh = new SshProfileConfig { Host = "h" } };
        var result = await ServerProfileResolver.ResolveAsync(profile, _repo.Object);
        Assert.Same(profile, result);
    }

    [Fact]
    public async Task ResolveAsync_ServerRefNoLinkId_Throws()
    {
        var profile = new TerminalProfile { Name = "My tab", Mode = TerminalProfileMode.ServerRef, ServerLinkId = null };
        await Assert.ThrowsAsync<InvalidOperationException>(() => ServerProfileResolver.ResolveAsync(profile, _repo.Object));
    }

    [Fact]
    public async Task ResolveAsync_ServerRefLinkMissing_Throws()
    {
        _repo.Setup(r => r.GetByIdAsync(42)).ReturnsAsync((Link?)null);
        var profile = new TerminalProfile { Name = "My tab", Mode = TerminalProfileMode.ServerRef, ServerLinkId = 42 };

        await Assert.ThrowsAsync<InvalidOperationException>(() => ServerProfileResolver.ResolveAsync(profile, _repo.Object));
    }

    [Fact]
    public async Task ResolveAsync_ServerRefLinkHasNoServerConfig_Throws()
    {
        var link = new LinkBuilder().WithId(42).WithType(LinkType.Server).WithServerConfigJson(null).Build();
        _repo.Setup(r => r.GetByIdAsync(42)).ReturnsAsync(link);
        var profile = new TerminalProfile { Name = "My tab", Mode = TerminalProfileMode.ServerRef, ServerLinkId = 42 };

        await Assert.ThrowsAsync<InvalidOperationException>(() => ServerProfileResolver.ResolveAsync(profile, _repo.Object));
    }

    [Fact]
    public async Task ResolveAsync_ServerRefValid_ReturnsSshProfileWithMappedFields()
    {
        var serverConfig = new ServerConfig
        {
            OS = ServerOS.Linux,
            Host = "10.0.0.9",
            Port = 22,
            Username = "deploy",
            AuthType = SshAuthType.OpenSSHKey,
            KeyPath = @"C:\keys\id_ed25519",
            CredentialKey = "WinWork:server:42:passphrase"
        };
        var link = new LinkBuilder().WithId(42).WithType(LinkType.Server).WithServerConfigJson(serverConfig.ToJson()).Build();
        _repo.Setup(r => r.GetByIdAsync(42)).ReturnsAsync(link);

        var profile = new TerminalProfile { Id = "tab-1", Name = "Prod box", Order = 2, Mode = TerminalProfileMode.ServerRef, ServerLinkId = 42 };
        var resolved = await ServerProfileResolver.ResolveAsync(profile, _repo.Object);

        Assert.Equal(TerminalProfileMode.SSH, resolved.Mode);
        Assert.Equal("tab-1", resolved.Id);
        Assert.Equal("Prod box", resolved.Name);
        Assert.Equal(2, resolved.Order);
        Assert.NotNull(resolved.Ssh);
        Assert.Equal("10.0.0.9", resolved.Ssh!.Host);
        Assert.Equal("deploy", resolved.Ssh.Username);
        Assert.Equal("WinWork:server:42:passphrase", resolved.Ssh.CredentialKey);
    }
}
