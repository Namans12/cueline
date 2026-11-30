// Puts the strip's HTML on the page by updating the nodes already there instead of replacing them, so CSS
// transitions can run between renders (a word lighting up, the progress line), and slides lines to their new
// places when the current line changes. Lines and notes are matched by their data-k key. With
// prefers-reduced-motion, nothing moves or fades: the DOM is still updated the same way.
(function () {
  const P = (window.Presenter = window.Presenter || {});
  const SLIDE = 260;   // ms
  const still = () => !!(window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches);
  const key = n => (n.nodeType === 1 ? n.getAttribute('data-k') : null);

  /** Makes `old` look like `next` (same tag), keeping old's nodes wherever they match. Calls `changed(el, was)`. */
  function morph(old, next, changed) {
    if (old.nodeType === 3) { if (old.data !== next.data) old.data = next.data; return; }
    for (const a of Array.from(old.attributes)) if (!next.hasAttribute(a.name)) old.removeAttribute(a.name);
    const was = old.getAttribute('class');
    for (const a of Array.from(next.attributes)) if (old.getAttribute(a.name) !== a.value) old.setAttribute(a.name, a.value);
    if (was !== old.getAttribute('class')) changed(old, was);

    const oc = Array.from(old.childNodes), nc = Array.from(next.childNodes);
    const fits = (o, n) => o && o.nodeType === n.nodeType && o.nodeName === n.nodeName && key(o) === key(n);
    const byKey = new Map();
    for (const o of oc) if (key(o)) byKey.set(key(o), o);
    const want = nc.map((n, i) => {
      const o = key(n) ? byKey.get(key(n)) : oc[i];
      if (fits(o, n)) { morph(o, n, changed); return o; }
      return n;
    });
    const keep = new Set(want);
    for (const o of oc) if (!keep.has(o)) old.removeChild(o);   // first, so kept nodes rarely have to move
    want.forEach((n, i) => { if (old.childNodes[i] !== n) old.insertBefore(n, old.childNodes[i] || null); });
  }

  /** Where each keyed line or note is before a render: on screen (with any slide in progress) and in the layout. */
  function measure(box) {
    const at = new Map();
    if (!box) return at;
    for (const el of box.children) {
      if (!key(el) || el.classList.contains('hide')) continue;
      at.set(key(el), { top: el.getBoundingClientRect().top, layout: el.offsetTop });
    }
    return at;
  }

  /** After a render: lines whose place changed slide there from where they were; new ones fade in. */
  function slide(box, before) {
    if (!box || !before.size || still()) return;
    const top = box.getBoundingClientRect().top;
    for (const el of box.children) {
      const k = key(el);
      if (!k || el.classList.contains('hide')) continue;
      const b = before.get(k);
      if (!b) { el.animate([{ opacity: 0 }, { opacity: 1 }], { duration: SLIDE, easing: 'ease-out' }); continue; }
      if (Math.abs(b.layout - el.offsetTop) < 0.5) continue;   // same place: leave any slide in progress alone
      if (el._slide) el._slide.cancel();
      const dy = b.top - (top + el.offsetTop);
      el._slide = el.animate([{ transform: `translateY(${dy}px)` }, { transform: 'none' }],
        { duration: SLIDE, easing: 'cubic-bezier(.2, .7, .2, 1)' });
    }
  }

  /** Words that lit up together (the recogniser often sends a few at once) light one after another. */
  function stagger(words) {
    if (still()) return;
    const step = words.length > 1 ? Math.min(90, 240 / words.length) : 0;
    words.forEach((w, i) => { w.style.transitionDelay = `${Math.round(i * step)}ms`; });
  }

  /** `root`: the strip element; `fit`: lays the lines out (hides what does not fit) before anything slides. */
  function paint(root, html, fit) {
    const box = root.querySelector('.lines');
    const before = measure(box);
    const t = document.createElement('template');
    t.innerHTML = html;
    const next = document.createElement(root.nodeName);
    next.appendChild(t.content);
    for (const a of Array.from(root.attributes)) next.setAttribute(a.name, a.value);
    const lit = [];
    morph(root, next, (el, was) => {
      if (el.classList.contains('w') && (el.classList.contains('said') || el.classList.contains('now'))) lit.push(el);
      else if (el.classList.contains('cur') && was && !/\bcur\b/.test(was) && !still()) {
        el.animate([{ opacity: 0.45 }, { opacity: 1 }], { duration: SLIDE, easing: 'ease-out' });   // the new current line
      }
    });
    stagger(lit);
    if (fit) fit();
    slide(root.querySelector('.lines'), before);
  }

  P.paint = paint;
})();
