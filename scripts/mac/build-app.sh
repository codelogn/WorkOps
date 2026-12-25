#!/usr/bin/env bash
# Self-contained, unsigned-distribution .app. Ad-hoc signing is not Developer ID signing.
set -euo pipefail
source "$(dirname "$0")/lib.sh"
rid="${1:-osx-arm64}"
case "$rid" in osx-arm64|osx-x64) ;; *) echo "Use osx-arm64 or osx-x64." >&2; exit 2 ;; esac
app="$root/artifacts/mac/$rid/WorkOps.app"
if [[ "${2:-}" == --dry-run ]]; then
  echo "PLAN ONLY (requires macOS): publish net9.0 self-contained for $rid to $app/Contents/MacOS"
  echo "PLAN ONLY: npm ci + npm run build the shared whiteboard app (system Node $whiteboard_node_needed, or a pinned, checksummed Node $whiteboard_node_version in a temp folder, deleted afterwards); copy dist to $app/Contents/MacOS/whiteboard-app"
  echo "PLAN ONLY: sips + iconutil convert assets/winwork-logo.png; write Info.plist"
  echo "PLAN ONLY: give WorkOps.Mac its own Mach-O UUID (scripts/mac/set-macho-uuid.pl) for Local Network privacy"
  echo "PLAN ONLY: codesign --force --deep --sign - $app; codesign --verify --deep --strict $app"
  exit 0
fi
[[ "$(uname -s)" == Darwin ]] || { echo "Build the app on macOS (or use --dry-run after the RID)." >&2; exit 2; }
check_build_prerequisites
# Everything temporary (the icon set, a downloaded Node) goes in one folder that is removed on any exit.
scratch="$(mktemp -d)"
trap 'rm -rf "$scratch"' EXIT
rm -rf "$app"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
dotnet publish "$root/apps/mac/WorkOps.Mac/WorkOps.Mac.csproj" -c Release -f net9.0 -r "$rid" \
  --self-contained true -p:PublishSingleFile=false -p:PublishTrimmed=false \
  -o "$app/Contents/MacOS"
# Whiteboards open in the browser with the same Excalidraw app Windows embeds. Its build needs Node
# $whiteboard_node_needed: a suitable system Node is used, otherwise a pinned Node is fetched into $scratch for
# this build only. Any failure here skips the whiteboard with a warning instead of stopping the build
# (WORKOPS_SKIP_WHITEBOARD=1 skips it on purpose); without it the app explains that the editor is missing.
whiteboard="$root/apps/desktop/WinWork.UI/wwwroot/whiteboard-app"
build_whiteboard() {
  if [[ -f "$whiteboard/dist/index.html" && "${WORKOPS_REBUILD_WHITEBOARD:-0}" != 1 ]]; then return 0; fi
  local node_dir
  if ! node_dir="$(system_node_dir)"; then
    mkdir -p "$scratch/node"
    node_dir="$(download_build_node "$scratch/node")" || return 1
  fi
  # PATH changes only inside this subshell, for this build.
  (cd "$whiteboard" && export PATH="$node_dir:$PATH" && npm ci --no-audit --no-fund && npm run build)
}
if [[ "${WORKOPS_SKIP_WHITEBOARD:-0}" == 1 ]]; then
  warn "WORKOPS_SKIP_WHITEBOARD=1: whiteboards will not open in this build."
elif build_whiteboard && [[ -f "$whiteboard/dist/index.html" ]]; then
  cp -R "$whiteboard/dist" "$app/Contents/MacOS/whiteboard-app"
else
  warn "The whiteboard could not be built (it needs Node $whiteboard_node_version or a system Node $whiteboard_node_needed). The rest of WorkOps is built; whiteboards will not open in this build."
fi
rm -rf "$scratch/node" # The downloaded Node is gone as soon as the whiteboard is built.
iconset="$scratch/WorkOps.iconset"
mkdir -p "$iconset"
for size in 16 32 128 256 512; do
  sips -z "$size" "$size" "$root/assets/winwork-logo.png" --out "$iconset/icon_${size}x${size}.png" >/dev/null
  double=$((size * 2))
  sips -z "$double" "$double" "$root/assets/winwork-logo.png" --out "$iconset/icon_${size}x${size}@2x.png" >/dev/null
done
iconutil -c icns "$iconset" -o "$app/Contents/Resources/WorkOps.icns"
cat > "$app/Contents/Info.plist" <<'PLIST'
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
  <key>CFBundleIdentifier</key><string>com.codelogn.workops</string>
  <key>CFBundleName</key><string>WorkOps</string>
  <key>CFBundleDisplayName</key><string>WorkOps</string>
  <key>CFBundleExecutable</key><string>WorkOps.Mac</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleIconFile</key><string>WorkOps.icns</string>
  <key>CFBundleShortVersionString</key><string>0.1.0</string>
  <key>CFBundleVersion</key><string>1</string>
  <key>LSMinimumSystemVersion</key><string>12.0</string>
  <key>NSHighResolutionCapable</key><true/>
  <!-- LAN sync: macOS asks once before WorkOps may find and connect to devices on the local network
       (Privacy & Security → Local Network). The text explains why; the service is what WorkOps advertises. -->
  <key>NSLocalNetworkUsageDescription</key><string>WorkOps finds and syncs with your other WorkOps devices (Mac or Windows) on this network.</string>
  <key>NSBonjourServices</key><array><string>_workops._tcp</string></array>
  <!-- workops://add links: Safari's Share menu shortcut and the bookmarklet send pages to Save to WorkOps. -->
  <key>CFBundleURLTypes</key><array><dict>
    <key>CFBundleURLName</key><string>com.codelogn.workops.share</string>
    <key>CFBundleURLSchemes</key><array><string>workops</string></array>
  </dict></array>
  <!-- Files and folders dropped on the Dock icon (or Open With) are offered to Save to WorkOps; never opened as documents. -->
  <key>CFBundleDocumentTypes</key><array><dict>
    <key>CFBundleTypeName</key><string>Any file or folder</string>
    <key>CFBundleTypeRole</key><string>Viewer</string>
    <key>LSHandlerRank</key><string>Alternate</string>
    <key>LSItemContentTypes</key><array><string>public.item</string><string>public.folder</string></array>
  </dict></array>
</dict></plist>
PLIST
chmod +x "$app/Contents/MacOS/WorkOps.Mac"
# Every .NET apphost shares one Mach-O UUID, and macOS Local Network privacy tells apps apart by it: give
# WorkOps its own, fixed per architecture so the user's Local Network choice survives rebuilds and upgrades.
perl "$root/scripts/mac/set-macho-uuid.pl" "$app/Contents/MacOS/WorkOps.Mac" "com.codelogn.workops/$rid"
codesign --force --deep --sign - "$app"
codesign --verify --deep --strict "$app"
echo "Built $app (ad-hoc signed, not notarized)"
