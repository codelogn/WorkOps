# Roadmap to Shipping on the Microsoft Store

**Status: recommendation, for your review.** This is my suggested path given everything discussed
across [`FEATURE_TIERS.md`](FEATURE_TIERS.md), [`FEATURE_FLAGS.md`](FEATURE_FLAGS.md), and what's
now actually built (see [Current state](#current-state)).

## The recommendation, in one paragraph

**Ship Free alone first, as a single Store listing. Don't submit Pro at the same time.** Free is,
by construction, the more conservative build — anything not `Stable` maturity or marked `Pro`
edition is already excluded from it, so it's the natural "prove the process works" candidate. Get
one listing through Partner Center review, live, and stable for real users before taking on a
second listing, a second set of screenshots/descriptions to maintain, and the added support
surface of a paid tier. Pro isn't lost work by waiting — it's the same codebase with more flags
flipped on, not a fork, so nothing about shipping Free-first makes Pro harder later.

## Why not ship both at once

- Two Partner Center submissions in parallel means two review cycles, two sets of certification
  feedback to act on, and two things that can go wrong on launch day instead of one.
- A paid tier invites more scrutiny (refunds, entitlement questions, "why did I pay for this")
  than a free utility does — better to take that on once the basic mechanics (does the app even
  install and run correctly as an MSIX for a stranger) are already proven.
- Nothing about `FEATURE_FLAGS.md`'s design requires deciding the final Free/Pro split before the
  first submission — `MinEdition` on a flag is a one-line change, flippable any time after.

## Current state

Already built, as of this session:

- [x] `IFeatureGateService` + `FeatureFlags` registry + `FeatureGateResolver` (tested) — the
  mechanism from `FEATURE_FLAGS.md` is real, not just planned.
- [x] Apps Management hidden (`FeatureFlags.AppsAutomation`, Experimental maturity) — its three UI
  entry points (toolbar, sidebar, dock tile) and the quick-launch dropdown are all collapsed;
  confirmed absent in a real packaged install, not just in theory.
- [x] `AppEdition` build metadata (Free/Pro), read by `FeatureGateService` at startup — confirmed
  correct via a real packaged install's startup log.
- [x] `scripts/publish-msix-free.ps1` and `scripts/publish-msix-pro.ps1` — both produce
  installable, distinctly-identified packages (`WinWork-Free.msix` / `WinWork-Pro.msix`) that can
  be sideloaded side by side (see [`TESTING.md`](TESTING.md)).
- [x] New app icon/logo, with a full MSIX Store tile asset set (all scale variants and taskbar
  `targetsize` variants) generated from `assets/winwork-logo.png`. Both
  `scripts/run_and_publish.ps1` and `publish-msix.ps1` now regenerate these automatically as a
  pre-build step, so a future logo change needs no separate manual script run.
- [x] The AppData-redirection question (`TESTING.md` §4.1) is answered: a packaged install's
  `Environment.SpecialFolder.ApplicationData` resolves to the same `%APPDATA%\Roaming` path as the
  unpackaged build. No data-migration step is needed.
- [x] WebView2 switched to a process-wide `WEBVIEW2_USER_DATA_FOLDER` environment variable instead
  of passing an explicit environment per call (`SharedWebView2Environment` in
  `WinWork.UI/Utils`) — the previous approach conflicted with any window that binds `Source` in
  XAML (whiteboard, App Designer, web-view windows) and broke them under MSIX.
- [x] Rebranded the Store-facing product name to **WorkOps** ("WinWork" was already taken in the
  Store). This is a display-only rebrand: window titles, tray text, context-menu label, dialogs,
  Settings copy, and the MSIX `DisplayName` all say WorkOps now. The database file was renamed to
  `workops.db` (with an automatic one-time rename of any existing `winwork.db` and its WAL/SHM
  sidecars on first run), but the rest of the underlying code stays WinWork-named throughout —
  namespaces, `WinWork.sln`/`.csproj` files, `WinWork.UI.exe`, the `%APPDATA%\WinWork` data folder,
  the mutex/pipe/AUMID/EventLog-source identifiers, Credential Manager target-name prefixes
  (`WinWork:server:...` etc.), and the git repo.
- [ ] Not yet confirmed by hands-on testing: Explorer context menu (`unvirtualizedResources`),
  startup-at-login toggle, and a clean uninstall — `TESTING.md` §4.2/4.3/4.7. These need an actual
  click-through; nothing about them can be verified from a terminal.
- [ ] Not yet confirmed: the WebView2 fix above actually renders the whiteboard/App
  Designer/Slideshow correctly post-fix — the code-level cause is understood and fixed, but no one
  has clicked through it since.
- [ ] Not yet decided: the final Free/Pro feature split (`FEATURE_TIERS.md` is still a draft).

## Sequencing

### Phase A — Harden Free (do this first)

1. **Decide if anything else needs hiding.** Apps Management is gated now because it came up
   explicitly; it's very possibly not the only feature you'd call "not fully tested." Go through
   WorkOps's feature list once with fresh eyes and flag anything else the same way — it's cheap
   (one entry in `FeatureFlags.All`, one `if` at its entry point) and far cheaper than a bad
   Store review calling out a broken button.
2. **Finish the pending MSIX verification** from `TESTING.md`, specifically against the **Free**
   build (`publish-msix-free.ps1`) — existing-data check first, then the rest of the checklist.
3. **Fix anything the verification turns up** (most likely candidate: the AppData-redirection
   migration step, if that check reproduces the problem).

### Phase B — Submit Free

4. Reserve the app name in Partner Center (free, per `FEATURE_TIERS.md`'s research).
5. Patch `Package.appxmanifest`'s `Identity/Publisher` and `Properties/PublisherDisplayName`
   placeholders with the real issued values; patch `Identity/Name` for the Free edition in
   `publish-msix.ps1` similarly.
6. Write the actual Store listing (description, screenshots, category — "Productivity" or
   "Developer tools" both fit) and paste in the [privacy policy](../legal/PRIVACY.md) URL in
   Partner Center.
7. Submit. Address any certification feedback (the `unvirtualizedResources` capability is the one
   most likely to draw a question — have the justification ready, referencing why the Explorer
   context menu needs it).

### Phase C — Let Free breathe

8. Live for a few weeks. Watch for crash reports / reviews. Fix what comes up.
9. This is also the natural point to revisit anything still `Experimental` — either promote it to
   `Stable` (if it held up) or leave it hidden longer.

### Phase D — Decide and ship Pro

10. Finalize `FEATURE_TIERS.md` — confirm which features actually move to `MinEdition = Pro`
    (Terminal Workspaces, Servers, Apps Management once it's stable, Sync, etc.).
11. Flip those flags in `FeatureFlags.All`. Build and sideload-test the **Pro** edition
    specifically — confirm the gated features actually appear there and nowhere in Free.
12. Reserve "WorkOps Pro" as a second Partner Center listing, submit.

## What this deliberately leaves for later

- The `windows.fileExplorerContextMenus` + `IExplorerCommand` COM rework (the more "correct"
  long-term fix for the Explorer context menu, vs. today's `unvirtualizedResources` capability) —
  only worth doing if the restricted-capability approach actually causes certification friction.
- ARM64 packages.
- A user-facing "Experimental Features" settings panel for `IFeatureGateService`'s developer-mode
  overrides — right now, enabling an Experimental flag requires directly setting the underlying
  setting (there's no UI toggle for it yet). Worth building once there's a second Experimental
  flag and internal testing on it becomes a recurring need, rather than a one-off.
- In-app purchase as an alternative to two listings, if the two-listing maintenance burden turns
  out to be more than expected.
