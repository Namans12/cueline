<p align="center">
  <img src="assets/icon-192.png" width="96" alt="">
</p>

<h1 align="center">Cueline</h1>

<p align="center">
  A teleprompter for calls and voice-overs.<br>
  Read your script without anyone seeing it, or record it in sync with your video.
</p>

<p align="center">
  <a href="https://github.com/Namans12/cueline/releases/latest"><img src="https://img.shields.io/github/v/release/Namans12/cueline?label=release&color=B4472A" alt="Latest release"></a>
  <a href="https://github.com/Namans12/cueline/actions/workflows/test.yml"><img src="https://github.com/Namans12/cueline/actions/workflows/test.yml/badge.svg?branch=main" alt="Tests"></a>
  <a href="LICENSE"><img src="https://img.shields.io/github/license/Namans12/cueline?color=1B1F2A" alt="MIT license"></a>
</p>

<p align="center">
  <a href="#download">Download</a> · <a href="https://namans12.github.io/cueline/">Open the website</a> · <a href="INSTALL.md">Install guide</a> · <a href="FORMAT.md">Script format</a>
</p>

![The Cueline strip showing three lines of a script, the current one filling in as it is read](docs/quick-start/strip.png)

There are two parts. Use either one on its own.

| | Cueline Presenter | Cueline website |
|---|---|---|
| **For** | Presenting on calls | Recording voice-overs |
| **What it is** | An app for Mac and Windows | A web page, with nothing to install |
| **What it does** | Shows your script in a strip above your slides, hidden from screen shares and recordings | Lights up each line when you should say it, and records your voice in sync with your video |
| **Get it** | [Download](#download) | [Open it](https://namans12.github.io/cueline/) |

Both read the same scripts: Markdown, plain text, Word and subtitles.

## Cueline Presenter

- **Hidden from screen shares and recordings.** Your audience sees your slides, not your script.
- **Moves with you.** It scrolls at a steady pace, or follows your voice word by word.
- **Never gets in the way.** It does not take the keyboard from your slides, except while you type a follow-up to Ask.
- **Private.** Speech is recognised on your computer.

### Download

| | File | Needs |
|---|---|---|
| **Mac** | [Cueline-0.2.3-mac.dmg](https://github.com/Namans12/cueline/releases/download/presenter-v0.2.3/Cueline-0.2.3-mac.dmg) or [.zip](https://github.com/Namans12/cueline/releases/download/presenter-v0.2.3/Cueline-0.2.3-mac.zip) | macOS 14 or later, Apple silicon (M1 or later). On an Intel Mac, [build it yourself](mac/README.md) |
| **Windows** | [Cueline-0.2.1-windows-x64-setup.exe](https://github.com/Namans12/cueline/releases/download/presenter-v0.2.1/Cueline-0.2.1-windows-x64-setup.exe) or [portable .zip](https://github.com/Namans12/cueline/releases/download/presenter-v0.2.1/Cueline-0.2.1-windows-x64.zip) | Windows 10 version 2004 or later, or Windows 11, 64-bit x64 |

On a Mac, the easiest way is one line in Terminal:

```bash
curl -fsSL https://raw.githubusercontent.com/Namans12/cueline/main/mac/install.sh | bash
```

> [!NOTE]
> The apps are not signed with a paid developer certificate, so the first open may show a warning.
> **Mac** says Cueline is "damaged" or offers "Move to Bin": use the Terminal line above instead.
> **Windows** says "Windows protected your PC": click **More info**, then **Run anyway**.

Step-by-step setup and removal: [INSTALL.md](INSTALL.md), or the 4-page [quick-start PDF](docs/Cueline-Quick-Start.pdf) to send to someone else.

### Ask (Mac, macOS 26 or later)

![An Ask answer card on the strip, with the caller's question above it and one-tap prompts below](docs/quick-start/answer.png)

Press Ask during a call and the strip answers the question you were just asked. It goes through your own Claude Code, Codex (ChatGPT login) or Antigravity (Google login), so there is no API key to set up. You can also type a follow-up, get a written recap, or let your assistant put scripts on the strip with the [plugin](claude-plugin/README.md).

By default Cueline listens for Ask only after you press it, and the words go to your assistant only when you ask, use a prompt or end the call with a recap. A picture of your screen goes along only if you turn that on and use its key. Audio never leaves your Mac. [What is sent, and when](mac/README.md#what-is-sent-and-when).

## The website

**[namans12.github.io/cueline](https://namans12.github.io/cueline/)** (best in Chrome or Edge)

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/web-dark.png">
  <img src="docs/images/web-light.png" alt="The Cueline website: a demo video and its timeline on the left, the script lighting up line by line on the right">
</picture>

Your scripts, videos and recordings stay in your browser. Nothing you load or record is uploaded.

1. **Load a script**, and a video if you have one. No times in the script? Tap **Space** as each line starts and Cueline sets them.
2. **Rehearse**, then **Record**. Each line fills in as you should say it.
3. **Fix single lines.** Record just the line you fluffed; the final track uses the newest take of each, or the one you pick.
4. **Download** the video with your voice on it, or a WAV that starts at exactly 0:00 of the video, so it drops into any editor in sync.

Your projects are saved in that browser. After the first visit you can install the page as an app, and it works offline.

To run it from your own computer instead, with [Node.js](https://nodejs.org) 18 or later, use the line below and open http://127.0.0.1:5173. Projects are saved per address, so the two do not share them.

```bash
npx github:Namans12/cueline
```

The full guide, with every feature, key and setting: [docs/web-app.md](docs/web-app.md).

## Writing a script

Plain Markdown. Times are optional.

```markdown
# Opening
[0:00.8 - 0:03.4] Every Monday starts with the same question.
A line with no time is timed from its word count.
> A note to yourself, never read aloud.
```

The full format is in [FORMAT.md](FORMAT.md), with examples in [examples/](examples/). To have an AI write one for you, use **Write with an agent** on the website or **Copy AI Prompt** in the app's menu.

## For developers

| Folder | What is in it |
|---|---|
| `index.html`, `src/` | The website: plain JavaScript, no build step |
| [`mac/`](mac/README.md) | The Mac app (Swift) |
| [`windows/`](windows/README.md) | The Windows app (C#, .NET 8) |
| [`claude-plugin/`](claude-plugin/README.md) | The plugin for Claude Code, Codex and Antigravity |

Run the website from a copy of the repository, and its tests:

```bash
git clone https://github.com/Namans12/cueline.git && cd cueline
node tools/serve.js
```

```bash
for f in tests/*.test.js; do node "$f" || break; done
```

There are no dependencies to install. GitHub Actions runs the tests and builds the Windows app on every push. The Mac app's checks run with `cd mac && swift run PresenterChecks`. Tests to do by hand are in [docs/TESTING.md](docs/TESTING.md), and known issues in [fixes.md](fixes.md).

## License

[MIT](LICENSE)
