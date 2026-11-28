// A short first-run tour: four steps pointing at the real controls. Shown once (after the welcome
// screen), and again from Settings > Take the tour. Esc or Skip ends it.
(function () {
  const C = (window.Cueline = window.Cueline || {});
  const KEY = 'cueline.toured';
  const STEPS = [
    { at: '#btnOpen', title: 'Load a script', text: 'Drop script files anywhere on the page, paste one, or have an agent write one for you. Markdown, text, Word, subtitles and JSON all work.' },
    { at: '#screen', side: 'right', title: 'Add your video', text: 'Drop the video here to read against it. The timeline under it shows every line: drag a block to retime it.' },
    { at: '#btnMic', side: 'right', title: 'Rehearse, then record', text: 'Allow the microphone, rehearse with P and record with R. Each line lights up as you should say it, and every take starts at 0:00 of the video.' },
    { at: '#btnProjects', title: 'Saved as you go', text: 'Scripts, videos and takes stay in this browser, so a reload loses nothing. Your projects are here.' },
  ];
  let box = null, ring = null, i = 0, target = null, back = null;   // back: where focus was before the tour

  function place() {
    if (!box || !target) return;
    const r = target.getBoundingClientRect(), pad = 6, m = 14;
    Object.assign(ring.style, { left: r.left - pad + 'px', top: r.top - pad + 'px', width: r.width + pad * 2 + 'px', height: r.height + pad * 2 + 'px' });
    const w = box.offsetWidth, h = box.offsetHeight;
    let left = Math.min(Math.max(m, r.left + r.width / 2 - w / 2), innerWidth - w - m);
    let top = r.bottom + pad + 12;
    if (top + h > innerHeight - m) top = Math.max(m, r.top - pad - 12 - h);   // no room below: go above
    if (STEPS[i].side === 'right' && r.right + pad + 16 + w < innerWidth - m) { left = r.right + pad + 16; top = Math.min(Math.max(m, r.top), innerHeight - h - m); }
    Object.assign(box.style, { left: left + 'px', top: top + 'px' });
  }

  function show(n) {
    i = n;
    const s = STEPS[i];
    target = document.querySelector(s.at);
    if (!target || !target.getClientRects().length) return n + 1 < STEPS.length ? show(n + 1) : end();
    target.scrollIntoView({ block: 'nearest' });
    box.querySelector('.tour-n').textContent = `${i + 1} of ${STEPS.length}`;
    box.querySelector('h4').textContent = s.title;
    box.querySelector('p').textContent = s.text;
    box.querySelector('[data-next]').textContent = i === STEPS.length - 1 ? 'Done' : 'Next';
    place();
    box.querySelector('[data-next]').focus();
  }

  function end() {
    try { localStorage.setItem(KEY, '1'); } catch { /* storage blocked */ }
    if (box) { box.remove(); ring.remove(); box = ring = null; if (back && back.isConnected) back.focus({ preventScroll: true }); }
    removeEventListener('resize', place); removeEventListener('keydown', onKey, true);
  }
  function onKey(e) { if (e.key === 'Escape') { e.stopPropagation(); end(); } }

  function start() {
    if (box) return;
    back = document.activeElement;
    ring = document.createElement('div'); ring.className = 'tour-ring';
    box = document.createElement('div'); box.className = 'tour'; box.setAttribute('role', 'dialog'); box.setAttribute('aria-label', 'Tour');
    box.innerHTML = '<span class="tour-n"></span><h4></h4><p></p><div class="tour-act"><button type="button" class="link" data-skip>Skip</button><button type="button" class="btn primary" data-next>Next</button></div>';
    box.querySelector('[data-skip]').onclick = end;
    box.querySelector('[data-next]').onclick = () => (i + 1 < STEPS.length ? show(i + 1) : end());
    document.body.append(ring, box);
    addEventListener('resize', place); addEventListener('keydown', onKey, true);
    show(0);
  }

  // First run: start once the welcome screen has gone.
  let seen = false;
  try { seen = !!localStorage.getItem(KEY); } catch { seen = true; }
  if (!seen && innerWidth > 860) {
    const go = () => setTimeout(() => { if (!document.querySelector('dialog[open]')) start(); }, 700);
    if (document.body.classList.contains('welcoming')) addEventListener('cueline:entered', go, { once: true }); else go();
  }
  C.tour = { start };
})();
