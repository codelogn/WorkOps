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

# ---- Node for the whiteboard build -------------------------------------------------------------
# The whiteboard (Excalidraw) build uses Vite (rolldown-vite 7), which needs Node ^20.19 or >= 22.12.
# A suitable system Node is used as is. Otherwise a pinned official Node is downloaded from nodejs.org
# into a temporary folder, checked against the SHA-256 pinned here and the one nodejs.org publishes,
# used only for this build (nothing is added to PATH, shell profiles or Homebrew) and deleted afterwards.
whiteboard_node_version="22.12.0"
whiteboard_node_sha_arm64="293dcc6c2408da21562d135b0412525e381bb6fe150d688edb58fe850d0f3e13"
whiteboard_node_sha_x64="52bc25dd026db7247c3c00439afdb83e95087248267f02d6c1a7250d1f896173"
whiteboard_node_needed="20.19 or 22.12+"

# True when "vMAJOR.MINOR.PATCH" (or MAJOR.MINOR.PATCH) can build the whiteboard.
node_version_ok() {
  local v="${1#v}" major minor
  major="${v%%.*}"; minor="${v#*.}"; minor="${minor%%.*}"
  [[ "$major" =~ ^[0-9]+$ && "$minor" =~ ^[0-9]+$ ]] || return 1
  (( (major == 20 && minor >= 19) || (major == 22 && minor >= 12) || major >= 23 ))
}

# The folder of a system Node that can build the whiteboard, if there is one.
system_node_dir() {
  command -v node >/dev/null && command -v npm >/dev/null || return 1
  node_version_ok "$(node -v 2>/dev/null)" || return 1
  dirname "$(command -v node)"
}

# Downloads the pinned Node into "$1" (a new empty temporary folder) and prints its bin folder.
# Returns non-zero, with a warning, when it can't be downloaded or doesn't match the pinned checksum.
download_build_node() {
  local into="$1" arch sha name base
  case "$(host_rid)" in osx-arm64) arch=arm64; sha="$whiteboard_node_sha_arm64" ;; *) arch=x64; sha="$whiteboard_node_sha_x64" ;; esac
  name="node-v$whiteboard_node_version-darwin-$arch"
  base="https://nodejs.org/dist/v$whiteboard_node_version"
  command -v curl >/dev/null && command -v shasum >/dev/null || { warn "curl or shasum is missing; can't fetch Node."; return 1; }
  log "Fetching Node $whiteboard_node_version ($arch) for the whiteboard build only; it is deleted afterwards" >&2
  curl -fsSL --proto '=https' --tlsv1.2 "$base/$name.tar.gz" -o "$into/$name.tar.gz" || { warn "Node download failed."; return 1; }
  curl -fsSL --proto '=https' --tlsv1.2 "$base/SHASUMS256.txt" -o "$into/SHASUMS256.txt" || { warn "Node checksum download failed."; return 1; }
  local actual published
  actual="$(shasum -a 256 "$into/$name.tar.gz" | awk '{print $1}')"
  published="$(awk -v f="$name.tar.gz" '$2 == f {print $1}' "$into/SHASUMS256.txt")"
  if [[ "$actual" != "$sha" || "$published" != "$sha" ]]; then
    warn "The downloaded Node does not match its checksum; not using it."
    return 1
  fi
  tar -xzf "$into/$name.tar.gz" -C "$into" || { warn "Could not unpack Node."; return 1; }
  echo "$into/$name/bin"
}

# Checks what a build needs before it starts, so a long build does not stop partway.
# Hard requirements stop the script; the whiteboard's Node is only reported (it is fetched if needed).
check_build_prerequisites() {
  local missing=()
  command -v dotnet >/dev/null || missing+=(".NET SDK 9 or newer (https://dotnet.microsoft.com/download)")
  if command -v dotnet >/dev/null && ! dotnet --list-sdks 2>/dev/null | awk '{split($1, v, "."); if (v[1] >= 9) found=1} END {exit !found}'; then
    missing+=(".NET SDK 9 or newer (found $(dotnet --version 2>/dev/null || echo none))")
  fi
  for tool in sips iconutil codesign; do
    command -v "$tool" >/dev/null || { missing+=("Xcode Command Line Tools ($tool): run xcode-select --install"); break; }
  done
  [[ -f "$root/assets/winwork-logo.png" ]] || missing+=("assets/winwork-logo.png (restore it from the repository)")
  if (( ${#missing[@]} > 0 )); then
    printf '\033[1;31merror:\033[0m This Mac is missing what the build needs:\n' >&2
    printf '  - %s\n' "${missing[@]}" >&2
    exit 2
  fi
  local whiteboard="$root/apps/desktop/WinWork.UI/wwwroot/whiteboard-app"
  if [[ "${WORKOPS_SKIP_WHITEBOARD:-0}" == 1 ]]; then
    log "Whiteboard build skipped (WORKOPS_SKIP_WHITEBOARD=1)"
  elif [[ -f "$whiteboard/dist/index.html" && "${WORKOPS_REBUILD_WHITEBOARD:-0}" != 1 ]]; then
    log "Whiteboard: using the existing build"
  elif system_node_dir >/dev/null; then
    log "Whiteboard: building with your Node $(node -v)"
  else
    log "Whiteboard: needs Node $whiteboard_node_needed; your Mac has $(command -v node >/dev/null && node -v || echo none), so the build will fetch Node $whiteboard_node_version just for itself and delete it afterwards"
  fi
}
