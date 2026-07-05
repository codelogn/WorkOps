# WinWork Release & Packaging Guide

This document covers all ways to build and release WinWork — locally on your machine and
automatically via GitHub Actions.

---

## Table of contents

1. [Prerequisites](#1-prerequisites)
2. [Local build](#2-local-build)
3. [Local publish (quick script)](#3-local-publish-quick-script)
4. [Manual publish command](#4-manual-publish-command)
5. [GitHub Actions CI/CD pipeline](#5-github-actions-cicd-pipeline)
6. [Creating a GitHub Release](#6-creating-a-github-release)
7. [Packaging & branding notes](#7-packaging--branding-notes)
8. [Installation instructions (end users)](#8-installation-instructions-end-users)
9. [Optional: code signing](#9-optional-code-signing)
10. [Troubleshooting](#10-troubleshooting)

---

## 1. Prerequisites

| Requirement | Notes |
|---|---|
| Windows 10/11 (x64) | Build machine and target machine |
| .NET 9 SDK | [Download](https://dotnet.microsoft.com/download/dotnet/9.0) |
| Node.js 18+ | For the React workflow-designer (`apps/desktop/WinWork.UI/wwwroot/workflow-designer`) |
| Git | Required for commit-hash stamping |

---

## 2. Local build

```powershell
# From repo root
dotnet build WinWork.sln -c Debug
```

---

## 3. Local publish (quick script)

The fastest way to publish and relaunch during development:

```powershell
# Kills the running WinWork process, publishes, relaunches
powershell -ExecutionPolicy Bypass -NonInteractive -File scripts/quick_publish.ps1
```

Output lands in `C:\bin\WinWork\WinWork.UI.exe`.

There is also a fuller script that rebuilds the React frontend first:

```powershell
powershell -ExecutionPolicy Bypass -NonInteractive -File scripts/run_and_publish.ps1
```

---

## 4. Manual publish command

Run this from the repo root to produce a self-contained single-file executable:

```powershell
$commit = git rev-parse --short=8 HEAD
$date   = (Get-Date).ToUniversalTime().ToString("yyyy-MM-dd HH:mm") + " UTC"

dotnet publish apps/desktop/WinWork.UI/WinWork.UI.csproj `
  -c Release `
  -r win-x64 `
  --self-contained true `
  -p:PublishSingleFile=true `
  -p:PublishTrimmed=false `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  "-p:GitCommitHash=$commit" `
  "-p:BuildDate=$date" `
  -o publish
```

The resulting `publish\WinWork.UI.exe` is a standalone binary — no .NET runtime needed on the
target machine.

> **Build the React frontend first** if you changed anything under
> `apps/desktop/WinWork.UI/wwwroot/workflow-designer/`:
> ```powershell
> cd apps/desktop/WinWork.UI/wwwroot/workflow-designer
> npm ci
> npm run build
> cd ../../../../..
> ```

---

## 5. GitHub Actions CI/CD pipeline

The pipeline lives at [`.github/workflows/build.yml`](../.github/workflows/build.yml).

### What triggers it

| Event | What happens |
|---|---|
| Push to `main` / `master` | Full build + test + artifact upload |
| Pull request to `main` / `master` | Full build + test (no artifact) |
| Tag push `v*.*.*` | Full build + test + artifact + **GitHub Release** |

### What the pipeline does (in order)

1. **Checkout** — full clone with git history so `git rev-parse` works.
2. **Set up .NET 9** — uses the official `actions/setup-dotnet@v4` action.
3. **Set up Node 20** — with npm cache keyed on `package-lock.json`.
4. **Build React designer** — `npm ci && npm run build` in the `workflow-designer` directory.
5. **Restore NuGet packages** — `dotnet restore WinWork.sln`.
6. **Run tests** — `dotnet test tests/WinWork.Core.Tests/...`.
7. **Stamp build metadata** — captures the short commit hash and UTC timestamp.
8. **Publish** — single-file self-contained `win-x64` exe with commit hash and date embedded; `wwwroot\` copied beside the exe.
9. **Strip PDB files** — keeps the artifact lean.
10. **Bundle WebView2 bootstrapper** — `MicrosoftEdgeWebview2Setup.exe` beside the exe.
11. **Upload artifact** — full `publish/` folder stored for 30 days, downloadable from the Actions run page.
12. *(Tag builds only)* **Zip + create GitHub Release** — `WinWork-v1.0.0-win-x64-portable.zip` attached to the release with auto-generated notes.

### Downloading a build artifact

1. Go to **Actions** tab on GitHub.
2. Click the workflow run for the commit you want.
3. Scroll to **Artifacts** at the bottom of the run summary.
4. Download `WinWork-<sha>` — extract the full folder (exe + `wwwroot\` + bootstrapper).

---

## 6. Creating a GitHub Release

A release is created automatically whenever you push a version tag. No manual steps needed.

### Step-by-step

```powershell
# 1. Make sure everything is committed and pushed
git add -A
git commit -m "chore: release v1.0.0"
git push

# 2. Create and push an annotated tag
git tag -a v1.0.0 -m "Release v1.0.0"
git push origin v1.0.0
```

GitHub Actions will:
- Build the project on a `windows-latest` runner
- Run all tests (build aborts if tests fail)
- Produce `WinWork-v1.0.0-win-x64-portable.zip`
- Create a GitHub Release at `https://github.com/codelogn/WinWork/releases/tag/v1.0.0`
- Attach the zip as a downloadable asset
- Auto-generate release notes from commits since the previous tag

### Deleting a bad release / re-releasing

```powershell
# Delete the tag locally and remotely, then re-push
git tag -d v1.0.0
git push origin :refs/tags/v1.0.0

# Fix the issue, commit, then re-tag
git tag -a v1.0.0 -m "Release v1.0.0 (fixed)"
git push origin v1.0.0
```

You will also need to delete the draft/failed release from the GitHub Releases UI before the
pipeline can create a new one with the same tag name.

### Version naming convention

| Tag | Meaning |
|---|---|
| `v1.0.0` | Major release — breaking changes or large new features |
| `v1.1.0` | Minor release — new features, backwards compatible |
| `v1.1.1` | Patch release — bug fixes only |
| `v1.2.0-beta.1` | Pre-release — opt-in testing, not shown as "latest" by default |

---

## 7. Packaging & branding notes

- The published `.exe` is self-contained — users do not need .NET installed.
- **Deploy the full publish folder**, not the exe alone. WebView2 features (whiteboard, App Designer, slideshows) load from `wwwroot\` beside the exe.
- The executable includes a multi-size `.ico` for full Windows integration (Explorer, taskbar, alt-tab).
- If the icon does not appear after copying the exe, clear the Windows icon cache:
  ```powershell
  ie4uinit.exe -show
  ```
- GitHub release zip: `WinWork-vX.Y.Z-win-x64-portable.zip` contains the entire `publish/` output (exe, `wwwroot\`, WebView2 bootstrapper, and sidecar files).

---

## 8. Installation instructions (end users)

1. Go to the [Releases page](https://github.com/<owner>/<repo>/releases) and download the
   latest `WinWork-vX.Y.Z-win-x64-portable.zip`.
2. Extract the **entire zip** to a folder (e.g. `C:\Tools\WinWork\`). Keep `wwwroot\` beside `WinWork.UI.exe`.
3. Double-click `WinWork.UI.exe` — no installer or .NET runtime needed.
4. **WebView2** installs automatically on first launch when `MicrosoftEdgeWebview2Setup.exe` is in the same folder.
5. On first run the app creates its SQLite database automatically in `%AppData%\WinWork\`.
6. Startup and upgrade details are logged to `%AppData%\WinWork\logs\startup\latest.log`.
7. The app appears in the system tray. Use the dock bar or system tray icon to open the main window.

---

## 9. Optional: code signing

For a production release, sign the executable so Windows SmartScreen does not flag it:

```powershell
# Using Windows SDK signtool (requires a valid .pfx certificate)
signtool sign /f MyCert.pfx /p $env:CERT_PASSWORD /tr http://timestamp.digicert.com /td sha256 /fd sha256 publish\WinWork.UI.exe
```

To integrate signing into the GitHub Actions pipeline, store the certificate as a base64-encoded
repository secret (`SIGNING_CERT`) and the password as `SIGNING_CERT_PASSWORD`, then add a step
after the publish step:

```yaml
- name: Sign executable
  if: startsWith(github.ref, 'refs/tags/v')
  shell: pwsh
  env:
    CERT_B64: ${{ secrets.SIGNING_CERT }}
    CERT_PASS: ${{ secrets.SIGNING_CERT_PASSWORD }}
  run: |
    [IO.File]::WriteAllBytes("cert.pfx", [Convert]::FromBase64String($env:CERT_B64))
    signtool sign /f cert.pfx /p $env:CERT_PASS /tr http://timestamp.digicert.com /td sha256 /fd sha256 publish\WinWork.UI.exe
    Remove-Item cert.pfx
```

---

## 10. Troubleshooting

| Problem | Fix |
|---|---|
| Pipeline fails on `npm ci` | Commit the `package-lock.json` inside `workflow-designer/` |
| `dotnet publish` fails — locked file | Use `scripts/quick_publish.ps1` which kills the process first |
| Release already exists for that tag | Delete the release from the GitHub UI, delete + re-push the tag |
| SmartScreen blocks the exe | Sign the executable (see section 9) or ask users to click "More info → Run anyway" |
| App won't start on target machine | Ensure you used `--self-contained true` — the exe must not depend on a local .NET install |

---

**WinWork is ready for production deployment!**
