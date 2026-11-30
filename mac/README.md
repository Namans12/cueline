# Cueline for Mac (Presenter)

Cueline is a small menu bar app that shows your script in a strip at the top of the screen. The strip is hidden from screen sharing and recordings, never takes focus from your slides, and works with no network.

Build: `./mac/build.sh` (needs the Swift command line tools; the app icon is made from `assets/icon-512.png`). The app is written to `mac/build/Cueline.app`. Run the logic checks with `cd mac && swift run PresenterChecks`.

Drop a `.md`, `.txt`, `.docx`, `.doc`, `.rtf`, `.srt`, `.vtt` or `.json` script onto the strip, or use Open Script in the menu, to load it. Word and RTF files are converted to plain text on this Mac, one paragraph per line.

In the menu, Write a Script with AI makes a prompt you can paste into any chat AI or coding agent; it asks for a Cueline presenting script (`talk.cueline.md`). Click the strip's mode pill to pause or resume, and its logo to open Settings.
