#!/bin/bash
# Installs Cueline for Mac in one step. Downloading with curl (not a browser) means macOS does not mark the
# app "from the internet", so it opens with no "damaged" or "Move to Bin" warning.
#
#   curl -fsSL https://raw.githubusercontent.com/Namans12/cueline/feat/presenter/mac/install.sh | bash
#
# Puts Cueline.app in /Applications (or ~/Applications if that is not writable) and opens it.
# Settings, for testing: CUELINE_TAG (release tag), CUELINE_DEST (folder), CUELINE_NO_OPEN=1.
set -euo pipefail

TAG="${CUELINE_TAG:-presenter-v0.1.0}"
VERSION="${TAG#presenter-v}"
URL="https://github.com/Namans12/cueline/releases/download/$TAG/Cueline-$VERSION-mac.zip"
DEST="${CUELINE_DEST:-/Applications}"
BUILD_HELP="To build it on this Mac instead, see https://github.com/Namans12/cueline/blob/feat/presenter/mac/README.md"

fail() { echo "Cueline was not installed: $1" >&2; exit 1; }

[ "$(uname -s)" = "Darwin" ] || fail "this is the Mac version. Windows is on the same release page."
[ "$(sysctl -n hw.optional.arm64 2>/dev/null || echo 0)" = "1" ] || fail "the download is for Apple silicon Macs (M1 or later). $BUILD_HELP"
[ "$(sw_vers -productVersion | cut -d. -f1)" -ge 14 ] || fail "Cueline needs macOS 14 or later."

if [ ! -d "$DEST" ] || [ ! -w "$DEST" ]; then
  DEST="$HOME/Applications"
  mkdir -p "$DEST"
fi

WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT

echo "Downloading Cueline $VERSION..."
curl -fL --progress-bar -o "$WORK/Cueline.zip" "$URL" || fail "the download did not work. Check the internet connection and try again."
unzip -q "$WORK/Cueline.zip" -d "$WORK/unzipped" || fail "the download was not a valid zip."
[ -d "$WORK/unzipped/Cueline.app" ] || fail "Cueline.app was not in the download."

pkill -f "$DEST/Cueline.app/Contents/MacOS/CuelinePresenter" 2>/dev/null || true   # the installed copy, if running
rm -rf "$DEST/Cueline.app"
mv "$WORK/unzipped/Cueline.app" "$DEST/Cueline.app"
xattr -dr com.apple.quarantine "$DEST/Cueline.app" 2>/dev/null || true
codesign --verify "$DEST/Cueline.app" 2>/dev/null || fail "the app did not pass its signature check."

echo "Installed in $DEST. Cueline lives in the menu bar (top right)."
[ -n "${CUELINE_NO_OPEN:-}" ] || open "$DEST/Cueline.app"
