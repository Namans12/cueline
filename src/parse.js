// Script parsing: Cueline Markdown, plain text, SRT/VTT, JSON and DOCX all become one list of timed cues.
// Plain script (no modules), so index.html also works when opened straight from disk.
(function () {
  const C = (window.Cueline = window.Cueline || {});

  const TIME = String.raw`(?:\d+:)?\d+:\d{2}(?:\.\d+)?|\d+(?:\.\d+)?s?`;
  const SEP = String.raw`\s*(?:->|→|-|–|—|to)\s*`;
  const BRACKETED = new RegExp(String.raw`^\[\s*(${TIME})(?:${SEP}(${TIME}))?\s*\]\s*[:|]?\s*`);
  const BARE = new RegExp(String.raw`^((?:\d+:)?\d+:\d{2}(?:\.\d+)?)(?:${SEP}((?:\d+:)?\d+:\d{2}(?:\.\d+)?))?\s*[:|-]?\s+`);
  const TAG = /\s*\{\s*(say|pause|wpm)\s*:\s*([^}]*)\}\s*$/i;   // {say: ...}, {pause: 1.5}, {wpm: 130} at the end of a line

  /** Peel {key: value} tags off the end of a line, in any order. */
  function tags(line) {
    const out = {};
    let m;
    while ((m = line.match(TAG))) { out[m[1].toLowerCase()] = m[2].trim(); line = line.slice(0, m.index); }
    return { line: line.trim(), ...out };
  }

  /** "1:02.5" | "0:01:02.5" | "62.5" | "62.5s" -> seconds */
  function parseTime(s) {
    s = String(s).trim().replace(/s$/, '');
    if (!s.includes(':')) return parseFloat(s);
    return s.split(':').reduce((acc, part) => acc * 60 + parseFloat(part), 0);
  }

  function fmtTime(t, decimals = 1) {
    const f = 10 ** decimals;
    t = Math.round(t * f) / f;   // first, or 59.97 would show as 0:60.0
    const m = Math.floor(t / 60), s = t - m * 60;
    return `${m}:${s.toFixed(decimals).padStart(decimals ? 3 + decimals : 2, '0')}`;
  }

  const words = s => (s.match(/[\p{L}\p{N}'’#@$%&+]+/gu) || []).length;

  const SHORT = /(?:^|[\s("“])(?:Mr|Mrs|Ms|Dr|Prof|St|vs|[Ee]\.g|[Ii]\.e)$/;   // a full stop after these ends no sentence

  /** A sentence ends at . ! or ? with a space (or nothing) after it, so 2.5, Node.js and .NET stay whole. */
  function splitSentences(text) {
    const parts = [];
    let from = 0;
    for (const m of text.matchAll(/[.!?]+["”’)\]]*(?=\s|$)/g)) {
      if (m[0] === '.' && SHORT.test(text.slice(from, m.index))) continue;
      parts.push(text.slice(from, m.index + m[0].length));
      from = m.index + m[0].length;
    }
    parts.push(text.slice(from));
    return parts.map(p => p.trim()).filter(Boolean);
  }

  const FENCE = /^[ \t]*(?:```|~~~)[^\n`]*$/gm;
  const RULE = /^(?:-{3,}|\*{3,}|_{3,}|(?:- ){2,}-|(?:\* ){2,}\*|(?:_ ){2,}_)$/;
  // the front matter of a second file joined below the first: only Cueline's own settings, between two rules
  const INNER_FRONT = /^---\n(?:[ \t]*(?:title|wpm|gap|lead|split)[ \t]*:.*\n)+---[ \t]*$/gmi;

  /** A chat AI's whole answer, pasted: the script is what is inside its one markdown block. */
  function unfence(text) {
    const blocks = [...text.matchAll(/^[ \t]*```(?:markdown|md|cueline)[ \t]*\n([\s\S]*?)\n[ \t]*```[ \t]*$/gmi)];
    if (blocks.length !== 1) return { text, left: false };
    const b = blocks[0];
    return { text: b[1] + '\n', left: !!(text.slice(0, b.index) + text.slice(b.index + b[0].length)).trim() };
  }

  /**
   * Cueline Markdown (see FORMAT.md) -> { title, settings, cues, warnings, front, tail }.
   * overrides beat the script's own front matter; defaults only fill in what it does not set.
   * front (the front matter's rows) and tail (a note after the last line) let toCueline write them back.
   */
  function parseCueline(text, overrides = {}, defaults = {}) {
    const settings = { wpm: 150, gap: 0.35, lead: 0.8, split: true, ...defaults, ...overrides };
    let title = '';
    const whole = unfence(String(text).replace(/\r\n?/g, '\n').replace(/<!--[\s\S]*?-->/g, ''));
    let body = whole.text;
    const fm = body.match(/^\s*---\n([\s\S]*?)\n---\s*\n/);
    if (fm) {
      for (const row of fm[1].split('\n')) {
        const m = row.match(/^\s*([\w-]+)\s*:\s*(.*?)\s*$/);
        if (!m) continue;
        const k = m[1].toLowerCase(), v = m[2].replace(/^["']|["']$/g, '');
        if (k === 'title') title = v;
        else if (k in settings && !(k in overrides)) {
          if (k === 'split') settings.split = v !== 'false';
          else if (parseFloat(v) >= 0 && (k !== 'wpm' || parseFloat(v) > 0)) settings[k] = parseFloat(v);
        }
      }
      body = body.slice(fm[0].length);
    }
    body = body.replace(INNER_FRONT, '').replace(FENCE, '');

    const raw = [];
    let scene = '', sceneWpm, note = '';
    for (let line of body.split('\n')) {
      line = line.trim();
      if (!line || RULE.test(line)) continue;
      const h = line.match(/^#{1,6}\s+(.*)$/);
      if (h) { const tg = tags(h[1]); scene = tg.line; sceneWpm = +tg.wpm > 0 ? +tg.wpm : undefined; continue; }
      if (line.startsWith('>')) { note = (note ? note + ' ' : '') + line.replace(/^>\s?/, ''); continue; }
      line = line.replace(/^(?:[-*+]\s+|\d+[.)]\s+)/, '');
      let start, end;
      const m = line.match(BRACKETED) || line.match(BARE);
      if (m) { start = parseTime(m[1]); if (m[2]) end = parseTime(m[2]); line = line.slice(m[0].length); }
      const tg = tags(line);
      line = tg.line;
      const say = tg.say || undefined, pause = +tg.pause > 0 ? +tg.pause : undefined;
      line = line.replace(/\*\*|__|`/g, '').replace(/\[([^\]]+)\]\([^)]*\)/g, '$1').trim();
      if (!line) continue;
      const pieces = start === undefined && !say && settings.split && words(line) > 16 ? splitSentences(line) : [line];
      pieces.forEach((p, i) => {
        const last = i === pieces.length - 1;
        raw.push({ text: p, say, scene, sceneWpm, note: i === 0 ? note : '', start: i === 0 ? start : undefined, end: last ? end : undefined, pause: last ? pause : undefined });
      });
      note = '';
    }
    const timed = assignTimes(raw, settings);
    if (whole.left) timed.warnings.unshift('Read only the script inside the ``` block. The text around it is left out.');
    return { title, settings, front: fm ? fm[1] : '', tail: note, ...timed };
  }

  /** Fill in missing starts and ends; flag cues that are too fast to say. */
  function assignTimes(raw, { wpm, gap, lead }) {
    const warnings = [];
    const dur = c => words(c.say || c.text) / ((c.sceneWpm || wpm) / 60) + 0.25;
    let prevEnd = null, prevPause = 0;
    const cues = raw.map((c, i) => {
      const start = c.start !== undefined ? c.start : (prevEnd === null ? lead : prevEnd + gap + prevPause);
      let end = c.end;
      if (end === undefined) {
        end = start + dur(c);
        const next = raw.slice(i + 1).find(n => n.start !== undefined);
        if (next && end > next.start - 0.15) end = Math.max(start + 0.6, next.start - 0.15);
      }
      prevEnd = end; prevPause = c.pause || 0;
      return { ...c, start, end, timed: c.start !== undefined };
    });
    cues.forEach((c, i) => {
      const n = cues[i + 1];
      if (n && n.start < c.start) warnings.push(`Line ${i + 2} starts before the line above it (${fmtTime(n.start)} after ${fmtTime(c.start)}).`);
      const rate = words(c.say || c.text) / Math.max(0.1, c.end - c.start);
      c.rate = rate;
      c.tight = rate > 3.2;
      if (c.tight) warnings.push(`"${(c.say || c.text).slice(0, 48)}..." needs ${rate.toFixed(1)} words a second; 2.2 to 2.7 is comfortable.`);
    });
    return { cues, warnings };
  }

  /** SRT or WebVTT -> Cueline text */
  function subtitlesToCueline(text) {
    const out = [];
    const blocks = String(text).replace(/\r\n?/g, '\n').split(/\n{2,}/);
    for (const b of blocks) {
      const m = b.match(/((?:\d+:)?\d{1,2}:\d{2}[.,]\d{1,3})\s*-->\s*((?:\d+:)?\d{1,2}:\d{2}[.,]\d{1,3})[^\n]*\n([\s\S]+)/);
      if (!m) continue;
      const t = s => parseTime(s.replace(',', '.'));
      const txt = m[3].replace(/<[^>]+>/g, '').replace(/\n+/g, ' ').trim();
      if (txt) out.push(`[${fmtTime(t(m[1]), 3)} - ${fmtTime(t(m[2]), 3)}] ${txt}`);
    }
    return out.join('\n');
  }

  /** JSON lines -> Cueline text */
  function jsonToCueline(text) {
    const data = JSON.parse(text);
    const lines = Array.isArray(data) ? data : data.lines || data.cues || [];
    const head = data.title ? `---\ntitle: ${data.title}\n---\n` : '';
    return head + lines.map(l => {
      const time = l.start !== undefined ? `[${fmtTime(+l.start, 3)}${l.end !== undefined ? ' - ' + fmtTime(+l.end, 3) : ''}] ` : '';
      return (l.scene ? `# ${l.scene}\n` : '') + time + l.text + (l.say ? ` {say: ${l.say}}` : '');
    }).join('\n');
  }

  let jszip;
  function loadJSZip() {
    if (window.JSZip) return Promise.resolve(window.JSZip);
    return jszip || (jszip = new Promise((res, rej) => {
      const s = document.createElement('script');
      s.src = 'https://cdnjs.cloudflare.com/ajax/libs/jszip/3.10.1/jszip.min.js';
      s.onload = () => res(window.JSZip);
      s.onerror = () => { jszip = null; s.remove(); rej(new Error('Could not load the DOCX reader (needs internet once).')); };   // the next file tries again
      document.head.appendChild(s);
    }));
  }

  /** .docx -> Cueline text: one paragraph per line, Word headings become # headings, a line break starts a new line */
  async function docxToCueline(buf) {
    const JSZip = await loadJSZip();
    const zip = await JSZip.loadAsync(buf);
    const xml = await zip.file('word/document.xml').async('string');
    const doc = new DOMParser().parseFromString(xml, 'application/xml');
    const W = 'http://schemas.openxmlformats.org/wordprocessingml/2006/main';
    const out = [];
    for (const p of doc.getElementsByTagNameNS(W, 'p')) {
      let text = [...p.getElementsByTagNameNS(W, '*')]
        .map(n => (n.localName === 't' ? n.textContent : n.parentNode.localName !== 'r' ? '' : n.localName === 'tab' ? ' ' : n.localName === 'br' || n.localName === 'cr' ? '\n' : ''))
        .join('').trim();
      if (!text) continue;
      const style = p.getElementsByTagNameNS(W, 'pStyle')[0];
      const heading = style && /^(Heading|Title)/i.test(style.getAttributeNS(W, 'val') || '');
      if (heading) text = text.replace(/\s*\n\s*/g, ' ');
      out.push(heading && !text.startsWith('#') ? `# ${text}` : text);
    }
    return out.join('\n');
  }

  /** Any supported file -> Cueline text */
  async function fileToCueline(file) {
    const ext = (file.name.split('.').pop() || '').toLowerCase();
    if (ext === 'docx') return docxToCueline(await file.arrayBuffer());
    if (ext === 'doc') throw new Error(`${file.name}: old .doc files are not supported. Save it as .docx or .txt.`);
    const text = await file.text();
    if (ext === 'srt' || ext === 'vtt' || /^WEBVTT/.test(text)) return subtitlesToCueline(text);
    if (ext === 'json') return jsonToCueline(text);
    return text;
  }

  /** Cues -> SRT, for captions on YouTube and in editors */
  function toSRT(cues) {
    const ts = t => {
      const ms = Math.round(t * 1000), h = Math.floor(ms / 3600000), m = Math.floor(ms / 60000) % 60, s = Math.floor(ms / 1000) % 60;
      return `${String(h).padStart(2, '0')}:${String(m).padStart(2, '0')}:${String(s).padStart(2, '0')},${String(ms % 1000).padStart(3, '0')}`;
    };
    return cues.map((c, i) => `${i + 1}\n${ts(c.start)} --> ${ts(c.end)}\n${c.text}\n`).join('\n');
  }

  /** Cues -> Cueline Markdown with every time written out (handy after auto-timing).
   *  keepUntimed: cues that were not timed stay untimed, and a cue with no end gets only a start.
   *  front, tail: the script's own front matter and last note, as parseCueline gave them. */
  function toCueline(title, cues, { keepUntimed = false, front = '', tail = '' } = {}) {
    // to the hundredth, with a second decimal only when it is needed (0:04.5, 0:04.55)
    const ft = t => { const r = Math.round(t * 100) / 100; return fmtTime(r, Math.round(r * 100) % 10 ? 2 : 1); };
    let scene = null;
    const head = front || (title && `title: ${title}`);
    const out = head ? [`---\n${head}\n---\n`] : [];
    for (const c of cues) {
      if (c.scene !== scene) { scene = c.scene; if (scene) out.push(`\n# ${scene}${c.sceneWpm ? ` {wpm: ${c.sceneWpm}}` : ''}`); }
      if (c.note) out.push(`> ${c.note}`);
      const time = keepUntimed && !c.timed ? '' : c.end === undefined ? `[${ft(c.start)}] ` : `[${ft(c.start)} - ${ft(c.end)}] `;
      out.push(`${time}${c.text}${c.say ? ` {say: ${c.say}}` : ''}${c.pause ? ` {pause: ${c.pause}}` : ''}`);
    }
    if (tail) out.push(`> ${tail}`);
    return out.join('\n') + '\n';
  }

  /** Tap to time: taps maps a cue index to the clock time its line was tapped.
   *  A tapped cue gets only a start. Its end is left to the word count, which the parser
   *  already keeps clear of the next timed line, so a long pause before the next tap does
   *  not stretch the line into a slow fill. */
  function applyTaps(cues, taps) {
    return cues.map((c, i) => (taps[i] === undefined ? c : { ...c, start: taps[i], end: undefined, timed: true }));
  }

  C.parse = { parseTime, fmtTime, words, parseCueline, fileToCueline, subtitlesToCueline, jsonToCueline, toSRT, toCueline, applyTaps };
})();
