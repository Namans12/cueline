---
title: Patch Precedent demo
wpm: 150
---

# Opening
[0:00.8 - 0:03.4] Every codebase is built on decisions.
[0:03.6 - 0:07.6] A patch can pass review and still quietly break one.

# The graph
[0:08.6 - 0:13.6] Patch Precedent maps the decisions in Relate's own repo into a Relate graph.
[0:13.8 - 0:17.4] Each file links to the architecture decision it cites,
[0:17.6 - 0:22.0] the commit that implemented it, and the regression checks that guard it.
[0:22.4 - 0:27.0] Citations come from the repo's own source. The rules and checks are hand-reviewed.

# The replay
[0:28.0 - 0:33.0] Then it replays each patch against the project's own, unmodified test harness.
[0:33.6 - 0:35.8] Six patches, two decisions.
[0:36.6 - 0:43.2] Three patches break a decision, and every failure is traced back to the rule it breaks.
[0:44.0 - 0:50.4] The wording changes pass, and a docs-only patch with no decision is the control.

# One patch
[0:52.4 - 0:54.0] Take token-header.
[0:54.4 - 0:59.4] It sends GITHUB_TOKEN as an Authorization header, to get a better rate limit.
[0:59.8 - 1:01.2] Looks helpful.
[1:01.8 - 1:05.8] But ADR-0585 says the installer never reads that token,
[1:06.2 - 1:09.8] and check #64 caught it in the replay. {say: and check sixty-four caught it in the replay.}
[1:10.4 - 1:15.2] The graph shows exactly which decision, commit and check are involved.

# The query
[1:16.6 - 1:23.0] One Relate query joins the patch, the file, the decision, its commit and every observed result.
[1:23.6 - 1:29.6] The whole site is built from queries like this, and you can run them yourself.

# Agents
[1:30.8 - 1:35.4] We also gave the graph to a coding agent, as an MCP tool.
[1:35.8 - 1:40.6] In a small test, it named the right decision in every run,
[1:41.0 - 1:45.6] in a third of the turns, at about half the cost.

# Close
[1:46.8 - 1:50.8] Clone it and run one command. No API key needed.
[1:51.4 - 1:55.4] Patch Precedent. Every patch has a precedent.
