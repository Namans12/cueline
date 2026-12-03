# Speech harness (Follow my voice on Windows)

Measures whether an offline speech recogniser on Windows can drive the strip's "Follow my voice" mode as well as
the Mac does. Two engines, both on this PC only (nothing leaves it; the online `Windows.Media.SpeechRecognition` is
never used):

- `--engine sapi` (default): SAPI dictation, `MS-1033-80-DESK` (en-US), with the in-process
  `SpeechRecognitionEngine` and `DictationGrammar` from `System.Speech`. Installed with Windows.
- `--engine vosk`: Vosk 0.3.38 (NuGet `Vosk`) with the small English model `vosk-model-small-en-us-0.15`, free
  dictation. Needs the model in `windows\models\` (git-ignored; see "Vosk model" below).
- `--engine app`: the app's own recogniser session (`windows\Cueline\Speech\VoskSession.cs`, compiled into the
  harness, with `VoskResults` from `Cueline.Core`), fed the WAV in the app's 100 ms chunks instead of the
  microphone. Same model.

## Run it

From the repo root (each line about 90 s; the WAVs and JSONs go to `%TEMP%`, never inside the repo):

```
dotnet run -c Release --project windows\tools\SpeechHarness
node windows\tools\speech-harness.js
dotnet run -c Release --project windows\tools\SpeechHarness -- --engine vosk
node windows\tools\speech-harness.js %TEMP%\cueline-speech-harness-vosk
```

The table below was made with these (`E` is `sapi` or `vosk`; `D` is `%TEMP%\cueline-speech-harness`):

```
dotnet run -c Release --project windows\tools\SpeechHarness -- --engine E --out D\E-david
dotnet run -c Release --project windows\tools\SpeechHarness -- --engine E --rate 0 --out D\E-david-r0
dotnet run -c Release --project windows\tools\SpeechHarness -- --engine E --voice "Microsoft Zira Desktop" --out D\E-zira
node windows\tools\speech-harness.js D\E-david        (and so on for each folder)
```

`SpeechHarness` writes a WAV and a JSON per test script. `speech-harness.js [DIR] [case ...] [--ideal SECONDS]`
replays each JSON through the page's own follower and prints the tables. It exits 1 on a wrong jump or a move
during an ad-lib. `--ideal 0.3` swaps the recogniser for a perfect one that shows each word 0.3 s after it ends,
one word at a time (the Mac target), which checks the harness itself and separates the recogniser from the page.

Options for `SpeechHarness` (before any script names; default: every `speech-scripts\*.say.txt`):

| Option | Default | What it does |
|---|---|---|
| `--engine sapi\|vosk\|app` | sapi | which recogniser (`app`: the app's own Vosk session) |
| `--out DIR` | `%TEMP%\cueline-speech-harness` (`-vosk` or `-app`) | where the WAVs and JSONs go (refused inside the repo) |
| `--voice NAME` | Microsoft David Desktop | e.g. `"Microsoft Zira Desktop"` |
| `--rate N` | -3 | synthesiser rate; -3 is about 155 wpm, a presenter's pace (0 is about 215 wpm) |
| `--hz N`, `--gap MS` | 16000, 450 | sample rate of the WAV; pause after each line |
| `--file` | off | SAPI: `SetInputToWaveFile` instead of real time (fast, but timings about 0.4 s early) |
| `--end-silence MS`, `--end-silence-ambiguous MS`, `--babble MS` | engine's | SAPI timeouts, for experiments |
| `--model DIR` | `windows\models\vosk-model-small-en-us-0.15` | Vosk model folder |
| `--chunk-ms N` | 100 | Vosk: audio per `AcceptWaveform` call |
| `--partial-words` | off | Vosk: `SetPartialWords(true)` (adds about 1 s of lag: see below) |
| `--script-grammar` | off | Vosk: only the script's words plus `[unk]` (an experiment, not safe: see below) |

## What it does

1. **Speech.** `System.Speech.Synthesis` speaks a `.say.txt` file (one line per utterance; `~` marks an ad-lib, said
   but not in the script; `# script:` names the script) into a 16 kHz mono 16-bit WAV. Each word's start comes from
   `SpeakProgress` and its end from the last non-silent viseme (these ends run 0.05 to 0.1 s after the audio's energy
   stops, so real lags are up to 0.1 s more than shown).
