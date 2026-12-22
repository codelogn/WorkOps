# This PowerShell script is used to run and publish the application.
#
#   .\scripts\run_and_publish.ps1                 # Free edition (default)
#   .\scripts\run_and_publish.ps1 -Edition Pro    # Pro edition: Remote API, LAN sync, Sync & Conflicts
param(
    [ValidateSet("Free", "Pro")]
    [string]$Edition = "Free"
)

# Navigate to the application directory
Set-Location -Path (Split-Path $PSScriptRoot -Parent)

$publishOutputDir = "C:\bin\WinWork"
New-Item -ItemType Directory -Force -Path $publishOutputDir | Out-Null
$publishLogPath = Join-Path $publishOutputDir "publish.log"
try { Start-Transcript -Path $publishLogPath -Append -Force | Out-Null } catch { }

# Get Git commit hash and build information
Write-Host "Getting Git commit information..."
try {
    $GitCommitHash = git rev-parse --short=8 HEAD 2>$null
    if ($LASTEXITCODE -ne 0) {
        $GitCommitHash = "unknown"
    }
} catch {
    $GitCommitHash = "unknown"
}

$BuildDate = (Get-Date).ToUniversalTime().ToString("yyyy-MM-dd HH:mm") + " UTC"
Write-Host "Git Commit Hash: $GitCommitHash"
Write-Host "Build Date: $BuildDate"

# Regenerate the embedded app icon from assets/winwork-logo.png so a logo change is picked up
# automatically on the next publish, without a separate manual script run.
Write-Host "Generating app icon..."
& (Join-Path $PSScriptRoot "generate-multisize-ico.ps1")
$IconPath = "apps\desktop\WinWork.UI\winwork-logo.ico"
if (-not (Test-Path $IconPath)) {
    Write-Host "ERROR: icon generation failed - $IconPath was not produced" -ForegroundColor Red
    exit 1
}

# Run the application
#dotnet run --project "apps\desktop\WinWork.UI\WinWork.UI.csproj"

# Publish the application as a self-contained portable app
# Replace <runtime-identifier> with the appropriate RID for your target platform
# Example: win-x64 for Windows 64-bit
# Stop running WinWork process if it exists (locks the exe and prevents publish)
$runningProcess = Get-Process -Name "WinWork.UI" -ErrorAction SilentlyContinue
if ($runningProcess) {
    Write-Host "Stopping running WinWork.UI process (PID: $($runningProcess.Id))..." -ForegroundColor Yellow
    $runningProcess | Stop-Process -Force
    Start-Sleep -Seconds 2
    Write-Host "WinWork.UI process stopped" -ForegroundColor Green
}

# Clean any previous build artifacts to ensure fresh build
Write-Host "Cleaning previous build artifacts..."
dotnet clean "WinWork.sln" -c Release

# Restore packages
Write-Host "Restoring packages..."
dotnet restore "WinWork.sln"

# First ensure Models project builds correctly as a library
Write-Host "Building Models project as library..."
dotnet build "apps\desktop\WinWork.Models\WinWork.Models.csproj" -c Release -p:OutputType=Library

# Build React workflow designer
Write-Host "Building React workflow designer..."
Push-Location "apps\desktop\WinWork.UI\wwwroot\workflow-designer"
try {
    if (Test-Path "package.json") {
        # Install dependencies if node_modules doesn't exist or is empty
        if (-not (Test-Path "node_modules") -or (Get-ChildItem "node_modules" -Force | Measure-Object).Count -eq 0) {
            Write-Host "Installing npm dependencies..."
            npm install
        }
        
        # Build the React app
        Write-Host "Running npm build..."
        npm run build
        
        if (-not (Test-Path "dist\index.html")) {
            Write-Host "ERROR: React build failed - dist/index.html not found" -ForegroundColor Red
            Pop-Location
            exit 1
        }
        Write-Host "React workflow designer built successfully" -ForegroundColor Green
    } else {
        Write-Host "WARNING: package.json not found in workflow-designer directory" -ForegroundColor Yellow
    }
} catch {
    Write-Host "ERROR building React workflow designer: $_" -ForegroundColor Red
    Pop-Location
    exit 1
}
Pop-Location

