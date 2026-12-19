# Packages WinWork as a locally-sideloadable MSIX for testing the Microsoft Store submission path.
#
# This is a SEPARATE flow from run_and_publish.ps1, which is untouched and keeps producing the
# portable, single-file, self-contained build. This script instead produces apps\desktop\
# WinWork.Package\bin\WinWork-<Edition>.msix, self-signed with a throwaway test certificate so it
# can be sideloaded on a dev machine — that signature is irrelevant to a real Store submission,
# since the Store re-signs every MSIX it ingests with its own certificate.
#
# Usually invoked via the edition-specific wrappers (scripts\publish-msix-free.ps1 /
# publish-msix-pro.ps1) rather than directly — see docs\ms-store\TESTING.md.
#
# Requires the Windows 10/11 SDK (for makeappx.exe / signtool.exe) — already present on most dev
# machines via Visual Studio; falls back to a clear error pointing at the standalone SDK installer
# if not found, rather than trying to silently fetch one.

param(
    [ValidateSet("Free", "Pro")]
    [string]$Edition = "Free",

    # Local sideload testing reinstalls over the previous build constantly, and Windows refuses to
    # replace a package that has the SAME version but DIFFERENT contents (error 0x80073CFB). By
    # default the version's last two components come from the clock, so every build strictly
    # outranks the last and Add-AppxPackage upgrades in place with no uninstall step.
    # Pass -FixedVersion for a reproducible 1.2.0.0 (what you'd actually submit to the Store).
    [switch]$FixedVersion,

    # Store ingestion requires revision=0, so this mode emits Major.Minor.Build.0.
    [switch]$StoreSubmission,

    # Runs submission preflight validation against the generated MSIX. Enabled by default in
    # StoreSubmission mode and can be disabled explicitly for troubleshooting.
    [switch]$SkipPreflight
)

Set-Location -Path (Split-Path $PSScriptRoot -Parent)

$PackageDir = "apps\desktop\WinWork.Package"
$StagingDir = Join-Path $PackageDir "staging"
$OutDir = Join-Path $PackageDir "bin"
$MsixPath = Join-Path $OutDir "WinWork-$Edition.msix"

# Each edition gets its own package Identity/Name, so Free and Pro install and run as genuinely
# separate apps, side by side, with no need to uninstall one to test the other. These are
# DEV/SIDELOAD placeholders - replace with the exact values Partner Center issues on reservation
# (typically of the form "12345CodeLogn.WinWork"). Deliberately WinWork-prefixed so an installed
# package is findable via Get-AppxPackage -Name "*WinWork*".
$IdentityName = if ($Edition -eq "Pro") { "CodeLogn.WinWork.Pro" } else { "CodeLogn.WinWork.Free" }
$DisplayName = if ($Edition -eq "Pro") { "WorkOps Pro" } else { "WorkOps" }

# Free uses Partner Center identity values; Pro stays on placeholders until that listing is reserved.
if ($Edition -eq "Free") {
    $IdentityName = "AutoWinDev.WorkOps"
    $IdentityPublisher = "CN=19208598-7ECA-4051-92C1-BD2CC88E99C5"
    $PublisherDisplayName = "AutoWinDev"
} else {
    $IdentityPublisher = "CN=REPLACE-AFTER-PARTNER-CENTER-RESERVATION"
    $PublisherDisplayName = "REPLACE-AFTER-PARTNER-CENTER-RESERVATION"
}

# Major.Minor stay tied to the app version; Build.Revision auto-advance for sideload testing.
# Build = days since 2024-01-01, Revision = minutes since midnight: jointly monotonic (so each
# build outranks the previous), fine-grained to the minute, and both stay far inside the 0-65535
# ceiling each version component has.
if ($FixedVersion) {
    $PackageVersion = "1.2.0.0"
} else {
    $days = [int]((Get-Date) - (Get-Date "2024-01-01")).TotalDays
    if ($StoreSubmission) {
        $PackageVersion = "1.2.$days.0"
    } else {
        $minutes = (Get-Date).Hour * 60 + (Get-Date).Minute
        $PackageVersion = "1.2.$days.$minutes"
    }
}

Write-Host "Edition: $Edition (Identity: $IdentityName, Display: $DisplayName, Publisher: $IdentityPublisher, PublisherDisplayName: $PublisherDisplayName, Version: $PackageVersion)" -ForegroundColor Cyan

