// Steady-pace clock for the Presenter strip: walks the lines at a fixed pace, no listening.
// Needs mac/web/script.js loaded first.
(function () {
  const P = (window.Presenter = window.Presenter || {});

  // Nearest 0.05 (via integers, so 1.05 and 0.8 come out exact), then clamp to 0.80..1.50.
  const clampFactor = f => Math.min(1.5, Math.max(0.8, Math.round(f * 20) / 20));

  /** A clock over Line[]. Times are seconds from any monotonic clock the caller supplies. */
  function createSteady(lines, { factor = 1 } = {}) {
    const { duration, GAP } = P.script;
    const last = lines.length - 1;
    let fac = clampFactor(factor);
    let line = 0;        // current line
    let elapsed = 0;     // seconds into the line's span (spoken part, then gap) as of `anchor`
    let anchor = 0;      // clock time `elapsed` was recorded at (while playing)
    let on = false;
    let done = false;

    const spoken = i => duration(lines[i], fac);
    const gap = i => GAP + (lines[i].pause || 0);

    /** Move the position forward to `now`; finishes on the last line once its spoken part ends. */
    function advance(now) {
      if (!on) return;
      let e = elapsed + Math.max(0, now - anchor);
      let l = line;
      for (;;) {
        if (l === last && e >= spoken(l)) { line = l; elapsed = spoken(l); on = false; done = true; return; }
        const total = spoken(l) + gap(l);
        if (e < total) break;
        e -= total; l++;
      }
      line = l; elapsed = e; anchor = now;
    }

    const api = {
      play(now) {
        if (on) return;
        if (done) { line = 0; elapsed = 0; done = false; }
        on = true; anchor = now;
      },
      pause(now) { advance(now); on = false; },
      toggle(now) { if (on) api.pause(now); else api.play(now); },
      playing() { return on; },
      factor() { return fac; },
      setFactor(f, now) {
        advance(now);
        const sp = spoken(line), g = gap(line);
        const inGap = elapsed >= sp;
        const frac = inGap ? (elapsed - sp) / g : elapsed / sp;
        fac = clampFactor(f);
        elapsed = inGap ? spoken(line) + frac * gap(line) : frac * spoken(line);
        anchor = now;
        return fac;
      },
      jump(i, now) {
        advance(now);
        line = Math.max(0, Math.min(last, Math.trunc(i) || 0));
        elapsed = 0; anchor = now; done = false;
      },
      at(now) {
        advance(now);
        if (done) return { line, progress: 1, done: true };
        return { line, progress: Math.min(1, elapsed / spoken(line)), done: false };
      },
    };
    return api;
  }

  P.createSteady = createSteady;
})();
