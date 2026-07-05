using WinWork.Core.Services;

namespace WinWork.Core.Tests.Services;

/// <summary>
/// Branch coverage for the pure tray-menu cache-validity helper
/// <see cref="HotNavsTrayService.IsMenuCacheValid"/>.
/// </summary>
public class HotNavsTrayMenuCacheTests
{
    private static readonly DateTime Now = new(2026, 7, 3, 12, 0, 0);
    private static readonly TimeSpan Ttl = TimeSpan.FromSeconds(60);

    private static bool Check(
        bool hasCachedMenu = true,
        bool invalidated = false,
        DateTime? builtAt = null,
        string cachedColor = "#2B2D30",
        string currentColor = "#2B2D30",
        int cachedOpacity = 95,
        int currentOpacity = 95)
    {
        return HotNavsTrayService.IsMenuCacheValid(
            hasCachedMenu, invalidated,
            builtAt ?? Now.AddSeconds(-10), Now, Ttl,
            cachedColor, currentColor, cachedOpacity, currentOpacity);
    }

    [Fact]
    public void FreshCacheWithSameSettings_IsValid()
    {
        Assert.True(Check());
    }

    [Fact]
    public void NoCachedMenu_IsInvalid()
    {
        Assert.False(Check(hasCachedMenu: false));
    }

    [Fact]
    public void InvalidatedByDataChange_IsInvalid()
    {
        Assert.False(Check(invalidated: true));
    }

    [Fact]
    public void OlderThanTtl_IsInvalid()
    {
        Assert.False(Check(builtAt: Now - Ttl));
    }

    [Fact]
    public void JustUnderTtl_IsValid()
    {
        Assert.True(Check(builtAt: Now - Ttl + TimeSpan.FromMilliseconds(1)));
    }

    [Fact]
    public void ColorChanged_IsInvalid()
    {
        Assert.False(Check(currentColor: "#000000"));
    }

    [Fact]
    public void OpacityChanged_IsInvalid()
    {
        Assert.False(Check(currentOpacity: 80));
    }
}
