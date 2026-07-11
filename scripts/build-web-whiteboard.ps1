# Build the desktop Excalidraw whiteboard app for embedding in the web frontend.
# Output: apps/web/frontend/public/whiteboard/

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$wbApp = Join-Path $root 'apps\desktop\WinWork.UI\wwwroot\whiteboard-app'
$outDir = Join-Path $root 'apps\web\frontend\public\whiteboard'

Write-Host "Installing whiteboard-app deps..."
Push-Location $wbApp
try {
  if (-not (Test-Path 'node_modules')) {
    npm install
  }
  Write-Host "Building with base /whiteboard/ ..."
  $env:WW_WEB_BASE = '/whiteboard/'
  npm run build
  if (-not (Test-Path 'dist')) {
    throw 'whiteboard-app build produced no dist/ folder'
  }
  if (Test-Path $outDir) {
    Remove-Item -Recurse -Force $outDir
  }
  New-Item -ItemType Directory -Path (Split-Path $outDir) -Force | Out-Null
  Copy-Item -Recurse -Force 'dist' $outDir
  Write-Host "Copied to $outDir"
}
finally {
  Pop-Location
  Remove-Item Env:WW_WEB_BASE -ErrorAction SilentlyContinue
}
