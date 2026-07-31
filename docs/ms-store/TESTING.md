# MSIX Sideload Testing — Step by Step

How to build, install, and verify a Microsoft Store (MSIX) build of WorkOps locally, before it
ever reaches Partner Center. This is the same package format the Store will ingest — sideloading
it is the closest you can get to "what a Store install looks like" without submitting anything.

See [`../deployment/RELEASE.md`](../deployment/RELEASE.md#10-microsoft-store-msix-packaging) for the short version and
the Store publishing plan for the full architecture/rationale behind each check below.

---

## Prerequisites

- Windows 11 (recommended — some checks, like the Mica backdrop, are Windows 11-only; Windows 10
  1809+ is the packaging floor but gets a degraded experience on a couple of unrelated features).
- Windows 10/11 SDK installed (ships with Visual Studio; otherwise grab it from
  [the standalone installer](https://developer.microsoft.com/windows/downloads/windows-sdk/)).
  `scripts/publish-msix.ps1` looks for `makeappx.exe`/`signtool.exe` under
  `Windows Kits\10\bin\<version>\x64\` and fails with a clear message if it can't find them.
- A PowerShell window you explicitly launched **as Administrator**. Two of the steps below need
  it, and a scripted `Start-Process -Verb RunAs` triggering the UAC prompt for you is *not* a
  reliable substitute — see [Known Issues](#known-issues-hit-while-building-this) below.

---

## Step 1 — Build and sign the package

```powershell
powershell -ExecutionPolicy Bypass -File scripts\publish-msix-free.ps1
# or: scripts\publish-msix-pro.ps1
```

Both are thin wrappers around `scripts\publish-msix.ps1 -Edition Free|Pro`. Each edition gets its
own package `Identity/Name` (`CodeLogn.WinWork.Free` / `CodeLogn.WinWork.Pro`, dev placeholders
pending Partner Center reservation) and its own output filename, so **both can be installed at the
same time without uninstalling either one** — Windows treats them as two distinct apps, each with
its own Start menu entry.

> **They can't both be *running* at once.** WorkOps uses a single-instance mutex
> (`WinWork_SingleInstance_Mutex` in `App.xaml.cs`) that is not namespaced per edition, so
> launching the second one just activates the window of whichever is already running. This is
> deliberate-by-consequence rather than a bug: both editions share the same
> `%APPDATA%\WinWork\winwork.db`, and letting two processes write it concurrently would risk
> SQLite lock contention. **To switch editions while testing, fully exit the running one first**
> (tray icon → Exit, or `Get-Process WinWork.UI | Stop-Process`) — otherwise you'll be looking at
> the old instance and think the new build didn't change anything.

The same collision applies to the portable build in `C:\bin\WinWork` — quit it before testing a
packaged build, for the same reason.

This publishes the app (multi-file, self-contained, `win-x64`), stages
`apps\desktop\WinWork.Package\Package.appxmanifest` (templated per edition) and its `Images\`
folder alongside the publish output, packs it with `makeappx.exe`, and signs it with a throwaway
self-signed test certificate.

Expect to see `Package creation succeeded.` and `Successfully signed: ...\WinWork-Free.msix` (or
`...-Pro.msix`) near the end. Output lands at `apps\desktop\WinWork.Package\bin\`, alongside the
shared test certificate `WinWork-test.pfx` (password `WinWorkTest123!`) — one certificate signs
both editions, since only `Identity/Name` differs between them, not `Identity/Publisher`.

## Step 2 — Trust the test certificate (elevated, one-time)

```powershell
$pwd = ConvertTo-SecureString -String "WinWorkTest123!" -Force -AsPlainText
Import-PfxCertificate -FilePath "apps\desktop\WinWork.Package\bin\WinWork-test.pfx" `
    -CertStoreLocation Cert:\LocalMachine\TrustedPeople -Password $pwd
```

Only needs to happen once per machine, covering both editions — re-running either publish script
reuses the same certificate (it looks for one already issued to
`CN=REPLACE-AFTER-PARTNER-CENTER-RESERVATION` before minting a new one).

## Step 3 — Install

```powershell
Add-AppxPackage -Path "apps\desktop\WinWork.Package\bin\WinWork-Free.msix"
# and/or:
Add-AppxPackage -Path "apps\desktop\WinWork.Package\bin\WinWork-Pro.msix"
```

If this succeeds silently, WorkOps (and/or WorkOps Pro) now appears in the Start menu like any
other installed app — as two separate entries if you install both.

## Step 4 — Verification checklist

Work through these **in order** — the first one is the single highest-impact thing to get right,
and everything after it assumes the app actually launched with your real data intact.

### 4.1 Existing data (do this first)

If you already run the portable/unpackaged build, your data lives at `%APPDATA%\WinWork\winwork.db`
today. A packaged app's calls to the same `Environment.SpecialFolder.ApplicationData` API can
resolve to a different, package-isolated folder instead — untested until now, because it can only
be observed by actually running as an installed package.

- [ ] Launch the Store build. Do your existing links, tasks, and settings show up?
- **If yes** — the AppData API resolves to the same place either way. Nothing further to do here.
- **If no (empty/fresh database)** — this confirms the redirection risk flagged in the Store
  publishing plan. Check `%LOCALAPPDATA%\Packages\<PackageFamilyName>\LocalCache\Roaming\WinWork\`
  (packaged apps' redirected AppData root) to confirm that's where the new, empty database landed.
  The fix is a one-time migration step (`PackagedDataMigrationService`, described in the plan) that
  copies `winwork.db` across on first packaged launch — not yet built, since it's only worth
  building if this check actually reproduces the problem.

### 4.2 Explorer context menu

- [ ] Right-click a folder (or empty space inside a folder) in File Explorer.
- [ ] Confirm **"Open in WorkOps Terminal"** appears (Windows 11: under "Show more options" is
      fine — that's normal placement for any classic context-menu verb, packaged or not).
- [ ] Click it and confirm the terminal picker opens for that folder.

This exercises `Package.appxmanifest`'s `unvirtualizedResources` capability declaration —
if it doesn't appear at all, the registry keys `ShellContextMenuService` writes are being
virtualized away as normal MSIX apps' would be, meaning that declaration isn't taking effect and
needs a second look before relying on it for the real submission.

### 4.3 Startup-at-login toggle

- [ ] Open Settings → enable "Start with Windows" (or equivalent toggle).
- [ ] Open Windows Settings → Apps → Startup, and confirm WorkOps is listed and enabled there.
- [ ] Toggle it off from WorkOps's own Settings, and confirm it reflects as disabled in Windows
      Settings too.
- [ ] Toggle it off from **Windows Settings** instead, restart WorkOps, and open its own Settings —
      confirm it now shows as disabled there as well (this direction isn't wired up yet per the
      plan's "nice-to-have" note — expect this one sub-check to fail until that's built).

### 4.4 WebView2-backed features

- [ ] Open the Whiteboard, App Designer, and Slideshow features. Confirm each renders without an
      elevation (UAC) prompt.
- [ ] If WebView2 genuinely isn't installed on the test machine, confirm you get the non-elevated
      message/link instead of a forced install — not a crash.

### 4.5 Regression check — everything that needed no code change

These don't touch anything the MSIX work changed, but a full-trust package is still a different
runtime environment than an unpackaged exe, so it's worth a quick pass:

- [ ] Open a local terminal tab and an SSH tab; confirm ConPTY sessions start normally.
- [ ] Split a terminal pane, change its appearance/theme, confirm both still work.
- [ ] Save an SSH credential, restart the app, confirm it's still retrievable (Credential Manager).
- [ ] Trigger a global hotkey.
- [ ] Dock a widget to a screen edge.

### 4.6 Feature gating

- [ ] In either edition, confirm the Apps Management entry points (toolbar "🧩 Apps" button,
      sidebar icon, Edge Dock tile, and the "Quick launch apps" dropdown) are **absent**, not just
      disabled — collapsed, no visible trace. It's gated `Experimental` maturity right now
      (`FeatureFlags.AppsAutomation`), which hides it in both editions until it's promoted.
- [ ] If you've installed both Free and Pro side by side, confirm they behave as independent
      apps — check whether they share the same `%APPDATA%\WinWork` data (tied to the same 4.1
      AppData-redirection question) and decide whether that's the behavior you want for testing
      purposes.

### 4.7 Uninstall

- [ ] Uninstall via Windows Settings → Apps (or `Remove-AppxPackage -Package <PackageFullName>`,
      found via `Get-AppxPackage -Name "*WinWork*"`).
- [ ] Confirm it's cleanly removed with no leftover Start menu entry.
- [ ] Decide whether to keep or delete `%APPDATA%\WinWork` — uninstalling a full-trust package does
      **not** automatically delete it (this is expected: it's outside the package's own storage).

---

## Known issues hit while building this

Kept here because they cost real time once already — check this list before re-debugging from
scratch.

| Symptom | Cause | Fix |
|---|---|---|
| `makeappx` error: "You must include a valid app package manifest file named AppxManifest.xml" | `makeappx pack` requires that *exact* filename at the content root, regardless of the source file's name | `publish-msix.ps1` copies `Package.appxmanifest` to `AppxManifest.xml` in the staging folder — already handled, just don't rename it back |
| PowerShell parser error: "The string is missing the terminator" pointing at an unrelated later line | An em dash and backtick-escaped quotes inside a `Write-Host "..."` string, likely combined with the script file's encoding, confused the tokenizer | Avoid backtick-escaped quotes in `Write-Host` strings — use the `-f` format operator or single-quoted strings instead; stick to plain ASCII punctuation in script string literals |
| `Add-AppxPackage`/`Import-PfxCertificate` fails with "The operation was canceled by the user" | The UAC prompt was declined — including when triggered indirectly via a scripted `Start-Process -Verb RunAs` from an automated tool, which is easy to miss or dismiss without noticing | Run Steps 2 and 3 yourself in a PowerShell window you explicitly launched as Administrator, rather than letting a script request elevation on your behalf |

---

## Before the real Partner Center submission

Everything above uses placeholder identity values (`REPLACE-AFTER-PARTNER-CENTER-RESERVATION`) in
`Package.appxmanifest`. Once the app name is reserved in Partner Center:

1. Patch `Identity/Name`, `Identity/Publisher`, and `Properties/PublisherDisplayName` with the
   exact values Partner Center issues.
2. Re-run this entire checklist once more against the re-built package — package identity changes
   can, in principle, interact with how `unvirtualizedResources`/`StartupTask` behave, so it's
   worth the ten minutes to confirm nothing regressed.
3. Only then submit — the Store re-signs the package on ingestion, so the self-signed test
   certificate from Step 1 never leaves your machine.
