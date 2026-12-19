using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using WinWork.Core.Services;
using WinWork.Data;
using WinWork.Models;

namespace WinWork.Core.Tests.Services;

public class StartupUpgradeServiceTests
{
    [Fact]
    public async Task RunPreflightAsync_NewDatabase_NeedsSchemaWork()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "WinWorkUpgradeTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        var dbPath = Path.Combine(tempDir, "winwork.db");

        try
        {
            var options = new DbContextOptionsBuilder<WinWorkDbContext>()
                .UseSqlite($"Data Source={dbPath}")
                .Options;

            await using var context = new WinWorkDbContext(options);

            var settings = new TestSettingsService();
            var service = new StartupUpgradeService(NullLogger<StartupUpgradeService>.Instance);

            var result = await service.RunPreflightAsync(context, settings);

            // A fresh install has no schema yet, so it must be routed through full schema creation.
            Assert.False(result.DatabaseExists);
            Assert.True(result.NeedsSchemaWork);
            Assert.True(result.IntegrityOk);
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task ApplyUpgradeAsync_FreshInstall_CreatesSchemaWithoutThrowing()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "WinWorkUpgradeTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        var dbPath = Path.Combine(tempDir, "winwork.db");

        try
        {
            var options = new DbContextOptionsBuilder<WinWorkDbContext>()
                .UseSqlite($"Data Source={dbPath}")
                .Options;

            var settings = new TestSettingsService();
            var service = new StartupUpgradeService(NullLogger<StartupUpgradeService>.Instance);

            await using (var context = new WinWorkDbContext(options))
            {
                var result = await service.ApplyUpgradeAsync(
                    context, settings, BackupGateChoice.ContinueWithoutBackup, backupPath: null);

                Assert.True(result.Success);
                Assert.False(result.Cancelled);
                Assert.Equal("full", result.DatabaseInitPath);
            }

            // The core AppSettings table must exist after a fresh-install upgrade.
            await using (var verify = new WinWorkDbContext(options))
            {
                Assert.True(await DatabaseConfiguration.AppSettingsTableExistsAsync(verify));
            }
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    private sealed class TestSettingsService : ISettingsService
    {
        private readonly Dictionary<string, string> _values = new();

        public Task<T?> GetSettingAsync<T>(string key) where T : struct
        {
            if (!_values.TryGetValue(key, out var raw))
                return Task.FromResult<T?>(null);
            return Task.FromResult((T?)Convert.ChangeType(raw, typeof(T)));
        }

        public Task<string?> GetSettingAsync(string key) =>
            Task.FromResult(_values.TryGetValue(key, out var v) ? v : null);

        public Task<bool> SetSettingAsync<T>(string key, T value) where T : struct
        {
            _values[key] = value.ToString() ?? "";
            return Task.FromResult(true);
        }

        public Task<bool> SetSettingAsync(string key, string value)
        {
            _values[key] = value;
            return Task.FromResult(true);
        }

        public Task<IEnumerable<AppSettings>> GetAllSettingsAsync() =>
            Task.FromResult<IEnumerable<AppSettings>>(Array.Empty<AppSettings>());

        public Task<bool> ResetToDefaultsAsync() => Task.FromResult(true);
        public Task<string> GetThemeAsync() => Task.FromResult("Dark");
        public Task<bool> SetThemeAsync(string theme) => Task.FromResult(true);
        public Task<string> GetGlobalHotkeyAsync() => Task.FromResult("");
        public Task<bool> SetGlobalHotkeyAsync(string hotkey) => Task.FromResult(true);
        public Task<bool> GetMinimizeToTrayAsync() => Task.FromResult(true);
        public Task<bool> SetMinimizeToTrayAsync(bool minimizeToTray) => Task.FromResult(true);
        public Task<bool> GetStartWithWindowsAsync() => Task.FromResult(false);
        public Task<bool> SetStartWithWindowsAsync(bool startWithWindows) => Task.FromResult(true);
        public Task<bool> GetShowNotificationsAsync() => Task.FromResult(true);
        public Task<bool> SetShowNotificationsAsync(bool showNotifications) => Task.FromResult(true);
        public Task<int> GetDefaultNotificationTypeAsync() => Task.FromResult(1);
        public Task<bool> SetDefaultNotificationTypeAsync(int notificationType) => Task.FromResult(true);
        public Task<string> GetBackgroundColorAsync() => Task.FromResult("#FF2B2D30");
        public Task<bool> SetBackgroundColorAsync(string color) => Task.FromResult(true);
        public Task<int> GetBackgroundOpacityAsync() => Task.FromResult(95);
        public Task<bool> SetBackgroundOpacityAsync(int opacity) => Task.FromResult(true);
        public Task<string> GetTrayMenuBackgroundColorAsync() => Task.FromResult("");
        public Task<bool> SetTrayMenuBackgroundColorAsync(string color) => Task.FromResult(true);
        public Task<int> GetTrayMenuOpacityAsync() => Task.FromResult(95);
        public Task<bool> SetTrayMenuOpacityAsync(int opacity) => Task.FromResult(true);
        public Task<string> GetDropdownBackgroundColorAsync() => Task.FromResult("");
        public Task<bool> SetDropdownBackgroundColorAsync(string color) => Task.FromResult(true);
        public Task<int> GetWebViewOpacityAsync() => Task.FromResult(95);
        public Task<bool> SetWebViewOpacityAsync(int opacity) => Task.FromResult(true);
        public Task<int> GetAiChatOpacityAsync() => Task.FromResult(95);
        public Task<bool> SetAiChatOpacityAsync(int opacity) => Task.FromResult(true);
        public Task<string> GetAiChatBackgroundColorAsync() => Task.FromResult("");
        public Task<bool> SetAiChatBackgroundColorAsync(string color) => Task.FromResult(true);
        public Task<string> GetTerminalPowerShellPathAsync() => Task.FromResult("powershell.exe");
        public Task<bool> SetTerminalPowerShellPathAsync(string path) => Task.FromResult(true);
        public Task<string> GetTerminalGitBashPathAsync() => Task.FromResult("");
        public Task<bool> SetTerminalGitBashPathAsync(string path) => Task.FromResult(true);
        public Task<string> GetTerminalCmdPathAsync() => Task.FromResult("cmd.exe");
        public Task<bool> SetTerminalCmdPathAsync(string path) => Task.FromResult(true);
        public Task<string> GetDefaultTerminalAsync() => Task.FromResult("powershell");
        public Task<bool> SetDefaultTerminalAsync(string terminal) => Task.FromResult(true);
        public Task<bool> GetDesktopSearchWidgetEnabledAsync() => Task.FromResult(false);
        public Task<bool> SetDesktopSearchWidgetEnabledAsync(bool enabled) => Task.FromResult(true);
        public Task<bool> GetDesktopTerminalWidgetEnabledAsync() => Task.FromResult(false);
        public Task<bool> SetDesktopTerminalWidgetEnabledAsync(bool enabled) => Task.FromResult(true);
        public Task<string> GetWidgetModeAsync(string widgetKey) => Task.FromResult("Topmost");
        public Task<bool> SetWidgetModeAsync(string widgetKey, string mode) => Task.FromResult(true);
        public Task<bool> GetWidgetControlBarEnabledAsync() => Task.FromResult(false);
        public Task<bool> SetWidgetControlBarEnabledAsync(bool enabled) => Task.FromResult(true);
        public Task<bool> GetBrowserBodySearchEnabledAsync() => Task.FromResult(false);
        public Task<bool> SetBrowserBodySearchEnabledAsync(bool enabled) => Task.FromResult(true);
        public Task<bool> GetUseCommonWindowStyleAsync() => Task.FromResult(true);
        public Task<bool> SetUseCommonWindowStyleAsync(bool value) => Task.FromResult(true);
        public Task<bool> GetHorizontalDockEnabledAsync() => Task.FromResult(false);
        public Task<bool> SetHorizontalDockEnabledAsync(bool enabled) => Task.FromResult(true);
        public Task<string> GetAnimatedLightingEffectStyleAsync() => Task.FromResult("Off");
        public Task<bool> SetAnimatedLightingEffectStyleAsync(string style) => Task.FromResult(true);
        public Task<string> GetAnimatedLightingEffectColorAsync() => Task.FromResult("#0A84FF");
        public Task<bool> SetAnimatedLightingEffectColorAsync(string color) => Task.FromResult(true);
        public Task<bool> GetAnimatedLightingEffectDimOnUnfocusAsync() => Task.FromResult(true);
        public Task<bool> SetAnimatedLightingEffectDimOnUnfocusAsync(bool value) => Task.FromResult(true);
        public Task<string> GetAnimatedLightingEffectTargetsAsync() => Task.FromResult("DockBar");
        public Task<bool> SetAnimatedLightingEffectTargetsAsync(string targetsCsv) => Task.FromResult(true);
    }
}
