param(
    [ValidateSet("Free", "Pro")]
    [string]$Edition = "Free",
    [string]$MsixPath = "apps/desktop/WinWork.Package/bin/WinWork-$Edition.msix"
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

if (-not (Test-Path $MsixPath)) {
    Write-Host "ERROR: MSIX not found: $MsixPath" -ForegroundColor Red
    exit 1
}

Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [System.IO.Compression.ZipFile]::OpenRead((Resolve-Path $MsixPath))
try {
    $entry = $zip.Entries | Where-Object { $_.FullName -eq "AppxManifest.xml" } | Select-Object -First 1
    if ($null -eq $entry) {
        Write-Host "ERROR: AppxManifest.xml not found in package." -ForegroundColor Red
        exit 1
    }

    $reader = New-Object System.IO.StreamReader($entry.Open())
    try {
        $manifestText = $reader.ReadToEnd()
    }
    finally {
        $reader.Dispose()
    }
}
finally {
    $zip.Dispose()
}

if ($manifestText -match "REPLACE-AFTER-PARTNER-CENTER-RESERVATION") {
    Write-Host "ERROR: Placeholder Partner Center identity values found in package manifest." -ForegroundColor Red
    exit 1
}

if ($manifestText -match "\{\{[A-Z_]+\}\}") {
    Write-Host "ERROR: Unsubstituted manifest tokens found in package manifest." -ForegroundColor Red
    exit 1
}

$xml = [xml]$manifestText
$id = $xml.Package.Identity
$publisherDisplayName = $xml.Package.Properties.PublisherDisplayName
$version = [string]$id.Version
$capabilities = @($xml.Package.Capabilities.ChildNodes | ForEach-Object { $_.Attributes["Name"].Value })

if ($Edition -eq "Free") {
    if ($id.Name -ne "AutoWinDev.WorkOps") {
        Write-Host "ERROR: Free package identity mismatch. Expected AutoWinDev.WorkOps, got $($id.Name)." -ForegroundColor Red
        exit 1
    }
}

if (-not ($capabilities -contains "runFullTrust")) {
    Write-Host "ERROR: runFullTrust capability missing." -ForegroundColor Red
    exit 1
}

if ($capabilities -contains "unvirtualizedResources") {
    Write-Host "ERROR: unvirtualizedResources capability present; this should be removed for current Store submission flow." -ForegroundColor Red
    exit 1
}

$revision = ($version -split "\.")[-1]
if ($revision -ne "0") {
    Write-Host "ERROR: Store submission package version must end in .0. Found $version." -ForegroundColor Red
    exit 1
}

Write-Host "MSIX submission preflight passed." -ForegroundColor Green
Write-Host "  Edition: $Edition"
Write-Host "  Identity.Name: $($id.Name)"
Write-Host "  Identity.Publisher: $($id.Publisher)"
Write-Host "  PublisherDisplayName: $publisherDisplayName"
Write-Host "  Version: $version"
Write-Host "  Capabilities: $($capabilities -join ', ')"
