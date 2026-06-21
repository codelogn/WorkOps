using Moq;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;
using WinWork.Core.Tests.Helpers;
using WinWork.Models;

namespace WinWork.Core.Tests.Services;

/// <summary>
/// Tests for LinkOpenerService's Server (SSH/RDP) handling. The Windows/RDP branch ultimately
/// spawns mstsc.exe via RdpLauncher.LaunchAsync, so — consistent with this project's convention
/// for process-spawning code (see README) — only the guard clauses reachable before that call
/// are exercised here; RdpLauncher's own argument-building logic has full coverage in
/// RdpLauncherTests. The Linux branch fires an event instead of spawning anything directly, so
/// it's fully covered.
/// </summary>
public class LinkOpenerServiceServerTests
{
    private readonly Mock<ISecretStorage> _secrets = new(MockBehavior.Strict);
    private readonly LinkOpenerService _sut;

    public LinkOpenerServiceServerTests() => _sut = new LinkOpenerService(secrets: _secrets.Object);

    [Fact]
    public void CanOpen_Server_ReturnsTrue()
    {
        Assert.True(_sut.CanOpen(LinkType.Server));
    }

    [Fact]
    public async Task OpenAsync_NoServerConfigJson_ReturnsFalse()
    {
        var link = new LinkBuilder().WithType(LinkType.Server).WithServerConfigJson(null).Build();
        Assert.False(await _sut.OpenAsync(link));
    }

    [Fact]
    public async Task OpenAsync_EmptyHost_ReturnsFalse()
    {
        var config = new ServerConfig { OS = ServerOS.Linux, Host = "" };
        var link = new LinkBuilder().WithType(LinkType.Server).WithServerConfigJson(config.ToJson()).Build();
        Assert.False(await _sut.OpenAsync(link));
    }

    [Fact]
    public async Task OpenAsync_LinuxServer_FiresServerSshOpenRequestedWithMappedProfile()
    {
        var config = new ServerConfig
        {
            OS = ServerOS.Linux,
            Host = "10.0.0.5",
            Port = 2222,
            Username = "admin",
            AuthType = SshAuthType.OpenSSHKey,
            KeyPath = @"C:\keys\id_rsa",
            CredentialKey = "WinWork:server:9:passphrase"
        };
        var link = new LinkBuilder().WithId(9).WithName("Prod Box").WithType(LinkType.Server).WithServerConfigJson(config.ToJson()).Build();

        ServerSshOpenRequestEventArgs? captured = null;
        _sut.ServerSshOpenRequested += (_, e) => captured = e;

        var result = await _sut.OpenAsync(link);

        Assert.True(result);
        Assert.NotNull(captured);
        Assert.Same(link, captured!.Link);
        Assert.Equal(TerminalProfileMode.SSH, captured.Profile.Mode);
        Assert.NotNull(captured.Profile.Ssh);
        Assert.Equal("10.0.0.5", captured.Profile.Ssh!.Host);
        Assert.Equal(2222, captured.Profile.Ssh.Port);
        Assert.Equal("admin", captured.Profile.Ssh.Username);
        Assert.Equal(@"C:\keys\id_rsa", captured.Profile.Ssh.KeyPath);
        Assert.Equal("WinWork:server:9:passphrase", captured.Profile.Ssh.CredentialKey);
    }

    [Fact]
    public async Task OpenAsync_LinuxServer_DoesNotTouchSecretStorage()
    {
        // SSH password/passphrase injection happens inside the in-app terminal control at
        // connect time, not in LinkOpenerService — it should never call into ISecretStorage
        // itself for the Linux path (the Strict mock would throw if it did).
        var config = new ServerConfig { OS = ServerOS.Linux, Host = "host", CredentialKey = "some-key" };
        var link = new LinkBuilder().WithType(LinkType.Server).WithServerConfigJson(config.ToJson()).Build();

        await _sut.OpenAsync(link);
    }
}
