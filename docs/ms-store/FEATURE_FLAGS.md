# Feature Flags — Plan

**Status: design proposal, not yet implemented.** Nothing in this document exists in the codebase
yet. It's written to be handed off as an implementation plan when you're ready to build it.

## Why

Two separate problems, both solved by the same mechanism:

1. **Don't ship broken things.** WorkOps has grown fast, and not every feature has had the same
   depth of testing — some are solid, some are newer and less battle-tested. Right now there's no
   way to hold a feature back except not merging it, which doesn't work once it's already in a
   release. A flag lets a half-finished feature exist in the codebase, in a release build, fully
   hidden, until it's actually ready.
2. **Free vs. Pro.** Per [`FEATURE_TIERS.md`](FEATURE_TIERS.md), some features should only be
   present in the Pro build. That's a gate of the exact same shape ("is this thing visible right
   now, yes or no") just keyed on a different input (which edition was installed, not how mature
   the code is).

Building one gating mechanism that serves both is less work than building two, and it means a
feature's journey is: **Experimental → Stable-but-Free** or **Experimental → Stable-and-Pro** —
the same on/off switch, just what decides "off" changes over time.

---

## Two kinds of gate, one mechanism

| | Maturity gate | Edition gate |
|---|---|---|
| Question it answers | "Is this feature done enough to show anyone?" | "Did this install include this feature at all?" |
| Who can flip it | You, during development (and optionally adventurous users via an "Experimental Features" settings section) | Nobody, at runtime — fixed by which package was installed |
| Where it's decided | A per-user setting, stored like any other WorkOps setting | A value baked into the binary at publish time |
| Lifecycle | Temporary — every flag here should eventually graduate to "always on" or get deleted with the feature | Permanent, as long as there's a Free tier at all |

Both answer the same question in the end — `IsEnabled(flagKey)` — they just consult different
storage.

---

## Design

### The registry

A single place listing every gate-able feature, similar in spirit to `LinkTypeProvider` (which
already centralizes metadata about every link type in one file rather than scattering it):

```csharp
// WinWork.Core/Services/FeatureFlags.cs
public enum FeatureMaturity { Stable, Beta, Experimental }
public enum FeatureEdition { Free, Pro }   // minimum edition required

public sealed record FeatureFlagDefinition(
    string Key,                 // "Terminals.SplitPanes" — stable, never renamed once shipped
    string DisplayName,         // "Terminal split panes" — shown in the Experimental Features UI
    FeatureMaturity Maturity,
    FeatureEdition MinEdition,
    bool DefaultEnabledWhenExperimental = false);

public static class FeatureFlags
{
    public const string TerminalSplitPanes   = "Terminals.SplitPanes";
    public const string TerminalWorkspaces   = "Terminals.Workspaces";
    public const string Servers              = "Servers";
    public const string AppsAutomation       = "Apps.WorkflowDesigner";
    public const string AiChat               = "Ai.Chat";
    public const string WhiteboardAi         = "Whiteboard.Ai";
    public const string Sync                 = "Sync.RemoteAndHybrid";
    public const string SpreadsheetExport    = "Spreadsheet.Export";
    public const string AnimatedLighting     = "Ui.AnimatedLighting";
    // ... one constant per gated feature, added as needed — see the candidate table below.

    public static IReadOnlyList<FeatureFlagDefinition> All { get; } = new[]
    {
        new FeatureFlagDefinition(TerminalWorkspaces, "Terminal Workspaces", FeatureMaturity.Stable, FeatureEdition.Pro),
        new FeatureFlagDefinition(Servers,            "Server connections",  FeatureMaturity.Stable, FeatureEdition.Pro),
        new FeatureFlagDefinition(AppsAutomation,     "Apps Management",     FeatureMaturity.Stable, FeatureEdition.Pro),
        new FeatureFlagDefinition(Sync,               "Multi-device sync",   FeatureMaturity.Stable, FeatureEdition.Pro),
        // A feature can be BOTH gated by edition AND still maturing — e.g. if split panes
        // launches inside Pro before it's fully hardened:
        new FeatureFlagDefinition(TerminalSplitPanes, "Terminal split panes", FeatureMaturity.Beta, FeatureEdition.Pro),
    };
}
```

