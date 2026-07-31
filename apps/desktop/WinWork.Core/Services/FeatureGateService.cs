using System.Collections.Concurrent;
using WinWork.Core.Interfaces;
using WinWork.Core.Utils;

namespace WinWork.Core.Services;

/// <summary>
/// DI-wired <see cref="IFeatureGateService"/>: loads edition (via
/// <see cref="FeatureGateResolver.DetermineCurrentEdition"/>, the same build-time metadata
/// mechanism WinWork.UI.csproj already uses for GitCommitHash/BuildDate) and developer-mode/
/// override settings once at startup, then answers <see cref="IsEnabled"/> purely from that
/// in-memory snapshot via <see cref="FeatureGateResolver"/>.
/// </summary>
public sealed class FeatureGateService : IFeatureGateService
{
    private const string DeveloperModeKey = "DeveloperModeEnabled";
    private static string OverrideKey(string flagKey) => $"Features.Experimental.{flagKey}";

    private readonly ISettingsService _settings;
    private readonly ConcurrentDictionary<string, bool> _overrides = new();

    public FeatureGateService(ISettingsService settings)
    {
        _settings = settings;
        CurrentEdition = FeatureGateResolver.DetermineCurrentEdition();
    }

    public FeatureEdition CurrentEdition { get; }
    public bool DeveloperModeEnabled { get; private set; }

    public async Task InitializeAsync()
    {
        DeveloperModeEnabled = await _settings.GetSettingAsync<bool>(DeveloperModeKey) ?? false;

        foreach (var flag in FeatureFlags.All)
        {
            var value = await _settings.GetSettingAsync<bool>(OverrideKey(flag.Key)) ?? false;
            _overrides[flag.Key] = value;
        }
    }

    public bool IsEnabled(string flagKey)
    {
        var definition = FeatureFlags.All.FirstOrDefault(f => f.Key == flagKey);
        _overrides.TryGetValue(flagKey, out var overrideValue);
        return FeatureGateResolver.Resolve(definition, CurrentEdition, DeveloperModeEnabled, overrideValue);
    }

    public async Task SetDeveloperModeEnabledAsync(bool enabled)
    {
        DeveloperModeEnabled = enabled;
        await _settings.SetSettingAsync(DeveloperModeKey, enabled);
    }

    public async Task SetExperimentalOverrideAsync(string flagKey, bool enabled)
    {
        _overrides[flagKey] = enabled;
        await _settings.SetSettingAsync(OverrideKey(flagKey), enabled);
    }
}