# Build the UI project first to avoid CS5001 issues
Write-Host "Building UI project with Git metadata (edition: $Edition)..."
dotnet build "apps\desktop\WinWork.UI\WinWork.UI.csproj" -c Release -p:GitCommitHash=$GitCommitHash -p:BuildDate="$BuildDate" -p:AppEdition=$Edition

# Publish as single-file self-contained portable executable (~140-180MB with all .NET runtime bundled)
Write-Host "Publishing application as single-file self-contained portable executable..."
dotnet publish "apps\desktop\WinWork.UI\WinWork.UI.csproj" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:PublishTrimmed=false -p:IncludeNativeLibrariesForSelfExtract=true -p:GitCommitHash=$GitCommitHash -p:BuildDate="$BuildDate" -p:AppEdition=$Edition -o "C:\bin\WinWork"

if ($LASTEXITCODE -ne 0) {
    Write-Host "" -ForegroundColor Red
    Write-Host "========================================" -ForegroundColor Red
    Write-Host "PUBLISH FAILED! (exit code: $LASTEXITCODE)" -ForegroundColor Red
    Write-Host "========================================" -ForegroundColor Red
    exit $LASTEXITCODE
}

# Download and include WebView2 Runtime bootstrapper
Write-Host "Downloading WebView2 Runtime bootstrapper..."
$webView2BootstrapperUrl = "https://go.microsoft.com/fwlink/p/?LinkId=2124703"
$webView2BootstrapperPath = "C:\bin\WinWork\MicrosoftEdgeWebview2Setup.exe"

try {
    # Use Invoke-WebRequest with proper error handling
    $ProgressPreference = 'SilentlyContinue' # Speeds up download
    Invoke-WebRequest -Uri $webView2BootstrapperUrl -OutFile $webView2BootstrapperPath -UseBasicParsing
    Write-Host "WebView2 Runtime bootstrapper downloaded successfully" -ForegroundColor Green
    Write-Host "File size: $((Get-Item $webView2BootstrapperPath).Length / 1MB) MB"
} catch {
    Write-Host "WARNING: Failed to download WebView2 Runtime bootstrapper: $_" -ForegroundColor Yellow
    Write-Host "Users will need to install WebView2 Runtime manually from: https://developer.microsoft.com/microsoft-edge/webview2/" -ForegroundColor Yellow
}

# Create a README for WebView2 installation
$readmePath = "C:\bin\WinWork\WebView2-README.txt"
$readmeContent = @"
WebView2 Runtime Requirement
=============================

WinWork requires Microsoft Edge WebView2 Runtime for the whiteboard, App Designer, and slideshow features.

INSTALLATION:
1. Run MicrosoftEdgeWebview2Setup.exe (included in this folder)
   OR
2. Download from: https://go.microsoft.com/fwlink/p/?LinkId=2124703

The WebView2 Runtime is a small download (~2MB) that installs the required components.
Most Windows 11 systems already have it installed.

If you encounter issues with the workflow designer not displaying properly,
please install or update the WebView2 Runtime.

For more information: https://developer.microsoft.com/microsoft-edge/webview2/
"@

Set-Content -Path $readmePath -Value $readmeContent -Force
Write-Host "Created WebView2-README.txt with installation instructions" -ForegroundColor Green

# Remove debug files for production deployment
Write-Host "Cleaning up debug files..."
Remove-Item "C:\bin\WinWork\*.pdb" -Force -ErrorAction SilentlyContinue

Write-Host ""
Write-Host "========================================" -ForegroundColor Cyan
Write-Host "Application has been published successfully!" -ForegroundColor Green
Write-Host "========================================" -ForegroundColor Cyan
Write-Host "Location: C:\bin\WinWork"
Write-Host "Main executable: WinWork.UI.exe (~180MB with full .NET 9 runtime included)"
Write-Host "Web assets: wwwroot\ (whiteboard + workflow designer - required beside the exe)"
Write-Host "WebView2 Runtime: MicrosoftEdgeWebview2Setup.exe (included)"
Write-Host "Build includes commit hash: $GitCommitHash"
Write-Host "Edition: $Edition"
Write-Host ""
Write-Host "NOTE: WebView2 Runtime will be automatically installed on first launch if not present." -ForegroundColor Green
Write-Host "Publish log: $publishLogPath" -ForegroundColor Green
try { Stop-Transcript | Out-Null } catch { }