### The service

```csharp
// WinWork.Core/Interfaces/IFeatureGateService.cs
public interface IFeatureGateService
{
    bool IsEnabled(string flagKey);
    Task SetExperimentalOverrideAsync(string flagKey, bool enabled);  // dev/advanced-user use only
    bool DeveloperModeEnabled { get; }
}
```

Resolution order inside `IsEnabled`:

1. Unknown key → `true` (fail open; a typo in a flag check should never silently hide a stable,
   unrelated feature — it should be caught in code review or a unit test over `FeatureFlags.All`,
   not by users losing access to something).
2. `MinEdition == Pro` and the running build's edition is `Free` → **`false`, unconditionally.**
   No override, no settings key, nothing a user can flip locally. This is the one gate that has to
   actually hold.
3. `Maturity == Experimental` (or `Beta`, if you want Beta to default off too) → `true` only if
   `DeveloperModeEnabled` **and** the specific flag has been enabled via
   `SetExperimentalOverrideAsync`.
4. Otherwise → `true`.

### Where edition lives — reuse the existing build-metadata pattern

`WinWork.UI.csproj` already has custom MSBuild targets (`GetGitHash`/`SetAssemblyMetadata`) that
stamp `GitCommitHash`/`BuildDate` into `AssemblyMetadata`, read back at runtime for the title-bar
version string. Do the exact same thing for edition — no new build infrastructure needed:

```xml
<!-- WinWork.UI.csproj, alongside the existing metadata target -->
<PropertyGroup>
  <AppEdition Condition="'$(AppEdition)' == ''">Free</AppEdition>
</PropertyGroup>
<ItemGroup>
  <AssemblyMetadata Include="AppEdition" Value="$(AppEdition)" />
</ItemGroup>
```

```powershell
# scripts/publish-msix.ps1, parametrized
param([ValidateSet("Free", "Pro")][string]$Edition = "Free")
# ... -p:AppEdition=$Edition passed through to both the dotnet build and dotnet publish steps
```

Read it back the same way the version string already does (`Assembly.GetEntryAssembly()`'s
`AssemblyMetadataAttribute` collection) — a small `static readonly FeatureEdition CurrentEdition`
computed once at startup in `FeatureGateService`'s constructor.

This also directly produces the two packages `FEATURE_TIERS.md` calls for:
`.\scripts\publish-msix.ps1 -Edition Free` and `.\scripts\publish-msix.ps1 -Edition Pro` — the two
would additionally need distinct `Identity/Name` values in `Package.appxmanifest` (Partner Center
requires each Store listing to have its own package identity), so the manifest's `Identity` block
becomes a small templated piece the script fills in per edition rather than a static file.

### Where maturity overrides live — reuse `ISettingsService`

No new storage mechanism — `SetExperimentalOverrideAsync` is just
`SettingsService.SetSettingAsync($"Features.Experimental.{flagKey}", enabled)`, following the same
dotted-key convention already used throughout (`"Terminal.PowerShellPath"`,
`"WidgetControlBarEnabled"`, etc.). `DeveloperModeEnabled` is one more settings key,
`"DeveloperModeEnabled"`, added to `_defaults` like every other setting.

### UI integration

For hiding a whole menu item, button, or window section, a converter avoids writing a bound
boolean property on every ViewModel that needs one:

```csharp
// WinWork.UI/Converters/FeatureFlagVisibilityConverter.cs
// Usage: Visibility="{Binding Converter={StaticResource FeatureFlagVisibility}, ConverterParameter=Terminals.SplitPanes}"
// The bound value itself is ignored — only ConverterParameter (the flag key) matters — which
// keeps this usable on elements with nothing else to bind to (e.g. a static MenuItem).
public class FeatureFlagVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var gate = ((App)Application.Current).Services.GetRequiredService<IFeatureGateService>();
        return gate.IsEnabled((string)parameter) ? Visibility.Visible : Visibility.Collapsed;
    }
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
```

