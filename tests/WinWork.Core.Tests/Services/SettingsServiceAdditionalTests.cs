using Moq;
using WinWork.Core.Services;
using WinWork.Data.Repositories;

namespace WinWork.Core.Tests.Services;

/// <summary>
/// Covers color, opacity, terminal path, and boolean settings that are not tested in SettingsServiceTests.
/// </summary>
public class SettingsServiceAdditionalTests
{
    private readonly Mock<ISettingsRepository> _repo = new(MockBehavior.Loose);
    private readonly SettingsService _sut;

    public SettingsServiceAdditionalTests()
    {
        _repo.Setup(r => r.GetValueAsync(It.IsAny<string>())).ReturnsAsync((string?)null);
        _repo.Setup(r => r.GetValueAsync<bool>(It.IsAny<string>())).ReturnsAsync((bool?)null);
        _repo.Setup(r => r.GetValueAsync<int>(It.IsAny<string>())).ReturnsAsync((int?)null);
        _repo.Setup(r => r.SetValueAsync(It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync(true);
        _repo.Setup(r => r.SetValueAsync(It.IsAny<string>(), It.IsAny<bool>())).ReturnsAsync(true);
        _repo.Setup(r => r.SetValueAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(true);
        _sut = new SettingsService(_repo.Object);
    }

    // ── SetBackgroundColorAsync ───────────────────────────────────────────────

    [Theory]
    [InlineData("#FF2B2D30")]   // 8-char with alpha
    [InlineData("#FFFFFF")]     // 6-char
    [InlineData("#abc123")]     // lowercase hex
    [InlineData("FFFFFF")]      // no leading # — regex allows it via #? optional
    public async Task SetBackgroundColorAsync_ValidHexColor_ReturnsTrue(string color)
    {
        var result = await _sut.SetBackgroundColorAsync(color);
        Assert.True(result);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("red")]
    [InlineData("#GGGGGG")]   // invalid hex chars
    public async Task SetBackgroundColorAsync_InvalidColor_ReturnsFalse(string color)
    {
        var result = await _sut.SetBackgroundColorAsync(color);
        Assert.False(result);
    }

    [Fact]
    public async Task GetBackgroundOpacityAsync_FreeEditionNotStored_Returns80()
    {
        _repo.Setup(r => r.GetValueAsync<int>("BackgroundOpacity")).ReturnsAsync((int?)null);

        var result = await _sut.GetBackgroundOpacityAsync();

        Assert.Equal(80, result);
        _repo.Verify(r => r.SetValueAsync("BackgroundOpacity", "80"), Times.Once);
    }

    [Fact]
    public async Task GetBackgroundOpacityAsync_ProEditionNotStored_Returns95()
    {
        _repo.Setup(r => r.GetValueAsync<int>("BackgroundOpacity")).ReturnsAsync((int?)null);
        var sut = new SettingsService(_repo.Object, WinWork.Core.Utils.FeatureEdition.Pro);

        var result = await sut.GetBackgroundOpacityAsync();

        Assert.Equal(95, result);
        _repo.Verify(r => r.SetValueAsync("BackgroundOpacity", "95"), Times.Once);
    }

    // ── SetTrayMenuOpacityAsync ───────────────────────────────────────────────

    [Theory]
    [InlineData(50)]
    [InlineData(100)]
    [InlineData(75)]
    public async Task SetTrayMenuOpacityAsync_ValidRange_ReturnsTrue(int opacity)
    {
        var result = await _sut.SetTrayMenuOpacityAsync(opacity);
        Assert.True(result);
    }

    [Theory]
    [InlineData(49)]
    [InlineData(101)]
    [InlineData(0)]
    public async Task SetTrayMenuOpacityAsync_OutOfRange_ReturnsFalse(int opacity)
    {
        var result = await _sut.SetTrayMenuOpacityAsync(opacity);
        Assert.False(result);
    }

    // ── SetWebViewOpacityAsync ────────────────────────────────────────────────

    [Theory]
    [InlineData(20)]
    [InlineData(100)]
    [InlineData(60)]
    public async Task SetWebViewOpacityAsync_ValidRange_ReturnsTrue(int opacity)
    {
        var result = await _sut.SetWebViewOpacityAsync(opacity);
        Assert.True(result);
    }

    [Theory]
    [InlineData(19)]
    [InlineData(101)]
    public async Task SetWebViewOpacityAsync_OutOfRange_ReturnsFalse(int opacity)
    {
        var result = await _sut.SetWebViewOpacityAsync(opacity);
        Assert.False(result);
    }

    // ── SetAiChatOpacityAsync ─────────────────────────────────────────────────

    [Theory]
    [InlineData(20)]
    [InlineData(100)]
    [InlineData(75)]
    public async Task SetAiChatOpacityAsync_ValidRange_ReturnsTrue(int opacity)
    {
        var result = await _sut.SetAiChatOpacityAsync(opacity);
        Assert.True(result);
    }

    [Theory]
    [InlineData(19)]
    [InlineData(101)]
    public async Task SetAiChatOpacityAsync_OutOfRange_ReturnsFalse(int opacity)
    {
        var result = await _sut.SetAiChatOpacityAsync(opacity);
        Assert.False(result);
    }

    // ── SetDefaultTerminalAsync ───────────────────────────────────────────────

    [Theory]
    [InlineData("PowerShell")]
    [InlineData("Git Bash")]
    [InlineData("CMD")]
    [InlineData("powershell")]   // case insensitive
    public async Task SetDefaultTerminalAsync_ValidTerminal_ReturnsTrue(string terminal)
    {
        var result = await _sut.SetDefaultTerminalAsync(terminal);
        Assert.True(result);
    }

    [Theory]
    [InlineData("bash")]
    [InlineData("zsh")]
    [InlineData("")]
    public async Task SetDefaultTerminalAsync_InvalidTerminal_ReturnsFalse(string terminal)
    {
        var result = await _sut.SetDefaultTerminalAsync(terminal);
        Assert.False(result);
    }

    // ── SetShowNotificationsAsync ─────────────────────────────────────────────

    [Fact]
    public async Task SetShowNotificationsAsync_True_SavesTrue()
    {
        var result = await _sut.SetShowNotificationsAsync(true);
        Assert.True(result);
        _repo.Verify(r => r.SetValueAsync("ShowNotifications", true), Times.Once);
    }

    [Fact]
    public async Task SetShowNotificationsAsync_False_SavesFalse()
    {
        var result = await _sut.SetShowNotificationsAsync(false);
        Assert.True(result);
        _repo.Verify(r => r.SetValueAsync("ShowNotifications", false), Times.Once);
    }

    // ── Desktop widget settings ───────────────────────────────────────────────

    [Fact]
    public async Task GetDesktopSearchWidgetEnabledAsync_NotStored_ReturnsFalse()
    {
        _repo.Setup(r => r.GetValueAsync<bool>("DesktopSearchWidgetEnabled")).ReturnsAsync((bool?)null);
        Assert.False(await _sut.GetDesktopSearchWidgetEnabledAsync());
    }

    [Fact]
    public async Task SetDesktopSearchWidgetEnabledAsync_SavesTrue()
    {
        var result = await _sut.SetDesktopSearchWidgetEnabledAsync(true);
        Assert.True(result);
        _repo.Verify(r => r.SetValueAsync("DesktopSearchWidgetEnabled", true), Times.Once);
    }

    [Fact]
    public async Task GetDesktopTerminalWidgetEnabledAsync_NotStored_ReturnsFalse()
    {
        _repo.Setup(r => r.GetValueAsync<bool>("DesktopTerminalWidgetEnabled")).ReturnsAsync((bool?)null);
        Assert.False(await _sut.GetDesktopTerminalWidgetEnabledAsync());
    }

    [Fact]
    public async Task SetDesktopTerminalWidgetEnabledAsync_SavesTrue()
    {
        var result = await _sut.SetDesktopTerminalWidgetEnabledAsync(true);
        Assert.True(result);
        _repo.Verify(r => r.SetValueAsync("DesktopTerminalWidgetEnabled", true), Times.Once);
    }

    // ── Dropdown background color settings ────────────────────────────────────

    [Fact]
    public async Task GetDropdownBackgroundColorAsync_NotStored_ReturnsDefault()
    {
        _repo.Setup(r => r.GetValueAsync("DropdownBackgroundColor")).ReturnsAsync((string?)null);
        Assert.Equal("#E6000000", await _sut.GetDropdownBackgroundColorAsync());
    }

    [Fact]
    public async Task GetDropdownBackgroundColorAsync_Stored_ReturnsValue()
    {
        _repo.Setup(r => r.GetValueAsync("DropdownBackgroundColor")).ReturnsAsync("#112233");
        Assert.Equal("#112233", await _sut.GetDropdownBackgroundColorAsync());
    }

    [Theory]
    [InlineData("#FFFFFF")]
    [InlineData("ABCDEF")]
    [InlineData("#12345678")]
    public async Task SetDropdownBackgroundColorAsync_ValidColor_ReturnsTrue(string color)
    {
        Assert.True(await _sut.SetDropdownBackgroundColorAsync(color));
    }

    [Theory]
    [InlineData("")]
    [InlineData("red")]
    [InlineData("#GGHHHH")]
    public async Task SetDropdownBackgroundColorAsync_InvalidColor_ReturnsFalse(string color)
    {
        Assert.False(await _sut.SetDropdownBackgroundColorAsync(color));
    }

    // ── Tray menu background color settings ──────────────────────────────────

    [Fact]
    public async Task GetTrayMenuBackgroundColorAsync_NotStored_ReturnsDefault()
    {
        _repo.Setup(r => r.GetValueAsync("TrayMenuBackgroundColor")).ReturnsAsync((string?)null);
        Assert.Equal("#1E1E1E", await _sut.GetTrayMenuBackgroundColorAsync());
    }

    [Fact]
    public async Task GetTrayMenuBackgroundColorAsync_Stored_ReturnsValue()
    {
        _repo.Setup(r => r.GetValueAsync("TrayMenuBackgroundColor")).ReturnsAsync("#654321");
        Assert.Equal("#654321", await _sut.GetTrayMenuBackgroundColorAsync());
    }

    [Theory]
    [InlineData("#010203")]
    [InlineData("ABCDEF")]
    public async Task SetTrayMenuBackgroundColorAsync_ValidColor_ReturnsTrue(string color)
    {
        Assert.True(await _sut.SetTrayMenuBackgroundColorAsync(color));
    }

    [Theory]
    [InlineData("")]
    [InlineData("blue")]
    [InlineData("#ZZZZZZ")]
    public async Task SetTrayMenuBackgroundColorAsync_InvalidColor_ReturnsFalse(string color)
    {
        Assert.False(await _sut.SetTrayMenuBackgroundColorAsync(color));
    }

    // ── Tray / minimize defaults ───────────────────────────────────────────────

    [Fact]
    public async Task GetMinimizeToTrayAsync_NotStored_ReturnsDefaultTrue()
    {
        _repo.Setup(r => r.GetValueAsync<bool>("MinimizeToTray")).ReturnsAsync((bool?)null);
        Assert.True(await _sut.GetMinimizeToTrayAsync());
    }

    // ── GetThemeAsync ─────────────────────────────────────────────────────────

    [Fact]
    public async Task GetThemeAsync_Stored_ReturnsStoredValue()
    {
        _repo.Setup(r => r.GetValueAsync("Theme")).ReturnsAsync("Light");
        Assert.Equal("Light", await _sut.GetThemeAsync());
    }

    [Fact]
    public async Task GetThemeAsync_NotStored_ReturnsDefaultDark()
    {
        Assert.Equal("Dark", await _sut.GetThemeAsync());
    }

    // ── GetGlobalHotkeyAsync ──────────────────────────────────────────────────

    [Fact]
    public async Task GetGlobalHotkeyAsync_Stored_ReturnsStoredValue()
    {
        _repo.Setup(r => r.GetValueAsync("GlobalHotkey")).ReturnsAsync("Ctrl+Shift+W");
        Assert.Equal("Ctrl+Shift+W", await _sut.GetGlobalHotkeyAsync());
    }

    [Fact]
    public async Task GetGlobalHotkeyAsync_NotStored_ReturnsDefault()
    {
        Assert.Equal("Ctrl+Alt+L", await _sut.GetGlobalHotkeyAsync());
    }

    // ── SetGlobalHotkeyAsync additional cases ─────────────────────────────────

    [Theory]
    [InlineData("Ctrl+L")]
    [InlineData("Alt+F4")]
    [InlineData("Shift+D")]
    [InlineData("Win+X")]
    public async Task SetGlobalHotkeyAsync_ValidHotkeys_ReturnsTrue(string hotkey)
    {
        Assert.True(await _sut.SetGlobalHotkeyAsync(hotkey));
    }

    [Theory]
    [InlineData("L")]        // no modifier
    [InlineData("F4")]
    [InlineData("")]
    [InlineData("   ")]
    public async Task SetGlobalHotkeyAsync_NoModifier_ReturnsFalse(string hotkey)
    {
        Assert.False(await _sut.SetGlobalHotkeyAsync(hotkey));
    }

    // ── SetBackgroundOpacityAsync boundary cases ──────────────────────────────

    [Theory]
    [InlineData(10)]
    [InlineData(100)]
    [InlineData(50)]
    public async Task SetBackgroundOpacityAsync_WithinBounds_ReturnsTrue(int opacity)
    {
        Assert.True(await _sut.SetBackgroundOpacityAsync(opacity));
    }

    [Theory]
    [InlineData(9)]
    [InlineData(101)]
    public async Task SetBackgroundOpacityAsync_OutOfBounds_ReturnsFalse(int opacity)
    {
        Assert.False(await _sut.SetBackgroundOpacityAsync(opacity));
    }

    // ── SetMinimizeToTrayAsync ────────────────────────────────────────────────

    [Fact]
    public async Task SetMinimizeToTrayAsync_True_SavesAndReturnsTrue()
    {
        var result = await _sut.SetMinimizeToTrayAsync(true);
        Assert.True(result);
        _repo.Verify(r => r.SetValueAsync("MinimizeToTray", true), Times.Once);
    }

    // ── ResetToDefaultsAsync ──────────────────────────────────────────────────

    [Fact]
    public async Task ResetToDefaultsAsync_SavesKnownDefaults()
    {
        await _sut.ResetToDefaultsAsync();
        _repo.Verify(r => r.SetValueAsync("Theme", "Dark"), Times.AtLeastOnce);
        _repo.Verify(r => r.SetValueAsync("GlobalHotkey", "Ctrl+Alt+L"), Times.AtLeastOnce);
    }

    // ── Terminal path settings (key: "Terminal.PowerShellPath") ───────────────

    [Fact]
    public async Task SetTerminalPowerShellPathAsync_ValidPath_UsesCorrectKey()
    {
        var path = @"C:\pwsh.exe";
        var result = await _sut.SetTerminalPowerShellPathAsync(path);
        Assert.True(result);
        _repo.Verify(r => r.SetValueAsync("Terminal.PowerShellPath", path), Times.Once);
    }

    [Fact]
    public async Task GetTerminalPowerShellPathAsync_Stored_ReturnsStoredValue()
    {
        _repo.Setup(r => r.GetValueAsync("Terminal.PowerShellPath")).ReturnsAsync(@"C:\pwsh.exe");
        Assert.Equal(@"C:\pwsh.exe", await _sut.GetTerminalPowerShellPathAsync());
    }

    [Fact]
    public async Task GetTerminalPowerShellPathAsync_NotStored_ReturnsDefaultExecutable()
    {
        // default is "powershell.exe" when no stored value
        Assert.Equal("powershell.exe", await _sut.GetTerminalPowerShellPathAsync());
    }

    // ── SetDefaultNotificationTypeAsync ──────────────────────────────────────

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task SetDefaultNotificationTypeAsync_ValidTypes_ReturnsTrue(int type)
    {
        Assert.True(await _sut.SetDefaultNotificationTypeAsync(type));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(-1)]
    public async Task SetDefaultNotificationTypeAsync_InvalidTypes_ReturnsFalse(int type)
    {
        Assert.False(await _sut.SetDefaultNotificationTypeAsync(type));
    }
}
