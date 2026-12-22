// The final track: one voice track built from the best take for each line.
// Every take is already aligned so its sample 0 is video 0:00, so stitching is only choosing,
// per line, which take's samples to copy, and crossfading where the source changes.
// Where the source changes, the join is placed by listening to both takes (their loudness in 10 ms
// frames), not by the script's timings: people start and finish lines a few hundred ms off script,
// and a join placed from the script alone can land inside a word and drop it.
(function () {
  const C = (window.Cueline = window.Cueline || {});
  const FADE = 0.02;        // seconds of crossfade at a join that falls in silence (inaudible there)
  const FADE_BUSY = 0.08;   // longer, smoother crossfade when there is no silence to cut in
  const MARGIN = 0.15;      // a take must run this far past a line's edges to count as covering it
  const END_SLACK = 0.05;   // a take that stopped this close to the video's end reached it
  const FRAME = 0.01;       // seconds per loudness frame
  const REACH = 0.4;        // a join may move this far into each neighbouring line from the gap between them
  const GUARD = 0.03;       // keep fades this far from detected speech: soft word edges sit below the speech level
  const BRIDGE = 0.2;       // pauses shorter than this inside speech are part of it (between words)
  const MIN_WORD = 0.05;    // sounds shorter than this are clicks or bumps, not words

  /**
   * Can this take be used for the cue? takes carry { from, until } in video seconds; total is the video's length.
   * No take can run past the video's end, so a line that ends there needs only a take that reached it.
   */
  function covers(take, cue, total = Infinity) {
    const atEnd = cue.end - MARGIN <= total;
    const until = atEnd ? Math.min(cue.end + MARGIN, total - END_SLACK) : cue.end + MARGIN;
    return take.from <= Math.max(0, cue.start - MARGIN) && take.until >= until;
  }

  /** Default choice: for each line, the newest take that covers it (a re-recorded line wins), or null. */
  function defaultChoice(cues, takes, total) {
    const newestFirst = [...takes].sort((a, b) => b.n - a.n);
    return cues.map(c => { const t = newestFirst.find(t => covers(t, c, total)); return t ? t.n : null; });
  }

  /** The script's own split between lines: halfway through the gap between them. */
  function bounds(cues, total) {
    const b = [0];
    for (let i = 0; i < cues.length - 1; i++) b.push(Math.max(cues[i].start, (cues[i].end + cues[i + 1].start) / 2));
    b.push(total);
    return b;
  }

  /**
   * Loudness of one aligned take: RMS per 10 ms frame, the level above which a frame counts as speech,
   * per-frame speech flags (short pauses between words filled in, clicks dropped), and the stretch of
   * samples that was actually recorded (alignment pads with exact zeros before a take starts).
   */
  function level(pcm, sampleRate) {
    const n = Math.max(1, Math.round(sampleRate * FRAME)), frames = Math.ceil(pcm.length / n);
    let start = 0, end = pcm.length;
    while (start < end && pcm[start] === 0) start++;
    while (end > start && pcm[end - 1] === 0) end--;
    const rms = new Float32Array(frames);
    for (let f = 0; f < frames; f++) {
      const a = f * n, e = Math.min(pcm.length, a + n);
      let s = 0;
      for (let i = a; i < e; i++) s += pcm[i] * pcm[i];
      rms[f] = Math.sqrt(s / n);
    }
    // the quiet tenth of the recorded frames is room tone; speech is 12 dB above it, and at least -48 dBFS
    const f0 = Math.ceil(start / n), f1 = Math.max(f0, Math.floor(end / n));
    const heard = Array.from(rms.subarray(f0, f1)).filter(x => x > 0).sort((a, b) => a - b);
    const thr = Math.max(0.004, 4 * (heard.length ? heard[Math.floor(heard.length * 0.1)] : 0));
    const speech = new Uint8Array(frames);
    for (let f = 0; f < frames; f++) speech[f] = rms[f] >= thr ? 1 : 0;
    const gap = Math.round(BRIDGE / FRAME), word = Math.round(MIN_WORD / FRAME);
    for (let f = 0; f < frames;) {              // fill short pauses between words
      if (speech[f]) { f++; continue; }
      let g = f; while (g < frames && !speech[g]) g++;
      if (f > 0 && g < frames && g - f < gap) speech.fill(1, f, g);
      f = g;
    }
    for (let f = 0; f < frames;) {              // drop clicks
      if (!speech[f]) { f++; continue; }
      let g = f; while (g < frames && speech[g]) g++;
      if (g - f < word) speech.fill(0, f, g);
      f = g;
    }
    return { n, rms, thr, speech, start, end };
  }

  // frame helpers that treat "no take" (null) and frames past a take's end as silence
  const lvl = (L, f) => (L && f >= 0 && f < L.rms.length ? L.rms[f] : 0);
  const talk = (L, f) => (L && f >= 0 && f < L.speech.length ? L.speech[f] === 1 : false);
  const quiet = (L, f) => !L || lvl(L, f) < L.thr;

  /**
   * Where to join from take A (outgoing, ends line `prev`) to take B (incoming, starts line `cue`).
   * A or B may be null (silence). Returns { at, fade } in samples: the fade runs from at - fade/2.
   * minAt: the earliest sample the fade may start (the end of the previous join's fade). len: track length.
   */
  function place(A, B, prev, cue, sr, minAt, len) {
    const n = (A || B).n;
    const fadeS = Math.round(FADE * sr), busyS = Math.round(FADE_BUSY * sr);
    const guardF = Math.ceil(GUARD / FRAME), halfF = Math.ceil(fadeS / 2 / n), busyHalfF = Math.ceil(busyS / 2 / n);
    // the join must sit where the incoming take has audio, the outgoing one still has, and after the last join
    const lowS = Math.min(len, Math.max(minAt, B ? B.start : 0)), highS = Math.min(len, A ? A.end : len);
    const fit = (at, fade) => {
      fade = Math.max(0, Math.min(fade, len - lowS));      // joins crowded at the very end of the track get shorter fades
      const h = fade >> 1;
      at = Math.min(at, highS - (fade - h), len - (fade - h));
      at = Math.max(at, lowS + h);                          // never before the previous join: that wins a conflict
      return { at: Math.round(at), fade };
    };
    // search from a little before the previous line ends to a little after this one starts
    let lo = Math.max(prev.start, prev.end - REACH), hi = Math.min(cue.end, cue.start + REACH);
    if (hi < lo) lo = hi = (prev.end + cue.start) / 2;
    const lowF = Math.ceil(lowS / n), highF = Math.floor(highS / n);
    const loF = Math.max(Math.round(lo * sr / n), lowF), hiF = Math.min(Math.round(hi * sr / n), highF);
    if (loF >= hiF) return fit(Math.round(((prev.end + cue.start) / 2) * sr), busyS);

    // first frame of the incoming line's speech (-1: not heard in the window)
    let on = -1;
    if (B) {
      let f = loF;
      if (B.start <= prev.start * sr) while (f < hiF && talk(B, f)) f++;   // this take also has the previous line: skip its end
      else if (talk(B, f)) while (f > lowF && talk(B, f - 1)) f--;       // a re-take begun even earlier than the window
      while (f < hiF && !talk(B, f)) f++;
      if (f < hiF) on = f;
    }
    // frame just past the outgoing line's speech (-1: not heard in the window)
    let off = -1;
    if (A) {
      let f = hiF;
      if (A.end >= cue.end * sr) while (f > loF && talk(A, f - 1)) f--;  // this take also has the next line: skip its start
      else if (talk(A, f - 1)) while (f < highF && talk(A, f)) f++;      // a re-take still talking past the window
      while (f > loF && !talk(A, f - 1)) f--;
      if (f > loF) off = f;
    }

    // between the two lines' speech, take the middle of the longest stretch that is quiet in both takes
    const a = off >= 0 ? Math.max(loF, off + guardF + halfF) : loF;
    const b = on >= 0 ? Math.min(hiF, on - guardF - halfF) : hiF;
    let best = 0, mid = -1;
    for (let f = a; f < b;) {
      if (!(quiet(A, f) && quiet(B, f))) { f++; continue; }
      let g = f; while (g < b && quiet(A, g) && quiet(B, g)) g++;
      if (g - f > best) { best = g - f; mid = (f + g) / 2; }
      f = g;
    }
    if (best >= 2) return fit(Math.round(mid * n), fadeS);

    // no real silence: a longer fade, at the quietest point between the lines if there is room,
    // otherwise finishing just before the incoming speech starts so none of it is lost
    const quietest = (from, to) => {
      let bestF = from, bestC = Infinity;
      for (let f = from; f < to; f++) {
        let c = 0;
        for (let j = f - busyHalfF; j < f + busyHalfF; j++) c += Math.max(lvl(A, j), lvl(B, j));
        if (c < bestC) { bestC = c; bestF = f; }
      }
      return bestF;
    };
    if (a < b) return fit(quietest(a, b) * n, busyS);
    if (on >= 0) return fit(on * n - guardF * n - (busyS - (busyS >> 1)), busyS);
    if (off >= 0) return fit(off * n + guardF * n + (busyS >> 1), busyS);
    return fit(quietest(loF, hiF) * n, busyS);
  }

  /**
   * The plan for a stitch: runs of consecutive lines that use the same take, and the join into each run
   * after the first ({ at, fade } in samples). Lines from the same take are never joined, only copied.
   */
  function plan(cues, tracks, choice, sampleRate, len) {
    const runs = [];
    cues.forEach((c, k) => {
      const pcm = (choice[k] != null && tracks[choice[k]]) || null;
      const last = runs[runs.length - 1];
      if (last && last.pcm === pcm) last.last = k;
      else runs.push({ pcm, first: k, last: k, join: null });
    });
    const levels = new Map();
    const levelOf = pcm => {
      if (!pcm) return null;
      if (!levels.has(pcm)) levels.set(pcm, level(pcm, sampleRate));
      return levels.get(pcm);
    };
    let minAt = 0;
    for (let r = 1; r < runs.length; r++) {
      const j = place(levelOf(runs[r - 1].pcm), levelOf(runs[r].pcm), cues[runs[r - 1].last], cues[runs[r].first], sampleRate, minAt, len);
      runs[r].join = j;
      minAt = j.at - (j.fade >> 1) + j.fade;
    }
    return runs;
  }

  /** Where each change of take is joined, for checking: [{ line, at, fade }], line = index of the first line after the join, times in seconds. */
  function joins(cues, tracks, choice, sampleRate, total) {
    return plan(cues, tracks, choice, sampleRate, Math.round(total * sampleRate)).slice(1)
      .map(r => ({ line: r.first, at: r.join.at / sampleRate, fade: r.join.fade / sampleRate }));
  }

  /**
   * cues: the script's cues. tracks: { [takeN]: Float32Array } aligned to 0:00. choice: take n per line (or null).
   * Returns a Float32Array of `total` seconds: each line's stretch copied from its take, an equal-power
   * crossfade wherever the take changes (placed in silence between the lines' actual speech when there is
   * any), silence where no take was chosen.
   */
  function stitch(cues, tracks, choice, sampleRate, total) {
    const out = new Float32Array(Math.round(total * sampleRate));
    const runs = plan(cues, tracks, choice, sampleRate, out.length);
    const at = (pcm, i) => (pcm && i < pcm.length ? pcm[i] : 0);
    const fadeStart = j => j.at - (j.fade >> 1);
    for (let r = 0; r < runs.length; r++) {
      const { pcm, join } = runs[r], next = runs[r + 1];
      // copy straight from the take between the joins on either side
      const s = Math.max(0, join ? fadeStart(join) + join.fade : 0), e = Math.min(out.length, next ? fadeStart(next.join) : out.length);
      if (pcm && s < e && s < pcm.length) out.set(pcm.subarray(s, Math.min(e, pcm.length)), s);
      if (join) {
        // equal-power crossfade: the previous take fades out as this one fades in
        const prev = runs[r - 1].pcm, s0 = fadeStart(join);
        for (let j = 0; j < join.fade; j++) {
          const i = s0 + j; if (i < 0 || i >= out.length) continue;
          const x = (j / join.fade) * Math.PI / 2;
          out[i] = at(prev, i) * Math.cos(x) + at(pcm, i) * Math.sin(x);
        }
      }
    }
    return out;
  }

  /** "Take 3: lines 1 to 4, 9. Take 5: lines 5 to 8." */
  function describe(choice) {
    const by = new Map();
    choice.forEach((n, i) => { const k = n == null ? 'none' : n; if (!by.has(k)) by.set(k, []); by.get(k).push(i + 1); });
    const ranges = a => a.reduce((r, x) => { const l = r[r.length - 1]; if (l && l[1] === x - 1) l[1] = x; else r.push([x, x]); return r; }, [])
      .map(([a, b]) => (a === b ? `${a}` : `${a} to ${b}`)).join(', ');
    return [...by.entries()].sort((a, b) => (a[0] === 'none') - (b[0] === 'none') || a[0] - b[0])
      .map(([n, lines]) => `${n === 'none' ? 'Not recorded' : `Take ${n}`}: line${lines.length > 1 ? 's' : ''} ${ranges(lines)}`).join('. ') + '.';
  }

  C.comp = { covers, defaultChoice, bounds, stitch, joins, describe };
})();
