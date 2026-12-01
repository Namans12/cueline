#!/bin/bash
# Makes the download files for a release: Cueline.app for Apple silicon (M1 and later), packed as
# mac/dist/Cueline-<version>-mac.dmg (drag to Applications) and mac/dist/Cueline-<version>-mac.zip.
# Run from anywhere. Needs only the Swift command line tools.
set -euo pipefail
HERE="$(cd "$(dirname "$0")" && pwd)"
"$HERE/build.sh" >/dev/null
APP="$HERE/build/Cueline.app"
VERSION="$(/usr/libexec/PlistBuddy -c 'Print :CFBundleShortVersionString' "$HERE/Info.plist")"

BIN="$APP/Contents/MacOS/CuelinePresenter"   # Apple silicon only (M1 and later); no Intel build

DIST="$HERE/dist"
NAME="Cueline-$VERSION-mac"
rm -rf "$DIST"
mkdir -p "$DIST"
# No extended attributes in the zip: unzip turns them into "._" files inside the app, which breaks its signature
# and makes macOS call the app damaged.
CLEAN=(--norsrc --noextattr --noqtn --noacl)
ditto -c -k --keepParent "${CLEAN[@]}" "$APP" "$DIST/$NAME.zip"

# The disk image: the app, a link to Applications to drag it onto, and a short note on the first open.
STAGE="$(mktemp -d)"
trap 'rm -rf "$STAGE"' EXIT
ditto "${CLEAN[@]}" "$APP" "$STAGE/Cueline.app"
ln -s /Applications "$STAGE/Applications"
cat > "$STAGE/First open.txt" <<'EOF'
Drag Cueline into Applications, then open it from there.

This build is not signed by an identified developer, so macOS may refuse the
first open. If it says Cueline is "damaged" or offers only "Move to Bin", open
Terminal (Applications, Utilities), paste this line, press Return, then open
Cueline again:

    xattr -dr com.apple.quarantine /Applications/Cueline.app

If it says Apple cannot check it for malicious software, go to System Settings,
Privacy & Security, scroll down and click Open Anyway. You only need to do this once.

Cueline lives in the menu bar (top right). Drop a script on the strip to start.
EOF
hdiutil create -volname "Cueline $VERSION" -srcfolder "$STAGE" -fs HFS+ -format UDZO -ov "$DIST/$NAME.dmg" >/dev/null

# Check what people will really get: the zip opened with plain unzip must still pass the signature check.
CHECK="$(mktemp -d)"
unzip -q "$DIST/$NAME.zip" -d "$CHECK"
codesign --verify --strict "$CHECK/Cueline.app"
[ -z "$(find "$CHECK" -name '._*')" ] || { echo "the zip contains ._ files" >&2; exit 1; }
rm -rf "$CHECK"

lipo -archs "$BIN"
ls -1 "$DIST"
