// Pacing feedback, worked out locally from when you are speaking (no speech recognition, nothing
// leaves the browser). Speech is told apart from room tone by level: a 20 ms block counts as
// speech when it is well above the quiet level of the same recording.
(function () {
  const C = (window.Cueline = window.Cueline || {});
  const BLOCK = 0.02;     // seconds per analysis block
  const BRIDGE = 0.25;    // pauses shorter than this inside speech are part of it (between words)

  /** Per-block speech flags for pcm (sample 0 = video 0:00). */
  function voiced(pcm, sampleRate) {
    const n = Math.round(sampleRate * BLOCK), rms = [];
    for (let i = 0; i < pcm.length; i += n) {
      let s = 0; const e = Math.min(pcm.length, i + n);
      for (let j = i; j < e; j++) s += pcm[j] * pcm[j];
      rms.push(Math.sqrt(s / Math.max(1, e - i)));
    }
    const sorted = rms.filter(x => x > 0).sort((a, b) => a - b);
    const floor = sorted.length ? sorted[Math.floor(sorted.length * 0.1)] : 0;   // the quiet tenth: room tone
    const thr = Math.max(0.004, floor * 4);                                       // 12 dB above it, -48 dBFS at least
    const v = rms.map(x => x > thr);
    // fill short gaps between words
    const gap = Math.round(BRIDGE / BLOCK);
    for (let i = 0; i < v.length; i++) if (!v[i]) {
      let j = i; while (j < v.length && !v[j]) j++;
      if (i > 0 && j < v.length && j - i <= gap) for (let k = i; k < j; k++) v[k] = true;
      i = j;
    }
    return v;
  }

  /**
   * For each line the take covers: late = seconds from the line's start to when you started speaking
   * (negative = early), over = seconds you kept speaking past its end. null where you said nothing.
   */
  function analyse(pcm, sampleRate, cues, from = 0, until = Infinity) {
    const v = voiced(pcm, sampleRate);
    const at = t => Math.max(0, Math.min(v.length, Math.round(t / BLOCK)));
    let claimed = 0;   // speech up to here already belongs to an earlier line (its overrun)
    return cues.map((c, i) => {
      if (c.start < from || c.end > until) return null;
      const prevEnd = i > 0 ? cues[i - 1].end : 0, next = i < cues.length - 1 ? cues[i + 1].start : until;
      // the line's speech starts somewhere between halfway into the gap before it and halfway into the gap after
      const a = Math.max(claimed, at(Math.max(from, (prevEnd + c.start) / 2))), b = at(Math.min(until, (c.end + next) / 2));
      let on = -1, off = -1;
      for (let k = a; k < b; k++) if (v[k]) { if (on < 0) on = k; off = k + 1; }
      if (on < 0) return { line: i, late: null, over: null };
      // and runs on for as long as it continues without a pause, up to where the next line starts
      const stop = at(Math.min(until, next));
      while (off < stop && v[off]) off++;
      claimed = off;
      const r = x => Math.round(x * 100) / 100;
      return { line: i, late: r(on * BLOCK - c.start), over: r(off * BLOCK - c.end) };
    });
  }

  /** One sentence for the take card. */
  function summary(res) {
    const got = res.filter(Boolean);
    if (!got.length) return '';
    const list = a => a.map(x => x.line + 1).join(', ');
    const late = got.filter(x => x.late !== null && x.late > 0.6);
    const over = got.filter(x => x.over !== null && x.over > 0.4);
    const silent = got.filter(x => x.late === null);
    const out = [];
    if (over.length) out.push(`Ran long on line${over.length > 1 ? 's' : ''} ${list(over)} (up to ${Math.max(...over.map(x => x.over)).toFixed(1)} s)`);
    if (late.length) out.push(`started late on line${late.length > 1 ? 's' : ''} ${list(late)}`);
    if (silent.length) out.push(`nothing heard on line${silent.length > 1 ? 's' : ''} ${list(silent)}`);
    if (!out.length) return `On pace for all ${got.length} line${got.length > 1 ? 's' : ''}.`;
    const s = out.join('; ');
    return s[0].toUpperCase() + s.slice(1) + '.';
  }

  /** Live state from a stream of levels: call update(t, rms) every frame while the clock runs. */
  function live(cues) {
    let floor = null, lastVoice = -1e9, spokeIn = -1, overSince = null;
    return function update(t, rms) {
      floor = floor === null ? rms : rms < floor ? rms : floor + (rms - floor) * 0.002;   // follows the quiet level
      if (rms > Math.max(0.006, floor * 4)) lastVoice = t;
      const speaking = t - lastVoice < BRIDGE;
      const k = cues.findIndex(c => t < c.end);
      const c = cues[k];
      if (!c) { const last = cues[cues.length - 1]; return !speaking || !last ? '' : t - last.end > 0.4 ? 'long' : 'ok'; }
      if (t >= c.start) {                                   // inside a line
        if (speaking) spokeIn = k;
        overSince = null;
        return spokeIn === k ? 'ok' : t - c.start > 0.7 ? 'late' : '';
      }
      // in the gap before line k: still speaking well past the previous line means running long
      const prev = cues[k - 1];
      if (prev && speaking && spokeIn === k - 1) {
        if (overSince === null) overSince = prev.end;
        return t - prev.end > 0.4 ? 'long' : 'ok';
      }
      return '';
    };
  }

  C.pace = { voiced, analyse, summary, live };
})();
