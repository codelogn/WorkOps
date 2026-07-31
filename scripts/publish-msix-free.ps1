# Builds the Free-edition MSIX. Thin wrapper around publish-msix.ps1 — see that script and
# docs\ms-store\TESTING.md for what this actually does and how to sideload-install the result.
# Extra switches (e.g. -StoreSubmission, -FixedVersion) pass straight through.
& (Join-Path $PSScriptRoot "publish-msix.ps1") -Edition Free @args
exit $LASTEXITCODE