2. **Recognition**, no faster than real time, like a microphone. Each result is stamped with the wall-clock audio
   time it arrived (audio fed so far plus the time the engine took), the same way for both engines.
   - SAPI: the WAV goes to `SpeechRecognitionEngine` through a stream that serves the 40 ms reads SAPI asks for.
     Every `SpeechHypothesized` (partial), `SpeechRecognized` (final) and rejection is recorded.
   - Vosk: 100 ms chunks go to `VoskRecognizer.AcceptWaveform`. True means an endpoint, so `Result()` is a final;
     otherwise `PartialResult()` is the partial, recorded only when its text changes.
3. **What the page receives.** The app's own `RunningTranscript` (`Cueline.Core`, a port of the Mac's) and the
   Mac's 0.1 s throttle give a timeline of `speech(text)` calls, with `speechReset()` at the start.
4. **Replay.** `speech-harness.js` loads `src/parse.js` and `mac/web/*.js` as the presenter tests do, loads the same
   script, enters voice mode and replays the timeline. It records when the strip shows each next line and when
   the follower lights each word.

SAPI settings: `AdaptationOn` and `PersistedBackgroundAdaptation` set to 0, so synthetic speech never trains the
user's speech profile; everything else is the engine's default. File mode is not used for timings because SAPI's
`RecognizerAudioPosition` trails the audio it has read by 0.39 to 0.40 s. Vosk settings: log level -1,
`SetWords(true)` (word times on finals, for the measurements only), `SetPartialWords(false)`, `SetMaxAlternatives(0)`.

## Results on this PC

Windows 11 26320, Ryzen 9 5900HX, .NET 8.0.319, `System.Speech` 8.0.0, Vosk 0.3.38. Real-time input. Both engines
heard the same WAVs. "Delta" is when the strip showed the next line, minus the end of the line's last spoken word
(median / worst). "Lit" is when the follower reached each word, minus its end (median / p90). Repeat runs agreed
within 0.02 s. No run made a wrong jump, and no run moved or lit a word during the ad-lib.

| Voice, pace | Script | SAPI delta | Vosk delta | SAPI lit | Vosk lit | SAPI WER | Vosk WER |
|---|---|---|---|---|---|---|---|
| David -3 (145-166 wpm) | sample | +0.05 / +0.26 | +0.06 / +0.26 | +0.38 / +0.74 | +0.31 / +0.47 | 8% | 6% |
| | v2 | +0.22 / **+3.51** | +0.14 / +0.31 | +0.42 / +1.12 | +0.37 / +0.59 | 12% | 6% |
| | adlib | +0.14 / **+10.56** | +0.13 / +0.19 | +0.37 / +10.56 | +0.33 / +1.48 | 7% | 7% |
| David 0 (198-226 wpm) | sample | +0.26 / +0.38 | +0.21 / +0.33 | +0.42 / +1.34 | +0.31 / +0.44 | 20% | 8% |
| | v2 | +0.31 / **+2.75**, last line never | +0.24 / **+2.02** | +0.55 / +1.30 | +0.37 / +0.58 | 15% | 6% |
| | adlib | +0.31 / +0.49 | +0.30 / +0.32 | +0.40 / +0.97 | +0.38 / +0.55 | 0% | 2% |
| Zira -3 (147-168 wpm) | sample | +0.10 / +0.11 | +0.10 / +0.24 | +0.48 / +1.12 | +0.28 / +0.50 | 29% | 2% |
| | v2 | +2.47 / **+5.86**, skipped line 3, last line never | +0.26 / **+2.92** | +0.98 / +3.23 | +0.32 / +0.67 | 38% | 12% |
| | adlib | +0.29 / +0.35 | +0.22 / +0.65 | +0.71 / +1.29 | +0.34 / +0.81 | 14% | 2% |

**The v2 line** ("We shipped it as v2.", said "version two"; the Mac moves on at "as"):
- Vosk, David -3: moves on at "as", 0.29 s before "two" starts (0.66 s before it ends), as on the Mac.
- Vosk, David 0 and Zira: "shipped it" heard as "shifted" ("we shifted as version to"), so fewer than three words
  agree, and "too" never matches "two". The strip moved on at "our users" of the next line (+2.0 s and +2.9 s).
- SAPI: never at "as" in any run (its partials always end in a guess: "as if", "as verge", "as for"); +2.75 to
  +5.86 s.

**Ad-lib:** both engines stay put through it in every run. SAPI with David -3 heard "every rage in this quarter",
so line 2 never finished and the strip stayed a line behind for 10.6 s. Vosk heard line 2 right in all three runs.

