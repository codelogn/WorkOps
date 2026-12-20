#!/usr/bin/env bash
set -euo pipefail
root="$(cd "$(dirname "$0")/../.." && pwd)"
rid="${1:-osx-arm64}"
case "$rid" in osx-arm64|osx-x64) ;; *) echo "Use osx-arm64 or osx-x64." >&2; exit 2 ;; esac
if [[ "${2:-}" == --dry-run ]]; then
  bash "$root/scripts/mac/build-app.sh" "$rid" --dry-run
  echo "PLAN ONLY: hdiutil create WorkOps-$rid.dmg with WorkOps.app + Applications link; codesign -s -"
  exit 0
fi
[[ "$(uname -s)" == Darwin ]] || { echo "Create the DMG on macOS (or use --dry-run after the RID)." >&2; exit 2; }
command -v hdiutil >/dev/null || { echo "hdiutil is required; run on a full macOS installation." >&2; exit 2; }
bash "$root/scripts/mac/build-app.sh" "$rid"
app="$root/artifacts/mac/$rid/WorkOps.app"
stage="$(mktemp -d)"
trap 'rm -rf "$stage"' EXIT
cp -R "$app" "$stage/"
ln -s /Applications "$stage/Applications"
dmg="$root/artifacts/mac/WorkOps-$rid.dmg"
hdiutil create -volname WorkOps -srcfolder "$stage" -ov -format UDZO "$dmg"
codesign --force --sign - "$dmg"
codesign --verify "$dmg"
echo "Created $dmg (ad-hoc signed, not notarized)"
