// The Presenter strip: draws the top bar, the script lines and the progress line, and runs the steady/voice
// controller. Needs script.js, steady.js, numbers.js, follow.js and ask.js loaded first. The controller never touches the
// DOM, so Node can test it.
(function () {
  const P = (window.Presenter = window.Presenter || {});

  // Must match mac/web/sample.md (used when that file cannot be fetched).
  const SAMPLE = [
    '---',
    'title: Sample script',
    '---',
    '# Welcome to Cueline',
    'Your script floats here while you talk, so you never lose your place.',
    '> Press play, or let your voice lead.',
    'Lines you have said fade out, and the next ones wait just below.',
    'Speed up or slow down any time, and the strip keeps the rhythm.',
    'Open your own script from the menu bar when you are ready.',
    '',
  ].join('\n');

  // Must match ScriptFile.allowed in Swift, which reads every file (Word and RTF files are converted to text there).
  const DROP_TYPES = ['md', 'markdown', 'txt', 'docx', 'doc', 'rtf', 'srt', 'vtt', 'json'];
  const TYPES_MESSAGE = 'Cueline opens .md, .txt, .docx, .doc, .rtf, .srt, .vtt and .json scripts.';
  const BEFORE = 1, AFTER = 8;   // lines drawn around the current one; the page clips what does not fit

  const esc = s => String(s).replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
  const clamp = (v, lo, hi) => Math.min(hi, Math.max(lo, v));
  const ext = name => { const m = String(name).match(/\.([^./]+)$/); return m ? m[1].toLowerCase() : ''; };

  /** File name -> '' when it can be loaded, else the message to show. */
  function dropCheck(name) {
    return DROP_TYPES.includes(ext(name)) ? '' : TYPES_MESSAGE;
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

  /**
   * view -> HTML for the strip: top bar, lines (the line before the current one, then up to 8 after it), progress.
   * word: null for the steady fill (--p); a number for voice mode's words: those before it said, it lit, so -1
   * lights none (a finished line moved on) and the word count marks them all said (the last line finished).
   * Every line and note has a key (data-k) that stays the same across renders, so the page can animate it.
   */
  function renderStrip(view) {
    const { title, lines, current, progress, word, pill, paused, voice } = view;
    const AK = window.PresenterAsk;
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
      if (ln.scene && (i === start || ln.scene !== lines[i - 1].scene)) out += `<div data-k="s${i}" class="note scene">${esc(ln.scene)}</div>`;
      if (ln.note) out += `<div data-k="n${i}" class="note">${esc(ln.note)}</div>`;
      out += `<div data-k="l${i}" class="l ${cls}">${body}</div>`;
    }
    const section = lines[current].scene;
    const where = ['', title, section].filter((x, k) => k === 0 || x).map(esc).join(' · ').trim();
    const done = Math.round((current + p) / lines.length * 1000) / 10;
    return `<div class="bar${voice ? ' voice' : ''}"><span class="logo" data-act="settings"><i></i><i></i><i></i></span>`
      + '<span class="word" data-act="settings">Cueline</span>'
      + `<span class="title">${where}</span>`
      + `<span class="pill mode${paused ? ' paused' : ''}" data-act="toggle"><i class="pp ${paused ? 'play' : 'pause'}"></i>${esc(pill)}</span>`
      + '<span class="pill look" data-act="look" title="Switch look (Paper or Glass)"><i class="lk"></i></span>'
      + AK.renderAskPills(view)
      + `<span class="pill count">${current + 1} / ${lines.length}</span></div>`
      + `<div class="lines${AK.covers(view) ? ' covered' : ''}">${out}</div>${AK.renderAskCard(view)}`
      + `<div class="prog"><i style="width:${done}%"></i></div>`;
  }

  const ACTS = ['toggle', 'settings', 'look', 'ask', 'hear', 'askCancel', 'askClose', 'askMore'];

  // See-through looks: each look's background opacity (10% to 100%); the words, pills and progress line stay opaque.
  // At or above its default a look is exactly as before; below it the border fades in proportion; below 60% the
  // words get a soft halo in the look's background colour so they stay readable over a busy screen.
  const LOOK_DEFAULT = { paper: 0.97, glass: 0.85 };
  const HALO_BELOW = 0.6;
  const alpha = v => Math.min(1, Math.max(0.1, Number(v)));
  const r3 = v => Math.round(v * 1000) / 1000;

  /** { theme, opacity (Glass), paperOpacity } -> the CSS variables and whether the halo is on. */
  function lookStyle({ theme, opacity, paperOpacity }) {
    const vars = {
      '--opacity': opacity, '--paper-alpha': paperOpacity,
      '--glass-border': r3(0.14 * Math.min(1, opacity / LOOK_DEFAULT.glass)),
      '--paper-border': r3(Math.min(1, paperOpacity / LOOK_DEFAULT.paper)),
    };
    return { vars, halo: (theme === 'glass' ? opacity : paperOpacity) < HALO_BELOW };
  }

  /** The element under a click (or null) -> what the click does: 'toggle', 'settings', 'look', an Ask act or ''. */
  function clickAct(el) {
    for (let n = el; n; n = n.parentElement) {
      const a = n.getAttribute && n.getAttribute('data-act');
      if (a) return ACTS.includes(a) ? a : '';
    }
    return '';
  }

  /**
   * `hit(x, y)`: the element at a point in page pixels (document.elementFromPoint in the page). The strip's web
   * view takes every mouse event for moving the panel, so Swift reports clicks through `clickAt`.
   */
  function createController({ render, post, now, style, hit, scroll }) {
    let script = null;             // { title, lines, warnings }
    let steady = null;
    let follower = null;           // voice mode: follows the transcript word for word
    let mode = 'steady';
    let listening = true;          // voice mode: listening or paused
    let cur = 0, progress = 0;
    let word = null;               // voice mode: the lit word of the line shown (see renderStrip)
    let factor = 1, defaultWpm = 150;
    let override = '';             // status text from Swift (or a refused drop); replaces the pill text while set
    let lastPos = '', lastHtml = null;
    const ask = window.PresenterAsk.createAskState();   // what Ask is doing, as the app last said
    const look = { theme: 'paper', opacity: LOOK_DEFAULT.glass, paperOpacity: LOOK_DEFAULT.paper };

    const playing = () => (mode === 'steady' ? !!steady && steady.playing() : listening);

    function pillText() {
      if (override) return override;
      if (mode === 'voice') return listening ? 'Voice · Listening' : 'Paused';
      return steady.playing() ? `Steady · ${Math.round(factor * 100)}%` : 'Paused';
    }

    function draw() {
      if (!script) return;
      const html = renderStrip({ title: script.title, lines: script.lines, current: cur, progress, word,
        pill: pillText(), paused: !playing(), voice: mode === 'voice', ask: ask.view() });
      if (html !== lastHtml) { lastHtml = html; render(html); }
    }

    function sync() {
      if (script && mode === 'steady') {
        const a = steady.at(now());
        cur = a.line; progress = a.progress; word = null;
      } else if (script) {
        // A finished line moves on at once: the next line shows with no word lit yet, so it is ready to read.
        // The last line, finished, stays with every word said.
        const p = follower.position(), n = script.lines[p.line].shown.length;
        if (!follower.lineDone()) { cur = p.line; word = p.word; progress = (p.word + 1) / n; }
        else if (p.line < script.lines.length - 1) { cur = p.line + 1; word = -1; progress = 0; }
        else { cur = p.line; word = n; progress = 1; }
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
      if (mode === 'voice') follower.jump(cur); else steady.jump(cur, now());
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
        follower = P.createFollower(s.lines);
        factor = steady.factor();
        post({ type: 'loaded', title: s.title, lines: s.lines.length, warnings: s.warnings });
        sync();
        return true;
      },
      /**
       * A file dropped on the page. The page cannot read its bytes in the app, so it only checks the name and asks
       * Swift to read the file from the drag pasteboard. True when Swift was asked; false when refused here.
       */
      requestDrop(name) {
        const n = name ? String(name) : '';
        const refused = n ? dropCheck(n) : '';
        if (refused) { api.setStatus(refused); return false; }
        post({ type: 'dropRequest', name: n });
        return true;
      },
      configure(o = {}) {
        if (o.defaultWpm != null) defaultWpm = o.defaultWpm;
        const theme = o.theme === 'paper' || o.theme === 'glass' ? o.theme : undefined;
        if (theme) look.theme = theme;
        for (const k of ['opacity', 'paperOpacity']) if (o[k] != null && Number.isFinite(Number(o[k]))) look[k] = alpha(o[k]);
        if (style) style(Object.assign({ textSize: o.textSize, theme }, lookStyle(look)));
        if (o.ask) ask.configure(o.ask);
        lastHtml = null; sync();
      },
      /** Ask Claude: the app says what it is doing (see PresenterAsk). Idle hides any card. */
      ask(o) { ask.set(o); draw(); },
      /** The script lines around the current one, for the app to send with a question. */
      askContext() { if (script) post(window.PresenterAsk.contextMessage(script, cur)); },
      /** The user closed an answer or error card (a click on it, or a key). */
      askClose() { post({ type: 'askClose' }); ask.close(); draw(); },
      restore({ line, factor: f } = {}) {
        if (!script) return;
        if (f != null) factor = steady.setFactor(f, now());
        goto(line || 0);
      },
      /** `paused`: enter voice mode paused (a restarted page whose voice mode was paused), so the mic stays off. */
      setMode(m, paused) {
        if (m !== 'steady' && m !== 'voice') return;
        if (m === mode) return;
        if (m === 'voice') listening = !paused;
        if (script) {
          if (m === 'voice') { steady.pause(now()); follower.jump(cur); }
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
      /** Pause or resume. A status in the pill (a failure, a refused drop) is cleared, so it never stays. */
      toggle() {
        if (ask.closable()) { api.askClose(); return; }   // with a card up, the pause key takes you back to the script
        override = ''; if (playing()) api.pause(); else api.play();
      },
      /** A click Swift saw at (x, y) in page pixels: the pill pauses or resumes, the logo asks for Settings, the
       *  look pill asks the app to switch between Paper and Glass (the app owns the look and sends it back). */
      clickAt(x, y) {
        const act = clickAct(hit ? hit(x, y) : null);
        if (act === 'toggle') api.toggle();
        else if (act === 'settings') post({ type: 'openSettings' });
        else if (act === 'look') post({ type: 'switchLook' });
        else if (act === 'ask') post({ type: 'askPress' });
        else if (act === 'hear') post({ type: 'hearSwitch' });
        else if (act === 'askCancel') post({ type: 'askCancel' });
        else if (act === 'askClose') api.askClose();
        else if (act === 'askMore') api.askMore();
      },
      /** The "more" mark on a long answer: scrolls it down one step, as the forward key does, and never closes the card. */
      askMore() { if (ask.view().state === 'answer' && scroll) scroll(1); },
      // On an answer the line keys step through its parts as through script lines: never past an end, never closing
      // it. On an error card they close it (there is nothing to read). Then keys move the script as usual.
      back() { if (ask.closable()) keyOnCard(-1); else goto(cur - 1); },
      forward() { if (ask.closable()) keyOnCard(1); else goto(cur + 1); },
      slower() { step(-0.05); },
      faster() { step(0.05); },
      tick: sync,
      /** Voice mode: the recogniser's running transcript. Moves word by word; heard while paused, it never counts. */
      speech(text) {
        if (!script || mode !== 'voice') return;
        if (!listening) { follower.ignore(text); return; }
        const was = follower.lineDone();   // a hard last word can finish the line without a move
        if (follower.hear(text).moved || follower.lineDone() !== was) sync();
      },
      /** Voice mode: the recogniser starts a new transcript, so the next one counts in full. */
      speechReset() { if (follower) follower.reset(); },
      setStatus(text) { override = String(text || ''); draw(); },
      /** The current line's effective words per minute (null before a script loads). */
      wpm() { return script ? Math.round(script.lines[cur].wpm * factor) : null; },
    };

    function keyOnCard(dir) {
      if (ask.view().state === 'answer') { if (ask.move(dir)) draw(); return; }
      api.askClose();
    }

    // Voice mode moves with the voice, so pace does not apply there.
    function step(d) {
      if (!script || mode === 'voice') return;
      factor = steady.setFactor(factor + d, now());
      sync();
    }

    return api;
  }

  P.renderStrip = renderStrip;
  P.createController = createController;
  P.dropCheck = dropCheck;
  P.clickAct = clickAct;
  P.lookStyle = lookStyle;
  P.fitPlan = fitPlan;
  P.FIT_SCALES = FIT_SCALES;
  P.SAMPLE = SAMPLE;
})();
