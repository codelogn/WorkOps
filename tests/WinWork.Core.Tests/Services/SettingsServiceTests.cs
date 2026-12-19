using Moq;
using WinWork.Core.Services;
using WinWork.Data.Repositories;
using WinWork.Models;

namespace WinWork.Core.Tests.Services;

public class SettingsServiceTests
{
    private readonly Mock<ISettingsRepository> _repo = new(MockBehavior.Loose);
    private readonly SettingsService _sut;

    public SettingsServiceTests()
    {
        // Default: settings not found in repo
        _repo.Setup(r => r.GetValueAsync(It.IsAny<string>())).ReturnsAsync((string?)null);
        _repo.Setup(r => r.GetValueAsync<bool>(It.IsAny<string>())).ReturnsAsync((bool?)null);
        _repo.Setup(r => r.GetValueAsync<int>(It.IsAny<string>())).ReturnsAsync((int?)null);
        _repo.Setup(r => r.SetValueAsync(It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync(true);
        _repo.Setup(r => r.SetValueAsync(It.IsAny<string>(), It.IsAny<bool>())).ReturnsAsync(true);
        _repo.Setup(r => r.SetValueAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(true);
        _sut = new SettingsService(_repo.Object);
    }

    [Fact]
    public async Task GetSettingAsync_TrayHoverMissing_DefaultsToEnabled()
    {
        Assert.Equal("true", await _sut.GetSettingAsync("TrayMenuOpenOnHover"));
        _repo.Verify(r => r.SetValueAsync("TrayMenuOpenOnHover", "true"), Times.Once);
    }

    [Fact]
    public async Task GetSettingAsync_TrayHoverDisabled_PreservesPreference()
    {
        await _sut.SetSettingAsync("TrayMenuOpenOnHover", false);
        Assert.False(await _sut.GetSettingAsync<bool>("TrayMenuOpenOnHover"));
    }

    // ── GetSettingAsync (string) ───────────────────────────────────────────────

    [Fact]
    public async Task GetSettingAsync_ExistingKey_ReturnsValue()
    {
        _repo.Setup(r => r.GetValueAsync("MyKey")).ReturnsAsync("stored_value");
        var result = await _sut.GetSettingAsync("MyKey");
        Assert.Equal("stored_value", result);
    }

    [Fact]
    public async Task GetSettingAsync_MissingKeyWithKnownDefault_SavesAndReturnsDefault()
    {
        // "Theme" has a known default of "Dark"
        _repo.Setup(r => r.GetValueAsync("Theme")).ReturnsAsync((string?)null);
        var result = await _sut.GetSettingAsync("Theme");
        Assert.Equal("Dark", result);
        _repo.Verify(r => r.SetValueAsync("Theme", "Dark"), Times.Once);
    }

    [Fact]
    public async Task GetSettingAsync_WhenSettingsTableMissing_ReturnsDefaultWithoutThrowing()
    {
        // Simulates first launch before schema initialization: the AppSettings table
        // does not exist yet, so loading the cache throws "no such table".
        _repo.Setup(r => r.GetAllAsync())
            .ThrowsAsync(new Exception("SQLite Error 1: 'no such table: AppSettings'."));
        _repo.Setup(r => r.GetValueAsync("Theme")).ReturnsAsync((string?)null);

        var result = await _sut.GetSettingAsync("Theme");

        Assert.Equal("Dark", result);
    }

    [Fact]
    public async Task GetSettingAsync_ReloadsCache_AfterSettingsTableBecomesAvailable()
    {
        // First load fails (table missing → provisional cache); second load succeeds once
        // the schema has been created, and must serve the freshly persisted value.
        _repo.SetupSequence(r => r.GetAllAsync())
            .ThrowsAsync(new Exception("SQLite Error 1: 'no such table: AppSettings'."))
            .ReturnsAsync(new[] { new AppSettings { Key = "Theme", Value = "Light" } });
        _repo.Setup(r => r.GetValueAsync("Theme")).ReturnsAsync((string?)null);

        var first = await _sut.GetSettingAsync("Theme");
        Assert.Equal("Dark", first);

        var second = await _sut.GetSettingAsync("Theme");
        Assert.Equal("Light", second);
    }

    [Fact]
    public async Task GetSettingAsync_UnknownKeyNoDefault_ReturnsNull()
    {
        _repo.Setup(r => r.GetValueAsync("UnknownKey")).ReturnsAsync((string?)null);
        var result = await _sut.GetSettingAsync("UnknownKey");
        Assert.Null(result);
    }

    // ── SetThemeAsync ──────────────────────────────────────────────────────────

    [Theory]
    [InlineData("Dark")]
    [InlineData("Light")]
    [InlineData("Auto")]
    [InlineData("dark")]   // case insensitive
    [InlineData("LIGHT")]
    public async Task SetThemeAsync_ValidTheme_ReturnsTrue(string theme)
    {
        var result = await _sut.SetThemeAsync(theme);
        Assert.True(result);
    }

    [Theory]
    [InlineData("Blue")]
    [InlineData("Neon")]
    [InlineData("invalid")]
    [InlineData("")]
    [InlineData("   ")]
    public async Task SetThemeAsync_InvalidTheme_ReturnsFalse(string theme)
    {
        var result = await _sut.SetThemeAsync(theme);
        Assert.False(result);
    }

    // ── SetGlobalHotkeyAsync ───────────────────────────────────────────────────

    [Theory]
    [InlineData("Ctrl+Alt+L")]
    [InlineData("Ctrl+Shift+S")]
    [InlineData("Alt+F4")]
    [InlineData("Win+R")]
    public async Task SetGlobalHotkeyAsync_WithModifier_ReturnsTrue(string hotkey)
    {
        var result = await _sut.SetGlobalHotkeyAsync(hotkey);
        Assert.True(result);
    }

    [Theory]
    [InlineData("F4")]          // no modifier
    [InlineData("S")]           // no modifier
    [InlineData("")]
    [InlineData("   ")]
    public async Task SetGlobalHotkeyAsync_InvalidHotkey_ReturnsFalse(string hotkey)
    {
        var result = await _sut.SetGlobalHotkeyAsync(hotkey);
        Assert.False(result);
    }

    // ── SetBackgroundOpacityAsync ──────────────────────────────────────────────

    [Theory]
    [InlineData(10)]
    [InlineData(50)]
    [InlineData(95)]
    [InlineData(100)]
    public async Task SetBackgroundOpacityAsync_ValidRange_ReturnsTrue(int opacity)
    {
        var result = await _sut.SetBackgroundOpacityAsync(opacity);
        Assert.True(result);
    }

    [Theory]
    [InlineData(9)]
    [InlineData(0)]
    [InlineData(101)]
    [InlineData(200)]
    public async Task SetBackgroundOpacityAsync_OutOfRange_ReturnsFalse(int opacity)
    {
        var result = await _sut.SetBackgroundOpacityAsync(opacity);
        Assert.False(result);
    }

    // ── SetDefaultNotificationTypeAsync ───────────────────────────────────────

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task SetDefaultNotificationTypeAsync_ValidType_ReturnsTrue(int type)
    {
        var result = await _sut.SetDefaultNotificationTypeAsync(type);
        Assert.True(result);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(-1)]
    public async Task SetDefaultNotificationTypeAsync_InvalidType_ReturnsFalse(int type)
    {
        var result = await _sut.SetDefaultNotificationTypeAsync(type);
        Assert.False(result);
    }

    // ── SetDefaultTerminalAsync ────────────────────────────────────────────────

    [Theory]
    [InlineData("PowerShell")]
    [InlineData("Git Bash")]
    [InlineData("CMD")]
    [InlineData("powershell")]  // case insensitive
    public async Task SetDefaultTerminalAsync_ValidTerminal_ReturnsTrue(string terminal)
    {
        var result = await _sut.SetDefaultTerminalAsync(terminal);
        Assert.True(result);
    }

    [Theory]
    [InlineData("Bash")]
    [InlineData("zsh")]
    [InlineData("")]
    [InlineData("   ")]
    public async Task SetDefaultTerminalAsync_InvalidTerminal_ReturnsFalse(string terminal)
    {
        var result = await _sut.SetDefaultTerminalAsync(terminal);
        Assert.False(result);
    }

    // ── SetSettingAsync validation ─────────────────────────────────────────────

    [Fact]
    public async Task SetSettingAsync_EmptyKey_ReturnsFalse()
    {
        var result = await _sut.SetSettingAsync("", "value");
        Assert.False(result);
    }

    [Fact]
    public async Task SetSettingAsync_WhitespaceKey_ReturnsFalse()
    {
        var result = await _sut.SetSettingAsync("   ", "value");
        Assert.False(result);
    }
}
