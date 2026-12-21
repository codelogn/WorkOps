#!/usr/bin/env bash
# Build installable WorkOps DMG(s) from the current checkout (optionally after pulling).
#
#   bash scripts/mac/package.sh                  # DMG for this Mac's chip
#   bash scripts/mac/package.sh --pull           # update master first, then build
#   bash scripts/mac/package.sh --all            # both Apple Silicon and Intel DMGs
#   bash scripts/mac/package.sh --rid osx-arm64  # a specific architecture
#   bash scripts/mac/package.sh --test           # run the Mac test suites before packaging
#
# Output: artifacts/mac/WorkOps-<rid>.dmg (ad-hoc signed, not notarized).
set -euo pipefail
source "$(dirname "$0")/lib.sh"

usage() { sed -n '2,10p' "$0" | sed 's/^# \{0,1\}//'; exit "${1:-0}"; }

pull=false; branch=master; rids=(); all=false; run_tests=false
while [[ $# -gt 0 ]]; do
  case "$1" in
    --pull) pull=true ;;
    --branch) branch="${2:?--branch needs a name}"; shift ;;
    --rid) validate_rid "${2:?--rid needs a value}"; rids+=("$2"); shift ;;
    --all) all=true ;;
    --test) run_tests=true ;;
    -h|--help) usage ;;
    *) warn "Unknown option: $1"; usage 2 ;;
  esac
  shift
done

require_macos
$pull && pull_branch "$branch"
$all && rids=(osx-arm64 osx-x64)
[[ ${#rids[@]} -gt 0 ]] || rids=("$(host_rid)")

if $run_tests; then
  # Certificate storage rejects symlinked paths; macOS /var -> /private/var is one.
  tmp="$(mktemp -d /private/tmp/workops-tests.XXXXXX)"
  trap 'rm -rf "$tmp"' EXIT
  log "Running Mac test suites"
  TMPDIR="$tmp/" dotnet test "$root/tests/WorkOps.Mac.Tests/WorkOps.Mac.Tests.csproj" --verbosity minimal
  TMPDIR="$tmp/" dotnet test "$root/tests/WinWork.Portable.Tests/WinWork.Portable.Tests.csproj" --verbosity minimal
fi

for rid in "${rids[@]}"; do
  log "Packaging $rid from $(source_version)"
  bash "$root/scripts/mac/build-dmg.sh" "$rid"
done

log "Done. Installable images:"
for rid in "${rids[@]}"; do echo "    $root/artifacts/mac/WorkOps-$rid.dmg"; done
