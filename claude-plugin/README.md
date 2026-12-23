# Cueline plugin for Claude Code, Codex and Antigravity

Lets Claude Code, Codex and Antigravity put text and scripts on your Cueline strip (the teleprompter for Mac and Windows that is hidden from screen share).

Tools:

- `show_on_strip(text)`: shows the text on an Answer card on the strip (up to 2000 characters).
- `load_script(name, markdown)`: loads a new script on the strip, as dropping a file does. A card that is showing (from `show_on_strip` or an Ask answer) is closed first, as its × would; the tool is refused only while Ask is listening or thinking.
- `strip_status()`: the script name, the current line and the mode.

Cueline must be open. If it is not, the tools say "Cueline is not running".

## Install

Easiest: open Cueline, Settings (on Windows, its Ask page), Claude plugin, press Install. On Windows this needs a Cueline newer than 0.2.3. Or by hand, the same on both:

```bash
claude plugin marketplace add Namans12/cueline --sparse .claude-plugin claude-plugin
claude plugin install cueline@cueline
```

If you added it before 0.2.1 from `Namans12/cueline#feat/presenter`, move it to main once: `claude plugin uninstall cueline@cueline`, `claude plugin marketplace remove cueline`, then the two lines above.

Start a new Claude Code session and run `/mcp`; `cueline` should show as connected. Then try "what is on my Cueline strip".

## Codex and Antigravity

On the Mac, the same three tools work in Codex (your ChatGPT login) and Antigravity (your Google login). Easiest: open Cueline, Settings, press Add on the Codex plugin or Antigravity plugin row. Or by hand, with the helper that Cueline copies to `~/Library/Application Support/Cueline/cueline-mcp` each time it opens (open Cueline once first):

```bash
# Codex
codex mcp add cueline -- "$HOME/Library/Application Support/Cueline/cueline-mcp"
codex mcp list

# Antigravity
agy mcp add cueline "$HOME/Library/Application Support/Cueline/cueline-mcp"
agy mcp list
```

`cueline` should show in the list. Start a new Codex or Antigravity session to use it, then try "what is on my Cueline strip".

To take it away again:

```bash
codex mcp remove cueline
agy mcp remove cueline
claude plugin uninstall cueline@cueline
claude plugin marketplace remove cueline
```

Codex may ask before it calls an MCP tool. In `codex exec` (no one to ask) the call is refused with "MCP tool call requires approval". To let Codex call the Cueline tools without asking, add this to `~/.codex/config.toml` (Cueline does not change that file for you):

```toml
[mcp_servers.cueline]
default_tools_approval_mode = "approve"
```

For one run only, pass `-c 'mcp_servers.cueline.default_tools_approval_mode="approve"'` to `codex exec`.

## How it works

In Claude Code the plugin's `.mcp.json` starts `bin/cueline-mcp`, a launcher (on Windows, `bin/cueline-mcp.cmd`). It runs a small command-line tool that Cueline copies into your own folder each time it opens: `~/Library/Application Support/Cueline/cueline-mcp` on the Mac, `%LOCALAPPDATA%\Cueline\cueline-mcp.exe` on Windows. The tool passes each request to the running app, through a socket in that folder on the Mac and a named pipe on Windows, open only to you. Codex and Antigravity start the same helper from their own MCP server list. No network and no API key are involved.
