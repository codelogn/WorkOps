#!/usr/bin/env bash
# Shared helpers for scripts/mac/package.sh and scripts/mac/install.sh. Source, don't run.

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
bundle_id="com.codelogn.workops"

log()  { printf '\033[1;34m==>\033[0m %s\n' "$*"; }
warn() { printf '\033[1;33mwarning:\033[0m %s\n' "$*" >&2; }
die()  { printf '\033[1;31merror:\033[0m %s\n' "$*" >&2; exit 1; }

require_macos() {
  [[ "$(uname -s)" == Darwin ]] || die "This script must run on macOS."
}

# osx-arm64 on Apple Silicon, osx-x64 on Intel. Rosetta shells report x86_64,
# so ask sysctl whether the hardware is actually arm64.
host_rid() {
  if [[ "$(sysctl -n hw.optional.arm64 2>/dev/null || echo 0)" == 1 ]]; then
    echo osx-arm64
  else
    echo osx-x64
  fi
}

validate_rid() {
  case "$1" in osx-arm64|osx-x64) ;; *) die "Unknown RID '$1' (use osx-arm64 or osx-x64)." ;; esac
}

# Switch to <branch> and fast-forward it from origin. Never merges, rebases or
# discards local work: if git can't fast-forward cleanly, stop and say why.
pull_branch() {
  local branch="$1"
  command -v git >/dev/null || die "git is not installed."
  cd "$root"
  local current
  current="$(git rev-parse --abbrev-ref HEAD)"
  log "Fetching origin"
  git fetch origin "$branch" || die "git fetch failed."
  if [[ "$current" != "$branch" ]]; then
    log "Switching from '$current' to '$branch'"
    git checkout "$branch" || die "Could not switch to '$branch' (commit or stash conflicting changes first)."
  fi
  log "Fast-forwarding '$branch' from origin/$branch"
  git merge --ff-only "origin/$branch" \
    || die "'$branch' has diverged from origin/$branch; resolve it manually, then rerun."
}

source_version() {
  (cd "$root" && git describe --always --dirty 2>/dev/null) || echo unknown
}
