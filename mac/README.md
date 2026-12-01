# Cueline for Mac (Presenter)

Cueline is a small menu bar app that shows your script in a strip at the top of the screen. The strip is hidden from screen sharing and recordings, never takes focus from your slides, and works with no network.

Download: [Cueline-0.1.0-mac.dmg](https://github.com/Namans12/cueline/releases/download/presenter-v0.1.0/Cueline-0.1.0-mac.dmg) (macOS 14 or later, Apple silicon Macs (M1 or later); not Intel Macs). Open it, drag Cueline into Applications, and on the first open use Open Anyway as described at the end of this page.

Build: `./mac/build.sh` (needs the Swift command line tools; the app icon is made from `assets/icon-512.png`). The app is written to `mac/build/Cueline.app`. Run the logic checks with `cd mac && swift run PresenterChecks`. To make the download files (a universal app as a `.dmg` and a `.zip` in `mac/dist/`): `./mac/package.sh`.

Drop a `.md`, `.txt`, `.docx`, `.doc`, `.rtf`, `.srt`, `.vtt` or `.json` script onto the strip, or use Open Script in the menu, to load it. Word and RTF files are converted to plain text on this Mac, one paragraph per line.

In the menu, Copy AI Prompt copies a prompt you can paste into any chat AI or coding agent; it turns your script, slides, notes or draft into a Cueline presenting script (`<talk-name>.cueline.md`) you can drop on the strip. Click the strip's mode pill to pause or resume, and its logo to open Settings. Settings (the window titled Cueline) is also a control panel: everything in the menu is there too (open or paste a script, copy the AI prompt, recent scripts, mode, pace, pause and show or hide the strip), and it stays in step with the keys and the pill. Cueline's windows open above the strip and, like the strip, never show in a screen share. To see the Settings layout without opening it: `mac/build/Cueline.app/Contents/MacOS/CuelinePresenter --settings-snapshot settings.png`.

Default keys, which work while any app is in front (change them in Settings, Keys):

- Control-Option-Space: pause or resume
- Control-Option-Up: previous line
- Control-Option-Down: next line
- Control-Option-Left: slower
- Control-Option-Right: faster
- Control-Option-H: show or hide the strip

Choose Follow my voice under Mode in the menu and the strip moves word by word as you read. When you say a line's last word, the next line comes up at once, ready to read; words and lines ease into place (no motion if Reduce motion is on in System Settings, Accessibility). It asks for the microphone and speech recognition the first time. Speech is recognised on this Mac only (Apple's SpeechAnalyzer on macOS 26 and later, otherwise SFSpeechRecognizer with on-device recognition required); it never falls back to a server, and if your language has no on-device speech the strip says so and stays on Steady pace. The first time you use a language, macOS may need the internet once to download its speech model; after that it works offline. Pause with the pause key or the pill: the microphone stops until you resume. Settings, Speech language lists only languages this Mac can recognise on-device. To see what voice mode would use without starting it: `mac/build/Cueline.app/Contents/MacOS/CuelinePresenter --speech-check`.

This build is signed ad hoc on the Mac that built it, not by an identified developer. If you copy it to another Mac, macOS blocks the first launch: try to open it once, then go to System Settings, Privacy & Security and click Open Anyway.
