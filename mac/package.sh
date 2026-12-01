#!/bin/bash
# Makes the download files for a release: a universal Cueline.app (Apple silicon and Intel), packed as
# mac/dist/Cueline-<version>-mac.dmg (drag to Applications) and mac/dist/Cueline-<version>-mac.zip.
# Run from anywhere. Needs only the Swift command line tools.
set -euo pipefail
HERE="$(cd "$(dirname "$0")" && pwd)"
"$HERE/build.sh" >/dev/null
APP="$HERE/build/Cueline.app"
VERSION="$(/usr/libexec/PlistBuddy -c 'Print :CFBundleShortVersionString' "$HERE/Info.plist")"

# Add the Intel half: build for x86_64 and join it to the Apple silicon binary build.sh made.
swift build -c release --package-path "$HERE" --triple x86_64-apple-macosx14.0 --product CuelinePresenter >/dev/null
INTEL="$(swift build -c release --package-path "$HERE" --triple x86_64-apple-macosx14.0 --show-bin-path)/CuelinePresenter"
BIN="$APP/Contents/MacOS/CuelinePresenter"
lipo -create "$BIN" "$INTEL" -output "$BIN.universal"
mv "$BIN.universal" "$BIN"
codesign --force --sign - "$APP"

DIST="$HERE/dist"
NAME="Cueline-$VERSION-mac"
rm -rf "$DIST"
mkdir -p "$DIST"
ditto -c -k --keepParent "$APP" "$DIST/$NAME.zip"

# The disk image: the app, a link to Applications to drag it onto, and a short note on the first open.
STAGE="$(mktemp -d)"
trap 'rm -rf "$STAGE"' EXIT
cp -R "$APP" "$STAGE/"
ln -s /Applications "$STAGE/Applications"
cat > "$STAGE/First open.txt" <<'EOF'
Drag Cueline into Applications, then open it from there.

This build is not signed by an identified developer, so the first time macOS
blocks it. Try to open Cueline once, then go to System Settings, Privacy &
Security, scroll down and click Open Anyway. You only need to do this once.

Cueline lives in the menu bar (top right). Drop a script on the strip to start.
EOF
hdiutil create -volname "Cueline $VERSION" -srcfolder "$STAGE" -fs HFS+ -format UDZO -ov "$DIST/$NAME.dmg" >/dev/null

lipo -archs "$BIN"
ls -1 "$DIST"
