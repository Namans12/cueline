// Script loading for the Presenter strip: a Cueline file becomes a flat list of lines to read.
// Reuses Cueline's parser (src/parse.js), which must be loaded first.
(function () {
  const P = (window.Presenter = window.Presenter || {});
  const CP = window.Cueline.parse;

  const GAP = 0.35;
  const WORD = /[\p{L}\p{N}'’#@$%&+]+/gu;
  const WORD_FILE = 'Word files are not supported here. Save it as .md or .txt, or open it in Cueline.';

  /** Lower-cased words, with the curly apostrophe folded to a straight one. */
  const tokens = s => (String(s).match(WORD) || []).map(w => w.toLowerCase().replace(/’/g, "'"));

  /** File name and text -> Cueline text (SRT/VTT and JSON are converted, Word files refused). */
  function toCuelineText(name, text) {
    const ext = (String(name).split('.').pop() || '').toLowerCase();
    if (ext === 'docx' || ext === 'doc') throw new Error(WORD_FILE);
    if (ext === 'srt' || ext === 'vtt' || /^WEBVTT/.test(text)) return CP.subtitlesToCueline(text);
    if (ext === 'json') return CP.jsonToCueline(text);
    return text;
  }

  /** Parse a script file into { title, lines, warnings }. */
  function load(name, text, { defaultWpm = 150 } = {}) {
    const cl = toCuelineText(name, text);
    // The default only fills in when the script sets no wpm of its own (overrides would beat front matter).
    const fm = String(cl).match(/^\s*---\r?\n([\s\S]*?)\r?\n---\s*\r?\n/);
    const own = !!fm && /^\s*wpm\s*:/im.test(fm[1]);
    const parsed = CP.parseCueline(cl, own ? {} : { wpm: defaultWpm });
    const lines = parsed.cues.map((c, i) => ({
      i,
      text: c.text,
      say: c.say,
      scene: c.scene,
      note: c.note,
      pause: c.pause,
      wpm: c.sceneWpm || parsed.settings.wpm,
      shown: c.text.split(/\s+/).filter(Boolean),
      spoken: tokens(c.say || c.text),
    }));
    if (!lines.length) throw new Error('This script has no lines to read.');
    return { title: parsed.title, lines, warnings: parsed.warnings };
  }

  /** Seconds to say a line at its rate times factor. Script times are ignored. */
  const duration = (line, factor) => CP.words(line.say || line.text) / (line.wpm * factor / 60) + 0.25;

  P.script = { toCuelineText, load, tokens, duration, GAP, WORD_FILE };
})();
