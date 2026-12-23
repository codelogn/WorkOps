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

## Build from source and install or upgrade

From the repository root on the Mac (Xcode Command Line Tools and a .NET 9 SDK required;
`install.sh` checks both before it starts and lists anything missing):

```sh
bash scripts/mac/install.sh --pull   # update master, build for this Mac, install or upgrade, relaunch
bash scripts/mac/package.sh --pull   # update master and build an installable DMG for this Mac
bash scripts/mac/package.sh --all    # DMGs for both Apple Silicon and Intel
```

Whiteboards need a Node build (Vite needs Node 20.19+ or 22.12+). A system Node that new is
used as is. Otherwise the build downloads Node 22.12.0 from nodejs.org into a temporary folder,
checks it against the SHA-256 pinned in `scripts/mac/lib.sh` and nodejs.org's `SHASUMS256.txt`,
uses it for the whiteboard only (no PATH, profile or Homebrew changes) and deletes it. If the
whiteboard still can't be built, the rest of WorkOps is built and a warning says so.

`install.sh` detects Apple Silicon or Intel and quits a running WorkOps (gracefully, then
SIGTERM after 15 s). It swaps the bundle in `/Applications` and restores the old one if the
swap fails. Your data in `~/Library/Application Support` is untouched. Options: `--skip-build`,
`--no-launch`, `--dest ~/Applications`, `--keep-backup`, `--rid`, `--branch`. `--pull`
only fast-forwards; it stops instead of merging if your branch has diverged.

## Develop / build

Install the .NET 9 SDK and Xcode Command Line Tools (`xcode-select --install`).
On macOS, from the repository root:

```sh
bash scripts/mac/run.sh
dotnet build apps/mac/WorkOps.Mac.sln
bash scripts/mac/build-app.sh osx-arm64
bash scripts/mac/build-dmg.sh osx-x64
```

Source-built SDKs such as Homebrew's `dotnet@9` lack the WindowsDesktop SDK; WinWork.Core
then builds only its portable `net9.0` target, which is all the Mac app needs. When running
`WinWork.Portable.Tests` locally, point `TMPDIR` at a non-symlinked directory (e.g. under
`/private/tmp`), because certificate storage rejects the `/var` → `/private/var` symlink.

Outputs: `artifacts/mac/<rid>/WorkOps.app`, `artifacts/mac/WorkOps-<rid>.dmg`.
No Apple credentials are needed. `--dry-run` after the RID prints the packaging
plan even on Linux. Actual `sips`, `iconutil`, `hdiutil` and codesign require macOS.
The app bundles the .NET runtime; end users do not need the SDK.

## Included

Feature-by-feature comparison with Windows: [docs/mac-parity.md](../../docs/mac-parity.md).
Menu bar sync status, start at login, global search (Cmd+Shift+Space), Keychain server passwords,
Save to WorkOps from Safari and Finder, and sticky note tools:
[docs/mac-menu-bar-and-sharing.md](../../docs/mac-menu-bar-and-sharing.md).

- Every shared item type except Event Automation: the editor has the Windows per-type sections
  (terminal command and shell, SSH/RDP server, terminal workspace sessions, web service request,
  slideshow pages, sticky-note colours, to-do fields, folder-path targets) and keeps fields it does not show.
- Terminal, Terminal Workspace and SSH Server items open in Terminal.app (Settings → Menu bar & data
  → Terminal app takes iTerm, Ghostty, Warp or any .app path). WorkOps writes a one-shot `.command`
  script under `~/Library/Caches/WorkOps/Launch` that deletes itself when it starts; no Automation
  permission is needed. RDP servers open Microsoft's Windows App through an `rdp://` link.
- Whiteboards open in the default browser with the same Excalidraw app as Windows, served by WorkOps
  on 127.0.0.1 with a per-launch token; keep WorkOps open while drawing. `build-app.sh` bundles the
  whiteboard build when npm is available.
- Spreadsheets, notes, sticky notes and web-service responses open in their own windows.
- Library: context menu (rename, cut/copy/paste, duplicate, favorites, copy URL, Show in Finder),
  Favorites and Recently opened views, Cmd shortcuts, Tags, Hot Navs, Times, Import & export
  (WorkOps JSON, Chrome/Edge/Firefox/Safari bookmarks, HTML/CSV) and database backup.

- To-dos: global searchable list with Active/Completed filters and Updated/Name/Due/
  Priority sorting. Add/edit task titles, status, description, local due time, priority
  and interval reminders; complete/reopen and delete with confirmation. Bulk add
  accepts up to 200 newline-separated titles in one transaction (not the Windows
  spreadsheet-style bulk editor). Changes use the shared LinkService and sync normally.
- Notifications: latest 200 history entries, unread filtering/count, mark one/all read,
  delete and confirmed clear. Shared ReminderService runs every 30 seconds while
  WorkOps is open, recording through NotificationService. Its existing interval
  reminders are independent of the due date, can apply to completed items, and
  may fire again after app restart; disable the task’s reminder to stop it.
  Styles 0/1 use macOS `osascript` notifications (allow WorkOps notifications in
  System Settings); style 2 shows a dismissible, 12-second in-app overlay.
  Existing Windows speech style is preserved and falls back to a native notification
  on Mac. macOS Focus/notification permissions may suppress native banners.