Concretely, gating this session's new Terminal split-pane commands would mean: the "Split Right" /
"Split Down" `MenuItem`s built in `TerminalWorkspaceWindow.BuildTerminalContextMenu` get wrapped in
`if (_featureGate.IsEnabled(FeatureFlags.TerminalSplitPanes)) { menu.Items.Add(splitRight); ... }`
(that method already builds its menu in code, not XAML, so a plain `if` is more natural there than
a converter), and the `Ctrl+Shift+D`/`E` keyboard handlers in `OnWindowPreviewKeyDown` get the same
guard so the shortcut doesn't silently work while the menu item hiding it suggests it's off.

For a whole **window** or **top-level entry point** (e.g. hiding "Apps Management" entirely in the
Free build) — gate at the point it's launched from (the menu item or dock tile that opens it),
same converter, same pattern, no changes needed inside the window itself.

---

## What this does *not* try to be

Worth being explicit about, so nobody over-builds this later:

- **Not DRM.** The edition gate lives in a local settings/metadata check, not a server-verified
  license. A technically motivated user could patch around it. That's an accepted trade-off for a
  personal productivity tool — the goal is a normal, good-faith paid tier, not copy protection.
  Revisit only if piracy actually turns out to be a real problem in practice.
- **Not a remote-config/experimentation platform.** No A/B testing, no server-pushed flag changes,
  no percentage rollouts. Every flag's value is decided locally, either at publish time (edition)
  or by the user themselves (experimental overrides). If WorkOps ever wants server-driven rollout
  percentages, that's a different, considerably bigger system than what's described here.
- **Not permanent.** A maturity flag that's still `Experimental` a year after the feature shipped
  is a sign the feature should either be finished or removed, not that the flag system needs more
  features. Edition flags are the only ones meant to live indefinitely.

---

## Rollout plan

1. **Foundation** — `IFeatureGateService`, `FeatureFlags` registry, `AppEdition` build metadata,
   `FeatureFlagVisibilityConverter`, DI registration. No behavior change yet — every flag defaults
   to enabled until something is actually gated.
2. **Prove it on one feature** — pick a single real, currently-shipping feature to gate first (a
   good candidate: something you personally consider under-tested today — you're the one who knows
   which features that is, this document only supplies the mechanism). Confirm the on/off path
   actually hides cleanly (no orphaned enabled buttons, no half-visible menu, no exception from
   code that assumed the feature was always present).
3. **Apply the Free/Pro split** from `FEATURE_TIERS.md` — mark each Pro feature's flag with
   `MinEdition = Pro`, in one commit, so the two lists (the doc and the code) never drift apart
   silently.
4. **Parametrize the build** — `publish-msix.ps1 -Edition Free|Pro`, two `Identity/Name` values in
   the manifest, two Partner Center reservations.
5. **Test both editions** — extend [`TESTING.md`](TESTING.md)'s checklist to cover: Free build
   shows no Pro entry points at all (not just disabled ones — actually absent, so there's nothing
   to click on to discover what you're missing until you look at the Store listing), Pro build
   shows everything, an experimental flag toggled on in Developer Mode actually appears.

---

## Candidate flags (starting point, not exhaustive)

| Flag key | Feature | Maturity | Edition |
|---|---|---|---|
| `Terminals.Workspaces` | Multi-tab Terminal Workspace | Stable | Pro |
| `Terminals.SplitPanes` | Split panes within a workspace (this session's work) | Beta — new this round | Pro |
| `Terminals.Appearance` | Color schemes / font / cursor / transparency | Beta — new this round | Pro |
| `Servers` | Saved SSH/RDP Server connections | Stable | Pro |
| `Apps.WorkflowDesigner` | Apps Management automation engine | Stable | Pro |
| `Ai.Chat` | AI chat (BYO key) | Stable | Pro *(see open question in `FEATURE_TIERS.md`)* |
| `Whiteboard.Ai` | Whiteboard AI diagram/summary | Stable | Pro |
| `Sync.RemoteAndHybrid` | Remote Only / Local+Sync storage modes | Stable | Pro |
| `Spreadsheet.Export` | XLSX/PDF export | Stable | Pro |
| `Ui.AnimatedLighting` | Rainbow/breathing window glow effects | Stable | Pro |

Add a row here whenever a new flag is introduced, so this table and `FeatureFlags.All` stay the
single source of truth together.
