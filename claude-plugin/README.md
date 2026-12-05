# Cueline plugin for Claude Code

Lets Claude Code put text and scripts on your Cueline strip (the Mac teleprompter that is hidden from screen share).

Tools:

- `show_on_strip(text)`: shows the text on an Answer card on the strip (up to 2000 characters).
- `load_script(name, markdown)`: loads a new script on the strip, as dropping a file does.
- `strip_status()`: the script name, the current line and the mode.

Cueline must be open. If it is not, the tools say "Cueline is not running".

## Install

Easiest: open Cueline, Settings, Claude plugin, press Install. Or by hand:

```bash
claude plugin marketplace add Namans12/cueline#feat/presenter --sparse .claude-plugin claude-plugin
claude plugin install cueline@cueline
```

(When the `feat/presenter` branch is merged to main, the source becomes `Namans12/cueline`.)

Start a new Claude Code session and run `/mcp`; `cueline` should show as connected. Then try "what is on my Cueline strip".

## How it works

The plugin's `.mcp.json` starts `~/Library/Application Support/Cueline/cueline-mcp`, a small command-line tool that Cueline copies there each time it opens. The tool passes each request to the running app through a socket in that folder, readable only by you. No network and no API key are involved.
