#!/usr/bin/env bash
set -euo pipefail
root="$(cd "$(dirname "$0")/../.." && pwd)"
if [[ "$(uname -s)" != Darwin ]]; then
  echo "WorkOps.Mac requires macOS. For Linux logic tests: dotnet test tests/WorkOps.Mac.Tests" >&2
  exit 2
fi
command -v dotnet >/dev/null || { echo "Install the .NET 9 SDK: https://dotnet.microsoft.com/download/dotnet/9.0" >&2; exit 2; }
exec dotnet run --project "$root/apps/mac/WorkOps.Mac/WorkOps.Mac.csproj" "$@"
