// The Presenter strip: draws a few script lines and runs the steady/voice controller.
// Needs script.js and steady.js loaded first. The controller never touches the DOM, so Node can test it.
(function () {
  const P = (window.Presenter = window.Presenter || {});

  const SAMPLE = [
    '# Welcome to Cueline Presenter',
    'Your script floats here while you talk, so you never lose your place.',
    '> Press play, or let your voice lead.',
    'Lines you have said fade out, and the next ones wait just below.',
    'Speed up or slow down any time, and the strip keeps the rhythm.',
    'Open your own script from the menu bar when you are ready.',
    '',
  ].join('\n');

  const esc = s => String(s).replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));

  /** view -> HTML string. The current line sits second from the top when 3 or more lines show. */
  function renderStrip(view) {
    const { lines, current, progress, visible, word, status } = view;
    const start = Math.max(0, current - (visible >= 3 ? 1 : 0));
    let out = '';
    for (let i = start; i < Math.min(lines.length, start + visible); i++) {
      const ln = lines[i];
      const cls = i < current ? 'past' : i === current ? 'cur' : 'next';
      let body;
      if (i !== current) body = `<span class="t">${esc(ln.text)}</span>`;
      else if (typeof word === 'number') {
        body = '<span class="t">' + ln.shown.map((w, k) =>
          `<span class="${k < word ? 'w said' : k === word ? 'w now' : 'w'}">${esc(w)}</span>`).join(' ') + '</span>';
      } else body = `<span class="t" style="--p:${Math.round(Math.max(0, Math.min(1, progress)) * 100)}%">${esc(ln.text)}</span>`;
      if (ln.scene && (i === start || ln.scene !== lines[i - 1].scene)) out += `<div class="note scene">${esc(ln.scene)}</div>`;
      if (ln.note) out += `<div class="note">${esc(ln.note)}</div>`;
      out += `<div class="l ${cls}">${body}</div>`;
    }
    return `${out}<div class="status">${esc(status)}</div>`;
  }

  const clamp = (v, lo, hi) => Math.min(hi, Math.max(lo, v));

  function createController({ render, post, now, style }) {
    let script = null;             // { title, lines, warnings }
    let steady = null;
    let mode = 'steady';
    let listening = true;          // voice mode: listening or paused
    let cur = 0, progress = 0;
    let factor = 1, visible = 3, defaultWpm = 150;
    let swiftStatus = '';
    let lastPos = '', lastHtml = null;

    const playing = () => (mode === 'steady' ? !!steady && steady.playing() : listening);

    function statusText() {
      let s;
      if (!script) s = '';
      else if (mode === 'voice') s = listening ? 'Voice · Listening' : 'Paused';
      else if (!steady.playing()) s = 'Paused';
      else s = `Steady · ${Math.round(factor * 100)}% · ${Math.round(script.lines[cur].wpm * factor)} wpm`;
      return [s, swiftStatus].filter(Boolean).join(' · ');
    }

    function draw() {
      if (!script) return;
      const html = renderStrip({ lines: script.lines, current: cur, progress, visible, word: null, status: statusText() });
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
      load(name, text) {
        let s;
        try { s = P.script.load(name, text, { defaultWpm }); }
        catch (e) { post({ type: 'error', message: e.message || String(e) }); return; }
        script = s; cur = 0; progress = 0; lastPos = ''; lastHtml = null;
        steady = P.createSteady(s.lines, { factor });
        factor = steady.factor();
        post({ type: 'loaded', title: s.title, lines: s.lines.length, warnings: s.warnings });
        sync();
      },
      configure(o = {}) {
        if (o.visible != null) visible = clamp(Math.round(o.visible), 2, 5);
        if (o.defaultWpm != null) defaultWpm = o.defaultWpm;
        if (style) style({ visible, textSize: o.textSize, opacity: o.opacity });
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
      setStatus(text) { swiftStatus = String(text || ''); draw(); },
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
  P.SAMPLE = SAMPLE;
})();