# ── Resolve makeappx.exe / signtool.exe from the newest installed Windows SDK ───────────────────
function Find-SdkTool {
    param([string]$ToolName)

    $cmd = Get-Command $ToolName -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }

    $sdkRoots = @(
        "${env:ProgramFiles(x86)}\Windows Kits\10\bin",
        "${env:ProgramFiles}\Windows Kits\10\bin"
    )
    foreach ($root in $sdkRoots) {
        if (-not (Test-Path $root)) { continue }
        $versionDirs = Get-ChildItem $root -Directory | Where-Object { $_.Name -match '^\d+\.\d+\.\d+\.\d+$' } | Sort-Object Name -Descending
        foreach ($versionDir in $versionDirs) {
            $candidate = Join-Path $versionDir.FullName "x64\$ToolName"
            if (Test-Path $candidate) { return $candidate }
        }
    }
    return $null
}

$MakeAppx = Find-SdkTool "makeappx.exe"
$SignTool = Find-SdkTool "signtool.exe"

if (-not $MakeAppx -or -not $SignTool) {
    Write-Host "ERROR: makeappx.exe / signtool.exe not found." -ForegroundColor Red
    Write-Host "Install the Windows 10/11 SDK (via Visual Studio Installer -> Individual Components -> 'Windows SDK', or https://developer.microsoft.com/windows/downloads/windows-sdk/) and re-run." -ForegroundColor Red
    exit 1
}
Write-Host "Using makeappx: $MakeAppx"
Write-Host "Using signtool: $SignTool"

# ── Git metadata (same convention as run_and_publish.ps1) ───────────────────────────────────────
try {
    $GitCommitHash = git rev-parse --short=8 HEAD 2>$null
    if ($LASTEXITCODE -ne 0) { $GitCommitHash = "unknown" }
} catch { $GitCommitHash = "unknown" }
$BuildDate = (Get-Date).ToUniversalTime().ToString("yyyy-MM-dd HH:mm") + " UTC"
Write-Host "Git Commit Hash: $GitCommitHash"

# ── Regenerate icon + Store assets ───────────────────────────────────────────────────────────────
# From assets/winwork-logo.png, so a logo change is picked up automatically on the next MSIX build
# without separately re-running generate-multisize-ico.ps1 / generate-store-assets.ps1 by hand.
Write-Host "Generating app icon and Store assets..."
& (Join-Path $PSScriptRoot "generate-multisize-ico.ps1")
& (Join-Path $PSScriptRoot "generate-store-assets.ps1")
$IconPath = "apps\desktop\WinWork.UI\winwork-logo.ico"
$StoreLogoPath = Join-Path $PackageDir "Images\StoreLogo.png"
if (-not (Test-Path $IconPath) -or -not (Test-Path $StoreLogoPath)) {
    Write-Host "ERROR: asset generation failed - expected icon/Store asset files were not produced" -ForegroundColor Red
    exit 1
}

# ── Build + publish (multi-file, not single-file — unnecessary inside an already-isolated MSIX) ─
# The staging wipe must genuinely succeed: an interrupted previous run can leave a stale
# AppxManifest.xml behind, and packing that silently produces a package with the WRONG edition's
# identity. Fail loudly rather than build something subtly incorrect.
if (Test-Path $StagingDir) {
    Remove-Item $StagingDir -Recurse -Force -ErrorAction SilentlyContinue
    if (Test-Path $StagingDir) {
        Start-Sleep -Seconds 2   # give a just-killed build's file handles a moment to release
        Remove-Item $StagingDir -Recurse -Force -ErrorAction SilentlyContinue
    }
    if (Test-Path $StagingDir) {
        Write-Host "ERROR: could not clear the staging folder: $StagingDir" -ForegroundColor Red
        Write-Host "Close anything using it (Explorer window, running WinWork.UI.exe, antivirus scan) and re-run." -ForegroundColor Red
        exit 1
    }
}
New-Item -ItemType Directory -Force -Path $StagingDir | Out-Null

Write-Host "Restoring and building..."
dotnet restore "WinWork.sln"
dotnet build "apps\desktop\WinWork.Models\WinWork.Models.csproj" -c Release -p:OutputType=Library
dotnet build "apps\desktop\WinWork.UI\WinWork.UI.csproj" -c Release -p:GitCommitHash=$GitCommitHash -p:BuildDate="$BuildDate" -p:AppEdition=$Edition

