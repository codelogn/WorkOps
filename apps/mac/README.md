# WorkOps for macOS (first core-set version)

Avalonia **11.3.24** (latest stable 11.x on NuGet when this was built), .NET 9.
Native Apple Silicon (`osx-arm64`) and Intel (`osx-x64`) distributions.
The separate `WorkOps.Mac.sln` keeps Windows' existing `WinWork.sln` unchanged.

## Install an unsigned-distribution build

1. Download the artifact for your Mac from the PR's **Build and Release** workflow.
   Unzip the artifact, open the DMG and drag **WorkOps.app** to **Applications**.
2. The app is **ad-hoc signed, not Developer ID signed or notarized**. On first
   launch use Finder **right-click → Open → Open**. Depending on the macOS version
   and security policy, you may also need **System Settings → Privacy & Security →
   Open Anyway** after the first attempt. Do not disable Gatekeeper system-wide.
3. A managed Mac may prohibit unsigned apps. This version does not bypass that policy.

## Develop / build

Install the .NET 9 SDK and Xcode Command Line Tools (`xcode-select --install`).
On macOS, from the repository root:

```sh
bash scripts/mac/run.sh
dotnet build apps/mac/WorkOps.Mac.sln
bash scripts/mac/build-app.sh osx-arm64
bash scripts/mac/build-dmg.sh osx-x64
```

Outputs: `artifacts/mac/<rid>/WorkOps.app`, `artifacts/mac/WorkOps-<rid>.dmg`.
No Apple credentials are needed. `--dry-run` after the RID prints the packaging
plan even on Linux. Actual `sips`, `iconutil`, `hdiutil` and codesign require macOS.
The app bundles the .NET runtime; end users do not need the SDK.

## Included

- Links: folder navigation, search (including tags/notes), open in the default Mac
  app, add/edit/delete, and comma-separated tags. Deleting a WorkOps folder
  requires confirmation and deletes its child links, never filesystem files.
- Translucent dark windows: the same `BackgroundColor` and `BackgroundOpacity`
  settings as Windows, applied to the background rather than fading the text.
  Avalonia requests AcrylicBlur → Blur → Transparent, with an opaque fallback.
- Native menu-bar icon: Hot Nav folder trees (lazy, bounded directory scans),
  quick launch, Quick Note, show and quit. Add a local Hot Nav folder in Settings.
  Existing Windows paths appear disabled when unavailable on the Mac.
  Native macOS menus open on **click**; the Windows hover flyout is not native.
- Floating, resizable Quick Notes with expand/collapse and an unsaved draft retained
  when hidden. Every **Save new note** calls the shared `QuickNoteService`, creating
  another searchable sticky note under the root **Quick Notes** folder.
- Configurable Carbon global shortcut, default **Cmd+Option+N**. No Accessibility
  permission/event tap is used. Shortcut conflicts produce an error without
  replacing the old working shortcut. Carbon uses ANSI physical key positions:
  non-US layouts may show a different glyph; function keys may be reserved by macOS.
- Seven-day weather including today, min/max and condition symbols, via the shared
  Open-Meteo service and cache. Choose a city/unit in Settings. Weather requests
  disclose the chosen city to Open-Meteo; otherwise no cloud service is required.
- Recent files/apps from Spotlight `kMDItemLastUsedDate`. Recent websites are read
  from Chrome/Edge History snapshots **only** if `RecentItems.IncludeWebsites` is
  enabled (default false). No Safari/Full Disk Access request. No recent history is
  persisted in WorkOps, logged or sent over the network.

Closing the main window hides it when the menu-bar icon is enabled; use the icon
to reopen or quit. With the icon disabled, closing the main window quits the app.
Weather and recent widgets can be shown manually or enabled at launch in Settings.

## Shared data and deliberate limits

Database: `Environment.GetFolderPath(ApplicationData)/WorkOps/workops.db` —
on macOS, `~/Library/Application Support/WorkOps/workops.db`. It uses the same
`WinWork.Data` EF model and `EnsureSchemaUpdatesAsync`, with no EF migrations.
Keep backups before replacing or copying an existing database. This first version
does not automatically import a Windows database or configure LAN sync.

Windows rich-text XamlPackage notes are shown using their searchable-text preview,
read-only. Editing other fields preserves the original rich payload. New Mac notes
are plain text/Markdown, which the Windows app supports.

Terminal/ConPTY, Windows automation, whiteboard, spreadsheets, embedded browser,
and sync UI are hidden, not shown as non-working controls. No PeerSync files are
changed. The Mac host starts only the core-set services, not background Windows
automation, MCP or browser bridge servers.

Keychain (`security` CLI) implements `ISecretStorage`, `say` implements the
`IAppComponent` speech seam, osascript implements `IToastService`; these adapters
are available for future features but credentials and workflow/TTS UI are not
exposed in the core set. The Keychain CLI can prompt for access, and its secret-write
argument exists transiently in the process argument list. A future Security.framework
adapter can remove that CLI limitation before adding credential-management UI.

Spotlight must be enabled/indexed and recently-used metadata must exist. Reads are
best effort (up to 200 candidates from the last week with a five-second scan
budget, plus bounded helper timeouts), not a complete activity history. Missing,
restricted, encrypted or uncheckpointed browser history can be omitted. The app
does not request extra permissions to get around restrictions.

## Tests and visual proof

```sh
dotnet test tests/WinWork.Portable.Tests/WinWork.Portable.Tests.csproj
dotnet test tests/WorkOps.Mac.Tests/WorkOps.Mac.Tests.csproj
WORKOPS_RENDER_DIR=/tmp/workops-headless dotnet test tests/WorkOps.Mac.Tests/WorkOps.Mac.Tests.csproj
```

The Mac tests run on Linux/macOS, exercising parsers, path helpers, argument
construction, SQLite/real shared services and a Quick Note save through an actual
Avalonia button. Avalonia.Headless renders the actual app windows with fixture
data: these are **headless renders, not macOS runtime screenshots**. They do not
prove native blur, Carbon hotkey delivery, menu behavior, Keychain permissions,
notification authorization, Spotlight results or Gatekeeper first launch.

macos-latest CI runs the tests and packages both architectures, verifies ad-hoc
signatures and uploads DMGs plus headless renders. Human testing on real Intel
and Apple Silicon Macs is still needed before calling this production-ready.

## Visual direction

This is a daily-use app surface, not a landing page. The Windows app's existing
dark material (`#2B2D30`), blue action (`#0A84FF`) and muted text/blue menu accents
are the reference, alongside native macOS click-menu behavior. The operating loop
is library → search/open → edit; scratch notes and widgets stay in separate
windows. The sidebar exposes only the core set. Typography uses the packaged Inter
fallback, 12/13/14/15/17/24/26 px; 12 px spacing and 24–28 px window insets keep
forms and lists aligned. No marketing or unrelated workspace branding is added.
