// "Ask Claude" on the Presenter strip: the Ask and hear pills, the listening/thinking/answer/error card, and the
// script lines sent as context. Loaded before strip.js. Pure functions and one small state holder, so Node can test it.
// The native side owns what Ask is doing; this page only shows it and reports clicks (see strip.js clickAt).
(function () {
  const A = (window.PresenterAsk = window.PresenterAsk || {});

  const RADIUS = 10;   // script lines sent either side of the current one
  const STATES = ['idle', 'listening', 'thinking', 'answer', 'error'];
  const HEAR_TITLE = { caller: 'Hearing: the caller only', callerAndMe: 'Hearing: the caller and you' };
  // Keep listening: the hear pill's dot and what it says (only when the app sends `live: true`).
  const LIVE_TITLE = 'Keep listening is on. Cueline is listening to the call.';
  // With `livePaused` too: keep listening is on but not hearing right now (asleep, locked, starting again); a hollow dot.
  const PAUSED_TITLE = 'Keep listening is on, but not hearing the call right now.';
  // Icons in currentColor: a phone handset (the caller) and a microphone (the caller and you).
  const ICON = {
    caller: '<svg viewBox="0 0 24 24"><path fill="currentColor" d="M6.62 10.79c1.44 2.83 3.76 5.14 6.59 6.59l2.2-2.2c.27-.27.67-.36 1.02-.24 1.12.37 2.33.57 3.57.57.55 0 1 .45 1 1V20c0 .55-.45 1-1 1-9.39 0-17-7.61-17-17 0-.55.45-1 1-1h3.5c.55 0 1 .45 1 1 0 1.25.2 2.45.57 3.57.11.35.03.74-.25 1.02l-2.2 2.2z"/></svg>',
    mic: '<svg viewBox="0 0 24 24"><path fill="currentColor" d="M12 14a3 3 0 0 0 3-3V5a3 3 0 0 0-6 0v6a3 3 0 0 0 3 3zm5-3a1 1 0 0 0-2 0 3 3 0 0 1-6 0 1 1 0 0 0-2 0 5 5 0 0 0 4 4.9V19H8.5a1 1 0 0 0 0 2h7a1 1 0 0 0 0-2H13v-3.1A5 5 0 0 0 17 11z"/></svg>',
  };

  const esc = s => String(s).replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
  const oneLine = s => String(s == null ? '' : s).replace(/[\r\n\u2028\u2029]+/g, ' ');
  const hearOf = a => (a && a.hearing === 'callerAndMe' ? 'callerAndMe' : 'caller');
  const kindOf = a => (hearOf(a) === 'callerAndMe' ? 'mic' : 'caller');
  const icon = a => `<i class="hear ${kindOf(a)}">${ICON[kindOf(a)]}</i>`;

  /** view.ask -> the hear pill and the Ask pill ('' unless the app says Ask is available). With `live` (Keep listening is
   *  hearing the call) the hear pill gets a small dot and says so; a host that never sends it shows no dot. */
  function renderAskPills(view) {
    const a = view && view.ask;
    if (!a || !a.available) return '';
    const text = a.state === 'listening' ? 'Listening' : a.state === 'thinking' ? 'Thinking' : 'Ask';
    const on = a.state === 'listening' ? ' on' : a.state === 'thinking' ? ' on busy' : '';
    const live = a.live === true, paused = live && a.livePaused === true;
    const title = live ? `${paused ? PAUSED_TITLE : LIVE_TITLE} ${HEAR_TITLE[hearOf(a)]}` : HEAR_TITLE[hearOf(a)];
    const dot = paused ? '<i class="livedot paused" aria-label="Not hearing the call right now"></i>'
      : '<i class="livedot" aria-label="Listening to the call"></i>';
    return `<span class="pill hearpill${live ? ' live' : ''}" data-act="hear" title="${esc(title)}">${icon(a)}`
      + `${live ? dot : ''}</span>`
      + `<span class="pill ask${on}" data-act="ask">${on ? icon(a) : '<i class="spark"></i>'}${text}</span>`;
  }

  /**
   * The answer text -> HTML: `1.` or `2)` lines are one ordered list (keeping their numbers), `-`, `*` or `\u2022` lines one
   * list of points, any other line a paragraph. `**`, `__` and leading `#` marks are removed. Everything is escaped. Text
   * that is only partly there (an answer still arriving) is fine: a bare "2" is a paragraph until its words come.
   */
  function formatAnswer(text, cur = -1) {
    const out = [];
    let n = 0;   // parts so far: each step or point, and each sentence of a paragraph
    const part = body => { const i = n++; return cur >= 0 ? `<span class="ap${i === cur ? ' cur' : ''}">${body}</span>` : body; };
    let list = null;   // { tag, cls, items } while consecutive lines of one kind
    const flush = () => {
      if (list) out.push(`<${list.tag} class="${list.cls}">${list.items.join('')}</${list.tag}>`);
      list = null;
    };
    const add = (tag, cls, item) => {
      if (!list || list.tag !== tag) { flush(); list = { tag, cls, items: [] }; }
      list.items.push(item);
    };
    for (const raw of String(text == null ? '' : text).split(/\r\n|[\r\n\u2028\u2029]/)) {
      const line = raw.replace(/\*\*|__/g, '').replace(/^\s*#+\s+/, '').replace(/\s+$/, '');
      if (!line.trim()) continue;
      let m;
      if ((m = /^\s*(\d+)[.)]\s+(.*)$/.exec(line))) add('ol', 'steps', `<li value="${m[1]}">${part(esc(m[2]))}</li>`);
      else if ((m = /^\s*[-*\u2022]\s+(.*)$/.exec(line))) add('ul', 'points', `<li>${part(esc(m[1]))}</li>`);
      else if (cur < 0) { flush(); n += sentences(line.trim()).length; out.push(`<p>${esc(line.trim())}</p>`); }
      else { flush(); out.push(`<p>${sentences(line.trim()).map(t => part(esc(t))).join(' ')}</p>`); }
    }
    flush();
    return out.join('');
  }

  /** A paragraph's sentences: split after . ! or ? (with any closing quote or bracket) where a space comes next. */
  function sentences(text) {
    return text.split(/(?<=[.!?]["'\u201D\u2019)\]]?)\s+(?=\S)/).filter(t => t);
  }

  /** How many parts the arrow keys step through in `text`: each step or point, and each sentence of a paragraph. */
  function answerParts(text) {
    const html = formatAnswer(text, 0);
    return (html.match(/class="ap( cur)?"/g) || []).length;
  }

  /** The only way to close an answer or error card with the mouse: a small x in its top right corner. A click
   *  anywhere else on the card does nothing, so a stray click or a short press to move the strip never loses an answer. */
  const CLOSE = '<span class="ax" data-act="askClose" title="Close">\u00D7</span>';

  /** The pager of an answer card, `\u2039 2/5 \u203A`, beside the close x: only with 2 or more answers in the call's history and
   *  only when the app sent where this one is. A click on an arrow pages; an arrow at its end is dimmed and does nothing. */
  function renderPager(raw) {
    const h = historyOf(raw);
    if (!h || h.count < 2) return '';
    const off = ok => (ok ? '' : ' off');
    return `<span class="pager"><span class="pg${off(h.index > 0)}" data-act="askOlder" title="Older answer">\u2039</span>`
      + ` ${h.index + 1}/${h.count} <span class="pg${off(h.index < h.count - 1)}" data-act="askNewer" title="Newer answer">\u203A</span></span>`;
  }

  /** What the app sent as `history` -> `{ index, count }` of whole numbers with 0 <= index < count, or null. */
  function historyOf(h) {
    if (!h || !Number.isInteger(h.index) || !Number.isInteger(h.count)) return null;
    return h.count >= 1 && h.index >= 0 && h.index < h.count ? { index: h.index, count: h.count } : null;
  }

  /** The one-tap prompt chips: the id the app is sent, and the label on the chip. The app's AskPreset has the same four. */
  const PRESETS = [
    { id: 'say', label: 'What should I say?' },
    { id: 'followups', label: 'Follow-ups' },
    { id: 'check', label: 'Fact check' },
    { id: 'sumup', label: 'Sum up' },
  ];

  /** A chip row, one line, for the listening and answer cards. '' unless the app said presets are available (Windows
   *  never does), and never for a card from Claude Code's plugin (an answer with no question: nothing was heard). An
   *  answer card also gets a "Type" chip first when the app says typing is available (`types`); it opens the field. */
  function renderChips(a, presets = PRESETS) {
    if (!(a.state === 'listening' || (a.state === 'answer' && a.question))) return '';
    if (a.history && a.history.index < a.history.count - 1) return '';   // an older answer: a chip would work from the latest words, not its own
    if (a.recap) return '';   // the call is over: a chip, or a typed follow-up, would start a new call from a card that looks like part of this one
    const type = a.types && a.state === 'answer' ? '<span class="chip type" data-act="askType">Type</span>' : '';
    const chips = a.presets ? presets.map(p =>
      `<span class="chip" data-act="askPreset" data-preset="${esc(p.id)}">${esc(p.label)}</span>`).join('') : '';
    return type || chips ? '<div class="chips">' + type + chips + '</div>' : '';
  }

  /** The follow-up field (one line). `maxlength` counts UTF-16 code units, while the app's AskRequest.typedLimit (also
   *  500) counts characters, so with emoji the field stops a little earlier and the app never has to cut what it
   *  allowed. Its key keeps the same node across renders, so what is typed and the caret survive an answer growing or a card redraw. Nothing typed
   *  is ever put into HTML: the text stays in the field until Return posts it. */
  const TYPE_LIMIT = 500;
  function renderTypeBox(placeholder = 'Type a follow-up') {
    return `<div data-k="askin" class="typebox"><input id="askin" class="askin" type="text" maxlength="${TYPE_LIMIT}"`
      + ` placeholder="${esc(placeholder)}" autocomplete="off" spellcheck="false" enterkeyhint="send"></div>`;
  }

  /** The preset id of the chip under a click (the element or a parent), or '' when it is not one of the four. */
  function presetOf(el) {
    for (let n = el; n; n = n.parentElement) {
      const id = n.getAttribute && n.getAttribute('data-preset');
      if (id) return PRESETS.some(p => p.id === id) ? id : '';
    }
    return '';
  }

  /** view.ask -> the card drawn over the script lines ('' when there is none). Every text is escaped. */
  function renderAskCard(view) {
    const a = view && view.ask;
    if (!a || !a.available) return '';
    const note = a.note ? `<div class="an">${esc(a.note)}</div>` : '';
    if (a.state === 'listening' || a.state === 'thinking') {
      const word = a.state === 'listening' ? 'Listening' : 'Thinking';
      return `<div data-k="ask" class="askcard ${a.state}"><div class="ah">${icon(a)}<span class="at">${word}</span>`
        + (a.screen && a.state === 'listening' ? '<span class="atag">Screen</span>' : '')
        + `<span class="ac" data-act="askCancel">Cancel</span></div>${note}${renderChips(a)}</div>`;
    }
    if (a.state === 'answer' && a.typeCard && a.types) {   // opened by the Type a follow-up key with no answer up
      return `<div data-k="ask" class="askcard answer asking">${CLOSE}<div class="ah"><span class="at">Ask a question</span></div>`
        + (a.input ? renderTypeBox('Type a question') : '') + '</div>';
    }
    if (a.state === 'answer') {
      const pager = renderPager(a.history);
      // While the field is open it takes the chip row's place at the bottom of the card. The app decides when it is open
      // (any answer card of its own), so the page draws it whenever it says so, with or without a question line.
      const bottom = a.input && a.types ? renderTypeBox() : renderChips(a);
      // data-h: which history entry the card shows, so fitCard can start a paged-to answer at its top
      const h = a.history ? ` data-h="${a.history.index}"` : '';
      return `<div data-k="ask" class="askcard answer${pager ? ' paged' : ''}"${h}>` + CLOSE + pager
        + (a.question ? `<div class="aq">${esc(a.question)}</div>` : '') + `<div class="aa${a.part >= 0 ? ' reading' : ''}">${formatAnswer(a.answer, a.part)}</div>`
        + bottom + '<span class="more-mark" data-act="askMore">\u25BE</span></div>';
    }
    if (a.state === 'error') return `<div data-k="ask" class="askcard error">${CLOSE}${note || '<div class="an">Ask did not work.</div>'}</div>`;
    return '';
  }

  /** True while a card shows over the script lines. */
  const covers = view => !!view && renderAskCard(view) !== '';

  /** Script (or its lines), current index, radius -> { lines: shown text of lines current-radius..current+radius, current }. */
  function contextWindow(script, cur, radius = RADIUS) {
    const all = Array.isArray(script) ? script : script.lines;
    const from = Math.max(0, cur - radius), to = Math.min(all.length - 1, cur + radius);
    return { lines: all.slice(from, to + 1).map(l => oneLine(l.text)), current: cur - from };
  }

  /** { title, lines } and the current index -> the page message that carries the script context. */
  function contextMessage(script, cur) {
    const w = contextWindow(script, cur);
    return { type: 'askContext', title: oneLine(script.title), section: oneLine(script.lines[cur].scene), lines: w.lines, current: w.current };
  }

  /**
   * What to do so a whole answer stays readable in the card. `avail`: the card's height; `question`: the space the
   * question takes (0 for none); `heights[k]`: the answer's height at `scales[k]` (biggest first). Order: the question is
   * dropped first, then the answer steps down the scales, and only at the smallest does it scroll. It is never cut.
   */
  function fitAnswer({ avail, question, heights, scales }) {
    if (heights[0] + question <= avail) return { hideQuestion: false, scale: scales[0], scroll: false };
    const hideQuestion = question > 0;
    for (let k = 0; k < scales.length; k++) if (heights[k] <= avail) return { hideQuestion, scale: scales[k], scroll: false };
    return { hideQuestion, scale: scales[scales.length - 1], scroll: true };
  }

  /** Whole lines of `lineHeight` that fit in `avail` (at least one), for an ellipsis clamp. */
  const clampLines = (avail, lineHeight) => Math.max(1, Math.floor(avail / lineHeight));

  const SLACK = 1;   // px: within this of an end counts as being at it
  /** `{ top, scrollHeight, clientHeight }` of a scrolling answer: is there more below what shows? */
  const moreBelow = e => e.scrollHeight - e.clientHeight > SLACK && e.scrollTop + e.clientHeight < e.scrollHeight - SLACK;

  /** Shows or hides the "more" mark on the card (CSS class `more`) from where its answer is scrolled to. */
  function showMore(card, aa) {
    if (moreBelow(aa)) card.classList.add('more'); else card.classList.remove('more');
  }

  /**
   * A back or forward key on a long answer: `dir` +1 moves down and -1 up by two lines (never past an end), giving
   * `{ top }`. At the end it is going to (within a pixel), or when nothing overflows, it gives 'close'.
   */
  function scrollStep({ top, scrollHeight, clientHeight, lineHeight, dir }) {
    const max = scrollHeight - clientHeight;
    if (max <= SLACK) return 'close';
    if (dir > 0) return top >= max - SLACK ? 'close' : { top: Math.min(max, top + 2 * lineHeight) };
    return top <= SLACK ? 'close' : { top: Math.max(0, top - 2 * lineHeight) };
  }

  /** Scrolls the answer card of `root` by a key (see scrollStep). True when it scrolled; false when the key should close the card. */
  function scrollCard(root, dir) {
    const card = root && root.querySelector('.askcard.answer'), aa = card && card.querySelector('.aa');
    if (!aa) return false;
    const r = scrollStep({ top: aa.scrollTop, scrollHeight: aa.scrollHeight, clientHeight: aa.clientHeight,
      lineHeight: parseFloat(getComputedStyle(aa).lineHeight) || 20, dir });
    if (r === 'close') return false;
    aa.scrollTop = r.top;
    showMore(card, aa);
    return true;
  }

  /**
   * Lays the card out after a render (strip.html's fit() calls it): an answer is fitted with fitAnswer (a long one
   * scrolls, with a "more" mark while there is more below), and a note (listening, thinking, error) is clamped to the
   * card with an ellipsis. `root`: the strip element; `scales`: the font ladder of the current line. Layout only, so it
   * is checked by eye (the decisions are tested in Node).
   */
  function fitCard(root, scales) {
    const card = root.querySelector('.askcard');
    if (!card || !card.clientHeight) return;
    const GAP = 6, aa = card.querySelector('.aa'), an = card.querySelector('.an');
    // The chip row (or the follow-up field in its place) sits at the bottom of the card, so the answer or note gets
    // what is left above it, and the "more" mark (absolute, at the card's bottom) moves up by the same amount.
    const chips = card.querySelector('.chips') || card.querySelector('.typebox'), below = chips ? chips.offsetHeight + GAP : 0;
    if (chips && card.style) card.style.setProperty('--chips-h', below + 'px');
    const clamp = (el, avail) => {
      el.style.setProperty('--lines', clampLines(avail, parseFloat(getComputedStyle(el).lineHeight) || 20));
      el.classList.add('clamp');
    };
    if (aa) {
      const aq = card.querySelector('.aq');
      const heights = scales.map(sc => { aa.style.setProperty('--aa-scale', sc); return aa.scrollHeight; });
      const plan = fitAnswer({ avail: card.clientHeight - below, question: aq ? aq.offsetHeight + GAP : 0, heights, scales });
      aa.style.setProperty('--aa-scale', plan.scale);
      if (plan.hideQuestion) aq.classList.add('hide');
      if (plan.scroll) aa.classList.add('scroll');
      const cur = aa.querySelector && aa.querySelector('.ap.cur');   // (the Node fakes have no querySelector)
      if (cur) {   // the part the arrow keys are on stays in view, as the script's current line does
        const box = aa.getBoundingClientRect(), r = cur.getBoundingClientRect(), all = aa.querySelectorAll('.ap');
        if (cur === all[all.length - 1]) aa.scrollTop = aa.scrollHeight;   // the last part: all the way, so no "more" mark
        else if (cur === all[0]) aa.scrollTop = 0;
        else if (r.top < box.top) aa.scrollTop -= box.top - r.top;
        else if (r.bottom > box.bottom) aa.scrollTop += Math.min(r.bottom - box.bottom, r.top - box.top);
      }
      // The card is reused from one answer to the next (the page updates it in place), so a paged-to answer would keep
      // the last one's scroll position, often its end. A different history entry starts at the top.
      const entry = card.getAttribute ? card.getAttribute('data-h') : null;
      if (!cur && entry !== null && card._entry != null && card._entry !== entry) aa.scrollTop = 0;
      card._entry = entry;
      showMore(card, aa);
    }
    if (an) {
      const head = card.querySelector('.ah');
      clamp(an, card.clientHeight - below - (head ? head.offsetHeight + GAP : 0));
    }
  }

  /** What Ask is doing, as the app last said: { available, hearing, presets, pages, types, state, note, question, answer,
   *  history, input, typeCard, screen }.
   *  `pages`: the app pages through the call's answers, so the pace keys do that under a finished answer card with 2 or more answers.
   *  `history`: `{ index, count }` of the answer shown, only when the app sent it (see historyOf).
   *  `types`: the app takes typed follow-ups (configure `typing: true`; Windows never sends it, so nothing shows there).
   *  `input`: the follow-up field is open on this answer card. `typeCard`: the card holds only the field.
   *  `recap`: the card is the recap at the call's end (the app sends it only then; no chips on it).
   *  `screen`: the listening card has a picture of the screen waiting to go with the Ask (a small "Screen" tag; the app sends
   *  it only then, so a host that never sends it, Windows, shows nothing).
   *  `live`: Keep listening is hearing the call (any state; the hear pill's dot). Missing means off.
   *  `livePaused`: with `live`, it is not hearing right now (a hollow dot). */
  function createAskState() {
    // part: the answer part the arrow keys are on (-1: none yet, the whole answer reads evenly)
    let v = { available: false, hearing: 'caller', presets: false, pages: false, types: false, state: 'idle', note: '', question: '', answer: '',
      history: null, input: false, typeCard: false, recap: false, screen: false, live: false, livePaused: false, part: -1 };
    const self = {
      configure(o) { if (o) v = Object.assign({}, v, { available: o.available === true, hearing: hearOf(o), presets: o.presets === true, pages: o.history === true, types: o.typing === true }); },
      set(o) {
        o = o || {};
        const s = STATES.includes(o.state) ? o.state : 'idle';
        const text = k => (s === 'idle' || o[k] == null ? '' : String(o[k]));
        // A growing answer to the same question keeps its place; a new question or another state starts over.
        // Two answers with the same question (a chip asked twice) are told apart by their place in the history.
        const history = s === 'answer' ? historyOf(o.history) : null;
        const sameEntry = !history || !v.history || history.index === v.history.index;
        const same = s === 'answer' && v.state === 'answer' && text('question') === v.question && sameEntry;
        v = Object.assign({}, v, { state: s, note: text('note'), question: text('question'), answer: text('answer'),
          history, input: s === 'answer' && o.input === true, typeCard: s === 'answer' && o.typeCard === true,
          recap: s === 'answer' && o.recap === true, screen: s === 'listening' && o.screen === true, live: o.live === true,
          livePaused: o.live === true && o.livePaused === true, part: same ? v.part : -1 });
      },
      /** The arrow keys on an answer: `dir` +1 lights the next part (the first, at the start), -1 the one before.
       *  It never goes past either end and never closes the card. False when there is no answer to move in. */
      move(dir) {
        if (!v.available || v.state !== 'answer') return false;
        const n = answerParts(v.answer);
        if (!n) return false;
        const at = v.part < 0 ? (dir > 0 ? 0 : -1) : Math.max(0, Math.min(n - 1, v.part + (dir > 0 ? 1 : -1)));
        v = Object.assign({}, v, { part: at });
        return true;
      },
      view: () => v,
      /** An answer or an error stays until the user closes it (listening and thinking end when the app says so). */
      closable: () => v.available && (v.state === 'answer' || v.state === 'error'),
      available: () => v.available,
      /** The pace keys page through the history: the app says it pages and the card is a finished, real answer with
       *  2 or more answers in the call to page between. Under any other card (a plugin card, an answer still arriving,
       *  the first answer of a call) they change pace as ever. */
      pages: () => v.available && v.pages && v.state === 'answer' && !!v.history && v.history.count >= 2,
      close() { self.set({ state: 'idle', live: v.live, livePaused: v.livePaused }); },
    };
    return self;
  }

  Object.assign(A, { renderAskPills, renderAskCard, renderPager, renderChips, renderTypeBox, TYPE_LIMIT, presetOf, PRESETS, covers, contextWindow, contextMessage, createAskState, formatAnswer, sentences, answerParts, fitAnswer, clampLines, scrollStep, scrollCard, showMore, fitCard, RADIUS });
})();
