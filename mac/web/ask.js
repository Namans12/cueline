// "Ask Claude" on the Presenter strip: the Ask and hear pills, the listening/thinking/answer/error card, and the
// script lines sent as context. Loaded before strip.js. Pure functions and one small state holder, so Node can test it.
// The native side owns what Ask is doing; this page only shows it and reports clicks (see strip.js clickAt).
(function () {
  const A = (window.PresenterAsk = window.PresenterAsk || {});

  const RADIUS = 10;   // script lines sent either side of the current one
  const STATES = ['idle', 'listening', 'thinking', 'answer', 'error'];
  const HEAR_TITLE = { caller: 'Hearing: the caller only', callerAndMe: 'Hearing: the caller and you' };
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

  /** view.ask -> the hear pill and the Ask pill ('' unless the app says Ask is available). */
  function renderAskPills(view) {
    const a = view && view.ask;
    if (!a || !a.available) return '';
    const text = a.state === 'listening' ? 'Listening' : a.state === 'thinking' ? 'Thinking' : 'Ask';
    const on = a.state === 'listening' ? ' on' : a.state === 'thinking' ? ' on busy' : '';
    return `<span class="pill hearpill" data-act="hear" title="${HEAR_TITLE[hearOf(a)]}">${icon(a)}</span>`
      + `<span class="pill ask${on}" data-act="ask">${on ? icon(a) : '<i class="spark"></i>'}${text}</span>`;
  }

  /**
   * The answer text -> HTML: `1.` or `2)` lines are one ordered list (keeping their numbers), `-`, `*` or `\u2022` lines one
   * list of points, any other line a paragraph. `**`, `__` and leading `#` marks are removed. Everything is escaped. Text
   * that is only partly there (an answer still arriving) is fine: a bare "2" is a paragraph until its words come.
   */
  function formatAnswer(text) {
    const out = [];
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
      if ((m = /^\s*(\d+)[.)]\s+(.*)$/.exec(line))) add('ol', 'steps', `<li value="${m[1]}">${esc(m[2])}</li>`);
      else if ((m = /^\s*[-*\u2022]\s+(.*)$/.exec(line))) add('ul', 'points', `<li>${esc(m[1])}</li>`);
      else { flush(); out.push(`<p>${esc(line.trim())}</p>`); }
    }
    flush();
    return out.join('');
  }

  /** The only way to close an answer or error card with the mouse: a small x in its top right corner. A click
   *  anywhere else on the card does nothing, so a stray click or a short press to move the strip never loses an answer. */
  const CLOSE = '<span class="ax" data-act="askClose" title="Close">\u00D7</span>';

  /** view.ask -> the card drawn over the script lines ('' when there is none). Every text is escaped. */
  function renderAskCard(view) {
    const a = view && view.ask;
    if (!a || !a.available) return '';
    const note = a.note ? `<div class="an">${esc(a.note)}</div>` : '';
    if (a.state === 'listening' || a.state === 'thinking') {
      const word = a.state === 'listening' ? 'Listening' : 'Thinking';
      return `<div data-k="ask" class="askcard ${a.state}"><div class="ah">${icon(a)}<span class="at">${word}</span>`
        + `<span class="ac" data-act="askCancel">Cancel</span></div>${note}</div>`;
    }
    if (a.state === 'answer') {
      return '<div data-k="ask" class="askcard answer">' + CLOSE
        + (a.question ? `<div class="aq">${esc(a.question)}</div>` : '') + `<div class="aa">${formatAnswer(a.answer)}</div>`
        + '<span class="more-mark" data-act="askMore">\u25BE</span></div>';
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
    const clamp = (el, avail) => {
      el.style.setProperty('--lines', clampLines(avail, parseFloat(getComputedStyle(el).lineHeight) || 20));
      el.classList.add('clamp');
    };
    if (aa) {
      const aq = card.querySelector('.aq');
      const heights = scales.map(sc => { aa.style.setProperty('--aa-scale', sc); return aa.scrollHeight; });
      const plan = fitAnswer({ avail: card.clientHeight, question: aq ? aq.offsetHeight + GAP : 0, heights, scales });
      aa.style.setProperty('--aa-scale', plan.scale);
      if (plan.hideQuestion) aq.classList.add('hide');
      if (plan.scroll) aa.classList.add('scroll');
      showMore(card, aa);
    }
    if (an) {
      const head = card.querySelector('.ah');
      clamp(an, card.clientHeight - (head ? head.offsetHeight + GAP : 0));
    }
  }

  /** What Ask is doing, as the app last said: { available, hearing, state, note, question, answer }. */
  function createAskState() {
    let v = { available: false, hearing: 'caller', state: 'idle', note: '', question: '', answer: '' };
    const self = {
      configure(o) { if (o) v = Object.assign({}, v, { available: o.available === true, hearing: hearOf(o) }); },
      set(o) {
        o = o || {};
        const s = STATES.includes(o.state) ? o.state : 'idle';
        const text = k => (s === 'idle' || o[k] == null ? '' : String(o[k]));
        v = Object.assign({}, v, { state: s, note: text('note'), question: text('question'), answer: text('answer') });
      },
      view: () => v,
      /** An answer or an error stays until the user closes it (listening and thinking end when the app says so). */
      closable: () => v.available && (v.state === 'answer' || v.state === 'error'),
      available: () => v.available,
      close() { self.set({ state: 'idle' }); },
    };
    return self;
  }

  Object.assign(A, { renderAskPills, renderAskCard, covers, contextWindow, contextMessage, createAskState, formatAnswer, fitAnswer, clampLines, scrollStep, scrollCard, showMore, fitCard, RADIUS });
})();