- Links: folder navigation, search (including tags/notes), open in the default Mac
  app, add/edit/delete, and comma-separated tags. Deleting a WorkOps folder
  requires confirmation and deletes its child links, never filesystem files.
- Translucent dark windows: the same `BackgroundColor` and `BackgroundOpacity`
  settings as Windows, applied to the background rather than fading the text.
  Avalonia requests AcrylicBlur → Blur → Transparent, with an opaque fallback.
  Settings → Appearance → *Window colors & transparency* mirrors the Windows
  Interface group: a 10–100% transparency slider with a live readout, the
  background color as hex (`#RRGGBB`/`#AARRGGBB`) or from a color picker, eight
  presets and **Reset to default**. Changes preview live on every open window and
  save automatically after a short pause (like the Windows slider); colours are
  stored as `#AARRGGBB`. A colour's own alpha multiplies the transparency. Windows'
  separate tray menu, web view, AI chat and dropdown colours have no Mac
  equivalent (the menu-bar menu is native macOS).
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
does not automatically import a Windows database. LAN sync is configured in Settings → LAN sync.

Windows rich-text XamlPackage notes are shown using their searchable-text preview,
read-only. Editing other fields preserves the original rich payload. New Mac notes
are plain text/Markdown, which the Windows app supports.

The embedded ConPTY terminal, embedded browser (Web View and Slideshow open in the default browser),
workflow automation, AI chat, rules and Event Automation are not in the Mac app; such items stay in the
library and open on Windows. The portable PeerSync protocol and security are unchanged. The Mac host starts only the core-set services, not background Windows
automation, MCP or browser bridge servers.

Keychain (`security` CLI) implements `ISecretStorage`, `say` implements the
`IAppComponent` speech seam, osascript implements `IToastService`; these adapters
store LAN client keys; general credential-management and workflow/TTS UI are not exposed in the core set. The Keychain CLI can prompt for access, and its secret-write
argument exists transiently in the process argument list. A future Security.framework
adapter can remove that CLI limitation before adding credential-management UI.

Spotlight must be enabled/indexed and recently-used metadata must exist. Reads are
best effort (up to 200 candidates from the last week with a five-second scan
budget, plus bounded helper timeouts), not a complete activity history. Missing,
restricted, encrypted or uncheckpointed browser history can be omitted. The app
does not request extra permissions to get around restrictions.

## Local network sync (Mac ↔ Windows)

Step-by-step setup for people using the app: [sync manual](../../docs/user/SYNC_USER_GUIDE.md), also in
**Settings → LAN sync → How to set up LAN sync**. The help topics are the Windows app's files, embedded at build.

1. On **one** Mac or Windows instance, enable **Share on local network** in Settings.
   Save the API key shown once (on Mac it clears after 60 seconds or leaving the tab).
   Sharing is opt-in and restores on next launch. Allow WorkOps local-network/firewall
   access on your trusted private LAN; never forward port 47820 to the internet.
2. On the other instance, leave sharing off and choose **Find devices**. Select
   the host and compare its certificate fingerprint with the sharing device's Settings
   through a trusted channel before entering its API key. Discovery is unauthenticated.
3. Choose **Pair with key**, then **Sync now**. Local edits on either device travel
   both ways. Paired Mac clients automatically sync every 30 seconds while running;
   sharing Mac libraries refresh every 30 seconds to display incoming edits.
4. **Regenerate API key** revokes old client keys: re-pair each client with the new key.
   **Unpair** stops client sync and removes its Keychain credential, retaining local
   data and database identity history. Use a separate/backed-up database for a different
   host; changing hosts on an existing mapped database is intentionally blocked.

Host keys remain **hash-only** in SQLite. Client keys use the Mac Keychain adapter;
TLS certificates are pinned after pairing. LAN-only, non-secret pairing metadata is
stored beside the database in `workops.db.peer.json`. Existing Windows/cloud storage
configuration is not imported or rewritten. Sync errors/conflict counts appear in the
LAN tab; conflicts retain both versions rather than silently overwriting. Choose
**Review conflicts** to compare full host/local payloads, then **Accept host** or
**Keep local**, with confirmation. Keep local queues your version for the next
sync. Host deletions and stale-version errors are handled by the shared conflict
service; sync/refresh and review again after an error. LAN does not support Save
as Copy, and the Mac UI does not expose manual JSON merge or resolve-all. Last-sync time is for this running client's
successful sync, not a persistent audit log of other clients' requests to a host.
See [LAN transport/security limits](../../docs/lan-peer-transport.md).

## Tests and visual proof

```sh
dotnet test tests/WinWork.Portable.Tests/WinWork.Portable.Tests.csproj
dotnet test tests/WorkOps.Mac.Tests/WorkOps.Mac.Tests.csproj
WORKOPS_RENDER_DIR=/tmp/workops-headless dotnet test tests/WorkOps.Mac.Tests/WorkOps.Mac.Tests.csproj
```

The Mac tests run on Linux/macOS, exercising parsers, path helpers, argument
construction, SQLite/real shared services, task/history CRUD, real HTTPS conflict resolution and saves through actual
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
