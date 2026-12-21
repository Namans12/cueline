// Word-for-word follower for the Presenter strip: fed the speech recogniser's running transcript, it moves
// through the script one word at a time. Needs script.js and numbers.js loaded first.
// Staying put is always better than a wrong jump: it moves only when several recent words agree.
(function () {
  const P = (window.Presenter = window.Presenter || {});

  const TAIL = 8;          // heard tokens looked at
  const BACK = 5;          // consecutive matches needed to move back
  const FUZZY = 5;         // tokens this long (both) may differ by one edit
  const SCALE = new Set(['hundred', 'thousand']);
  const NUMWORD = new Set();
  for (let i = 0; i < 100; i += i < 20 ? 1 : 10) NUMWORD.add(P.numbers.toWords(i)[0]);
  const NUMBER = /^#?\d+%?$/;   // 64, #64, 20%
  const LETTERS = /^\p{L}+$/u;

  /** Text tidied before tokenising: "1,000" -> "1000". (Hyphens already split tokens.) */
  const prep = s => String(s).replace(/(\d),(?=\d{3}\b)/g, '$1');

  /**
   * Raw tokens -> canonical tokens [{ t, k, skip }], k = the raw token's index. Apostrophes go; numbers become words
   * (so "64", "#64", "sixty four" and "sixty-four" read the same); "a hundred" -> "one hundred"; the filler "and"
   * in "one hundred and five" goes; "20%" -> "twenty percent". skip: a symbol token (v2, at&t) that may be passed over
   * once. hard: from a symbol or a percent, a word that is often said differently (see `early` in createFollower).
   */
  function canon(raw) {
    const out = [];
    raw.forEach((tok, k) => {
      const w = tok.replace(/'/g, '');
      if (!w) return;
      if (NUMBER.test(w)) {
        const alts = P.numbers.expand([w])[0], words = alts[alts.length - 1], pct = w.endsWith('%');
        for (const x of words) out.push({ t: x, k, skip: pct && words.length === 1, hard: pct });
      } else {
        const skip = !LETTERS.test(w);
        out.push({ t: w, k, skip, hard: skip });
      }
    });
    const res = [];
    for (let i = 0; i < out.length; i++) {
      const c = out[i], next = out[i + 1], prev = res[res.length - 1];
      if (c.t === 'a' && next && SCALE.has(next.t)) res.push({ t: 'one', k: c.k, skip: false, hard: false });
      else if (c.t === 'and' && prev && SCALE.has(prev.t) && next && NUMWORD.has(next.t)) continue;
      else res.push(c);
    }
    return res;
  }

  /** At most one insertion, deletion or substitution apart. */
  function near(a, b) {
    if (Math.abs(a.length - b.length) > 1) return false;
    let i = 0, j = 0, edits = 0;
    while (i < a.length && j < b.length) {
      if (a[i] === b[j]) { i++; j++; continue; }
      if (++edits > 1) return false;
      if (a.length > b.length) i++; else if (b.length > a.length) j++; else { i++; j++; }
    }
    return edits + (a.length - i) + (b.length - j) <= 1;
  }
  const same = (a, b) => a === b || (a.length >= FUZZY && b.length >= FUZZY && near(a, b));

  function createFollower(lines, { behind = 4, ahead = 40, agree = 3 } = {}) {
    const { tokens } = P.script;
    const S = [];       // script tokens: { t, line, w (index in line.shown), skip, k (its word in the line) }
    const first = [];   // per line, index in S of its first token (the next line's when it has none)
    // Per line whose last word is a symbol or a percent ("v2", "20%"), often said differently: the token before that
    // word, which finishes the line when reached. None when that word is the line's only one.
    const early = [];
    const isLast = e => e === S.length - 1 || S[e + 1].line !== S[e].line;   // the line's last spoken token
    const finished = e => isLast(e) || (early[S[e].line] != null && e >= early[S[e].line]);
    lines.forEach((ln, li) => {
      first[li] = S.length;
      const raw = [], word = [];
      // Without {say:}, each token knows its shown word; with it, tokens map to shown words by order, clamped.
      if (ln.say) tokens(prep(ln.say)).forEach((x, k) => { raw.push(x); word.push(Math.min(k, ln.shown.length - 1)); });
      else ln.shown.forEach((s, wi) => tokens(prep(s)).forEach(x => { raw.push(x); word.push(wi); }));
      for (const c of canon(raw)) S.push({ t: c.t, line: li, w: Math.max(0, word[c.k]), skip: c.skip, hard: c.hard, k: c.k });
      const end = S.length - 1;
      if (end > first[li] && S[end].hard) {
        let g = end;
        while (g > first[li] && S[g - 1].k === S[end].k) g--;
        if (g > first[li]) early[li] = g - 1;
      }
    });

    let cur = -1;                   // index in S of the current word
    let pos = { line: 0, word: 0 };
    let lastText = null, lastH = [];
    let mark = 0;                   // heard tokens before this index of lastH came before a jump or a pause: they do not count
    let H = [];                     // the heard tail being matched
    let done = false;               // the current line is finished (see lineDone)

    /**
     * How many heard tokens match, walking back from heard index h and script index e. budget: misses allowed
     * (a wrong word or an extra heard word; never a script word left out, which would let old words bridge a gap
     * and agree with a place further on); skips: symbol tokens that may be passed over,
     * said as up to 2 words or not at all. At the top the last heard word itself must match. Stops below hMin.
     */
    function walk(h, e, budget, skips, top, hMin) {
      if (h < hMin || e < 0) return 0;
      const s = S[e].t, heard = H[h];
      if (same(s, heard)) return 1 + walk(h - 1, e - 1, budget, skips, false, hMin);
      let best = 0;
      if (h > hMin && H[h - 1] + heard === s) best = 2 + walk(h - 2, e - 1, budget, skips, false, hMin);   // "code base"
      if (e > 0 && S[e - 1].t + s === heard) best = Math.max(best, 1 + walk(h - 1, e - 2, budget, skips, false, hMin));
      if (top) return best;
      if (S[e].skip && skips) for (let d = 0; d <= 2; d++) best = Math.max(best, walk(h - d, e - 1, budget, 0, false, hMin));
      if (budget) {
        best = Math.max(best, walk(h - 1, e - 1, 0, skips, false, hMin), walk(h - 1, e, 0, skips, false, hMin));
      }
      return best;
    }

    const result = moved => ({ line: pos.line, word: pos.word, moved });

    /**
     * With no move, whether the line is finished anyway, its position staying put: on a line ending in a symbol,
     * the word before it was heard while already there (after a jump); or on the line's second-to-last token,
     * heard, the speaker went on with words that match nothing in this line or from lo to hi (their version of the
     * last word).
     */
    function endHeard(last, lo, hi) {
      if (cur < 0) return false;
      if (early[S[cur].line] === cur) return same(S[cur].t, H[last]);
      if (isLast(cur) || !isLast(cur + 1)) return false;
      let j = last;
      while (j >= 0 && !same(S[cur].t, H[j])) j--;
      if (j < 0 || j === last) return false;
      // Any word of this line counts as a match too (a restart of the sentence is not a guess at the last word).
      const from = Math.min(lo, first[S[cur].line]);
      for (let h = j + 1; h <= last; h++) for (let e = from; e <= hi; e++) if (same(S[e].t, H[h])) return false;
      return true;
    }
    const heardTokens = text => canon(tokens(prep(text))).map(c => c.t);

    /**
     * Where the marked part ends in the next transcript. Found by the 3 words just before the mark (so a transcript
     * trimmed from the front keeps it). Fails safe: if the recogniser revised those words, the mark keeps its count,
     * less what the transcript lost; only a clear restart (empty, or 4+ words shorter) counts in full.
     */
    function rebase(next) {
      if (!mark || !next.length) return 0;
      const before = lastH.slice(Math.max(0, mark - 3), mark);
      outer: for (let j = next.length - before.length; j >= 0; j--) {
        for (let m = 0; m < before.length; m++) if (next[j + m] !== before[m]) continue outer;
        return j + before.length;
      }
      if (next.length < lastH.length - 3) return 0;
      return Math.min(next.length, Math.max(0, mark - (lastH.length - next.length)));
    }

    const api = {
      /** The recogniser's running transcript -> { line, word, moved }. */
      hear(text) {
        text = String(text || '');
        if (text === lastText || !S.length) return result(false);
        lastText = text;
        const next = heardTokens(text);
        mark = rebase(next); lastH = next;
        H = next.slice(mark).slice(-TAIL);
        const last = H.length - 1;
        if (last < 0) return result(false);
        let best = null;
        const lo = Math.max(0, cur - behind), hi = Math.min(S.length - 1, cur + ahead);
        for (let e = lo; e <= hi; e++) {
          const strict = walk(last, e, 0, 1, true, 0);
          if (!strict) continue;
          const d = e - cur;
          let score = strict;
          if (d > 0) {
            // Within this line or into the next: `agree` words (or 3 of the last 4). One more per further line.
            const need = Math.min(TAIL, agree + Math.max(0, S[e].line - pos.line - 1));
            if (strict < need) {
              if (need > agree || walk(last, e, 1, 1, true, Math.max(0, last - 3)) < agree) continue;
              score = agree - 0.5;
            }
          } else if (d < 0 && strict < BACK) continue;
          // Most agreement wins; on a tie, the nearest (staying put is nearest of all).
          if (!best || score > best.score || (score === best.score && Math.abs(d) < Math.abs(best.d))) best = { e, d, score };
        }
        if (!best || best.d === 0) {
          if (!done && endHeard(last, lo, hi)) done = true;
          return result(false);
        }
        cur = best.e; pos = { line: S[cur].line, word: S[cur].w }; mark = 0;
        done = finished(cur);
        return result(true);
      },
      /** To a line's first word. Words heard so far no longer count. */
      jump(line) {
        const li = Math.max(0, Math.min(lines.length - 1, Math.trunc(line) || 0));
        cur = first[li] < S.length && S[first[li]].line === li ? first[li] : first[li] - 1;
        pos = { line: li, word: 0 };
        mark = lastH.length;
        done = false;
      },
      /** A transcript heard while paused: its words never count. */
      ignore(text) {
        lastText = String(text || '');
        lastH = heardTokens(lastText);
        mark = lastH.length;
      },
      /** From now on only words after the transcript heard so far count. */
      mark() { mark = lastH.length; },
      /** Forget the transcript (the recogniser starts a new one): the next one counts in full. */
      reset() { lastText = null; lastH = []; mark = 0; },
      position() { return { line: pos.line, word: pos.word }; },
      /**
       * True once the line is finished, so the strip can show the next one: its last spoken token was heard (a move
       * onto it, under the usual agreement rules); or, when that last word is a symbol or a percent, the word before
       * it; or, from the second-to-last token, words that match nothing (a misheard or reworded last word). The
       * position itself stays where it is, so matching goes on across the line break.
       */
      lineDone() { return done; },
    };
    api.jump(0);
    return api;
  }

  P.createFollower = createFollower;
})();
