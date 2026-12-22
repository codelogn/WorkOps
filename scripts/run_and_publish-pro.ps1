# Publishes the Pro edition to C:\bin\WinWork. Thin wrapper around run_and_publish.ps1, which does
# the build; this only fixes the edition. Pro adds Remote API, local network (Windows-Mac) sync and
# Sync & Conflicts.
& (Join-Path $PSScriptRoot "run_and_publish.ps1") -Edition Pro @args
exit $LASTEXITCODE
