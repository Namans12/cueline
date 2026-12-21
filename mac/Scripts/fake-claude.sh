#!/bin/bash
# A stand-in for `claude -p`, used only by the flow check. It prints the recorded stream in
# tests/fixtures/claude-stream.jsonl, or only its first 10 lines (a partial answer, then it exits) when the
# prompt sent on stdin contains CUTOFF.
#
# Run the flow check from the SwiftPM build (not the installed app), in the mac folder:
#   swift build
#   CUELINE_CLAUDE="$PWD/Scripts/fake-claude.sh" .build/debug/CuelinePresenter --ask-flow-check
# It prints every page call and ends with "ask-flow-check: all ok". Needs macOS 26 or later.

here="$(cd "$(dirname "$0")" && pwd)"
fixture="$here/../../tests/fixtures/claude-stream.jsonl"

if [ "$1" = "--version" ]; then echo "0.0.0 (stand-in)"; exit 0; fi

prompt="$(cat)"
case "$prompt" in
  *CUTOFF*) head -n 10 "$fixture" ;;
  *) cat "$fixture" ;;
esac