Write-Host "Publishing (multi-file, self-contained, win-x64, edition=$Edition)..."
dotnet publish "apps\desktop\WinWork.UI\WinWork.UI.csproj" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -p:GitCommitHash=$GitCommitHash -p:BuildDate="$BuildDate" -p:AppEdition=$Edition -o $StagingDir

if ($LASTEXITCODE -ne 0) {
    Write-Host "PUBLISH FAILED (exit code $LASTEXITCODE)" -ForegroundColor Red
    exit $LASTEXITCODE
}

# No WebView2 bootstrapper here — the MSIX build no longer self-elevates an installer at runtime
# (App.xaml.cs falls back to a non-elevated per-user install attempt, or a "please install
# manually" message, when the runtime is genuinely absent).
Remove-Item (Join-Path $StagingDir "*.pdb") -Force -ErrorAction SilentlyContinue

# ── Stage manifest (templated per edition) + images alongside the publish output ─────────────────
# makeappx requires the manifest at the content root named exactly AppxManifest.xml, regardless of
# the source file's own name.
$stagedManifest = Join-Path $StagingDir "AppxManifest.xml"
$manifestTemplate = Get-Content (Join-Path $PackageDir "Package.appxmanifest") -Raw
$manifestContent = $manifestTemplate `
    -replace '\{\{IDENTITY_NAME\}\}', $IdentityName `
    -replace '\{\{IDENTITY_PUBLISHER\}\}', $IdentityPublisher `
    -replace '\{\{DISPLAY_NAME\}\}', $DisplayName `
    -replace '\{\{PUBLISHER_DISPLAY_NAME\}\}', $PublisherDisplayName `
    -replace '\{\{PACKAGE_VERSION\}\}', $PackageVersion

try {
    Set-Content -Path $stagedManifest -Value $manifestContent -Encoding UTF8 -NoNewline -ErrorAction Stop
} catch {
    Write-Host "ERROR: failed to write the staged manifest: $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}

# Read back and verify. Packing a stale or unsubstituted manifest yields a package with the wrong
# edition identity that still installs fine - a silent, hard-to-spot failure worth guarding.
$written = Get-Content $stagedManifest -Raw
if ($written -notmatch [regex]::Escape(('Name="' + $IdentityName + '"')) -or
    $written -notmatch [regex]::Escape(('Publisher="' + $IdentityPublisher + '"')) -or
    $written -notmatch [regex]::Escape(('Version="' + $PackageVersion + '"')) -or
    $written -notmatch [regex]::Escape("<PublisherDisplayName>$PublisherDisplayName</PublisherDisplayName>") -or
    $written -match '\{\{') {
    Write-Host "ERROR: staged manifest does not match this build (expected identity '$IdentityName', publisher '$IdentityPublisher', publisherDisplayName '$PublisherDisplayName', version '$PackageVersion')." -ForegroundColor Red
    Write-Host "Refusing to pack a package with the wrong identity. Delete '$StagingDir' and re-run." -ForegroundColor Red
    exit 1
}

Copy-Item (Join-Path $PackageDir "Images") (Join-Path $StagingDir "Images") -Recurse -Force

# ── Build resources.pri ─────────────────────────────────────────────────────────────────────────
# Without a PRI file the ~30 scale-qualified (".scale-200") and unplated
# (".targetsize-48_altform-unplated") image variants are dead weight: Windows' resource loader
# maps the plain "Images\StoreLogo.png" the manifest references onto the right variant purely via
# this index. With no PRI, only the literal base asset is ever used - so high-DPI displays get an
# upscaled, blurry 50x50 StoreLogo, and the unplated taskbar icons never apply.
# makeappx does NOT produce this; it has to be generated separately with makepri.exe.
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

$MakePri = Find-SdkTool "makepri.exe"
if (-not $MakePri) {
    Write-Host "ERROR: makepri.exe not found alongside makeappx.exe in the Windows SDK." -ForegroundColor Red
    Write-Host "Without resources.pri the scale/unplated image variants cannot be resolved by Windows." -ForegroundColor Red
    exit 1
}
Write-Host "Using makepri: $MakePri"

# Config lives in bin (gitignored, and outside the staging root) so it never gets packed.
$PriConfig = Join-Path $OutDir "priconfig.xml"
Write-Host "Generating resources.pri..."
& $MakePri createconfig /cf $PriConfig /dq en-US /o | Out-Null
if ($LASTEXITCODE -ne 0) {
    Write-Host "makepri createconfig FAILED (exit code $LASTEXITCODE)" -ForegroundColor Red
    exit $LASTEXITCODE
}

& $MakePri new /pr $StagingDir /cf $PriConfig /of (Join-Path $StagingDir "resources.pri") /o | Out-Null
if ($LASTEXITCODE -ne 0) {
    Write-Host "makepri new FAILED (exit code $LASTEXITCODE)" -ForegroundColor Red
    exit $LASTEXITCODE
}
Remove-Item $PriConfig -Force -ErrorAction SilentlyContinue

if (-not (Test-Path (Join-Path $StagingDir "resources.pri"))) {
    Write-Host "ERROR: resources.pri was not produced - refusing to pack a package whose image variants cannot resolve." -ForegroundColor Red
    exit 1
}

# ── Pack ──────────────────────────────────────────────────────────────────────────────────────

Write-Host "Packing MSIX..."
& $MakeAppx pack /d $StagingDir /p $MsixPath /overwrite
if ($LASTEXITCODE -ne 0) {
    Write-Host "makeappx pack FAILED (exit code $LASTEXITCODE)" -ForegroundColor Red
    exit $LASTEXITCODE
}

# ── Self-sign for local sideload testing only ────────────────────────────────────────────────────
# Irrelevant to the real Store submission (the Store re-signs on ingestion) — this exists purely
# so Add-AppxPackage will install it on a dev machine that trusts the test certificate. One
# certificate covers both editions: only Identity/Name differs between them, and the certificate
# subject only has to match Identity/Publisher, which is shared.
$TestCertPath = Join-Path $OutDir "WinWork-test.pfx"
$TestCertPassword = "WinWorkTest123!"
$existingCert = Get-ChildItem Cert:\CurrentUser\My | Where-Object { $_.Subject -eq $IdentityPublisher } | Select-Object -First 1

if (-not $existingCert) {
    Write-Host "Creating self-signed test certificate..."
    $existingCert = New-SelfSignedCertificate -Type Custom -Subject $IdentityPublisher `
        -KeyUsage DigitalSignature -FriendlyName "WinWork MSIX test cert" `
        -CertStoreLocation "Cert:\CurrentUser\My" `
        -TextExtension @("2.5.29.37={text}1.3.6.1.5.5.7.3.3", "2.5.29.19={text}")
}

