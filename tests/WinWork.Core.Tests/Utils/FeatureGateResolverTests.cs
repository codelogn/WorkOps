using WinWork.Core.Utils;
using Xunit;

namespace WinWork.Core.Tests.Utils;

public class FeatureGateResolverTests
{
    private static FeatureFlagDefinition Flag(FeatureMaturity maturity, FeatureEdition minEdition) =>
        new("test.flag", "Test Flag", maturity, minEdition);

    [Theory]
    [InlineData(FeatureEdition.Free, "Basic", "WorkOps Basic")]
    [InlineData(FeatureEdition.Pro, "Pro", "WorkOps Pro")]
    public void DisplayNameAndProductTitle_NameTheEdition(FeatureEdition edition, string name, string title)
    {
        Assert.Equal(name, FeatureGateResolver.GetDisplayName(edition));
        Assert.Equal(title, FeatureGateResolver.GetProductTitle(edition));
    }

    [Fact]
    public void Resolve_UnknownFlag_FailsOpenToEnabled()
    {
        Assert.True(FeatureGateResolver.Resolve(null, FeatureEdition.Free, developerModeEnabled: false, experimentalOverride: null));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [InlineData(null)]
    public void Resolve_StableFreeFlag_AlwaysEnabledRegardlessOfDeveloperModeOrOverride(bool? overrideValue)
    {
        var flag = Flag(FeatureMaturity.Stable, FeatureEdition.Free);

        Assert.True(FeatureGateResolver.Resolve(flag, FeatureEdition.Free, developerModeEnabled: false, overrideValue));
        Assert.True(FeatureGateResolver.Resolve(flag, FeatureEdition.Pro, developerModeEnabled: false, overrideValue));
    }

    [Fact]
    public void Resolve_ProOnlyFlag_DisabledOnFreeEdition_NoOverrideCanBypassIt()
    {
        var flag = Flag(FeatureMaturity.Stable, FeatureEdition.Pro);

        Assert.False(FeatureGateResolver.Resolve(flag, FeatureEdition.Free, developerModeEnabled: false, experimentalOverride: null));
        Assert.False(FeatureGateResolver.Resolve(flag, FeatureEdition.Free, developerModeEnabled: true, experimentalOverride: true));
    }

    [Fact]
    public void Resolve_ProOnlyFlag_EnabledOnProEdition()
    {
        var flag = Flag(FeatureMaturity.Stable, FeatureEdition.Pro);

        Assert.True(FeatureGateResolver.Resolve(flag, FeatureEdition.Pro, developerModeEnabled: false, experimentalOverride: null));
    }

    [Fact]
    public void Resolve_ExperimentalFlag_DisabledByDefault_EvenOnProEdition()
    {
        var flag = Flag(FeatureMaturity.Experimental, FeatureEdition.Free);

        Assert.False(FeatureGateResolver.Resolve(flag, FeatureEdition.Pro, developerModeEnabled: false, experimentalOverride: null));
    }

    [Fact]
    public void Resolve_ExperimentalFlag_DisabledWhenDeveloperModeOnButNoOverride()
    {
        var flag = Flag(FeatureMaturity.Experimental, FeatureEdition.Free);

        Assert.False(FeatureGateResolver.Resolve(flag, FeatureEdition.Free, developerModeEnabled: true, experimentalOverride: null));
        Assert.False(FeatureGateResolver.Resolve(flag, FeatureEdition.Free, developerModeEnabled: true, experimentalOverride: false));
    }

    [Fact]
    public void Resolve_ExperimentalFlag_DisabledWhenOverrideTrueButDeveloperModeOff()
    {
        var flag = Flag(FeatureMaturity.Experimental, FeatureEdition.Free);

        Assert.False(FeatureGateResolver.Resolve(flag, FeatureEdition.Free, developerModeEnabled: false, experimentalOverride: true));
    }

    [Fact]
    public void Resolve_ExperimentalFlag_EnabledOnlyWithDeveloperModeAndOverrideBothTrue()
    {
        var flag = Flag(FeatureMaturity.Experimental, FeatureEdition.Free);

        Assert.True(FeatureGateResolver.Resolve(flag, FeatureEdition.Free, developerModeEnabled: true, experimentalOverride: true));
    }

    [Fact]
    public void Resolve_BetaFlag_FollowsSameRuleAsExperimental()
    {
        var flag = Flag(FeatureMaturity.Beta, FeatureEdition.Free);

        Assert.False(FeatureGateResolver.Resolve(flag, FeatureEdition.Free, developerModeEnabled: false, experimentalOverride: null));
        Assert.True(FeatureGateResolver.Resolve(flag, FeatureEdition.Free, developerModeEnabled: true, experimentalOverride: true));
    }

    [Fact]
    public void Resolve_ExperimentalProFlag_EditionGateAppliesBeforeMaturityGate()
    {
        // Free edition should still be false even with dev mode + override, since Pro-only wins first.
        var flag = Flag(FeatureMaturity.Experimental, FeatureEdition.Pro);

        Assert.False(FeatureGateResolver.Resolve(flag, FeatureEdition.Free, developerModeEnabled: true, experimentalOverride: true));
        // On Pro edition, the maturity gate still applies.
        Assert.False(FeatureGateResolver.Resolve(flag, FeatureEdition.Pro, developerModeEnabled: false, experimentalOverride: null));
        Assert.True(FeatureGateResolver.Resolve(flag, FeatureEdition.Pro, developerModeEnabled: true, experimentalOverride: true));
    }
}
