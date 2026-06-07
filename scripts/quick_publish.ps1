# Fast publish: kill running WinWork, publish, relaunch.
# Use this during development instead of run_and_publish.ps1 (which does a full clean+restore+React build).

Set-Location -Path (Split-Path $PSScriptRoot -Parent)

# Kill running instance so the .exe/.dll are not locked
$proc = Get-Process -Name "WinWork.UI" -ErrorAction SilentlyContinue
if ($proc) {
    Write-Host "Stopping WinWork.UI (PID $($proc.Id))..." -ForegroundColor Yellow
    $proc | Stop-Process -Force
    Start-Sleep -Milliseconds 800
    Write-Host "Stopped." -ForegroundColor Green
}

# Publish (skip restore — assumes packages are already up to date)
Write-Host "Publishing..." -ForegroundColor Cyan
dotnet publish "apps\desktop\WinWork.UI\WinWork.UI.csproj" -c Release -o "C:\bin\WinWork" --no-restore

if ($LASTEXITCODE -ne 0) {
    Write-Host "Publish FAILED (exit $LASTEXITCODE)" -ForegroundColor Red
    exit $LASTEXITCODE
}

Write-Host "Published to C:\bin\WinWork" -ForegroundColor Green

# Relaunch
$exe = "C:\bin\WinWork\WinWork.UI.exe"
if (Test-Path $exe) {
    Write-Host "Launching WinWork..." -ForegroundColor Cyan
    Start-Process $exe
}
