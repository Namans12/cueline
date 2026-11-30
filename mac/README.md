# Cueline Presenter (Mac)

A small menu bar app that shows your script in a strip at the top of the screen. The strip is hidden from screen sharing and recordings, never takes focus from your slides, and works with no network.

Build: `./mac/build.sh` (needs the Swift command line tools). The app is written to `mac/build/Cueline Presenter.app`. Run the logic checks with `cd mac && swift run PresenterChecks`.

Drop a `.md`, `.txt`, `.srt`, `.vtt` or `.json` script onto the strip to load it.
