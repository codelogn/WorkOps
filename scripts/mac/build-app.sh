#!/usr/bin/env bash
# Self-contained, unsigned-distribution .app. Ad-hoc signing is not Developer ID signing.
set -euo pipefail
root="$(cd "$(dirname "$0")/../.." && pwd)"
rid="${1:-osx-arm64}"
case "$rid" in osx-arm64|osx-x64) ;; *) echo "Use osx-arm64 or osx-x64." >&2; exit 2 ;; esac
app="$root/artifacts/mac/$rid/WorkOps.app"
if [[ "${2:-}" == --dry-run ]]; then
  echo "PLAN ONLY (requires macOS): publish net9.0 self-contained for $rid to $app/Contents/MacOS"
  echo "PLAN ONLY: npm ci + npm run build the shared whiteboard app; copy dist to $app/Contents/MacOS/whiteboard-app"
  echo "PLAN ONLY: sips + iconutil convert assets/winwork-logo.png; write Info.plist"
  echo "PLAN ONLY: codesign --force --deep --sign - $app; codesign --verify --deep --strict $app"
  exit 0
fi
[[ "$(uname -s)" == Darwin ]] || { echo "Build the app on macOS (or use --dry-run after the RID)." >&2; exit 2; }
for tool in dotnet sips iconutil codesign; do
  command -v "$tool" >/dev/null || { echo "Missing $tool. Install .NET 9 and Xcode Command Line Tools (xcode-select --install)." >&2; exit 2; }
done
[[ -f "$root/assets/winwork-logo.png" ]] || { echo "Restore assets/winwork-logo.png from the repository." >&2; exit 2; }
rm -rf "$app"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
dotnet publish "$root/apps/mac/WorkOps.Mac/WorkOps.Mac.csproj" -c Release -f net9.0 -r "$rid" \
  --self-contained true -p:PublishSingleFile=false -p:PublishTrimmed=false \
  -o "$app/Contents/MacOS"
# Whiteboards open in the browser with the same Excalidraw app Windows embeds. Bundle its build when npm is
# available (WORKOPS_SKIP_WHITEBOARD=1 skips it); without it the app explains that the editor is missing.
whiteboard="$root/apps/desktop/WinWork.UI/wwwroot/whiteboard-app"
if [[ "${WORKOPS_SKIP_WHITEBOARD:-0}" != 1 ]] && command -v npm >/dev/null; then
  if [[ ! -f "$whiteboard/dist/index.html" || "${WORKOPS_REBUILD_WHITEBOARD:-0}" == 1 ]]; then
    (cd "$whiteboard" && npm ci --no-audit --no-fund && npm run build)
  fi
  cp -R "$whiteboard/dist" "$app/Contents/MacOS/whiteboard-app"
else
  echo "Note: npm not found or WORKOPS_SKIP_WHITEBOARD=1; whiteboards will not open in this build." >&2
fi
iconset="$(mktemp -d)/WorkOps.iconset"
mkdir -p "$iconset"
trap 'rm -rf "$(dirname "$iconset")"' EXIT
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
</dict></plist>
PLIST
chmod +x "$app/Contents/MacOS/WorkOps.Mac"
codesign --force --deep --sign - "$app"
codesign --verify --deep --strict "$app"
echo "Built $app (ad-hoc signed, not notarized)"
