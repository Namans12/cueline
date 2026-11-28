// Dropdowns drawn in the app's style, opening below the field (or above it when there is no room
// below), lined up with it. The native <select> stays in the page, hidden, and keeps the value, so
// the rest of the app reads and sets it as before and still gets its input and change events.
(function () {
  const C = (window.Cueline = window.Cueline || {});
  const P = HTMLSelectElement.prototype;
  const VALUE = Object.getOwnPropertyDescriptor(P, 'value');
  const INDEX = Object.getOwnPropertyDescriptor(P, 'selectedIndex');
  const POP = typeof HTMLElement.prototype.showPopover === 'function';
  const MAX = 320, M = 8, GAP = 4;
  let n = 0, current = null;   // current: the dropdown that is open

  function enhance(sel, size) {
    if (sel._dd) return sel._dd;
    const id = `dd${++n}`, label = sel.closest('label');
    const btn = document.createElement('button');
    btn.type = 'button';
    btn.className = 'dd' + (size ? ` ${size}` : '');
    btn.setAttribute('role', 'combobox');
    btn.setAttribute('aria-haspopup', 'listbox');
    btn.setAttribute('aria-expanded', 'false');
    btn.setAttribute('aria-controls', `${id}-list`);
    btn.innerHTML = '<span class="dd-v"></span><svg width="12" height="12" viewBox="0 0 12 12" aria-hidden="true"><path d="M2.5 4.5 6 8l3.5-3.5" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round"/></svg>';
    const name = sel.getAttribute('aria-label')
      || (label ? [...label.childNodes].filter(x => x.nodeType === 3).map(x => x.textContent).join(' ').trim() : '');
    if (name) btn.setAttribute('aria-label', name);

    const list = document.createElement('ul');
    list.id = `${id}-list`;
    list.className = 'dd-list' + (size ? ` ${size}` : '');
    list.setAttribute('role', 'listbox');
    if (name) list.setAttribute('aria-label', name);
    list.tabIndex = -1;
    if (POP) list.popover = 'manual'; else list.hidden = true;

    sel.hidden = true; sel.tabIndex = -1; sel.setAttribute('aria-hidden', 'true');
    sel.before(btn);
    (label || btn).after(list);   // outside the label, so a click in the list does not reach it

    let active = -1, typed = '', typedAt = 0;
    const opts = () => [...sel.options];
    const isOpen = () => btn.getAttribute('aria-expanded') === 'true';

    function sync() {
      const o = sel.options[INDEX.get.call(sel)];
      btn.querySelector('.dd-v').textContent = o ? o.textContent : '';
      btn.disabled = sel.disabled;
    }
    // Code that sets the value directly (sel.value = ...) updates the button too.
    Object.defineProperty(sel, 'value', { configurable: true, get: () => VALUE.get.call(sel), set: v => { VALUE.set.call(sel, v); sync(); } });
    Object.defineProperty(sel, 'selectedIndex', { configurable: true, get: () => INDEX.get.call(sel), set: v => { INDEX.set.call(sel, v); sync(); } });
    new MutationObserver(sync).observe(sel, { childList: true, subtree: true, characterData: true, attributes: true, attributeFilter: ['disabled'] });

    function render() {
      const cur = INDEX.get.call(sel);
      list.innerHTML = '';
      opts().forEach((o, i) => {
        const li = document.createElement('li');
        li.id = `${id}-${i}`;
        li.setAttribute('role', 'option');
        li.setAttribute('aria-selected', String(i === cur));
        if (o.disabled) li.setAttribute('aria-disabled', 'true');
        li.innerHTML = '<span class="dd-t"></span><svg class="dd-ck" width="12" height="12" viewBox="0 0 12 12" aria-hidden="true"><path d="M2.5 6.2 5 8.6 9.5 3.6" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round"/></svg>';
        li.firstChild.textContent = o.textContent;
        li.addEventListener('mousedown', e => e.preventDefault());   // keep focus on the button
        li.addEventListener('click', () => { if (!o.disabled) { choose(i); close(); } });
        li.addEventListener('mousemove', () => mark(i));
        list.appendChild(li);
      });
    }
    function mark(i, scroll) {
      const items = list.children;
      if (!items.length) return;
      i = Math.max(0, Math.min(items.length - 1, i));
      if (items[active]) items[active].classList.remove('act');
      active = i;
      items[i].classList.add('act');
      btn.setAttribute('aria-activedescendant', items[i].id);
      if (scroll) items[i].scrollIntoView({ block: 'nearest' });
    }
    function place() {
      const r = btn.getBoundingClientRect();
      list.style.minWidth = `${r.width}px`;
      list.style.maxHeight = '';
      const natural = Math.min(list.scrollHeight + 2, MAX);
      const below = innerHeight - r.bottom - GAP - M, above = r.top - GAP - M;
      const down = below >= natural || below >= above;
      const h = Math.min(natural, down ? below : above);
      list.style.maxHeight = `${h}px`;
      list.style.top = `${down ? r.bottom + GAP : r.top - GAP - h}px`;
      list.style.left = `${Math.max(M, Math.min(r.left, innerWidth - list.offsetWidth - M))}px`;
      list.classList.toggle('up', !down);
    }
    function open() {
      if (isOpen() || btn.disabled) return;
      if (current) current.close();
      current = api;
      render();
      if (POP) list.showPopover(); else list.hidden = false;
      btn.setAttribute('aria-expanded', 'true');
      place();
      mark(INDEX.get.call(sel), true);
      addEventListener('pointerdown', outside, true);
      addEventListener('scroll', onScroll, true);
      addEventListener('resize', close);
    }
    function close() {
      if (!isOpen()) return;
      if (POP) list.hidePopover(); else list.hidden = true;
      btn.setAttribute('aria-expanded', 'false');
      btn.removeAttribute('aria-activedescendant');
      active = -1;
      if (current === api) current = null;
      removeEventListener('pointerdown', outside, true);
      removeEventListener('scroll', onScroll, true);
      removeEventListener('resize', close);
    }
    function outside(e) { if (!btn.contains(e.target) && !list.contains(e.target)) close(); }
    function onScroll(e) { if (e.target !== list) close(); }
    function choose(i) {
      const o = sel.options[i];
      if (!o || o.disabled || i === INDEX.get.call(sel)) return;
      INDEX.set.call(sel, i);
      sync();
      sel.dispatchEvent(new Event('input', { bubbles: true }));
      sel.dispatchEvent(new Event('change', { bubbles: true }));
    }
    function find(ch) {   // type the start of an option to jump to it
      const now = Date.now();
      typed = (now - typedAt < 700 ? typed : '') + ch.toLowerCase(); typedAt = now;
      const all = opts(), from = isOpen() ? active : INDEX.get.call(sel);
      for (let k = 1; k <= all.length; k++) {
        const i = (from + (typed.length > 1 ? k - 1 : k) + all.length) % all.length;
        if (all[i].textContent.trim().toLowerCase().startsWith(typed)) return i;
      }
      return -1;
    }

    btn.addEventListener('click', () => (isOpen() ? close() : open()));
    btn.addEventListener('blur', () => setTimeout(() => { if (document.activeElement !== btn) close(); }));
    btn.addEventListener('keydown', e => {
      const k = e.key, last = sel.options.length - 1;
      let done = true;
      if (!isOpen()) {
        if (k === 'ArrowDown' || k === 'ArrowUp' || k === 'Enter' || k === ' ') open();
        else if (k.length === 1 && !e.metaKey && !e.ctrlKey && !e.altKey) { const i = find(k); if (i >= 0) choose(i); }
        else done = false;
      } else if (k === 'ArrowDown') mark(active + 1, true);
      else if (k === 'ArrowUp') mark(active - 1, true);
      else if (k === 'Home' || k === 'PageUp') mark(0, true);
      else if (k === 'End' || k === 'PageDown') mark(last, true);
      else if (k === 'Enter' || k === ' ') { choose(active); close(); }
      else if (k === 'Escape') close();
      else if (k === 'Tab') { close(); done = false; }
      else if (k.length === 1 && !e.metaKey && !e.ctrlKey && !e.altKey) { const i = find(k); if (i >= 0) mark(i, true); }
      else done = false;
      if (done) { e.preventDefault(); e.stopPropagation(); }
    });
    // Clicking the label's words focuses the field, as with a native select, rather than opening it.
    if (label) label.addEventListener('click', e => { if (!btn.contains(e.target) && !list.contains(e.target)) { e.preventDefault(); btn.focus(); } });

    sync();
    const api = { button: btn, list, open, close, sync };
    sel._dd = api;
    return api;
  }

  C.select = enhance;
  document.querySelectorAll('.dlg select').forEach(s => enhance(s));
})();
