#!/bin/bash
# Builds "Cueline.app" into mac/build, with its icon made from assets/icon-512.png. Run from anywhere.
set -euo pipefail
HERE="$(cd "$(dirname "$0")" && pwd)"
ROOT="$(dirname "$HERE")"
swift build -c release --package-path "$HERE"
BIN="$(swift build -c release --package-path "$HERE" --show-bin-path)/CuelinePresenter"
APP="$HERE/build/Cueline.app"
rm -rf "$APP" "$HERE/build/Cueline Presenter.app"   # the old name too: never leave two copies
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources/web"
cp "$BIN" "$APP/Contents/MacOS/CuelinePresenter"
# The Claude Code plugin's MCP helper; the app copies it to ~/Library/Application Support/Cueline at launch.
cp "$(dirname "$BIN")/cueline-mcp" "$APP/Contents/MacOS/cueline-mcp"
cp "$HERE/Info.plist" "$APP/Contents/Info.plist"
cp -R "$HERE/web/." "$APP/Contents/Resources/web/"
cp "$ROOT/src/parse.js" "$APP/Contents/Resources/web/parse.js"

# App icon: the square mark scaled onto the macOS icon grid (412 of 512, transparent margin), in every size.
WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT
sips -z 412 412 "$ROOT/assets/icon-512.png" --out "$WORK/body.png" >/dev/null
sips -p 512 512 "$WORK/body.png" --out "$WORK/base.png" >/dev/null
SET="$WORK/Cueline.iconset"
mkdir -p "$SET"
for s in 16 32 128 256; do
  sips -z "$s" "$s" "$WORK/base.png" --out "$SET/icon_${s}x${s}.png" >/dev/null
  sips -z $((s * 2)) $((s * 2)) "$WORK/base.png" --out "$SET/icon_${s}x${s}@2x.png" >/dev/null
done
cp "$WORK/base.png" "$SET/icon_512x512.png"
iconutil -c icns "$SET" -o "$APP/Contents/Resources/Cueline.icns"

codesign --force --sign - "$APP/Contents/MacOS/cueline-mcp"   # nested code is signed before the app
codesign --force --sign - "$APP"
echo "$APP"
