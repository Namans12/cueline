# Cueline script format

A Cueline script is plain Markdown. Every line you will speak is one cue. Timing is optional: give exact times when the words must land on a moment in the video, and leave them out when the pace is up to you.

```markdown
---
title: Patch Precedent demo
wpm: 150
---

# Opening
[0:00.8 - 0:03.4] Every codebase is built on decisions.
[0:03.6] A patch can pass review and still quietly break one.

# The graph
> Graph builds node by node. Pause on the ADR.
Patch Precedent maps the decisions in Relate's own repo into a Relate graph.
And check #64 caught it. {say: And check sixty-four caught it.} {pause: 1}

# Results {wpm: 140}
Every patch was replayed against the graph.
```

## Rules

| Syntax | Meaning |
|---|---|
| `---` front matter at the top | Optional settings: `title`, `wpm` (speaking rate for untimed lines; without it the app's own setting is used, 150 unless you change it), `gap` (seconds between untimed lines, default 0.35), `lead` (seconds before the first untimed line, default 0.8). |
| `# Heading` (any level) | Starts a section. Shown as a small label above its lines. Not spoken. |
| `[m:ss - m:ss] text` | A cue with a start and an end time. |
| `[m:ss] text` | A cue with a start time. Its end is worked out from the word count, and never runs into the next timed cue. |
| `text` | An untimed cue. It starts after the previous cue and lasts as long as its words take at `wpm`. |
| `> text` | A stage note. Shown dimmed above the next cue, never timed, never spoken. |
| `{pause: 1.5}` at the end of a cue | Seconds of silence after the line, before the next untimed line starts. The prompter shows it under the line. |
| `# Heading {wpm: 130}` | A speaking rate for this section's untimed lines (a heading without one goes back to the script's rate). It wins over the app's speaking-rate setting. |
| `{say: words}` at the end of a cue | What to actually say, when it differs from what is shown (numbers, acronyms, names). The teleprompter shows the `say` text. Captions use the main text. |
| `- `, `* `, `1. ` at the start | List markers are removed, so a bulleted script works as is. |
| `<!-- comment -->` | Ignored. |
| Blank lines, and rules (`---`, `***`) between lines | Ignored. |
| A chat AI's whole answer | If it holds one ```` ```markdown ```` block, only that block is read, and Cueline says so. Other fence lines are ignored. |

**Times.** `1:02`, `1:02.5`, `0:01:02.5` (h:mm:ss), `62.5` or `62.5s`. The separator between start and end can be `-`, `->`, or `to`. Brackets are optional when the time has a colon: `0:03.6 A patch can pass review` also works.

**Long untimed paragraphs** are split into sentences, one cue each. Numbers and names such as 2.5 and Node.js stay whole.

**Pacing.** Comfortable narration is 2.2 to 2.7 words per second (130 to 160 wpm). Cueline marks any cue faster than 3.2 words per second as tight.

## Other files Cueline reads

| File | How it is read |
|---|---|
| `.md`, `.markdown`, `.txt` | As above. A plain text file with no times becomes untimed cues. |
| `.srt`, `.vtt` | Subtitle files: each subtitle becomes a timed cue. |
| `.json` | `{ "lines": [{ "start": 0.8, "end": 3.4, "text": "...", "say": "..." }] }` or a bare array of those. Times in seconds. |
| `.docx` | Word documents: each paragraph is read as one line of the format above (a line break inside it starts a new line), so Word headings and `[0:03]` times work too. |

Several files load in the order you pick them and are joined into one script. Only the first file's front matter counts. Times are always measured from the start of the video, so if you split one timed script across files, keep the times absolute.
