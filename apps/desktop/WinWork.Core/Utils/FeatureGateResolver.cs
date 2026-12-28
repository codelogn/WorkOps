using System.Reflection;
using System.Diagnostics;

namespace WinWork.Core.Utils;

/// <summary>How ready a feature is — separate from, and orthogonal to, which edition carries it.</summary>
public enum FeatureMaturity { Stable, Beta, Experimental }

/// <summary>Which build a feature ships in. Fixed per package at publish time, never user-togglable.</summary>
public enum FeatureEdition { Free, Pro }

/// <summary>One gate-able feature's metadata. See WinWork.Core.Services.FeatureFlags for the registry.</summary>
public sealed record FeatureFlagDefinition(
    string Key,
    string DisplayName,
    FeatureMaturity Maturity,
    FeatureEdition MinEdition);

/// <summary>
/// Pure resolution logic for "is this feature visible right now" — no I/O, no settings, no DI, so
/// every combination of inputs is trivially unit-testable. <c>IFeatureGateService</c> (the DI-wired
/// class in <c>WinWork.Core.Interfaces</c>/<c>Services</c>) owns loading the actual current edition
/// and override values and calling this.
/// </summary>
public static class FeatureGateResolver
{
    /// <param name="definition">Null for an unknown flag key — resolves to enabled (fail-open),
    /// since a typo in a flag check should never silently hide an unrelated, otherwise-stable
    /// feature.</param>
    /// <param name="currentEdition">Which edition this build is.</param>
    /// <param name="developerModeEnabled">Whether the user has turned on the (advanced,
    /// normally-hidden) developer/experimental-features mode.</param>
    /// <param name="experimentalOverride">The user's stored per-flag override, if any — only
    /// consulted for non-Stable flags, and only once developer mode itself is on.</param>
    public static bool Resolve(
        FeatureFlagDefinition? definition,
        FeatureEdition currentEdition,
        bool developerModeEnabled,
        bool? experimentalOverride)
    {
        if (definition == null)
        {
            Trace.WriteLine("FeatureGateResolver warning: unknown feature flag key resolved fail-open.");
            return true;
        }

        // Edition is a hard gate: no override, in either direction, ever bypasses it.
        if (definition.MinEdition == FeatureEdition.Pro && currentEdition == FeatureEdition.Free)
            return false;

        if (definition.Maturity != FeatureMaturity.Stable)
            return developerModeEnabled && experimentalOverride == true;

        return true;
    }

    /// <summary>
    /// The edition name shown to users. The Free build is presented as "Basic"; the enum, the build
    /// property and the publish scripts keep calling it Free.
    /// </summary>
    public static string GetDisplayName(FeatureEdition edition) =>
        edition == FeatureEdition.Pro ? "Pro" : "Basic";

    /// <summary>Product name with the edition, e.g. "WorkOps Pro" — for window titles.</summary>
    public static string GetProductTitle(FeatureEdition edition) => $"WorkOps {GetDisplayName(edition)}";

    /// <summary>
    /// Reads the "AppEdition" build-time metadata off the entry assembly (WinWork.UI.exe) rather
    /// than the executing one, since callers in WinWork.Core would otherwise resolve
    /// GetExecutingAssembly() to WinWork.Core.dll, which never carries the stamp. No DI, no
    /// settings I/O — safe to call before the service container exists (e.g. deciding which
    /// repositories to register in CreateHost()), not just from the DI-wired FeatureGateService.
    /// </summary>
    public static FeatureEdition DetermineCurrentEdition()
    {
        try
        {
            var value = Assembly.GetEntryAssembly()?
                .GetCustomAttributes<AssemblyMetadataAttribute>()
                .FirstOrDefault(a => a.Key == "AppEdition")?.Value;

            if (string.IsNullOrWhiteSpace(value))
                Trace.WriteLine("FeatureGateResolver warning: AppEdition metadata missing; defaulting to Free.");

            return string.Equals(value, "Pro", StringComparison.OrdinalIgnoreCase)
                ? FeatureEdition.Pro
                : FeatureEdition.Free;
        }
        catch
        {
            return FeatureEdition.Free;
        }
    }
}
