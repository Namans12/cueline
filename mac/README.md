# Cueline for Mac (Presenter)

Cueline is a small menu bar app that shows your script in a strip at the top of the screen. The strip is hidden from screen sharing and recordings, never takes focus from your slides, and works with no network.

Build: `./mac/build.sh` (needs the Swift command line tools; the app icon is made from `assets/icon-512.png`). The app is written to `mac/build/Cueline.app`. Run the logic checks with `cd mac && swift run PresenterChecks`.

Drop a `.md`, `.txt`, `.docx`, `.doc`, `.rtf`, `.srt`, `.vtt` or `.json` script onto the strip, or use Open Script in the menu, to load it. Word and RTF files are converted to plain text on this Mac, one paragraph per line.

In the menu, Write a Script with AI makes a prompt you can paste into any chat AI or coding agent; it asks for a Cueline presenting script (`talk.cueline.md`). Click the strip's mode pill to pause or resume, and its logo to open Settings.

Mode, Follow my voice moves the strip word by word as you read. It asks for the microphone and speech recognition the first time. Speech is recognised on this Mac only (Apple's SpeechAnalyzer on macOS 26 and later, otherwise SFSpeechRecognizer with on-device recognition required); it never falls back to a server, and if your language has no on-device speech the strip says so and stays on Steady pace. The first time you use a language, macOS may need the internet once to download its speech model; after that it works offline. Pause with the pause key or the pill: the microphone stops until you resume. Settings, Speech language lists only languages this Mac can recognise on-device. To see what voice mode would use without starting it: `mac/build/Cueline.app/Contents/MacOS/CuelinePresenter --speech-check`.
