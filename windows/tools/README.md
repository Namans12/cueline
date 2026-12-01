# Speech harness (Follow my voice on Windows)

Measures whether Windows' offline speech recogniser (SAPI dictation through `System.Speech`) can drive the strip's
"Follow my voice" mode as well as the Mac does. Nothing leaves the PC: the speech is made and recognised here, by
`MS-1033-80-DESK` (en-US), with the in-process `SpeechRecognitionEngine` and `DictationGrammar`. The online
`Windows.Media.SpeechRecognition` is never used.

## Run it

From the repo root:

```
dotnet run -c Release --project windows\tools\SpeechHarness
node windows\tools\speech-harness.js
```

The first builds and runs `SpeechHarness`, which writes a WAV and a JSON per test script to
`%TEMP%\cueline-speech-harness` (never inside the repo). The second replays each JSON through the page's own
follower and prints the tables. It exits 1 on a wrong jump or a move during an ad-lib. About 90 s in all.

Options for `SpeechHarness` (before any script names; default: every `speech-scripts\*.say.txt`):

| Option | Default | What it does |
|---|---|---|
| `--out DIR` | `%TEMP%\cueline-speech-harness` | where the WAVs and JSONs go (refused inside the repo) |
| `--file` | off | `SetInputToWaveFile` instead of real time (fast, but its timings are wrong: see below) |
| `--voice NAME` | Microsoft David Desktop | e.g. `"Microsoft Zira Desktop"` |
| `--rate N` | -3 | synthesiser rate; -3 is about 155 wpm, a presenter's pace (0 is about 215 wpm) |
| `--hz N` | 16000 | sample rate of the WAV |
| `--gap MS` | 450 | pause after each line |
| `--end-silence MS`, `--end-silence-ambiguous MS`, `--babble MS` | engine's | SAPI timeouts, for experiments |

`speech-harness.js [DIR] [case ...] [--ideal SECONDS]` reads `DIR` (same default). `--ideal 0.3` swaps SAPI for a
perfect recogniser that shows each word 0.3 s after it ends, one word at a time: the Mac target. It checks the
harness itself and separates the recogniser from the page.

## What it does

1. **Speech.** `System.Speech.Synthesis` speaks a `.say.txt` file (one line per utterance; `~` marks an ad-lib, said
   but not in the script; `# script:` names the script) into a 16 kHz mono 16-bit WAV. Each word's start comes from
   `SpeakProgress` and its end from the last non-silent viseme (these ends run 0.05 to 0.1 s after the audio's energy
   stops, so real lags are up to 0.1 s more than shown).
2. **Recognition.** The WAV goes to `SpeechRecognitionEngine` through a stream that serves it no faster than real
   time, in the 40 ms reads SAPI asks for, like a microphone. Every `SpeechHypothesized` (partial),
   `SpeechRecognized` (final) and rejection is recorded with the wall-clock audio time it arrived.
3. **What the page receives.** The Mac's `RunningTranscript` (final text plus the latest partial) and 0.1 s
   throttle, ported, give a timeline of `speech(text)` calls, with `speechReset()` at the start.
4. **Replay.** `speech-harness.js` loads `src/parse.js` and `mac/web/*.js` as the presenter tests do, loads the same
   script, enters voice mode and replays the timeline. It records when the strip shows each next line and when
   the follower lights each word.

Settings used: `AdaptationOn` and `PersistedBackgroundAdaptation` set to 0, so synthetic speech never trains the
user's speech profile. Everything else is the engine's default (`EndSilenceTimeout` 150 ms, ambiguous 500 ms, babble
timeout off). The engine takes the audio as 16 kHz 16-bit mono, its native rate.

Why real time and not `SetInputToWaveFile`: with a file, the only clock is `RecognizerAudioPosition`, and in real
time that position trails the audio the engine has already read by 0.39 to 0.40 s on every event. So file-mode
timings come out about 0.4 s too early (even before the word ends). The recognised text is identical in both modes.

## Results on this PC

Windows 11 26320, .NET 8.0.319, `System.Speech` 8.0.0. Real-time input, David at rate -3 (145 to 166 wpm). Two runs
gave the same text and timings within 0.01 s. "Delta" is when the strip showed the next line, minus the end of the
line's last spoken word.

| Script | Delta median | Delta worst | Wrong jumps | Word lit after it ends (median, p90) | Word error rate |
|---|---|---|---|---|---|
| sample (mac/web/sample.md) | +0.05 s | +0.26 s | none | +0.38 s, +0.75 s | 8% |
| v2 | +0.22 s | **+3.50 s** (the v2 line) | none | +0.41 s, +1.12 s | 12% |
| adlib | +0.13 s | **+10.56 s** (line 2) | none | +0.38 s, +10.56 s | 7% |

Raw SAPI partials: one every 0.24 s (p90 0.29 s); a phrase's last word first shows 0.28 to 0.32 s after it ends
(worst 0.45 s); the final comes 0.75 to 0.95 s after it.

- **v2 line** ("We shipped it as v2.", said "version two"): the strip did not move on at "as". It moved at 11.60 s,
  on "users love it" of the next line, 3.5 s after "two" and 1.7 s after "Our" began. SAPI's partials always carry
  a guess at the word in progress, so the transcript never ends on "as": "we shipped it as if", "as verge",
  "as version", "as version two". The same at rate 0 ("as for") and with Zira ("we shipped as for", "it" lost).
  "Our" was heard as "are" in every run, which is why the next line needed three more words.
- **Ad-lib:** no jump and no word lit in any run. But line 2 ("...every region this quarter") never finished: SAPI
  heard "every rage in this quarter", so fewer than three words agreed, and the strip stayed on line 2 through the
  ad-lib until "two engineers for" of line 3 (10.6 s late).
- **Other voice and pace:** Zira at rate -3 had 14% to 38% word errors; on v2 line 1 was 2.5 s late, the strip
  skipped line 3 (it went from line 2 to 4 after line 3 was read) and the last line never finished. David at rate 0
  (about 200 to 225 wpm): deltas +0.26 to +0.32 s median, v2 line +2.75 s, last v2 line never finished ("mobile at").
- **Ideal recogniser** (`--ideal 0.3`): every line moves on 0.30 s after its end and the v2 line moves on at "as",
  0.64 s before "two" ends and well before the next line, as on the Mac. So the page and harness are right, and the
  misses above come from SAPI.

What was tried to rule out settings: 8 kHz audio makes it much worse (25% to 29% word errors); 22.05 and 44.1 kHz are
no better overall than 16 kHz (4% to 18%). `EndSilenceTimeout` 50/150 ms and 500/1500 ms change only when finals come, not the partials;
the v2 line is still 1.9 to 3.2 s late (file-mode timings, so about 0.4 s more in real time). Babble timeout is already off.

## Verdict

SAPI dictation is as quick as the Mac (partials every 0.24 s, about 0.3 s behind the voice) and never made a wrong
jump or moved on an ad-lib. But it is clearly less accurate, even on clean synthetic speech from Microsoft's own
voices, and its partials always end in a guess at the word in progress. One misheard word near a line's end leaves
the strip a whole line behind (3.5 s and 10.6 s here), and the v2 line never moves on at "as" as it does on the Mac.
That is enough to justify offering Vosk to the user (measure it with this same harness before adopting it).
