// Projects and takes, saved in this browser's IndexedDB so a reload loses nothing.
// Nothing leaves the machine. A project holds the script (and its source files) and the video;
// each take is stored on its own, with its raw samples, so its sync can still be nudged later.
(function () {
  const C = (window.Cueline = window.Cueline || {});
  const NAME = 'cueline', VERSION = 1;
  let dbp = null;

  function open() {
    if (dbp) return dbp;
    dbp = new Promise((res, rej) => {
      if (!window.indexedDB) return rej(new Error('This browser cannot save projects.'));
      const r = indexedDB.open(NAME, VERSION);
      r.onupgradeneeded = () => {
        const db = r.result;
        if (!db.objectStoreNames.contains('projects')) db.createObjectStore('projects', { keyPath: 'id' });
        if (!db.objectStoreNames.contains('takes')) db.createObjectStore('takes', { keyPath: 'id' }).createIndex('project', 'project');
      };
      r.onsuccess = () => res(r.result);
      r.onerror = () => rej(r.error);
    });
    // Ask once for storage the browser will not clear under pressure (it may say no; that is fine).
    if (navigator.storage && navigator.storage.persist) navigator.storage.persist().catch(() => {});
    return dbp;
  }

  const done = req => new Promise((res, rej) => { req.onsuccess = () => res(req.result); req.onerror = () => rej(req.error); });
  async function tx(stores, mode, fn) {
    const db = await open();
    const t = db.transaction(stores, mode);
    const out = fn(...[].concat(stores).map(s => t.objectStore(s)));
    await new Promise((res, rej) => { t.oncomplete = res; t.onerror = () => rej(t.error); t.onabort = () => rej(t.error); });
    return out instanceof IDBRequest ? out.result : out;
  }

  const id = () => Date.now().toString(36) + Math.random().toString(36).slice(2, 7);

  const db = {
    id,
    listProjects: () => tx('projects', 'readonly', s => s.getAll())
      .then(all => all.map(({ video, ...p }) => ({ ...p, hasVideo: !!video })).sort((a, b) => b.updated - a.updated)),
    getProject: pid => tx('projects', 'readonly', s => s.get(pid)),
    putProject: p => tx('projects', 'readwrite', s => s.put({ ...p, updated: Date.now() })),
    /** Merge fields into a saved project (keeps the video unless it is replaced). */
    async patchProject(pid, fields) {
      return tx('projects', 'readwrite', s => {
        const g = s.get(pid);
        g.onsuccess = () => { if (g.result) s.put({ ...g.result, ...fields, updated: Date.now() }); };
      });
    },
    async deleteProject(pid) {
      return tx(['projects', 'takes'], 'readwrite', (ps, ts) => {
        ps.delete(pid);
        const c = ts.index('project').openKeyCursor(IDBKeyRange.only(pid));
        c.onsuccess = () => { const k = c.result; if (k) { ts.delete(k.primaryKey); k.continue(); } };
      });
    },
    takesFor: pid => tx('takes', 'readonly', s => s.index('project').getAll(pid)).then(t => t.sort((a, b) => a.n - b.n)),
    countTakes: pid => tx('takes', 'readonly', s => s.index('project').count(pid)),
    putTake: t => tx('takes', 'readwrite', s => s.put(t)),
    patchTake: (tid, fields) => tx('takes', 'readwrite', s => {
      const g = s.get(tid);
      g.onsuccess = () => { if (g.result) s.put({ ...g.result, ...fields }); };
    }),
    deleteTake: tid => tx('takes', 'readwrite', s => s.delete(tid)),
    async clearAll() { return tx(['projects', 'takes'], 'readwrite', (ps, ts) => { ps.clear(); ts.clear(); }); },
    async usage() {
      try { const e = await navigator.storage.estimate(); return e.usage || 0; } catch { return 0; }
    },
  };

  C.db = db;
})();
