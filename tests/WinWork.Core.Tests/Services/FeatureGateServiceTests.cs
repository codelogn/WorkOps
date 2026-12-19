using Moq;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;
using WinWork.Core.Utils;

namespace WinWork.Core.Tests.Services;

public class FeatureGateServiceTests
{
    [Fact]
    public async Task InitializeAsync_LoadsDeveloperModeAndOverrides()
    {
        var settings = new Mock<ISettingsService>();
        settings.Setup(s => s.GetSettingAsync<bool>("DeveloperModeEnabled")).ReturnsAsync(true);

        foreach (var flag in FeatureFlags.All)
        {
            var key = $"Features.Experimental.{flag.Key}";
            settings.Setup(s => s.GetSettingAsync<bool>(key)).ReturnsAsync(flag.Key == FeatureFlags.AppsAutomation);
        }

        var sut = new FeatureGateService(settings.Object);
        await sut.InitializeAsync();

        Assert.True(sut.DeveloperModeEnabled);
        Assert.True(sut.IsEnabled(FeatureFlags.AppsAutomation));
        Assert.False(sut.IsEnabled(FeatureFlags.RemoteApiSync));
    }

    [Fact]
    public async Task SetDeveloperModeEnabledAsync_PersistsSetting()
    {
        var settings = new Mock<ISettingsService>();
        settings.Setup(s => s.SetSettingAsync("DeveloperModeEnabled", true)).ReturnsAsync(true);

        var sut = new FeatureGateService(settings.Object);
        await sut.SetDeveloperModeEnabledAsync(true);

        Assert.True(sut.DeveloperModeEnabled);
        settings.Verify(s => s.SetSettingAsync("DeveloperModeEnabled", true), Times.Once);
    }

    [Fact]
    public async Task SetExperimentalOverrideAsync_PersistsOverrideSetting()
    {
        var settings = new Mock<ISettingsService>();
        settings.Setup(s => s.SetSettingAsync($"Features.Experimental.{FeatureFlags.AppsAutomation}", true))
            .ReturnsAsync(true);

        var sut = new FeatureGateService(settings.Object);
        await sut.SetExperimentalOverrideAsync(FeatureFlags.AppsAutomation, true);

        settings.Verify(s => s.SetSettingAsync($"Features.Experimental.{FeatureFlags.AppsAutomation}", true), Times.Once);
    }

    [Fact]
    public async Task IsEnabled_UnknownFlag_FailsOpenToEnabled()
    {
        var settings = new Mock<ISettingsService>();
        settings.Setup(s => s.GetSettingAsync<bool>("DeveloperModeEnabled")).ReturnsAsync(false);
        foreach (var flag in FeatureFlags.All)
            settings.Setup(s => s.GetSettingAsync<bool>($"Features.Experimental.{flag.Key}")).ReturnsAsync(false);

        var sut = new FeatureGateService(settings.Object);
        await sut.InitializeAsync();

        Assert.True(sut.IsEnabled("Unknown.Flag"));
    }

    [Fact]
    public void Constructor_UsesEditionResolver()
    {
        var settings = new Mock<ISettingsService>();
        var sut = new FeatureGateService(settings.Object);

        Assert.True(sut.CurrentEdition is FeatureEdition.Free or FeatureEdition.Pro);
    }
}
