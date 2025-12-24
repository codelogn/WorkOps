# This PowerShell script is used to run and publish the application.

# Navigate to the application directory
Set-Location -Path "$PSScriptRoot"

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

# Run the application
#dotnet run --project "src\WinWork.UI\WinWork.UI.csproj"

# Publish the application as a self-contained portable app
# Replace <runtime-identifier> with the appropriate RID for your target platform
# Example: win-x64 for Windows 64-bit
# Clean any previous build artifacts to ensure fresh build
Write-Host "Cleaning previous build artifacts..."
dotnet clean "WinWork.sln" -c Release

# Restore packages
Write-Host "Restoring packages..."
dotnet restore "WinWork.sln"

# First ensure Models project builds correctly as a library
Write-Host "Building Models project as library..."
dotnet build "src\WinWork.Models\WinWork.Models.csproj" -c Release -p:OutputType=Library

# Build React workflow designer
Write-Host "Building React workflow designer..."
Push-Location "src\WinWork.UI\wwwroot\workflow-designer"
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
Write-Host "Building UI project with Git metadata..."
dotnet build "src\WinWork.UI\WinWork.UI.csproj" -c Release -p:GitCommitHash=$GitCommitHash -p:BuildDate="$BuildDate"

# Publish as single-file self-contained portable executable (~140-180MB with all .NET runtime bundled)
Write-Host "Publishing application as single-file self-contained portable executable..."
dotnet publish "src\WinWork.UI\WinWork.UI.csproj" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:PublishTrimmed=false -p:IncludeNativeLibrariesForSelfExtract=true -p:GitCommitHash=$GitCommitHash -p:BuildDate="$BuildDate" -o "C:\bin\WinWork"

# Remove debug files for production deployment
Write-Host "Cleaning up debug files..."
Remove-Item "C:\bin\WinWork\*.pdb" -Force -ErrorAction SilentlyContinue

Write-Host "Application has been published as a single-file self-contained portable executable to C:\bin\WinWork"
Write-Host "Main executable: WinWork.UI.exe (~180MB with full .NET 9 runtime included)"
Write-Host "Build includes commit hash: $GitCommitHash"