// The Presenter strip: draws the top bar, the script lines and the progress line, and runs the steady/voice
// controller. Needs script.js and steady.js loaded first. The controller never touches the DOM, so Node can test it.
(function () {
  const P = (window.Presenter = window.Presenter || {});

  // Must match mac/web/sample.md (used when that file cannot be fetched).
  const SAMPLE = [
    '---',
    'title: Sample script',
    '---',
    '# Welcome to Cueline Presenter',
    'Your script floats here while you talk, so you never lose your place.',
    '> Press play, or let your voice lead.',
    'Lines you have said fade out, and the next ones wait just below.',
    'Speed up or slow down any time, and the strip keeps the rhythm.',
    'Open your own script from the menu bar when you are ready.',
    '',
  ].join('\n');

  const DROP_TYPES = ['md', 'markdown', 'txt', 'srt', 'vtt', 'json'];
  const TYPES_MESSAGE = 'Cueline Presenter opens .md, .txt, .srt, .vtt and .json scripts.';
  const BEFORE = 1, AFTER = 8;   // lines drawn around the current one; the page clips what does not fit

  const esc = s => String(s).replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
  const clamp = (v, lo, hi) => Math.min(hi, Math.max(lo, v));
  const ext = name => { const m = String(name).match(/\.([^./]+)$/); return m ? m[1].toLowerCase() : ''; };

  /** File name -> '' when it can be loaded, else the message to show. */
  function dropCheck(name) {
    const e = ext(name);
    if (e === 'docx' || e === 'doc') return P.script.WORD_FILE;
    return DROP_TYPES.includes(e) ? '' : TYPES_MESSAGE;
  }

  /** Bytes of a dropped file -> text, decoded like ScriptFile.swift: UTF-16 by its BOM, else strict UTF-8, else Latin-1. */
  function decodeText(bytes) {
    const b = bytes instanceof Uint8Array ? bytes : new Uint8Array(bytes);
    let t;
    if (b.length >= 2 && b[0] === 0xFF && b[1] === 0xFE) t = new TextDecoder('utf-16le').decode(b);
    else if (b.length >= 2 && b[0] === 0xFE && b[1] === 0xFF) t = new TextDecoder('utf-16be').decode(b);
    else {
      try { t = new TextDecoder('utf-8', { fatal: true }).decode(b); }
      catch (e) { t = new TextDecoder('iso-8859-1').decode(b); }
    }
    return t.charCodeAt(0) === 0xFEFF ? t.slice(1) : t;
  }

  /** Font scales tried, in order, for a current line too tall for the strip even on its own. */
  const FIT_SCALES = [1, 0.9, 0.8, 0.7, 0.6];

  /**
   * What to hide so the current line is never cut. `before`: the vertical space each element above the current
   * line takes; `curBottom`: the current line's bottom; `after`: bottoms of what follows (all as laid out with
   * nothing hidden). Returns how many leading elements to hide, which following ones to hide because they would
   * show only in part, and whether the current line still does not fit (shrink it and measure again).
   */
  function fitPlan({ avail, before, curBottom, after }) {
    let hide = 0, shift = 0;
    while (hide < before.length && curBottom - shift > avail) shift += before[hide++];
    const clip = [];
    after.forEach((bottom, i) => { if (bottom - shift > avail) clip.push(i); });
    return { hide, clip, shrink: curBottom - shift > avail };
  }

  /** view -> HTML for the strip: top bar, lines (the line before the current one, then up to 8 after it), progress. */
  function renderStrip(view) {
    const { title, lines, current, progress, word, pill, paused } = view;
    const p = clamp(progress || 0, 0, 1);
    const start = Math.max(0, current - BEFORE);
    let out = '';
    for (let i = start; i < Math.min(lines.length, current + AFTER + 1); i++) {
      const ln = lines[i];
      const cls = i < current ? 'past' : i === current ? 'cur' : 'next';
      let body;
      if (i !== current) body = `<span class="t">${esc(ln.text)}</span>`;
      else if (typeof word === 'number') {
        body = '<span class="t">' + ln.shown.map((w, k) =>
          `<span class="${k < word ? 'w said' : k === word ? 'w now' : 'w'}">${esc(w)}</span>`).join(' ') + '</span>';
      } else body = `<span class="t" style="--p:${Math.round(p * 100)}%">${esc(ln.text)}</span>`;
      if (ln.scene && (i === start || ln.scene !== lines[i - 1].scene)) out += `<div class="note scene">${esc(ln.scene)}</div>`;
      if (ln.note) out += `<div class="note">${esc(ln.note)}</div>`;
      out += `<div class="l ${cls}">${body}</div>`;
    }
    const section = lines[current].scene;
    const where = ['', title, section].filter((x, k) => k === 0 || x).map(esc).join(' · ').trim();
    const done = Math.round((current + p) / lines.length * 1000) / 10;
    return '<div class="bar"><span class="logo"><i></i><i></i><i></i></span><span class="word">Cueline</span>'
      + `<span class="title">${where}</span>`
      + `<span class="pill mode${paused ? ' paused' : ''}"><i class="dot"></i>${esc(pill)}</span>`
      + `<span class="pill count">${current + 1} / ${lines.length}</span></div>`
      + `<div class="lines">${out}</div>`
      + `<div class="prog"><i style="width:${done}%"></i></div>`;
  }

  function createController({ render, post, now, style }) {
    let script = null;             // { title, lines, warnings }
    let steady = null;
    let mode = 'steady';
    let listening = true;          // voice mode: listening or paused
    let cur = 0, progress = 0;
    let factor = 1, defaultWpm = 150;
    let override = '';             // status text from Swift (or a refused drop); replaces the pill text while set
    let lastPos = '', lastHtml = null;

    const playing = () => (mode === 'steady' ? !!steady && steady.playing() : listening);

    function pillText() {
      if (override) return override;
      if (mode === 'voice') return listening ? 'Voice · Listening' : 'Paused';
      return steady.playing() ? `Steady · ${Math.round(factor * 100)}%` : 'Paused';
    }

    function draw() {
      if (!script) return;
      const html = renderStrip({ title: script.title, lines: script.lines, current: cur, progress, word: null,
        pill: pillText(), paused: !playing() });
      if (html !== lastHtml) { lastHtml = html; render(html); }
    }

    function sync() {
      if (script && mode === 'steady') {
        const a = steady.at(now());
        cur = a.line; progress = a.progress;
      }
      draw();
      if (!script) return;
      const key = [cur, factor, playing(), mode].join('|');
      if (key !== lastPos) {
        lastPos = key;
        post({ type: 'position', line: cur, factor, playing: playing(), mode });
      }
    }

    function goto(i) {
      if (!script) return;
      cur = clamp(Math.trunc(i) || 0, 0, script.lines.length - 1); progress = 0;
      steady.jump(cur, now());
      sync();
    }

    const api = {
      /** Returns true when the script loaded. */
      load(name, text) {
        let s;
        try { s = P.script.load(name, text, { defaultWpm }); }
        catch (e) { post({ type: 'error', message: e.message || String(e) }); return false; }
        if (!s.title) s.title = String(name).replace(/\.[^./]+$/, '');
        script = s; cur = 0; progress = 0; lastPos = ''; lastHtml = null;
        steady = P.createSteady(s.lines, { factor });
        factor = steady.factor();
        post({ type: 'loaded', title: s.title, lines: s.lines.length, warnings: s.warnings });
        sync();
        return true;
      },
      /** A file dropped on the page: checked, loaded, then handed to Swift to remember. True when it loaded. */
      dropFile(name, text) {
        const refused = dropCheck(name);
        if (refused) { api.setStatus(refused); return false; }
        if (!api.load(name, text)) return false;
        override = ''; lastHtml = null; draw();
        post({ type: 'dropped', name, text });
        return true;
      },
      configure(o = {}) {
        if (o.defaultWpm != null) defaultWpm = o.defaultWpm;
        const theme = o.theme === 'paper' || o.theme === 'glass' ? o.theme : undefined;
        if (style) style({ textSize: o.textSize, opacity: o.opacity, theme });
        lastHtml = null; sync();
      },
      restore({ line, factor: f } = {}) {
        if (!script) return;
        if (f != null) factor = steady.setFactor(f, now());
        goto(line || 0);
      },
      setMode(m) {
        if (m !== 'steady' && m !== 'voice') return;
        if (m === mode) return;
        if (script) {
          if (m === 'voice') { steady.pause(now()); listening = true; }
          else steady.jump(cur, now());
        }
        mode = m; sync();
      },
      play() {
        if (!script) return;
        if (mode === 'voice') listening = true; else steady.play(now());
        sync();
      },
      pause() {
        if (!script) return;
        if (mode === 'voice') listening = false; else steady.pause(now());
        sync();
      },
      toggle() { if (playing()) api.pause(); else api.play(); },
      back() { goto(cur - 1); },
      forward() { goto(cur + 1); },
      slower() { step(-0.05); },
      faster() { step(0.05); },
      tick: sync,
      setStatus(text) { override = String(text || ''); draw(); },
      /** The current line's effective words per minute (null before a script loads). */
      wpm() { return script ? Math.round(script.lines[cur].wpm * factor) : null; },
    };

    function step(d) {
      if (!script) return;
      factor = steady.setFactor(factor + d, now());
      sync();
    }

    return api;
  }

  P.renderStrip = renderStrip;
  P.createController = createController;
  P.dropCheck = dropCheck;
  P.decodeText = decodeText;
  P.fitPlan = fitPlan;
  P.FIT_SCALES = FIT_SCALES;
  P.SAMPLE = SAMPLE;
})();
