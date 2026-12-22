#!/usr/bin/env bash
# Build WorkOps for this Mac and install it, replacing (upgrading) any existing copy.
# Your data in ~/Library/Application Support is not touched.
#
#   bash scripts/mac/install.sh                # build current checkout, install, relaunch
#   bash scripts/mac/install.sh --pull         # update master first (typical upgrade)
#   bash scripts/mac/install.sh --skip-build   # install the last build in artifacts/mac
#   bash scripts/mac/install.sh --no-launch    # don't start WorkOps afterwards
#   bash scripts/mac/install.sh --dest ~/Applications
#   bash scripts/mac/install.sh --keep-backup  # keep the previous app as WorkOps.app.previous
set -euo pipefail
source "$(dirname "$0")/lib.sh"

usage() { sed -n '2,10p' "$0" | sed 's/^# \{0,1\}//'; exit "${1:-0}"; }

pull=false; branch=master; rid=""; build=true; launch=true; keep_backup=false
dest="/Applications"
while [[ $# -gt 0 ]]; do
  case "$1" in
    --pull) pull=true ;;
    --branch) branch="${2:?--branch needs a name}"; shift ;;
    --rid) validate_rid "${2:?--rid needs a value}"; rid="$2"; shift ;;
    --skip-build) build=false ;;
    --no-launch) launch=false ;;
    --dest) dest="${2:?--dest needs a folder}"; shift ;;
    --keep-backup) keep_backup=true ;;
    -h|--help) usage ;;
    *) warn "Unknown option: $1"; usage 2 ;;
  esac
  shift
done

require_macos
[[ -n "$rid" ]] || rid="$(host_rid)"
$pull && pull_branch "$branch"

built="$root/artifacts/mac/$rid/WorkOps.app"
target="$dest/WorkOps.app"
staged="$dest/.WorkOps.app.installing"
backup="$dest/WorkOps.app.previous"

if $build; then
  check_build_prerequisites # Say what's missing before a several-minute build starts.
  log "Building WorkOps ($rid) from $(source_version)"
  bash "$root/scripts/mac/build-app.sh" "$rid"
fi
[[ -d "$built" ]] || die "No build at $built (run without --skip-build)."
codesign --verify --deep --strict "$built" || die "Built app failed signature verification."

mkdir -p "$dest"
[[ -w "$dest" ]] || die "Cannot write to $dest (try --dest ~/Applications)."

# Quit a running copy so its files can be replaced. Ask nicely first so it can
# save state; only signal the process if it hasn't exited after 15 seconds.
quit_running() {
  pgrep -f "WorkOps.app/Contents/MacOS/WorkOps.Mac" >/dev/null || return 0
  log "Quitting running WorkOps"
  osascript -e "tell application id \"$bundle_id\" to quit" >/dev/null 2>&1 || true
  for _ in $(seq 1 30); do
    pgrep -f "WorkOps.app/Contents/MacOS/WorkOps.Mac" >/dev/null || return 0
    sleep 0.5
  done
  warn "WorkOps did not quit in time; sending SIGTERM"
  pkill -TERM -f "WorkOps.app/Contents/MacOS/WorkOps.Mac" || true
  sleep 2
  if pgrep -f "WorkOps.app/Contents/MacOS/WorkOps.Mac" >/dev/null; then
    die "WorkOps is still running; quit it manually and rerun."
  fi
}

# Copy next to the target first, so the swap below is two same-volume renames.
log "Staging new app in $dest"
rm -rf "$staged"
ditto "$built" "$staged"
codesign --verify --deep --strict "$staged" || { rm -rf "$staged"; die "Staged copy failed verification."; }

quit_running

upgraded=false
if [[ -d "$target" ]]; then
  old_version="$(defaults read "$target/Contents/Info.plist" CFBundleShortVersionString 2>/dev/null || echo '?')"
  log "Replacing existing install (version $old_version)"
  rm -rf "$backup"
  mv "$target" "$backup"
  upgraded=true
fi

if ! mv "$staged" "$target"; then
  warn "Install failed; restoring the previous version"
  $upgraded && mv "$backup" "$target"
  rm -rf "$staged"
  die "Could not move the new app into $dest."
fi

# A local build has no quarantine flag, but clear it in case the folder was copied around.
xattr -dr com.apple.quarantine "$target" 2>/dev/null || true
# Re-register so Finder/Launchpad pick up the new icon and metadata.
/System/Library/Frameworks/CoreServices.framework/Frameworks/LaunchServices.framework/Support/lsregister -f "$target" >/dev/null 2>&1 || true

if $upgraded && ! $keep_backup; then rm -rf "$backup"; fi

if $upgraded; then
  log "Upgraded $target to $(source_version)"
else
  log "Installed $target ($(source_version))"
fi
$keep_backup && $upgraded && echo "    Previous version kept at $backup"

if $launch; then
  log "Launching WorkOps"
  open "$target"
fi
