using WinWork.Core.Utils;

namespace WinWork.Core.Interfaces;

/// <summary>
/// Answers "is this feature visible right now" for both reasons a feature can be hidden: it isn't
/// ready yet (maturity), or this build's edition doesn't include it (Free vs Pro). See
/// docs/ms-store/FEATURE_FLAGS.md for the design.
///
/// <see cref="IsEnabled"/> is synchronous and safe to call from UI code (click handlers, XAML
/// converters) — <see cref="InitializeAsync"/> loads the settings-backed state once at startup so
/// later lookups never need to await anything.
/// </summary>
public interface IFeatureGateService
{
    FeatureEdition CurrentEdition { get; }

    /// <summary>Loads developer-mode and per-flag overrides from settings. Call once at startup.</summary>
    Task InitializeAsync();

    bool IsEnabled(string flagKey);

    bool DeveloperModeEnabled { get; }
    Task SetDeveloperModeEnabledAsync(bool enabled);

    /// <summary>Only takes effect for non-Stable flags, and only while developer mode is on.</summary>
    Task SetExperimentalOverrideAsync(string flagKey, bool enabled);
}
