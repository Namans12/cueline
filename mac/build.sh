#!/bin/bash
# Builds "Cueline Presenter.app" into mac/build. Run from anywhere.
set -euo pipefail
HERE="$(cd "$(dirname "$0")" && pwd)"
ROOT="$(dirname "$HERE")"
swift build -c release --package-path "$HERE"
BIN="$(swift build -c release --package-path "$HERE" --show-bin-path)/CuelinePresenter"
APP="$HERE/build/Cueline Presenter.app"
rm -rf "$APP"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources/web"
cp "$BIN" "$APP/Contents/MacOS/CuelinePresenter"
cp "$HERE/Info.plist" "$APP/Contents/Info.plist"
cp -R "$HERE/web/." "$APP/Contents/Resources/web/"
cp "$ROOT/src/parse.js" "$APP/Contents/Resources/web/parse.js"
codesign --force --sign - "$APP"
echo "$APP"
