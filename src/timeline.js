// A small timeline under the video: one block per line. Drag a block's edges to change when the
// line starts or ends, drag its middle to move it, click it to select the line, click empty space
// to seek. Edits are handed back to the app, which writes the times into the script.
// Keyboard: Tab to the timeline, arrows go from line to line, Enter selects, Alt+arrows move the
// line, Shift+arrows move its start, Shift+Alt+arrows move its end (0.1 s per press).
(function () {
  const C = (window.Cueline = window.Cueline || {});
  const MIN = 0.3, GAP = 0.05;   // shortest line, and the space kept from neighbours, in seconds
  const STEP = 0.1;              // seconds per key press

  /** New { start, end } for cue i after dragging by dt seconds in mode 'start' | 'end' | 'move',
   *  kept inside its neighbours and the video. */
  function dragTimes(cues, i, mode, dt, total) {
    const c = cues[i];
    const lo = i > 0 ? cues[i - 1].end + GAP : 0;
    const hi = i < cues.length - 1 ? cues[i + 1].start - GAP : total;
    let { start, end } = c;
    if (mode === 'start') start = Math.min(Math.max(lo, start + dt), end - MIN);
    else if (mode === 'end') end = Math.max(Math.min(hi, end + dt), start + MIN);
    else {
      const len = end - start;
      start = Math.min(Math.max(lo, start + dt), Math.max(lo, hi - len));
      end = start + len;
    }
    const r = x => Math.round(x * 100) / 100;
    return { start: r(start), end: r(end) };
  }

  /**
   * api: { cues(), duration(), now(), seek(t), select(i), edit(i, start, end, byKey), busy(), selectedIndex() }
   * Returns { render(), time(t, follow), selected(i) }.
   */
  function mount(box, api) {
    const inner = box.querySelector('.tl-in'), head = box.querySelector('.tl-head');
    let pps = 20, blocks = [], cur = 0;   // cur: the block Tab lands on

    const label = (c, i, s = c.start, e = c.end) =>
      `Line ${i + 1}, ${C.parse.fmtTime(s)} to ${C.parse.fmtTime(e)}${c.timed ? '' : ' (from word count)'}: ${c.say || c.text}`;

    function render() {
      const cues = api.cues(), total = api.duration();
      const a = document.activeElement, refocus = a && a.classList && a.classList.contains('tl-b') && box.contains(a) ? +a.dataset.i : -1;
      box.hidden = !cues.length || !total;
      if (box.hidden) return;
      const view = box.clientWidth || 300;
      pps = Math.max(view / total, view / 20);            // about 20 seconds in view, all of it if shorter
      inner.style.width = Math.ceil(total * pps) + 'px';
      inner.querySelectorAll('.tl-b, .tl-tick').forEach(n => n.remove());
      const step = pps > 40 ? 1 : pps > 15 ? 5 : 10;
      for (let s = 0; s <= total; s += step) {
        const t = document.createElement('span'); t.setAttribute('aria-hidden', 'true'); t.className = 'tl-tick' + (s % (step * 5) === 0 || step >= 5 ? ' major' : '');
        t.style.left = s * pps + 'px';
        if (t.classList.contains('major')) t.textContent = C.parse.fmtTime(s, 0);
        inner.appendChild(t);
      }
      blocks = cues.map((c, i) => {
        const b = document.createElement('div');
        b.className = 'tl-b' + (c.timed ? '' : ' auto') + (c.tight ? ' tight' : '');
        b.innerHTML = '<i class="tl-h tl-hs"></i><span aria-hidden="true"></span><i class="tl-h tl-he"></i>';
        b.querySelector('span').textContent = i + 1;
        b.dataset.i = i; b.tabIndex = -1;
        b.setAttribute('role', 'option'); b.setAttribute('aria-label', label(c, i));
        b.title = `${i + 1}. ${c.say || c.text}\n${C.parse.fmtTime(c.start)} to ${C.parse.fmtTime(c.end)}${c.timed ? '' : ' (from word count)'}`;
        place(b, c.start, c.end);
        b.addEventListener('pointerdown', e => grab(e, i, b));
        inner.appendChild(b);
        return b;
      });
      cur = Math.min(refocus >= 0 ? refocus : cur, blocks.length - 1);
      selected(api.selectedIndex());
      time(api.now(), false);
      if (refocus >= 0) focusBlock(cur);
    }
    const place = (b, s, e) => { b.style.left = s * pps + 'px'; b.style.width = Math.max(4, (e - s) * pps) + 'px'; };

    function grab(e, i, b) {
      if (e.button !== 0 || api.busy()) return;
      e.preventDefault(); e.stopPropagation();
      const mode = e.target.classList.contains('tl-hs') ? 'start' : e.target.classList.contains('tl-he') ? 'end' : 'move';
      const x0 = e.clientX, cues = api.cues(), total = api.duration();
      let moved = false, next = { start: cues[i].start, end: cues[i].end };
      b.setPointerCapture(e.pointerId);
      b.classList.add('drag');
      const move = ev => {
        const dx = ev.clientX - x0;
        if (Math.abs(dx) > 3) moved = true;
        if (!moved) return;
        next = dragTimes(cues, i, mode, dx / pps, total);
        place(b, next.start, next.end);
        b.title = `${C.parse.fmtTime(next.start)} to ${C.parse.fmtTime(next.end)}`;
        api.seek(mode === 'end' ? next.end : next.start);
      };
      const up = () => {
        b.removeEventListener('pointermove', move); b.removeEventListener('pointerup', up); b.removeEventListener('pointercancel', up);
        b.classList.remove('drag');
        if (moved) api.edit(i, next.start, next.end); else api.select(i);
      };
      b.addEventListener('pointermove', move); b.addEventListener('pointerup', up); b.addEventListener('pointercancel', up);
    }

    inner.addEventListener('pointerdown', e => {
      if (e.target !== inner && !e.target.classList.contains('tl-tick')) return;
      if (api.busy()) return;
      api.seek((e.clientX - inner.getBoundingClientRect().left) / pps);
    });

    function focusBlock(i) {
      if (!blocks[i]) return;
      cur = i;
      blocks.forEach((b, j) => { b.tabIndex = j === i ? 0 : -1; });
      blocks[i].focus({ preventScroll: true });
      reveal(i);
    }
    function reveal(i) {
      const b = blocks[i]; if (!b) return;
      const l = b.offsetLeft, r = l + b.offsetWidth;
      if (l < box.scrollLeft || r > box.scrollLeft + box.clientWidth) box.scrollLeft = Math.max(0, l - box.clientWidth * 0.25);
    }

    inner.addEventListener('keydown', e => {
      const b = e.target.closest && e.target.closest('.tl-b');
      if (!b || e.metaKey || e.ctrlKey) return;
      const i = +b.dataset.i, cues = api.cues();
      const dir = e.key === 'ArrowRight' ? 1 : e.key === 'ArrowLeft' ? -1 : 0;
      if (api.busy()) { if (dir || e.key === 'Home' || e.key === 'End') e.preventDefault(); return; }   // no seeking or edits while recording
      if (dir && (e.altKey || e.shiftKey)) {
        const mode = e.altKey && e.shiftKey ? 'end' : e.shiftKey ? 'start' : 'move';
        const next = dragTimes(cues, i, mode, dir * STEP, api.duration());
        if (next.start !== cues[i].start || next.end !== cues[i].end) api.edit(i, next.start, next.end, true);
      } else if (dir || e.key === 'Home' || e.key === 'End') {
        if (e.altKey || e.shiftKey) return;
        const j = Math.max(0, Math.min(cues.length - 1, e.key === 'Home' ? 0 : e.key === 'End' ? cues.length - 1 : i + dir));
        focusBlock(j); api.seek(cues[j].start);
      } else if (e.key === 'Enter' || e.key === ' ') {
        api.select(i);
      } else return;
      e.preventDefault(); e.stopPropagation();   // keep the arrows from also seeking 5 seconds
    });

    /** Move the playhead; follow keeps it in view while playing. */
    function time(t, follow) {
      head.style.left = t * pps + 'px';
      if (follow) {
        const x = t * pps - box.scrollLeft;
        if (x < 0 || x > box.clientWidth - 24) box.scrollLeft = Math.max(0, t * pps - box.clientWidth * 0.25);
      }
    }
    function selected(i) {
      blocks.forEach((b, j) => { b.classList.toggle('sel', j === i); b.setAttribute('aria-selected', String(j === i)); });
      if (i >= 0 && blocks[i]) {
        if (!box.contains(document.activeElement)) { cur = i; blocks.forEach((b, j) => { b.tabIndex = j === i ? 0 : -1; }); }
        reveal(i);
      } else if (blocks[cur]) blocks[cur].tabIndex = 0;
    }
    return { render, time, selected };
  }

  C.timeline = { dragTimes, mount };
})();
