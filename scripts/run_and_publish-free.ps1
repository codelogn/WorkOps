# Publishes the Free edition to C:\bin\WinWork. Thin wrapper around run_and_publish.ps1, which does
# the build; this only fixes the edition. Pro-only pages (Remote API, local network sync,
# Sync & Conflicts) are hidden in this build.
& (Join-Path $PSScriptRoot "run_and_publish.ps1") -Edition Free @args
exit $LASTEXITCODE
