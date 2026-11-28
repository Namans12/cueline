// The final track: one voice track built from the best take for each line.
// Every take is already aligned so its sample 0 is video 0:00, so stitching is only choosing,
// per line, which take's samples to copy, and crossfading where the source changes.
(function () {
  const C = (window.Cueline = window.Cueline || {});
  const FADE = 0.02;      // seconds of crossfade at a join
  const MARGIN = 0.15;    // a take must run this far past a line's edges to count as covering it

  /** Can this take be used for the cue? takes carry { from, until } in video seconds. */
  const covers = (take, cue) => take.from <= Math.max(0, cue.start - MARGIN) && take.until >= cue.end + MARGIN;

  /** Default choice: for each line, the newest take that covers it (a re-recorded line wins), or null. */
  function defaultChoice(cues, takes) {
    const newestFirst = [...takes].sort((a, b) => b.n - a.n);
    return cues.map(c => { const t = newestFirst.find(t => covers(t, c)); return t ? t.n : null; });
  }

  /** Where each line's stretch of audio begins and ends: halfway through the gap between lines. */
  function bounds(cues, total) {
    const b = [0];
    for (let i = 0; i < cues.length - 1; i++) b.push(Math.max(cues[i].start, (cues[i].end + cues[i + 1].start) / 2));
    b.push(total);
    return b;
  }

  /**
   * cues: the script's cues. tracks: { [takeN]: Float32Array } aligned to 0:00. choice: take n per line (or null).
   * Returns a Float32Array of `total` seconds: each line's stretch copied from its take, 20 ms crossfades at
   * joins between different takes, silence where no take was chosen.
   */
  function stitch(cues, tracks, choice, sampleRate, total) {
    const out = new Float32Array(Math.round(total * sampleRate));
    const b = bounds(cues, total).map(t => Math.round(t * sampleRate));
    const fade = Math.round(FADE * sampleRate), half = fade >> 1;
    const at = (pcm, i) => (pcm && i >= 0 && i < pcm.length ? pcm[i] : 0);
    for (let k = 0; k < cues.length; k++) {
      const pcm = choice[k] != null ? tracks[choice[k]] : null;
      const prev = k > 0 && choice[k - 1] != null ? tracks[choice[k - 1]] : null;
      const join = k > 0 && prev !== pcm;
      const s = b[k], e = b[k + 1];
      for (let i = join ? s + half : s; i < e; i++) out[i] = at(pcm, i);
      if (join) {
        // equal-power crossfade centred on the boundary: the old take fades out as the new one fades in
        for (let j = -half; j < half; j++) {
          const i = s + j; if (i < 0 || i >= out.length) continue;
          const x = (j + half) / fade;
          out[i] = at(prev, i) * Math.cos(x * Math.PI / 2) + at(pcm, i) * Math.sin(x * Math.PI / 2);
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

  C.comp = { covers, defaultChoice, bounds, stitch, describe };
})();