**Raw recogniser** (all runs):

| | SAPI | Vosk |
|---|---|---|
| Partial cadence (median) | every 0.24 to 0.25 s (every event) | text changes every 0.23 to 0.40 s (about once per word) |
| Last word of a phrase first shown (median) | +0.29 to +0.40 s after it ends | +0.08 to +0.30 s (worst +1.0 s: a word that only the final got right, such as "too") |
| Final after the phrase ends | +0.64 to +0.94 s | +0.92 to +1.10 s (the model's endpoint needs 0.5 s of silence) |
| Engine's own delay | results 0.39 to 0.41 s behind the audio it has read | 0.02 to 0.04 s of processing per result |
| CPU while recognising (process, one core = 100%) | 4.5% to 6.8% | 9.2% to 14.1% (faster speech costs more) |
| Peak working set of the harness (includes the synthesiser) | 121 to 153 MB | 220 to 234 MB |

Vosk's model loads in 0.6 s and adds 114 MB to the working set (635 MB committed, mostly never touched). The first
1.5 s of a new recogniser has a few slow chunks (110 to 345 ms; later ones are 1 to 47 ms), so create it before
the presenter starts speaking. 50 ms chunks were no better than 100 ms; 200 ms chunks were 0.05 to 0.1 s worse.

**Things that looked odd, and why:**
- `SetPartialWords(true)` (`--partial-words`, David -3) made Vosk partials about 1 s late: one every 0.8 to 0.9 s,
  words lit +1.6 to +1.7 s, lines moved on +0.8 to +1.0 s. Worse, a line's last words then reached the page only
  in the final, so where the final misheard them ("this corridor") the ad-lib line was +13.1 s late and the last
  sample line never finished. With it, Vosk builds the partial from the part of the lattice it has already
  determinised, which trails the audio; without it, the partial is the best path so far. Leave it off.
- A Vosk final covers all the audio fed so far, so it must replace the whole partial. Mapping it with the end of its
  last word instead left the partial whole beside the final, and the page got the line twice for a moment.
- A Vosk final can revise words the follower already used ("this quarter" became "this corridor" after the strip
  had moved on). Nothing stepped back in any run.

**Script grammar** (`--script-grammar`, David -3): free dictation is required because presenters ad-lib, so this
is an experiment only. It was very quick (lines moved -0.20 to +0.15 s, words lit +0.11 to +0.20 s, the v2 line at
"as") and made no wrong jump here, but it is not safe: the ad-lib was forced onto script words ("[unk] grew me",
"[unk] [unk] [unk] next"), lines moved on before their last word ended, and it needs every spoken form of the
script (numbers, "v2") in its word list. Not recommended.

## Verdict

Use Vosk with the small English model. On the same audio it was as quick as SAPI or quicker (words lit +0.28 to
+0.38 s median, against SAPI's +0.37 to +0.98 s), with word errors of 2% to 12% against SAPI's 0% to 38%. Its worst
line change outside the v2 line was +0.65 s, against SAPI's +10.6 s; it never left a line unfinished or skipped
one, and it never made a wrong jump or moved during the ad-lib. The v2 line still depends on hearing "shipped it"
right: it moved on at "as" in one run of three (SAPI: none). The small model is good enough; a larger model was not
tried.

## Vosk model

`vosk-model-small-en-us-0.15.zip` from https://alphacephei.com/vosk/models (Apache 2.0, Alpha Cephei Inc).
41,205,931 bytes, SHA-256 `30f26242c4eb449f948e42cb302dd7a686cb29a3423a8367f99ff41780942498`. Unzipped into
`windows\models\vosk-model-small-en-us-0.15\` (20 entries, 70,898,967 bytes; data files only, no code). The zip
carries no licence file, so the app must ship the Apache 2.0 text with it.

The `Vosk` 0.3.38 package (Apache 2.0, 24 MB `.nupkg`) adds `Vosk.dll` (8 KB, managed) and, for win-x64,
`libvosk.dll` 26.0 MB (Kaldi and OpenFst, Apache 2.0; OpenBLAS and CLAPACK, BSD), `libstdc++-6.dll` 19.4 MB and
`libgcc_s_seh-1.dll` 1.3 MB (GCC runtime: GPL 3 with the GCC Runtime Library Exception, which allows shipping
them in any app), and `libwinpthread-1.dll` 0.6 MB (mingw-w64, MIT-style). In all about 47 MB of DLLs plus 71 MB
of model.
