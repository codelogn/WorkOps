# Run code coverage for WinWork.Core.Tests
# Workaround: copy Windows Desktop framework DLLs so coverlet's Cecil resolver can find them
param(
    [string]$OutputDir = "TestResults/Coverage"
)

# Anchor all paths to the repo root (this script's folder) so Coverlet (which resolves
# CoverletOutput relative to the test PROJECT dir) and reportgenerator/Get-Content (run from
# the current dir) all agree on one absolute location.
$repoRoot     = Split-Path $PSScriptRoot -Parent
$coverageDir  = Join-Path $repoRoot $OutputDir
$coverageXml  = Join-Path $coverageDir "coverage.cobertura.xml"
$htmlDir      = Join-Path $coverageDir "html"
$testProject  = Join-Path $repoRoot "tests/WinWork.Core.Tests/WinWork.Core.Tests.csproj"
$testBin      = Join-Path $repoRoot "tests/WinWork.Core.Tests/bin/Debug/net9.0-windows10.0.19041.0"

New-Item -ItemType Directory -Force $coverageDir | Out-Null

$winDesktopRuntime = Get-ChildItem "C:\Program Files\dotnet\shared\Microsoft.WindowsDesktop.App" |
    Sort-Object Name -Descending | Select-Object -First 1 -ExpandProperty FullName

Write-Host "Copying Windows Desktop framework DLLs from: $winDesktopRuntime"
dotnet build $testProject -c Debug -q

Copy-Item "$winDesktopRuntime\System.Windows.Forms.dll" "$testBin\" -Force
Copy-Item "$winDesktopRuntime\System.Drawing.dll" "$testBin\" -Force -ErrorAction SilentlyContinue

Write-Host "Running tests with coverage..."
dotnet test $testProject `
    /p:CollectCoverage=true `
    /p:CoverletOutputFormat=cobertura `
    /p:CoverletOutput="$coverageXml" `
    --no-build

Write-Host "Generating report..."
reportgenerator `
    -reports:"$coverageXml" `
    -targetdir:"$htmlDir" `
    -reporttypes:"TextSummary;Html"

Write-Host ""
Get-Content (Join-Path $htmlDir "Summary.txt")