$securePassword = ConvertTo-SecureString -String $TestCertPassword -Force -AsPlainText
Export-PfxCertificate -Cert $existingCert -FilePath $TestCertPath -Password $securePassword | Out-Null

Write-Host "Signing MSIX with test certificate..."
& $SignTool sign /fd SHA256 /a /f $TestCertPath /p $TestCertPassword $MsixPath
if ($LASTEXITCODE -ne 0) {
    Write-Host "signtool sign FAILED (exit code $LASTEXITCODE)" -ForegroundColor Red
    exit $LASTEXITCODE
}

if ($StoreSubmission -and -not $SkipPreflight) {
    Write-Host "Running Store submission preflight validation..."
    & (Join-Path $PSScriptRoot "validate-msix-for-submission.ps1") -Edition $Edition -MsixPath $MsixPath
    if ($LASTEXITCODE -ne 0) {
        Write-Host "MSIX preflight validation FAILED (exit code $LASTEXITCODE)" -ForegroundColor Red
        exit $LASTEXITCODE
    }
}

Write-Host ""
Write-Host "========================================" -ForegroundColor Cyan
Write-Host "MSIX packaged ($Edition): $MsixPath" -ForegroundColor Green
Write-Host "========================================" -ForegroundColor Cyan
Write-Host ""
Write-Host "To sideload for local testing (one-time cert trust, then install - both need an elevated PowerShell):"
Write-Host ('  Import-Certificate -FilePath "{0}" -CertStoreLocation Cert:\LocalMachine\TrustedPeople' -f $TestCertPath)
Write-Host "    (skip if you already trusted it for the other edition - same certificate covers both)"
Write-Host ('  Add-AppxPackage -Path "{0}"' -f $MsixPath)
Write-Host ""
Write-Host "To list or remove installed WinWork packages:"
Write-Host '  Get-AppxPackage -Name "*WinWork*" | Select-Object Name, Version'
Write-Host '  Get-AppxPackage -Name "*WinWork*" | Remove-AppxPackage'
Write-Host ""
if ($Edition -eq "Pro") {
    Write-Host "NOTE: Pro still uses placeholder Partner Center identity values in this script." -ForegroundColor Yellow
    Write-Host "Replace Pro identity/publisher values after reserving the Pro listing." -ForegroundColor Yellow
}
