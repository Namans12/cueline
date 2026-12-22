// Cueline app: loading scripts and video, the karaoke-style prompter, rehearsal, recording and takes.
(function () {
  const C = window.Cueline, P = C.parse;
  const $ = id => document.getElementById(id);
  const store = {
    get(k, d) { try { const v = localStorage.getItem('cueline.' + k); return v === null ? d : JSON.parse(v); } catch { return d; } },
    set(k, v) { try { localStorage.setItem('cueline.' + k, JSON.stringify(v)); } catch { /* private mode */ } },
  };

  // ---------- state ----------
  const S = {
    files: [],            // [{ name, text }] script sources in order (text already converted to Cueline Markdown)
    source: '',           // the combined Cueline text currently in use
    title: '', cues: [], warnings: [],
    front: '', tail: '', ownWpm: 0,   // the script's front matter, its last note, and the rate it sets itself (0: none)
    video: null,          // { url, name }
    mode: 'idle',         // idle | countdown | rehearse | record | playback
    selected: -1,         // selected cue index, for "start from the selected line"
    timer: { running: false, t: 0, perf0: 0, rate: 1 },
    takes: [], takeN: 0,
    history: [],          // earlier scripts, { source, files }, for undo (S.files is replaced, never changed in place)
    future: [],           // undone scripts, for redo
    picks: {},            // line text -> take n chosen by hand for the final track (0 = none)
    settings: Object.assign({ font: 44, readAt: 0.38, wpm: 150, count: 3, rate: 1, mic: '', noise: true, mirror: false, theme: 'system', keys: true }, store.get('settings', {})),
  };
  let project = null;            // { id, name, named } of the open project; null if the browser cannot save
  let saveTimer = 0, pendingSave = null, opening = false, tl = null, paceLive = null, paceShown = '';
  const rec = new C.Recorder();
  const video = $('video');

  // ---------- script ----------
  function useScript(text, { keepFiles = false } = {}) {
    const tapsDropped = S.tap && text !== S.source;
    if (tapsDropped) dropTaps();   // the taps so far were for the old script's lines
    S.source = text;
    if (!keepFiles) S.files = [];
    const r = P.parseCueline(text, {}, { wpm: S.settings.wpm });   // a script's own wpm wins
    S.front = r.front; S.tail = r.tail; S.ownWpm = /^\s*wpm\s*:\s*["']?\d/im.test(r.front) ? r.settings.wpm : 0;
    S.title = r.title; S.cues = r.cues; S.warnings = r.warnings; S.selected = -1;
    store.set('source', text);
    renderScript();
    if (tapsDropped) status('The script changed, so tapping stopped and its times were dropped. Press T to tap this one.', true);
    saveProject();
    scheduleFinal();
  }

  /** The user put another script in place of this one (pasted, opened, the example): undo brings this one back. */
  function replaceScript(text) {
    if (S.source && text !== S.source) remember();
    useScript(text);
  }

  /**
   * The same script with new times (the timeline, or tapping). Its files become one that holds the edited text, so a
   * file added later joins it instead of taking its place.
   */
  function editScript(cues) {
    const text = P.toCueline(S.title, cues, { keepUntimed: true, front: S.front, tail: S.tail });
    if (S.files.length) S.files = [{ name: S.files.map(f => f.name).join(' + '), text }];
    useScript(text, { keepFiles: true });
    renderFiles();
  }

  /** Make the script from these files, in this order. */
  function combineFiles(files) {
    const text = files.map(f => f.text).join('\n\n');
    if (S.source && text !== S.source) remember();   // before the list changes: undo brings back both
    S.files = files;
    useScript(text, { keepFiles: true });
    renderFiles();
  }

  const VIDEO_EXT = ['mp4', 'webm', 'mov', 'm4v', 'mkv'], SCRIPT_EXT = ['md', 'markdown', 'txt', 'text', 'docx', 'doc', 'srt', 'vtt', 'json'];
  /** 'video', 'script', or '' for a file Cueline cannot use. */
  function kindOf(f) {
    const ext = (f.name.split('.').pop() || '').toLowerCase();
    if (f.type.startsWith('video/') || VIDEO_EXT.includes(ext)) return 'video';
    if (SCRIPT_EXT.includes(ext) || f.type.startsWith('text/')) return 'script';
    return '';
  }
  async function addFiles(fileList) {
    const scripts = [], errors = [], skipped = [];
    for (const f of fileList) {
      const kind = kindOf(f);
      if (kind === 'video') { setVideo(f); continue; }
      if (!kind) { skipped.push(f.name); continue; }
      try { scripts.push({ name: f.name, text: await P.fileToCueline(f) }); }
      catch (e) { errors.push(e.message || String(e)); }
    }
    if (scripts.length) combineFiles(S.files.concat(scripts));
    if (skipped.length) errors.push(`Skipped ${skipped.join(', ')}: not a video or a script.`);
    if (errors.length) status(errors.join(' '), true);
  }

  function setVideo(file, { restore = false } = {}) {
    if (S.video) URL.revokeObjectURL(S.video.url);
    if (!restore && project) C.db.patchProject(project.id, { video: file, videoName: file.name }).catch(saveFailed);
    S.video = { url: URL.createObjectURL(file), name: file.name, file };
    document.querySelectorAll('.take [data-mp4]').forEach(b => { b.hidden = false; });
    video.src = S.video.url;
    $('videoName').textContent = file.name; $('rmVideo').hidden = false;
    document.body.classList.remove('no-video');
    video.addEventListener('loadedmetadata', () => { renderScript(); scheduleFinal(); }, { once: true });
  }

  const duration = () => {
    const end = S.cues.length ? S.cues[S.cues.length - 1].end + 1.5 : 0;
    return S.video && isFinite(video.duration) ? video.duration : end;
  };

  // ---------- rendering ----------
  let lineEls = [];
  /** What a screen reader says for a line: its section and note when they start here, its times, its words. */
  function lineLabel(c, i, newScene) {
    return [newScene && `Section: ${c.scene}.`, c.note && `Note: ${c.note}.`,
      `Line ${i + 1}, ${P.fmtTime(c.start)} to ${P.fmtTime(c.end)}${c.timed ? '' : ' (timed from word count)'}${c.pause ? `, then ${c.pause} seconds of silence` : ''}:`,
      c.say || c.text].filter(Boolean).join(' ');
  }
  function renderScript() {
    const has = S.cues.length > 0;
    const a = document.activeElement, refocus = a && a.closest && a.closest('#lines .l') ? +a.dataset.i : -1;
    $('empty').hidden = has; $('prompter').hidden = !has;
    $('scriptTitle').textContent = project ? projectName() : S.title || (S.files[0] && S.files[0].name) || (has ? 'Untitled script' : 'No script loaded');
    const box = $('lines'); box.innerHTML = ''; lineEls = [];
    let scene = null;
    S.cues.forEach((c, i) => {
      const newScene = c.scene && c.scene !== scene;
      if (newScene) { scene = c.scene; const h = document.createElement('div'); h.className = 'sec'; h.setAttribute('aria-hidden', 'true'); h.textContent = scene; box.appendChild(h); }
      if (c.note) { const n = document.createElement('div'); n.className = 'note'; n.setAttribute('aria-hidden', 'true'); n.textContent = c.note; box.appendChild(n); }
      const d = document.createElement('div');
      d.setAttribute('role', 'option'); d.tabIndex = -1; d.dataset.i = i;
      d.setAttribute('aria-label', lineLabel(c, i, newScene));
      d.className = 'l' + (c.tight ? ' tight' : '');
      d.innerHTML = '<span class="cue"></span><span class="t"></span><span class="tag"></span>' + (c.pause ? '<span class="pz"></span>' : '');
      if (c.pause) d.querySelector('.pz').textContent = `pause ${c.pause} s`;
      d.querySelector('.t').textContent = c.say || c.text;
      d.querySelector('.tag').textContent = `${P.fmtTime(c.start)} to ${P.fmtTime(c.end)}${c.timed ? '' : ' (auto)'}`;
      d.title = c.say ? `Shown in captions as: ${c.text}` : '';
      d.addEventListener('click', () => selectLine(i));
      box.appendChild(d); lineEls.push(d);
    });
    const w = $('warns'); w.innerHTML = '';
    S.warnings.slice(0, 12).forEach(t => { const li = document.createElement('li'); li.textContent = t; w.appendChild(li); });
    $('warnPanel').hidden = !S.warnings.length;
    syncLineSel();
    if (refocus >= 0 && lineEls.length) focusLine(Math.min(refocus, lineEls.length - 1));
    renderFiles(); renderSeek(); if (tl) tl.render();
    if (has) paint(currentTime()); else { $('scene').textContent = ''; updateClock(currentTime()); }
    setButtons();
    status(has ? `${S.cues.length} lines, ${P.fmtTime(duration(), 0)} long.${S.video ? '' : ' Add a video to read against it, or rehearse on the script clock.'}` : 'Load a script to begin.');
  }

  function renderFiles() {
    const ol = $('files'); ol.innerHTML = '';
    $('filesPanel').hidden = !S.cues.length;
    ol.hidden = !S.files.length;   // pasted and example scripts have no files to list
    S.files.forEach((f, i) => {
      const li = document.createElement('li');
      li.innerHTML = `<span></span><button type="button" title="Move up">↑</button><button type="button" title="Move down">↓</button><button type="button" title="Remove">×</button>`;
      li.querySelector('span').textContent = f.name;
      const [up, down, rm] = li.querySelectorAll('button');
      up.setAttribute('aria-label', `Move ${f.name} up`); down.setAttribute('aria-label', `Move ${f.name} down`); rm.setAttribute('aria-label', `Remove ${f.name}`);
      const without = () => S.files.filter(x => x !== f);
      const move = to => { if (to >= 0 && to < S.files.length) { const list = without(); list.splice(to, 0, f); combineFiles(list); } };
      up.onclick = () => move(i - 1);
      down.onclick = () => move(i + 1);
      rm.onclick = () => { const list = without(); list.length ? combineFiles(list) : replaceScript(''); };
      ol.appendChild(li);
    });
  }

  /** Esc when nothing is running: drop the selected line, so Record covers the whole script again. */
  function clearLine() {
    selectLine(S.selected);
    $('fromLine').checked = false; syncOnlyLine();
    status('Back to the whole script.');
  }
  function selectLine(i) {
    if (S.mode !== 'idle') return;
    S.selected = S.selected === i ? -1 : i;
    syncLineSel();
    if (S.selected >= 0) { $('fromLine').checked = true; seekTo(Math.max(0, S.cues[i].start - 0.5)); }
    syncOnlyLine();
    if (tl) tl.selected(S.selected);
  }

  /** Selection marks, and which line Tab lands on (the focused one, else the selected one, else the first). */
  function syncLineSel() {
    const f = lineEls.indexOf(document.activeElement), cur = f >= 0 ? f : S.selected >= 0 ? S.selected : 0;
    lineEls.forEach((d, j) => { d.classList.toggle('sel', j === S.selected); d.setAttribute('aria-selected', String(j === S.selected)); d.tabIndex = j === cur ? 0 : -1; });
  }
  function focusLine(j) {
    lineEls.forEach((d, k) => { d.tabIndex = k === j ? 0 : -1; });
    lineEls[j].focus({ preventScroll: true });   // the prompter scrolls itself to the reading line
  }
  // Keyboard on the script: arrows go from line to line, Enter or Space selects (like a click).
  $('lines').addEventListener('keydown', e => {
    const d = e.target.closest && e.target.closest('.l');
    if (!d || S.mode !== 'idle' || e.altKey || e.metaKey || e.ctrlKey) return;
    const i = +d.dataset.i, last = lineEls.length - 1;
    const j = { ArrowDown: i + 1, ArrowUp: i - 1, Home: 0, End: last }[e.key];
    if (j !== undefined) { const k = Math.max(0, Math.min(last, j)); focusLine(k); seekTo(Math.max(0, S.cues[k].start - 0.5)); }
    else if (e.key === 'Enter' || e.key === ' ') selectLine(i);
    else return;
    e.preventDefault(); e.stopPropagation();
  });
  // Focusing a line must not scroll the stage: the prompter positions its lines itself.
  $('stage').addEventListener('scroll', e => { e.target.scrollTop = 0; e.target.scrollLeft = 0; }, true);

  function paint(t) {
    if (S.tap) return paintTaps(t);
    let focus = S.cues.findIndex(c => t < c.end + 0.25);
    if (focus === -1) focus = S.cues.length - 1;
    S.cues.forEach((c, i) => {
      const d = lineEls[i]; if (!d) return;
      const p = Math.max(0, Math.min(1, (t - c.start) / Math.max(0.1, c.end - c.start)));
      d.querySelector('.t').style.setProperty('--p', (p * 100).toFixed(1) + '%');
      d.classList.toggle('past', t > c.end + 0.25);
      d.classList.toggle('next', t < c.start);
      d.classList.toggle('soon', t < c.start && t > c.start - 1);
      d.classList.remove('target', 'tapped');
    });
    const el = lineEls[focus];
    if (el) $('lines').style.transform = `translateY(${-el.offsetTop + $('stage').clientHeight * S.settings.readAt}px)`;
    const c = S.cues[focus];
    $('scene').textContent = c ? c.scene || '' : '';
    updateClock(t);
  }

  function updateClock(t) {
    const d = duration(), txt = `${P.fmtTime(t, 0)} / ${P.fmtTime(d, 0)}`;
    $('clock').textContent = $('clock2').textContent = txt;
    $('timerBig').textContent = P.fmtTime(t, 0);
    $('progress').style.width = d ? Math.min(100, t / d * 100) + '%' : '0';
    if (!seeking) $('seek').value = d ? t / d : 0;
    if ($('seek').getAttribute('aria-valuetext') !== txt) $('seek').setAttribute('aria-valuetext', txt);
    if (tl) tl.time(t, S.mode !== 'idle' || (S.video && !video.paused));
  }
  let seeking = false;
  function renderSeek() { $('seek').disabled = !S.cues.length && !S.video; }

  // ---------- clock: the video when there is one, otherwise a timer ----------
  function currentTime() {
    if (S.video) return video.currentTime || 0;
    const T = S.timer;
    return T.running ? T.t + (performance.now() - T.perf0) / 1000 * T.rate : T.t;
  }
  function seekTo(t) {
    t = Math.max(0, Math.min(duration(), t));
    if (S.video) video.currentTime = t;
    else { S.timer.t = t; if (S.timer.running) S.timer.perf0 = performance.now(); }
    paint(t);
  }
  function playClock(rate = 1) {
    if (S.video) { video.playbackRate = rate; return video.play(); }
    Object.assign(S.timer, { running: true, perf0: performance.now(), rate });
    return Promise.resolve();
  }
  function pauseClock() {
    if (S.video) video.pause();
    else if (S.timer.running) { S.timer.t = currentTime(); S.timer.running = false; }
  }
  /** performance.now() ms at which clock time 0 is (or would be) shown, measured from the first frame drawn. */
  function zeroOnScreen() {
    if (!S.video) return Promise.resolve(S.timer.perf0 - S.timer.t * 1000);
    return new Promise(res => {
      if (video.requestVideoFrameCallback) video.requestVideoFrameCallback((now, meta) => res(meta.expectedDisplayTime - meta.mediaTime * 1000));
      else video.addEventListener('playing', () => res(performance.now() - video.currentTime * 1000), { once: true });
      // no frame drawn (a hidden tab, say): estimate from the clock rather than wait forever
      setTimeout(() => res(performance.now() - video.currentTime * 1000), 1500);
    });
  }

  (function loop() {
    requestAnimationFrame(loop);   // first, so an error in one frame can never stop the ones after it
    if (S.mode === 'rehearse' || S.mode === 'record' || S.mode === 'playback' || S.mode === 'timing' || (S.video && !video.paused)) {
      const t = currentTime();
      paint(t);
      if (!S.video && t >= duration() && S.mode !== 'idle' && S.mode !== 'timing') stop();
      if (S.mode === 'record' && take && t > take.stopAt) stop();   // "Stop after that line"
    }
    if (paceLive && (S.mode === 'rehearse' || S.mode === 'record') && rec.ready) showPace(paceLive(currentTime(), rec.rms()));
    else if (paceLive && S.mode === 'idle') { paceLive = null; $('pace').hidden = true; }
    if (rec.ready) {
      const pk = rec.level();
      $('meter').style.width = Math.min(100, pk * 140) + '%';
      $('meter').style.background = pk > 0.8 ? 'var(--accent)' : 'var(--pass)';
    }
  })();

  // ---------- pacing: a live hint while you read, from when you are speaking ----------
  const PACE = { ok: 'On pace', late: 'Start the line', long: 'Running long' };
  function startPace() { paceLive = rec.ready ? C.pace.live(S.cues) : null; paceShown = null; }
  function showPace(state) {
    if (state === paceShown) return;
    paceShown = state;
    const el = $('pace');
    el.hidden = !state;
    if (state) { el.className = 'pace ' + state; el.querySelector('b').textContent = PACE[state]; }
  }

  // ---------- rehearse, record, stop ----------
  function status(text, live) { $('status').textContent = text; $('status').classList.toggle('live', !!live); }
  function setButtons() {
    const busy = S.mode !== 'idle', has = S.cues.length > 0;
    $('btnRehearse').disabled = busy || !has;
    $('btnTap').disabled = busy || !has;
    // While recording, Record starts the take over (the take so far is kept, like any other).
    // While rehearsing or playing a take, it ends that and records, so it never sits there doing nothing.
    $('btnRecord').disabled = S.mode === 'countdown' || S.mode === 'timing' || !has;
    $('btnRecord').textContent = S.mode === 'record' ? 'Start over' : recordLabel();
    $('btnRecord').title = S.mode === 'record' ? 'Start this take again. Shortcut: R' : `${recordTitle()} Shortcut: R`;
    $('btnStop').disabled = !busy;
  }
  /** Where Record starts, on the button itself, so a selected line never catches you out. */
  function recordLabel() {
    if (!$('fromLine').checked || S.selected < 0) return 'Record';
    return $('onlyLine').checked ? `Record line ${S.selected + 1}` : `Record from ${S.selected + 1}`;
  }
  function recordTitle() {
    if (!$('fromLine').checked || S.selected < 0) return 'Records the whole script.';
    return $('onlyLine').checked ? `Records line ${S.selected + 1} only.` : `Records from line ${S.selected + 1} to the end.`;
  }
  const startAt = () => ($('fromLine').checked && S.selected >= 0 ? Math.max(0, S.cues[S.selected].start - 1.5) : 0);

  let cancelCount = null;   // set while a countdown runs; Esc or Stop calls it
  /** Resolves true when the countdown ends, false when it was cancelled. */
  function countdown() {
    const n0 = +S.settings.count;
    if (!n0) return Promise.resolve(true);
    status(`Starting in ${n0} second${n0 > 1 ? 's' : ''}. Esc cancels.`);
    return new Promise(res => {
      const el = $('count'); let n = n0; el.hidden = false; el.textContent = n;
      const end = ok => { clearInterval(iv); el.hidden = true; cancelCount = null; res(ok); };
      const iv = setInterval(() => { n--; if (n <= 0) end(true); else el.textContent = n; }, 800);
      cancelCount = () => end(false);
    });
  }

  async function rehearse() {
    if (S.mode !== 'idle') return;
    S.mode = 'countdown'; setButtons();
    seekTo(startAt());
    if (!(await countdown())) return;
    S.mode = 'rehearse'; setButtons();
    startPace();
    const rate = +S.settings.rate;
    status(rate === 1 ? 'Rehearsing. Nothing is recorded.' : `Rehearsing at ${rate}x. Nothing is recorded.`);
    playClock(rate).catch(e => {
      console.warn(e);
      if (S.mode !== 'rehearse') return;
      S.mode = 'idle'; setButtons();
      status('The video did not start playing. Press Rehearse to try again.', true);
    });
  }

  const START_WAIT = 3000;   // ms to wait for the microphone's first samples, or for the video to start, before giving up
  /** Settle with p, or reject with an error of this code if p takes longer than ms. */
  const withTimeout = (p, ms, code) => new Promise((res, rej) => {
    const t = setTimeout(() => rej(Object.assign(new Error(`${code}: timed out`), { code })), ms);
    p.then(v => { clearTimeout(t); res(v); }, e => { clearTimeout(t); rej(e); });
  });

  // starting: { cancelled } while a take is starting up (microphone, then video). Esc cancels it at once.
  let take = null, starting = null, stopping = false, micAfterTake = false;
  async function record() {
    if (stopping || S.mode === 'countdown' || S.mode === 'timing' || !S.cues.length) return;
    // While recording this starts over (the take so far is kept); while rehearsing or playing a take it ends that first.
    if (S.mode !== 'idle') { await stop(); if (S.mode !== 'idle') return; }
    if (!rec.live()) {
      status('Turning the microphone on...');
      if (!(await openMicNow()) || S.mode !== 'idle') return;
    }
    S.mode = 'countdown'; setButtons();
    const from = startAt(), only = $('fromLine').checked && $('onlyLine').checked && S.selected >= 0 ? S.selected : -1;
    const stopAt = only >= 0 ? S.cues[only].end + 1 : Infinity;   // taken now: the script may be replaced before the line ends
    seekTo(from);
    if (!(await countdown())) return;
    S.mode = 'record'; setButtons();
    status('Starting the microphone. Esc cancels.', true);
    startPace();
    take = null;
    const run = starting = { cancelled: false };
    const err = await begin(run, from, only, stopAt);
    if (starting === run) starting = null;
    if (run.cancelled) return;
    if (err) { failStart(err); return; }
    status('Recording. Esc stops, R starts over.', true);
    // A microphone that is muted, or not allowed by the system, sends pure silence: say so while there is time to fix it.
    const tk = take;
    setTimeout(() => {
      if (take === tk && S.mode === 'record' && rec.peak === 0)
        status('Recording, but the microphone is sending silence. Check it is not muted and is the one chosen in Settings, then press R to start over.', true);
    }, 2500);
  }
  /**
   * Start the microphone, then the video, and note when video 0:00 was on screen.
   * Resolves with null once the take is running (or was cancelled), or with the error that stopped it.
   * Every step has a time limit, so a stalled microphone or video can never leave it waiting.
   */
  async function begin(run, from, only, stopAt) {
    try {
      try {
        await rec.start(START_WAIT);           // microphone samples are flowing before the video starts
      } catch (e) {
        if (run.cancelled || (e.code !== 'no-mic' && e.code !== 'no-sound')) throw e;
        // Unplugged, asleep, taken by another app, or a Bluetooth headset switching: opening it again often fixes it.
        status('The microphone did not respond. Turning it on again...', true);
        if (!(await openMicNow({ quiet: true }))) throw micError || e;
        if (run.cancelled) return null;
        await rec.start(START_WAIT);
      }
      if (run.cancelled) return null;
      const played = withTimeout(playClock(1).catch(e => { throw Object.assign(new Error(e.message), { code: 'video' }); }), START_WAIT, 'video');
      let zero;
      if (S.video) { const zeroP = zeroOnScreen(); await played; zero = await zeroP; }
      else { await played; zero = await zeroOnScreen(); }
      if (run.cancelled) return null;
      take = { from, zero, only, stopAt };
      return null;
    } catch (e) {
      if (!run.cancelled) console.warn(e);
      return e;
    }
  }
  /** The take could not start: put everything back as it was and say what to do. */
  function failStart(e) {
    rec.abort(); pauseClock(); take = null;
    S.mode = 'idle'; setButtons();
    if (e.code === 'video') status('The video did not start playing, so nothing was recorded. Press Record to try again.', true);
    else if (e.code === 'no-mic' || e.code === 'no-sound' || e instanceof DOMException) status(micAdvice(e), true);
    else status(`The recording did not start (${e.message}). Press Record to try again.`, true);
  }

  async function stop() {
    if (S.mode === 'idle' || stopping) return;
    if (S.mode === 'countdown') {             // nothing has started yet: just cancel
      if (cancelCount) cancelCount();
      if (S.tap) { S.tap = null; document.body.classList.remove('timing'); renderScript(); }
      S.mode = 'idle'; setButtons();
      status('Cancelled.');
      return;
    }
    if (starting) {                           // Esc while the take is still starting: cancel it, nothing was recorded yet
      starting.cancelled = true; starting = null;
      rec.abort(); pauseClock(); take = null;
      S.mode = 'idle'; setButtons();
      status('Cancelled. Nothing was recorded.');
      return;
    }
    stopping = true;
    try {
      const was = S.mode;
      pauseClock();
      S.mode = 'idle'; setButtons();
      if (was === 'playback') { stopPlayback(); status('Ready.'); return; }
      if (was === 'timing') { finishTaps(); return; }
      if (was !== 'record') { status('Rehearsal done.'); return; }
      const raw = await rec.stop();             // gives up waiting after a few seconds and keeps what arrived
      const t = take; take = null;
      if (!t) { status('The recording did not start. Press Record to try again.', true); return; }
      const until = currentTime();
      if (until - t.from < 1) { status('Stopped. Nothing was kept: it was under a second.'); return; }
      addTake({ ...raw, zero: t.zero, from: t.from, until });
      status(t.only >= 0 ? `Take of line ${t.only + 1} saved. Record again to redo it, or press Esc to go back to the whole script.`
        : until < duration() - 1 ? 'Take saved. It stopped early, so it covers only part of the script.' : 'Take saved. Play it back, then download it.');
    } catch (e) {
      console.warn(e);
      status('Something went wrong saving that take. Press Record to try again.', true);
    } finally {
      stopping = false; setButtons();
      if (micAfterTake) { micAfterTake = false; openMicNow(); }   // a microphone setting changed during the take
    }
  }
  video.addEventListener('ended', () => stop());

  // ---------- tap to time ----------
  // The clock plays (at the rehearsal speed) and each tap sets the start of the next line.
  // Times are clock times, so a slower speed makes tapping easier without skewing them.
  function startTaps() {
    if (S.mode !== 'idle' || !S.cues.length) return;
    if (document.activeElement) document.activeElement.blur();   // a focused button would also take the Space
    const k0 = $('fromLine').checked && S.selected >= 0 ? S.selected : 0;
    S.tap = { k: k0, k0, times: {} };
    document.body.classList.add('timing');
    S.mode = 'countdown'; setButtons();
    seekTo(startAt());
    countdown().then(ok => {
      if (!ok || !S.tap) return;
      S.mode = 'timing'; setButtons();
      tapStatus();
      playClock(+S.settings.rate);
    });
  }
  function tapStatus() {
    const T = S.tap;
    status(`Line ${T.k + 1} of ${S.cues.length}: press Space or click the script as it starts. Backspace undoes, Esc finishes.`, true);
  }
  function tap() {
    const T = S.tap, t = currentTime();
    T.times[T.k] = t;
    lineEls[T.k].querySelector('.tag').textContent = P.fmtTime(t);
    T.k++;
    if (T.k >= S.cues.length) return stop();
    tapStatus(); paint(t);
  }
  function untap() {
    const T = S.tap;
    if (T.k <= T.k0) return;
    T.k--;
    const t = T.times[T.k]; delete T.times[T.k];
    tapStatus();
    seekTo(Math.max(0, t - 2));   // rewind a little so the line can be tapped again
  }
  function paintTaps(t) {
    const T = S.tap;
    lineEls.forEach((d, i) => {
      d.querySelector('.t').style.setProperty('--p', i < T.k ? '100%' : '0%');
      d.classList.toggle('past', i < T.k);
      d.classList.toggle('next', i > T.k);
      d.classList.toggle('target', i === T.k);
      d.classList.toggle('tapped', T.times[i] !== undefined);
      d.classList.remove('soon');
    });
    const el = lineEls[Math.min(T.k, lineEls.length - 1)];
    if (el) $('lines').style.transform = `translateY(${-el.offsetTop + $('stage').clientHeight * S.settings.readAt}px)`;
    const c = S.cues[T.k];
    $('scene').textContent = c ? c.scene || '' : '';
    updateClock(t);
  }
  /** Another script is taking this one's place: stop tapping, or its countdown, and keep none of the times. */
  function dropTaps() {
    S.tap = null;
    document.body.classList.remove('timing');
    if (cancelCount) cancelCount();
    pauseClock();
    S.mode = 'idle';
  }
  function finishTaps() {
    const T = S.tap; S.tap = null;
    document.body.classList.remove('timing');
    const n = Object.keys(T.times).length;
    if (!n) { renderScript(); status('Nothing was tapped, so the script is unchanged.'); return; }
    remember();
    editScript(P.applyTaps(S.cues, T.times));
    seekTo(T.times[T.k0]);
    status(`Timed ${n} line${n > 1 ? 's' : ''}. Rehearse to check them, and download the timed script to keep them.`);
  }

  // ---------- takes ----------
  /** Show a take. A new one is saved to the project; a restored one (saved: true) already is. */
  function addTake(t, { saved = false } = {}) {
    const n = saved ? t.n : ++S.takeN;
    S.takeN = Math.max(S.takeN, n);
    const tk = { nudge: 0, ...t, n, id: t.id || C.db.id(), wavUrl: null };
    if (!saved && project) {
      const { wavUrl, offset, ...rec } = tk;
      C.db.putTake({ ...rec, project: project.id, created: Date.now() }).catch(saveFailed);
    }
    S.takes.unshift(tk);
    $('takesPanel').hidden = false;
    const el = document.createElement('div'); el.className = 'take';
    el.setAttribute('role', 'group'); el.setAttribute('aria-label', `Take ${n}`);
    el.innerHTML = `<div class="head"><b>Take ${n}</b><span class="cover small muted"></span><button class="del" data-del type="button"><svg width="15" height="15" viewBox="0 0 16 16" aria-hidden="true"><path d="M2.5 4h11M6.5 4V2.6h3V4M4 4l.7 9.4h6.6L12 4M6.6 6.5v4.6M9.4 6.5v4.6" fill="none" stroke="currentColor" stroke-width="1.4" stroke-linecap="round" stroke-linejoin="round"/></svg></button></div>
      <p class="use small" hidden></p>
      <div class="row"><button class="btn" data-play type="button">Play with ${S.video ? 'video' : 'script'}</button></div>
      <label class="nudge">Sync <input type="range" min="-0.5" max="0.5" step="0.01" value="0"><span></span></label>
      <button class="btn mp4" data-mp4 type="button" hidden>Download video with voice</button>
      <p class="pace-sum small"></p>
      <div class="dl"><a data-wav>Voice WAV (starts at 0:00)</a><a data-raw>Backup recording</a><a data-json>sync.json</a></div>`;
    tk.el = el;
    const slug = (S.title || 'cueline').toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-|-$/g, '') || 'cueline';
    const refresh = () => {
      if (tk.wavUrl) URL.revokeObjectURL(tk.wavUrl);
      const a = C.audio.align(tk, tk.zero, tk.nudge);
      tk.offset = a.offset;
      el.querySelector('.pace-sum').textContent = C.pace.summary(C.pace.analyse(a.pcm, tk.sampleRate, S.cues, t.from, t.until));
      tk.wavUrl = URL.createObjectURL(C.audio.wav(a.pcm, tk.sampleRate));
      const w = el.querySelector('[data-wav]'); w.href = tk.wavUrl; w.download = `${slug}-take${n}.wav`;
      const j = el.querySelector('[data-json]');
      const meta = { take: n, script: S.title, video: S.video && S.video.name, sampleRate: tk.sampleRate,
        wavStartsAtVideoTime: 0, coveredFrom: +t.from.toFixed(3), coveredUntil: +t.until.toFixed(3),
        trimmedSecondsFromRecording: +a.offset.toFixed(4), nudgeSeconds: tk.nudge, inputLatencySeconds: tk.inputLatency, device: tk.device };
      j.href = URL.createObjectURL(new Blob([JSON.stringify(meta, null, 2)], { type: 'application/json' })); j.download = `${slug}-take${n}.sync.json`;
    };
    const raw = el.querySelector('[data-raw]');
    raw.href = URL.createObjectURL(t.compressed);
    raw.download = `${slug}-take${n}-backup.${/mp4/.test(t.compressed.type) ? 'm4a' : 'webm'}`;
    raw.title = 'The browser\'s own compressed recording, untrimmed. Use the WAV unless something went wrong.';
    refresh();
    const slider = el.querySelector('input[type=range]'), label = el.querySelector('.nudge span');
    const showNudge = () => {
      label.textContent = `${tk.nudge > 0 ? '+' : ''}${Math.round(tk.nudge * 1000)} ms ${tk.nudge > 0 ? 'later' : tk.nudge < 0 ? 'earlier' : ''}`;
      slider.setAttribute('aria-valuetext', tk.nudge ? `voice ${Math.abs(Math.round(tk.nudge * 1000))} milliseconds ${tk.nudge > 0 ? 'later' : 'earlier'}` : 'no change');
    };
    slider.value = tk.nudge; showNudge();
    slider.oninput = () => { tk.nudge = +slider.value; showNudge(); };
    const playBtn = el.querySelector('[data-play]');
    slider.onchange = () => { refresh(); scheduleFinal(); C.db.patchTake(tk.id, { nudge: tk.nudge }).catch(saveFailed); if (S.mode === 'playback') playTake(tk, playBtn); };
    playBtn.onclick = () => (S.mode === 'playback' ? stop() : playTake(tk, playBtn));
    const mp4 = el.querySelector('[data-mp4]');
    mp4.hidden = !S.video;
    mp4.onclick = () => exportVideo(mp4, C.audio.align(tk, tk.zero, tk.nudge).pcm, tk.sampleRate, `${slug}-take${n}`);
    el.querySelector('[data-del]').setAttribute('aria-label', `Delete take ${n}`);
    el.querySelector('[data-del]').title = `Delete take ${n}`;
    el.querySelector('[data-del]').onclick = () => {
      if (!confirm(`Delete take ${n}? It cannot be brought back.`)) return;
      deleteTakes([tk]);
    };
    $('takes').prepend(el);
    describeTakes();
    scheduleFinal();
  }
  function deleteTakes(list) {
    if (S.mode === 'playback') stop();
    for (const tk of list) {
      tk.el.remove();
      if (tk.wavUrl) URL.revokeObjectURL(tk.wavUrl);
      C.db.deleteTake(tk.id).catch(saveFailed);
    }
    S.takes = S.takes.filter(x => !list.includes(x));
    $('takesPanel').hidden = !S.takes.length;
    status(list.length === 1 ? `Deleted take ${list[0].n}.` : `Deleted ${list.length} takes.`);
    describeTakes();
    scheduleFinal();
  }
  /** "5", "5 to 7", "2, 5 to 7": line numbers (0-based in) as short ranges. */
  function lineRanges(idx) {
    const out = [];
    for (let i = 0; i < idx.length; i++) {
      let j = i; while (j + 1 < idx.length && idx[j + 1] === idx[j] + 1) j++;
      out.push(i === j ? `${idx[i] + 1}` : `${idx[i] + 1} to ${idx[j] + 1}`); i = j;
    }
    return out.join(', ');
  }
  /** Each take's card says which lines it covers and, once there is a final track, which of them it supplies. */
  function describeTakes(choice) {
    let unused = 0;
    for (const tk of S.takes) {
      const cov = S.cues.map((c, i) => (C.comp.covers(tk, c, duration()) ? i : -1)).filter(i => i >= 0);
      const span = `${P.fmtTime(tk.from, 0)} to ${P.fmtTime(tk.until, 0)}`;
      tk.el.querySelector('.cover').textContent = !cov.length ? span
        : cov.length === S.cues.length ? `Whole script, ${span}`
        : `${cov.length === 1 ? 'Line' : 'Lines'} ${lineRanges(cov)}, ${span}`;
      const use = tk.el.querySelector('.use');
      use.hidden = !choice;
      if (!choice) continue;
      const mine = choice.map((n, i) => (n === tk.n ? i : -1)).filter(i => i >= 0);
      if (!mine.length) unused++;
      use.textContent = mine.length ? `In the final track: ${mine.length === 1 ? 'line' : 'lines'} ${lineRanges(mine)}` : 'Not used in the final track';
      use.classList.toggle('muted', !mine.length);
    }
    $('delUnused').hidden = !choice || !unused;
    $('delUnused').textContent = `Delete ${unused} unused take${unused === 1 ? '' : 's'}`;
  }
  $('delUnused').onclick = () => {
    const choice = finalChoice(), list = S.takes.filter(t => !choice.includes(t.n));
    if (!list.length) return;
    if (!confirm(`Delete ${list.length === 1 ? 'take' : 'takes'} ${list.map(t => t.n).sort((a, b) => a - b).join(', ')}? ${list.length === 1 ? 'It is' : 'They are'} not used in the final track, and cannot be brought back.`)) return;
    deleteTakes(list);
  };

  // ---------- final track: the best take of each line, stitched ----------
  let finalTimer = 0, finalUrl = null, finalPcm = null, finalRate = 48000;
  const scheduleFinal = () => { clearTimeout(finalTimer); finalTimer = setTimeout(renderFinal, 50); };
  function finalChoice() {
    const auto = C.comp.defaultChoice(S.cues, S.takes, duration());
    return S.cues.map((c, i) => {
      const pick = S.picks[c.text];
      if (pick === 0) return null;                                    // "none" chosen on purpose
      return pick && S.takes.some(t => t.n === pick && C.comp.covers(t, c, duration())) ? pick : auto[i];
    });
  }
  /** A take's voice from video 0:00, at the final track's rate. Converting takes a moment, so it is kept. */
  const converted = new WeakMap();
  function alignedAt(t, rate) {
    const pcm = () => C.audio.align(t, t.zero, t.nudge).pcm;
    if (t.sampleRate === rate) return pcm();
    const key = `${rate} ${t.zero} ${t.nudge}`, had = converted.get(t);
    if (had && had.key === key) return had.pcm;
    const out = C.audio.resample(pcm(), t.sampleRate, rate);
    converted.set(t, { key, pcm: out });
    return out;
  }
  function renderFinal() {
    const box = $('final');
    box.hidden = S.takes.length < 2 || !S.cues.length;
    if (box.hidden) { describeTakes(); return; }
    const takes = S.takes, choice = finalChoice();
    finalRate = Math.max(...takes.map(t => t.sampleRate));   // takes from another microphone can have another rate
    const tracks = Object.fromEntries(takes.map(t => [t.n, alignedAt(t, finalRate)]));
    finalPcm = C.comp.stitch(S.cues, tracks, choice, finalRate, duration());
    if (finalUrl) URL.revokeObjectURL(finalUrl);
    finalUrl = URL.createObjectURL(C.audio.wav(finalPcm, finalRate));
    const slug = (S.title || 'cueline').toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-|-$/g, '') || 'cueline';
    const a = $('finalWav'); a.href = finalUrl; a.download = `${slug}-final.wav`;
    $('finalSum').textContent = C.comp.describe(choice);
    describeTakes(choice);
    $('finalMp4').hidden = !S.video;
    $('finalMp4').onclick = () => exportVideo($('finalMp4'), finalPcm, finalRate, `${slug}-final`);
    const ol = $('picks'); ol.innerHTML = '';
    S.cues.forEach((c, i) => {
      const li = document.createElement('li');
      li.innerHTML = '<span class="pn"></span><span class="pt"></span><select></select>';
      li.querySelector('.pn').textContent = i + 1;
      li.querySelector('.pt').textContent = c.say || c.text;
      const sel = li.querySelector('select');
      sel.setAttribute('aria-label', `Take for line ${i + 1}`);
      const opts = takes.filter(t => C.comp.covers(t, c, duration())).sort((a, b) => b.n - a.n);
      sel.innerHTML = opts.map(t => `<option value="${t.n}">Take ${t.n}</option>`).join('') + '<option value="0">None</option>';
      sel.value = String(choice[i] == null ? 0 : choice[i]);
      sel.onchange = () => { S.picks[c.text] = +sel.value; savePicks(); scheduleFinal(); };
      ol.appendChild(li);
      C.select(sel, 'sm');
    });
  }
  $('finalPlay').onclick = () => (S.mode === 'playback' ? stop() : playTake({ wavUrl: finalUrl, from: 0, label: 'the final track' }, $('finalPlay')));

  /** Put a voice track (sample 0 = video 0:00) onto the loaded video and download the result. */
  let exporting = false;
  async function exportVideo(btn, pcm, sampleRate, name) {
    if (exporting || !S.video) return;
    exporting = true;
    const label = btn.textContent;
    btn.disabled = true;
    status('Putting the voice on the video. This takes a few seconds.');
    try {
      const out = await C.merge.videoWithVoice(S.video.file, pcm, sampleRate, {
        onProgress: (p, what) => { btn.textContent = `${what}... ${Math.round(p * 100)}%`; } });
      const a = document.createElement('a');
      a.href = URL.createObjectURL(out.blob); a.download = `${name}.${out.ext}`; a.click();
      setTimeout(() => URL.revokeObjectURL(a.href), 60000);
      status(`Saved ${name}.${out.ext}: your video with the voice on it.`);
    } catch (e) {
      console.warn(e);
      status(e.message || 'Could not make the video. Download the WAV and use tools/merge.sh instead.', true);
    } finally {
      exporting = false; btn.disabled = false; btn.textContent = label;
    }
  }

  let player = null, drift = null;
  /** Play a voice track over the video (or the script clock). tk: { wavUrl, from, label }; btn turns into Stop. */
  async function playTake(tk, btn) {
    if (S.mode !== 'idle') await stop();
    S.mode = 'playback'; setButtons();
    status(`Playing ${tk.label || `take ${tk.n}`}. Press Stop or Esc to end.`);
    player = new Audio(tk.wavUrl);
    const from = tk.from;
    seekTo(from);
    player.currentTime = from;
    if (S.video) await new Promise(r => (video.seeking ? video.addEventListener('seeked', r, { once: true }) : r()));
    await Promise.all([player.play(), playClock(1)]);
    const was = btn.textContent;
    btn.textContent = 'Stop';
    // keep the two in step: correct drift beyond 40 ms
    drift = setInterval(() => { const d = player.currentTime - currentTime(); if (Math.abs(d) > 0.04) player.currentTime = currentTime(); }, 400);
    player.onended = () => stop();
    player._btn = btn; player._label = was;
  }
  function stopPlayback() {
    clearInterval(drift);
    if (player) { player.pause(); player._btn && (player._btn.textContent = player._label); player = null; }
  }

  // ---------- microphone ----------
  /** The microphone button, and a microphone or noise setting changing. Never swaps the microphone in the middle of a take. */
  async function openMic() {
    if (S.mode === 'record') { micAfterTake = true; status('The new microphone setting applies when this take stops.', true); return false; }
    return openMicNow();
  }
  let micError = null;   // why the microphone last failed to open
  /** Open (or reopen) the microphone. Resolves true when it is on; otherwise says why, unless quiet. */
  async function openMicNow({ quiet = false } = {}) {
    try {
      let info;
      try { info = await rec.open({ noiseSuppression: S.settings.noise, deviceId: S.settings.mic }); }
      catch (e) {
        // the microphone chosen in Settings is gone (unplugged, say): use the default one rather than none
        if (!S.settings.mic || (e.name !== 'OverconstrainedError' && e.name !== 'NotFoundError')) throw e;
        info = await rec.open({ noiseSuppression: S.settings.noise });
        if (!quiet) status('The microphone chosen in Settings was not found, so the default one is on.', true);
      }
      micError = null;
      $('btnMic').textContent = 'Microphone on';
      $('micInfo').textContent = `${info.label || 'Microphone'} · ${info.sampleRate / 1000} kHz. Speak: the bar should reach the middle, not the end.`;
      // Bluetooth headsets drop to 16 or 24 kHz while their microphone is in use: it sounds like a phone call.
      $('micInfo').classList.toggle('warn', info.sampleRate < 32000);
      if (info.sampleRate < 32000) {
        $('micInfo').textContent = `${info.label || 'Microphone'} records at ${info.sampleRate / 1000} kHz, which sounds like a phone call. A Bluetooth headset does this. For a clear voice, pick the computer's own or a USB microphone in Settings; you can still listen on the headset.`;
        status('This microphone is low quality (phone-call sound). See the note under the microphone button.', true);
      }
      setButtons(); listMics();
      return true;
    } catch (e) {
      console.warn(e); micError = e;
      $('btnMic').textContent = 'Turn microphone on';
      setButtons();
      if (!quiet) status(micAdvice(e), true);
      return false;
    }
  }
  /** What to tell the user when the microphone is the problem: what happened, and exactly what to do. */
  function micAdvice(e) {
    const check = 'Check it is connected and chosen in Settings, then press Record again.';
    switch (e && (typeof e.code === 'string' ? e.code : e.name)) {   // a DOMException's code is a number: use its name
      case 'NotAllowedError': case 'SecurityError':
        return location.protocol === 'file:' ? 'The microphone was blocked. Allow it in the address bar, or serve the folder (see README).' : 'The microphone was blocked. Allow it in the address bar and try again.';
      case 'NotFoundError': case 'OverconstrainedError': return `No microphone was found. ${check}`;
      case 'NotReadableError': case 'AbortError': return 'The microphone is busy or not working. Quit other apps that use it, check it is chosen in Settings, then press Record again.';
      case 'no-sound': return `The microphone is on but not sending sound. ${check}`;
      default: return `The microphone is off or was disconnected. ${check}`;
    }
  }
  // Unplugged, or taken away by the system: say so now, rather than when Record seems to do nothing.
  rec.onended = () => {
    $('btnMic').textContent = 'Turn microphone on';
    const check = 'Check it is connected and chosen in Settings, then press Record: it turns the microphone back on.';
    if (S.mode === 'record' && !starting) stop().then(() => status(`The microphone was disconnected, so recording stopped. ${check}`, true));
    else if (S.mode === 'idle') status(`The microphone was disconnected. ${check}`, true);
  };
  async function listMics() {
    try {
      const devs = (await navigator.mediaDevices.enumerateDevices()).filter(d => d.kind === 'audioinput');
      const sel = $('sMic'), cur = S.settings.mic;
      sel.innerHTML = '<option value="">Default</option>' + devs.map(d => `<option value="${d.deviceId}">${(d.label || 'Microphone').replace(/</g, '&lt;')}</option>`).join('');
      sel.value = cur;
    } catch { /* no permission yet */ }
  }

  // ---------- dialogs ----------
  function openEditor() {
    $('editText').value = S.source || store.get('source', '') || '';
    $('dlgEdit').showModal();
  }
  $('dlgEdit').addEventListener('close', () => { if ($('dlgEdit').returnValue === 'apply') replaceScript($('editText').value); });

  // Two prompts: "project" for a coding agent inside the repo (the default), "chat" for a chat AI.
  const AGENT_FIELDS = ['video', 'length', 'file', 'audience', 'tone', 'notes'];   // ids aVideo, aLength, ...
  const CHAT_FIELDS = ['about', 'sources', 'length', 'audience', 'tone'];          // ids pAbout, pSources, ...
  const fieldId = (prefix, k) => prefix + k[0].toUpperCase() + k.slice(1);
  let agentMode = store.get('agentMode', 'project') === 'chat' ? 'chat' : 'project';

  function refreshPrompt() {
    if (agentMode === 'project') {
      const v = Object.fromEntries(AGENT_FIELDS.map(k => [k, $(fieldId('a', k)).value]));
      $('pOut').value = C.buildAgentPrompt({ ...v, length: +v.length || 0,
        loadedName: S.video ? S.video.name : '', loadedLength: S.video && isFinite(video.duration) ? video.duration : 0 });
      store.set('agent', v);
    } else {
      $('pVideoNotesWrap').hidden = !$('pHaveVideo').checked;
      $('pOut').value = C.buildPrompt({ about: $('pAbout').value, sources: $('pSources').value, length: +$('pLength').value || 120,
        audience: $('pAudience').value, tone: $('pTone').value, haveVideo: $('pHaveVideo').checked, videoNotes: $('pVideoNotes').value });
      store.set('prompt', Object.fromEntries(CHAT_FIELDS.map(k => [k, $(fieldId('p', k)).value])));
    }
  }
  function setAgentMode(mode) {
    agentMode = mode; store.set('agentMode', mode);
    document.querySelectorAll('#dlgAgent [role=tab]').forEach(t => { const on = t.dataset.mode === mode; t.setAttribute('aria-selected', String(on)); t.tabIndex = on ? 0 : -1; });
    $('paneProject').hidden = mode !== 'project'; $('paneChat').hidden = mode !== 'chat';
    refreshPrompt();
  }
  function openAgent() {
    const a = store.get('agent', {}), p = store.get('prompt', {});
    for (const k of AGENT_FIELDS) if (a[k] !== undefined) $(fieldId('a', k)).value = a[k];
    for (const k of CHAT_FIELDS) if (p[k] !== undefined) $(fieldId('p', k)).value = p[k];
    if (S.video) $('pHaveVideo').checked = true;
    setAgentMode(agentMode); $('dlgAgent').showModal();
  }
  document.querySelectorAll('#dlgAgent [role=tab]').forEach(t => t.addEventListener('click', () => setAgentMode(t.dataset.mode)));
  document.querySelector('#dlgAgent [role=tablist]').addEventListener('keydown', e => {
    if (!['ArrowLeft', 'ArrowRight', 'Home', 'End'].includes(e.key)) return;
    e.preventDefault();
    const mode = e.key === 'Home' ? 'project' : e.key === 'End' ? 'chat' : agentMode === 'project' ? 'chat' : 'project';
    setAgentMode(mode); document.querySelector(`#dlgAgent [data-mode=${mode}]`).focus();
  });
  [...AGENT_FIELDS.map(k => fieldId('a', k)), 'pAbout', 'pSources', 'pLength', 'pAudience', 'pTone', 'pHaveVideo', 'pVideoNotes']
    .forEach(id => $(id).addEventListener('input', refreshPrompt));
  $('pCopy').onclick = async () => {
    try { await navigator.clipboard.writeText($('pOut').value); $('pCopy').textContent = 'Copied'; }
    catch { $('pOut').select(); document.execCommand('copy'); $('pCopy').textContent = 'Copied'; }
    setTimeout(() => ($('pCopy').textContent = 'Copy prompt'), 1600);
  };

  function applySettings() {
    const s = S.settings;
    document.documentElement.style.setProperty('--font', s.font + 'px');
    document.documentElement.style.setProperty('--readAt', s.readAt);
    $('prompter').classList.toggle('mirror', !!s.mirror);
    if (s.theme === 'light' || s.theme === 'dark') document.documentElement.dataset.theme = s.theme;
    else delete document.documentElement.dataset.theme;
    $('vFont').textContent = `${s.font} px`;
    $('vReadAt').textContent = `${Math.round(s.readAt * 100)}% from the top`;
    store.set('settings', s);
    if (S.cues.length) paint(currentTime());
  }
  function openSettings() {
    const s = S.settings;
    $('sFont').value = s.font; $('sReadAt').value = s.readAt; $('sWpm').value = s.wpm; $('sCount').value = s.count;
    $('sRate').value = String(s.rate); $('sMic').value = s.mic; $('sNoise').checked = s.noise; $('sMirror').checked = s.mirror; $('sTheme').value = s.theme; $('sKeys').checked = s.keys;
    $('dlgSettings').showModal();
  }
  const bindSetting = (id, key, read = el => el.value, after) => $(id).addEventListener('input', () => { S.settings[key] = read($(id)); applySettings(); after && after(); });
  bindSetting('sFont', 'font', el => +el.value);
  bindSetting('sReadAt', 'readAt', el => +el.value);
  bindSetting('sWpm', 'wpm', el => +el.value || 150, () => {
    if (!S.source) return;
    useScript(S.source, { keepFiles: true });
    if (S.ownWpm) status(`This script sets its own rate, ${S.ownWpm} words per minute (wpm: at its top), so the setting does not change it.`);
  });
  bindSetting('sCount', 'count', el => +el.value);
  bindSetting('sRate', 'rate', el => +el.value);
  bindSetting('sMirror', 'mirror', el => el.checked);
  bindSetting('sTheme', 'theme', el => el.value);
  bindSetting('sKeys', 'keys', el => el.checked);
  $('sTour').onclick = () => { $('dlgSettings').close(); C.tour && C.tour.start(); };
  bindSetting('sNoise', 'noise', el => el.checked, () => rec.ready && openMic());
  bindSetting('sMic', 'mic', el => el.value, () => rec.ready && openMic());

  // ---------- downloads ----------
  function download(name, text, type) {
    const a = document.createElement('a');
    a.href = URL.createObjectURL(new Blob([text], { type })); a.download = name; a.click();
    setTimeout(() => URL.revokeObjectURL(a.href), 2000);
  }
  const base = () => (S.title || 'script').toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-|-$/g, '') || 'script';
  $('dlTimed').onclick = () => download(`${base()}.timed.md`, P.toCueline(S.title, S.cues, { front: S.front, tail: S.tail }), 'text/markdown');
  $('dlSrt').onclick = () => download(`${base()}.srt`, P.toSRT(S.cues), 'application/x-subrip');

  // ---------- wiring ----------
  $('btnOpen').onclick = $('btnOpen2').onclick = () => $('fileInput').click();
  $('fileInput').onchange = e => { addFiles([...e.target.files]); e.target.value = ''; };
  $('btnEdit').onclick = $('btnEdit2').onclick = openEditor;
  $('btnAgent').onclick = $('btnAgent2').onclick = openAgent;
  $('btnSettings').onclick = openSettings;
  $('btnExample').onclick = () => replaceScript(C.EXAMPLE);
  $('btnMic').onclick = openMic;
  $('rmVideo').onclick = () => {
    if (S.mode !== 'idle') return;
    clearVideo();
    if (project) C.db.patchProject(project.id, { video: null, videoName: '' }).catch(saveFailed);
    renderScript();
  };
  function clearVideo() {
    if (!S.video) return;
    URL.revokeObjectURL(S.video.url); S.video = null; video.removeAttribute('src'); video.load();
    document.querySelectorAll('.take [data-mp4]').forEach(b => { b.hidden = true; });
    $('videoName').textContent = 'No video'; $('rmVideo').hidden = true;
    document.body.classList.add('no-video'); S.timer.t = 0;
  }
  $('btnRehearse').onclick = rehearse;
  $('btnRecord').onclick = record;
  $('btnStop').onclick = stop;
  $('btnTap').onclick = startTaps;
  $('stage').addEventListener('pointerdown', e => { if (S.mode === 'timing' && e.button === 0) { e.preventDefault(); tap(); } });
  $('seek').addEventListener('input', e => { seeking = true; seekTo(+e.target.value * duration()); });
  $('seek').addEventListener('change', () => { seeking = false; });

  // ---------- dropping files: the video on the left (over the video panel), scripts on the right ----------
  // While dragging, the browser tells us each file's type but not its name, so the outlines
  // show from the types: a video lights up the left, anything script-like the right, both for a mix.
  let dragDepth = 0, dragKinds = null;
  function draggedKinds(dt) {
    const k = { video: false, script: false };
    for (const it of dt.items || []) {
      if (it.kind !== 'file') continue;
      const t = it.type || '';
      if (t.startsWith('video/')) k.video = true;
      else if (!t) k.video = k.script = true;   // type unknown: could be either, so offer both sides
      else if (t.startsWith('text/') || /json|word|subrip|markdown/.test(t)) k.script = true;
    }
    return k;
  }
  function placeDrop(el, box) {
    const r = box.getBoundingClientRect(), top = Math.max(r.top, 0), bottom = Math.min(r.bottom, innerHeight);
    Object.assign(el.style, { left: r.left + 12 + 'px', top: top + 12 + 'px', width: r.width - 24 + 'px', height: Math.max(0, bottom - top - 24) + 'px' });
  }
  function showDrops(k) {
    $('dropVideo').hidden = !k.video; $('drop').hidden = !k.script;
    if (k.video) placeDrop($('dropVideo'), document.querySelector('.side'));
    if (k.script) placeDrop($('drop'), $('stage'));
  }
  function hideDrops() { dragDepth = 0; dragKinds = null; $('drop').hidden = $('dropVideo').hidden = true; $('drop').classList.remove('over'); $('dropVideo').classList.remove('over'); }
  /** Which side the pointer is over, and whether what is dragged belongs there. */
  function dropZone(e) {
    const el = document.elementFromPoint(e.clientX, e.clientY);
    const side = el && el.closest('.side') ? 'video' : el && el.closest('#stage') ? 'script' : '';
    return { side, ok: !!side && !!dragKinds && dragKinds[side] };
  }
  addEventListener('dragenter', e => {
    if (!e.dataTransfer.types.includes('Files')) return;
    if (dragDepth++ === 0) { dragKinds = draggedKinds(e.dataTransfer); showDrops(dragKinds); }
  });
  addEventListener('dragleave', () => { if (--dragDepth <= 0) hideDrops(); });
  addEventListener('dragover', e => {
    e.preventDefault();   // always, so a file dropped in the wrong place is refused rather than opened by the browser
    if (!dragKinds) return;
    const z = dropZone(e);
    e.dataTransfer.dropEffect = z.ok ? 'copy' : 'none';
    $('dropVideo').classList.toggle('over', z.ok && z.side === 'video');
    $('drop').classList.toggle('over', z.ok && z.side === 'script');
  });
  addEventListener('drop', e => {
    e.preventDefault();
    const z = dropZone(e), k = dragKinds;
    hideDrops();
    if (!z.ok) return;
    const files = [...e.dataTransfer.files];
    const has = kind => files.some(f => kindOf(f) === kind);
    // A mix lights up both sides, so it is taken wherever it lands; one kind only goes to its own side.
    if (!(k.video && k.script) && !has(z.side)) {
      status(z.side === 'video' ? 'Only a video goes on the left. Drop scripts on the script, on the right.' : 'Drop the video on the left, over the video panel.', true);
      return;
    }
    addFiles(k.video && k.script ? files : files.filter(f => kindOf(f) === z.side || !kindOf(f)));
  });

  addEventListener('keydown', e => {
    if (document.body.classList.contains('welcoming') || (e.target.closest && e.target.closest('input, textarea, select, dialog, [role=combobox]'))) return;
    if ((e.metaKey || e.ctrlKey) && (e.key === 'z' || e.key === 'Z')) e.shiftKey ? redo() : undo();
    else if (e.metaKey || e.ctrlKey || e.altKey) return;
    else if (S.mode === 'timing' && e.key === ' ') { if (!e.repeat) tap(); }
    else if (S.mode === 'timing' && e.key === 'Backspace') untap();
    else if (e.key === 'Escape') { if (S.mode !== 'idle') stop(); else if (S.selected >= 0) clearLine(); }
    else if (S.settings.keys && (e.key === 't' || e.key === 'T')) startTaps();
    else if (S.settings.keys && (e.key === 'p' || e.key === 'P')) rehearse();
    else if (S.settings.keys && (e.key === 'r' || e.key === 'R')) { if (!e.repeat) record(); }
    else if (S.mode === 'idle' && e.key === 'ArrowRight') seekTo(currentTime() + 5);
    else if (S.mode === 'idle' && e.key === 'ArrowLeft') seekTo(currentTime() - 5);
    else return;
    e.preventDefault();
  });
  // ---------- timeline under the video, and undo and redo for the script ----------
  /** Show line i as selected without the side effects of clicking it. */
  function markSelected(i) {
    S.selected = i;
    syncLineSel();
    tl.selected(i);
    setButtons();
  }
  let lastKeyEdit = { i: -1, t: 0 };
  function remember() {
    S.history.push({ source: S.source, files: S.files }); if (S.history.length > 50) S.history.shift();
    S.future = [];
    lastKeyEdit = { i: -1, t: 0 };   // the next key press on the timeline is a step of its own
  }
  function step(from, to, done) {
    if (S.mode !== 'idle' || !from.length) return;
    const keep = S.selected;
    to.push({ source: S.source, files: S.files });
    lastKeyEdit = { i: -1, t: 0 };
    const was = from.pop();
    S.files = was.files;
    useScript(was.source, { keepFiles: true });
    renderFiles();
    if (keep >= 0 && keep < S.cues.length) markSelected(keep);
    status(done);
  }
  const undo = () => step(S.history, S.future, 'Undone.'), redo = () => step(S.future, S.history, 'Redone.');
  tl = C.timeline.mount($('tl'), {
    cues: () => S.cues, duration, now: currentTime, busy: () => S.mode !== 'idle',
    selectedIndex: () => S.selected,
    seek: t => seekTo(t),
    select: i => { if (S.selected !== i) selectLine(i); },
    edit(i, start, end, byKey) {
      // a run of key presses on one line is one step to undo
      const now = Date.now();
      if (!(byKey && lastKeyEdit.i === i && now - lastKeyEdit.t < 1500)) remember();
      lastKeyEdit = byKey ? { i, t: now } : { i: -1, t: 0 };
      const cues = S.cues.map((c, j) => (j === i ? { ...c, start, end, timed: true } : c));
      editScript(cues);
      markSelected(i);
      status(`Line ${i + 1} now runs ${P.fmtTime(start)} to ${P.fmtTime(end)}. ${/Mac/.test(navigator.platform) ? 'Cmd' : 'Ctrl'}+Z undoes.`);
    },
  });
  new ResizeObserver(() => tl.render()).observe($('screen'));

  // The prompter's scroll depends on how its lines wrap, so repaint whenever the stage changes size.
  new ResizeObserver(() => S.cues.length && paint(currentTime())).observe($('stage'));

  // ---------- side panel width: drag the divider, arrows on it, double-click to reset ----------
  const layout = document.querySelector('.layout'), rz = $('resizer');
  // Widest the panel may go: leave the stage at least 440px (as --side in styles.css), and stop
  // where the 16:9 video, with its name and seek bar, would no longer fit the panel's height.
  function sideMax() {
    const side = document.querySelector('.side'), screen = $('screen'), panel = screen.closest('.panel');
    const cs = getComputedStyle(side);
    const roomH = side.clientHeight - parseFloat(cs.paddingTop) - parseFloat(cs.paddingBottom) - (panel.offsetHeight - screen.offsetHeight);
    const byHeight = roomH * 16 / 9 + (side.offsetWidth - screen.offsetWidth);
    return Math.max(300, Math.floor(Math.min(innerWidth - 440, byHeight)));
  }
  function setSide(px, save) {
    if (!px) { layout.style.removeProperty('--sideW'); px = 380; }
    else { px = Math.round(Math.max(300, Math.min(sideMax(), px))); layout.style.setProperty('--sideW', px + 'px'); }
    rz.setAttribute('aria-valuenow', px); rz.setAttribute('aria-valuemax', sideMax());
    if (save) store.set('side', px === 380 ? 0 : px);
  }
  setSide(store.get('side', 0), false);
  rz.addEventListener('pointerdown', e => {
    if (e.button !== 0) return;
    e.preventDefault();
    rz.setPointerCapture(e.pointerId);
    rz.classList.add('drag'); document.body.classList.add('resizing');
    const left = layout.getBoundingClientRect().left;
    const move = ev => setSide(ev.clientX - left, false);
    const up = () => {
      rz.classList.remove('drag'); document.body.classList.remove('resizing');
      rz.removeEventListener('pointermove', move); rz.removeEventListener('pointerup', up); rz.removeEventListener('pointercancel', up);
      setSide(rz.getAttribute('aria-valuenow') | 0, true);
    };
    rz.addEventListener('pointermove', move); rz.addEventListener('pointerup', up); rz.addEventListener('pointercancel', up);
  });
  rz.addEventListener('dblclick', () => setSide(0, true));
  rz.addEventListener('keydown', e => {
    const now = rz.getAttribute('aria-valuenow') | 0, step = e.shiftKey ? 80 : 24;
    if (e.key === 'ArrowLeft') setSide(now - step, true);
    else if (e.key === 'ArrowRight') setSide(now + step, true);
    else if (e.key === 'Home' || e.key === 'Enter') setSide(0, true);
    else return;
    e.preventDefault(); e.stopPropagation();   // keep the arrows from also seeking the video
  });
  addEventListener('resize', () => setSide(store.get('side', 0), false));
  const syncOnlyLine = () => { $('onlyLineWrap').hidden = !$('fromLine').checked; setButtons(); };
  $('fromLine').addEventListener('change', syncOnlyLine);
  $('onlyLine').addEventListener('change', setButtons);

  // ---------- projects: script, files, video and takes, saved in this browser ----------
  function projectName() {
    return (project.named && project.name) || S.title || (S.files[0] && S.files[0].name.replace(/\.[^.]+$/, '')) || 'Untitled project';
  }
  function saveFailed(e) {
    console.warn(e);
    status('Could not save to this browser\'s storage. Download your takes to keep them.', true);
  }
  function saveProject() {
    if (!project || opening) return;
    if (pendingSave && pendingSave.pid !== project.id) flushSave();
    clearTimeout(saveTimer);
    // What to save is taken now, not when the timer runs: another project may be open by then.
    pendingSave = { pid: project.id, fields: { source: S.source, files: [...S.files], name: projectName(), named: !!project.named, lines: S.cues.length } };
    saveTimer = setTimeout(flushSave, 300);
  }
  /** Save a waiting edit at once: before another project opens, and when the page closes. */
  function flushSave() {
    clearTimeout(saveTimer);
    const p = pendingSave;
    pendingSave = null;
    return p ? C.db.patchProject(p.pid, p.fields).catch(saveFailed) : Promise.resolve();
  }
  addEventListener('pagehide', flushSave);

  async function openProject(pid) {
    if (S.mode !== 'idle') await stop();
    await flushSave();   // an edit made just before the switch belongs to the project it was made in
    const p = await C.db.getProject(pid);
    if (!p) return false;
    project = { id: p.id, name: p.name || '', named: !!p.named };
    store.set('project', p.id);
    $('takes').innerHTML = ''; S.takes = []; S.takeN = 0; $('takesPanel').hidden = true;
    clearVideo();
    if (p.video) setVideo(p.video instanceof File ? p.video : new File([p.video], p.videoName || 'video.mp4', { type: p.video.type }), { restore: true });
    S.history = []; S.future = [];   // undo stays within one project
    S.files = p.files || [];
    S.picks = p.picks || {};
    opening = true;
    try { useScript(p.source || '', { keepFiles: true }); } finally { opening = false; }
    for (const t of await C.db.takesFor(p.id)) addTake(t, { saved: true });
    return true;
  }
  function savePicks() { if (project) C.db.patchProject(project.id, { picks: S.picks }).catch(saveFailed); }
  async function newProject(source = '') {
    const p = { id: C.db.id(), name: '', named: false, source, files: [], created: Date.now() };
    await C.db.putProject(p);
    return openProject(p.id);
  }

  async function renderProjects() {
    const list = $('projList'); list.innerHTML = '';
    const all = await C.db.listProjects();
    for (const p of all) {
      const takes = await C.db.countTakes(p.id);
      const li = document.createElement('li');
      li.className = 'proj' + (project && p.id === project.id ? ' cur' : '');
      li.innerHTML = `<div class="pinfo"><b></b><span class="small muted"></span></div>
        <div class="pact"><button class="btn" type="button" data-open>Open</button><button class="link" type="button" data-ren>Rename</button><button class="link" type="button" data-del>Delete</button></div>`;
      const pname = p.name || 'Untitled project';
      li.querySelector('b').textContent = pname;
      li.querySelector('[data-open]').setAttribute('aria-label', project && p.id === project.id ? `${pname} is open now` : `Open ${pname}`);
      li.querySelector('[data-ren]').setAttribute('aria-label', `Rename ${pname}`);
      li.querySelector('[data-del]').setAttribute('aria-label', `Delete ${pname}`);
      const ago = (() => { const m = Math.round((Date.now() - p.updated) / 60000); return m < 1 ? 'just now' : m < 60 ? `${m} min ago` : m < 1440 ? `${Math.round(m / 60)} h ago` : new Date(p.updated).toLocaleDateString(); })();
      li.querySelector('span').textContent = [`${p.lines || 0} line${p.lines === 1 ? '' : 's'}`, `${takes} take${takes === 1 ? '' : 's'}`, p.hasVideo ? p.videoName : 'no video', ago].join(' · ');
      const open = li.querySelector('[data-open]');
      if (project && p.id === project.id) { open.textContent = 'Open now'; open.disabled = true; }
      open.onclick = async () => { $('dlgProjects').close(); await openProject(p.id); };
      li.querySelector('[data-ren]').onclick = () => {
        const b = li.querySelector('b'), inp = document.createElement('input');
        inp.value = p.name || ''; inp.className = 'ren'; inp.setAttribute('aria-label', 'Project name');
        b.replaceWith(inp); inp.focus(); inp.select();
        let saved = false;
        const commit = async () => {
          if (saved) return; saved = true;
          const name = inp.value.trim();
          await flushSave();   // a waiting save still has the old name
          await C.db.patchProject(p.id, { name, named: !!name });
          if (project && p.id === project.id) { project.name = name; project.named = !!name; renderScript(); }
          renderProjects();
        };
        inp.onkeydown = e => { if (e.key === 'Enter') { e.preventDefault(); commit(); } if (e.key === 'Escape') { e.preventDefault(); e.stopPropagation(); renderProjects(); } };
        inp.onblur = commit;
      };
      li.querySelector('[data-del]').onclick = async () => {
        if (!confirm(`Delete "${p.name || 'Untitled project'}" with its script, video and ${takes} take${takes === 1 ? '' : 's'}? This cannot be undone.`)) return;
        await C.db.deleteProject(p.id);
        if (project && p.id === project.id) {
          const rest = (await C.db.listProjects())[0];
          if (rest) await openProject(rest.id); else await newProject();
        }
        renderProjects();
      };
      list.appendChild(li);
    }
    const mb = (await C.db.usage()) / 1e6;
    $('projUsage').textContent = `${all.length} project${all.length === 1 ? '' : 's'}, about ${mb < 1 ? '<1' : Math.round(mb)} MB, saved only in this browser.`;
  }
  async function openProjects() {
    if (!project) { status('This browser cannot save projects, so there is only the current one.', true); return; }
    await renderProjects();
    $('dlgProjects').showModal();
  }
  $('scriptTitle').onclick = $('btnProjects').onclick = openProjects;
  $('projNew').onclick = async () => { $('dlgProjects').close(); await newProject(); status('New project. Load a script to begin.'); };
  $('projClear').onclick = async () => {
    if (!confirm('Delete every saved project, video and take in this browser? This cannot be undone.')) return;
    await C.db.clearAll();
    $('dlgProjects').close();
    await newProject();
  };

  document.body.classList.add('no-video');
  applySettings();
  (async function boot() {
    try {
      const last = store.get('project', '');
      if (last && await openProject(last)) return;
      const recent = (await C.db.listProjects())[0];
      if (recent && await openProject(recent.id)) return;
      await newProject(store.get('source', ''));   // first run, or moving over a script saved by an older version
    } catch (e) {
      console.warn(e); project = null;
      const saved = store.get('source', '');
      if (saved) useScript(saved); else renderScript();
      status('This browser cannot save projects. Download your takes to keep them.', true);
    }
  })();
  // Offline support and "Install app" in the browser (needs http(s); opening the file from disk skips it).
  if ('serviceWorker' in navigator && /^https?:$/.test(location.protocol)) {
    addEventListener('load', () => navigator.serviceWorker.register('sw.js').catch(e => console.warn('No offline support:', e)));
  }
  window.CuelineApp = { S, useScript, addFiles, paint, seekTo, openProject, newProject, addTake, get project() { return project; } };   // for debugging and tests
})();
