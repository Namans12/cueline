// Welcome screen. Three bands, one per bar of the logo, fill in like lines in the prompter.
// After the intro, moving the pointer across a line scrubs its fill. Enter slides the bands away.
(() => {
  const W = document.getElementById('welcome');
  if (!W) return;
  if (document.documentElement.classList.contains('entered')) { W.remove(); return; }

  const reduce = matchMedia('(prefers-reduced-motion: reduce)').matches;
  const bands = [...W.querySelectorAll('.w-band')];
  const marks = [...W.querySelectorAll('.w-mark i')];
  const app = [document.querySelector('.top'), document.querySelector('.layout')];
  const PLAN = [[0.7, 1.1], [2.0, 0.8], [3.0, 1.1]];   // [start, duration] in seconds; the times shown in the gutters
  let leaving = false, done = false, raf = 0;

  document.body.classList.add('welcoming');
  app.forEach(el => { if (el) el.inert = true; });

  function set(i, v) {
    bands[i].style.setProperty('--wp', (v * 100).toFixed(2) + '%');
    marks[i].style.setProperty('--m', v);
  }

  function finish() {
    done = true;
    bands.forEach((b, i) => { b.classList.remove('soon', 'reading'); b.classList.add('on'); set(i, 1); });
    W.classList.add('shown', 'done');
  }

  const t0 = performance.now();
  function tick(now) {
    const t = (now - t0) / 1000;
    if (t > 0.9) W.classList.add('shown');
    PLAN.forEach(([s, d], i) => {
      const v = Math.min(1, Math.max(0, (t - s) / d));
      set(i, v);
      bands[i].classList.toggle('soon', t > s - 0.6 && t < s);
      bands[i].classList.toggle('reading', v > 0 && v < 1);
      bands[i].classList.toggle('on', t >= s);
    });
    const [s, d] = PLAN[PLAN.length - 1];
    if (t < s + d) raf = requestAnimationFrame(tick); else finish();
  }
  if (reduce) finish(); else raf = requestAnimationFrame(tick);

  // Scrub a line with the pointer once the intro has played. The fill edge and the
  // reading cursor sit exactly under the pointer; only the first move eases in, so the
  // jump from a full line to the pointer's position is not a snap.
  bands.forEach((b, i) => {
    const line = b.querySelector('.w-t');
    let catchTimer = 0;
    b.addEventListener('pointerenter', () => {
      if (!done || leaving) return;
      b.classList.add('catch');
      clearTimeout(catchTimer);
      catchTimer = setTimeout(() => b.classList.remove('catch'), 150);
    });
    b.addEventListener('pointermove', e => {
      if (!done || leaving) return;
      const r = line.getBoundingClientRect();
      const v = Math.min(1, Math.max(0, (e.clientX - r.left) / r.width));
      b.classList.remove('settle');
      b.classList.add('scrub');
      b.classList.toggle('reading', v < 1);
      W.classList.add('scrubbing');
      marks.forEach((m, j) => m.classList.toggle('hot', j === i));
      set(i, v);
    });
    b.addEventListener('pointerleave', () => {
      if (!done || leaving) return;
      b.classList.remove('scrub', 'reading');
      W.classList.remove('scrubbing');
      b.classList.add('settle');
      marks[i].classList.remove('hot');
      set(i, 1);
    });
  });

  function enter() {
    if (leaving) return;
    leaving = true;
    cancelAnimationFrame(raf);
    try { sessionStorage.setItem('cueline.entered', '1'); } catch { /* storage blocked */ }
    app.forEach(el => { if (el) el.inert = false; });
    W.classList.add('leaving');
    setTimeout(() => {
      const a = document.activeElement, had = !a || a === document.body || W.contains(a);
      W.remove(); document.body.classList.remove('welcoming');
      if (had) document.getElementById('scriptTitle').focus({ preventScroll: true });   // keyboard and screen-reader users land in the app, not on the page itself
      dispatchEvent(new Event('cueline:entered'));
    }, reduce ? 0 : 1000);
  }

  document.getElementById('wEnter').addEventListener('click', enter);
  addEventListener('keydown', e => {
    if (leaving || !document.body.classList.contains('welcoming')) return;
    if (e.target.closest && e.target.closest('dialog')) return;
    if (e.key === 'Enter' || e.key === ' ') {
      if (e.target.closest && e.target.closest('a, button') && e.target.id !== 'wEnter') return;
      e.preventDefault();
      enter();
    }
  });
  // Dropping a file on the welcome screen goes straight to the app, which loads it.
  addEventListener('dragenter', e => { if (e.dataTransfer && e.dataTransfer.types.includes('Files')) enter(); });
})();
