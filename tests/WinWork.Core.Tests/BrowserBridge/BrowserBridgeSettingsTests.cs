using Moq;
using WinWork.Core.BrowserBridge;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;
using Xunit;

namespace WinWork.Core.Tests.BrowserBridge;

public class BrowserBridgeSettingsTests
{
    private readonly Dictionary<string, string> _values = new();
    private readonly Mock<ISettingsService> _settings = new();
    private readonly Mock<IBrowserBridgeService> _bridge = new();
    private bool _running;

    public BrowserBridgeSettingsTests()
    {
        _settings.Setup(s => s.GetSettingAsync(It.IsAny<string>()))
                 .ReturnsAsync((string k) => _values.TryGetValue(k, out var v) ? v : null);
        _settings.Setup(s => s.SetSettingAsync(It.IsAny<string>(), It.IsAny<string>()))
                 .ReturnsAsync((string k, string v) => { _values[k] = v; return true; });

        _bridge.SetupGet(b => b.IsRunning).Returns(() => _running);
        _bridge.Setup(b => b.StartAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string?>()))
               .Callback(() => _running = true)
               .Returns(Task.CompletedTask);
        _bridge.Setup(b => b.StopAsync()).Callback(() => _running = false).Returns(Task.CompletedTask);
    }

    [Theory]
    [InlineData("5838", 5838)]
    [InlineData(" 6000 ", 6000)]
    [InlineData("1024", 1024)]
    [InlineData("65535", 65535)]
    [InlineData("1023", BrowserBridgeRules.DefaultPort)]
    [InlineData("70000", BrowserBridgeRules.DefaultPort)]
    [InlineData("abc", BrowserBridgeRules.DefaultPort)]
    [InlineData(null, BrowserBridgeRules.DefaultPort)]
    public void ParsePort_ValidatesRange(string? raw, int expected)
    {
        Assert.Equal(expected, BrowserBridgeSettings.ParsePort(raw));
    }

    [Fact]
    public async Task EnsureApiKeyAsync_GeneratesAndPersistsOnce()
    {
        var first = await BrowserBridgeSettings.EnsureApiKeyAsync(_settings.Object);
        var second = await BrowserBridgeSettings.EnsureApiKeyAsync(_settings.Object);

        Assert.Equal(32, first.Length);
        Assert.Equal(first, second);
        Assert.Equal(first, _values[BrowserBridgeSettings.ApiKeyKey]);
        _settings.Verify(s => s.SetSettingAsync(BrowserBridgeSettings.ApiKeyKey, It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public async Task EnsureApiKeyAsync_ExistingKeyIsTrimmedAndKept()
    {
        _values[BrowserBridgeSettings.ApiKeyKey] = "  existing ";
        Assert.Equal("existing", await BrowserBridgeSettings.EnsureApiKeyAsync(_settings.Object));
    }

    [Fact]
    public async Task RegenerateApiKeyAsync_ReplacesKey()
    {
        _values[BrowserBridgeSettings.ApiKeyKey] = "old";
        var key = await BrowserBridgeSettings.RegenerateApiKeyAsync(_settings.Object);
        Assert.NotEqual("old", key);
        Assert.Equal(key, _values[BrowserBridgeSettings.ApiKeyKey]);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("garbage", true)]
    [InlineData("true", true)]
    [InlineData("False", false)]
    public async Task IsEnabledAsync_DefaultsToOn(string? raw, bool expected)
    {
        if (raw != null) _values[BrowserBridgeSettings.EnabledKey] = raw;
        Assert.Equal(expected, await BrowserBridgeSettings.IsEnabledAsync(_settings.Object));
    }

    [Fact]
    public async Task ApplyAsync_Enabled_StartsWithStoredPortKeyAndFolder()
    {
        _values[BrowserBridgeSettings.PortKey] = "6123";
        _values[BrowserBridgeSettings.ApiKeyKey] = "k";
        _values[BrowserBridgeSettings.DefaultFolderKey] = "Inbox";

        Assert.True(await BrowserBridgeSettings.ApplyAsync(_settings.Object, _bridge.Object));
        _bridge.Verify(b => b.StartAsync(6123, "k", "Inbox"), Times.Once);
    }

    [Fact]
    public async Task ApplyAsync_Disabled_StopsRunningBridge()
    {
        _values[BrowserBridgeSettings.EnabledKey] = "false";
        _running = true;

        Assert.False(await BrowserBridgeSettings.ApplyAsync(_settings.Object, _bridge.Object));
        _bridge.Verify(b => b.StopAsync(), Times.Once);
        _bridge.Verify(b => b.StartAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string?>()), Times.Never);
    }

    [Fact]
    public async Task ApplyAsync_Disabled_NotRunning_DoesNothing()
    {
        _values[BrowserBridgeSettings.EnabledKey] = "false";
        Assert.False(await BrowserBridgeSettings.ApplyAsync(_settings.Object, _bridge.Object));
        _bridge.Verify(b => b.StopAsync(), Times.Never);
    }

    [Fact]
    public async Task ApplyAsync_StartFailure_ReturnsFalseWithoutThrowing()
    {
        _bridge.Setup(b => b.StartAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string?>()))
               .ThrowsAsync(new IOException("port in use"));

        Assert.False(await BrowserBridgeSettings.ApplyAsync(_settings.Object, _bridge.Object));
    }

    [Fact]
    public async Task GetAppearanceAsync_MapsThemeAndBackground()
    {
        _settings.Setup(s => s.GetThemeAsync()).ReturnsAsync("Light");
        _settings.Setup(s => s.GetBackgroundColorAsync()).ReturnsAsync("#FFF5F5F7");

        _settings.Setup(s => s.GetBackgroundOpacityAsync()).ReturnsAsync(63);

        var a = await BrowserBridgeSettings.GetAppearanceAsync(_settings.Object);

        Assert.Equal(new BridgeAppearance("light", "#F5F5F7", "light", 63), a);
    }
}
