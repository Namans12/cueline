// Microphone capture with sample-level timing.
//
// Two recordings run at once while you read:
//   1. raw PCM from an AudioWorklet, stamped with the AudioContext frame of its first sample;
//   2. a compressed MediaRecorder file, kept only as a backup.
// The PCM frame stamps are mapped onto performance.now() (the same clock requestVideoFrameCallback
// uses for video frames), so the take can be trimmed to start exactly at video time 0:00 and
// exported as a WAV that any editor can drop at the start of the timeline.
(function () {
  const C = (window.Cueline = window.Cueline || {});

  // Each take has a number (id). The worklet tags what it sends with it, so anything that arrives
  // late from an abandoned take is ignored instead of being mistaken for the next take's audio.
  const WORKLET = `
  class CuelineCapture extends AudioWorkletProcessor {
    constructor() { super(); this.id = 0; this.parts = []; this.n = 0; this.first = -1;
      this.port.onmessage = e => { const m = e.data;
        if (m.start) { this.id = m.start; this.parts = []; this.n = 0; this.first = -1; }
        if (m.stop) { if (this.id === m.stop) { this.flush(); this.id = 0; } this.port.postMessage({ id: m.stop, done: true }); } }; }
    process(inputs) {
      const ch = inputs[0] && inputs[0][0];
      if (this.id && ch) { if (this.first < 0) this.first = currentFrame; this.parts.push(ch.slice(0)); this.n += ch.length; if (this.n >= 8192) this.flush(); }
      return true;
    }
    flush() {
      if (!this.n) return;
      const out = new Float32Array(this.n); let o = 0;
      for (const p of this.parts) { out.set(p, o); o += p.length; }
      this.port.postMessage({ id: this.id, frame: this.first, data: out }, [out.buffer]);
      this.parts = []; this.n = 0; this.first = -1;
    }
  }
  registerProcessor('cueline-capture', CuelineCapture);`;

  /** An error the app turns into advice. code: 'no-mic' (off or disconnected), 'no-sound' (on, but nothing arrives), 'cancelled'. */
  const fail = (code, message) => Object.assign(new Error(message), { code });
  /** Settle with p, or with onTimeout() (or its error) if p takes longer than ms. */
  const within = (p, ms, onTimeout) => new Promise((res, rej) => {
    const t = setTimeout(() => { try { res(onTimeout()); } catch (e) { rej(e); } }, ms);
    p.then(v => { clearTimeout(t); res(v); }, e => { clearTimeout(t); rej(e); });
  });

  class Recorder {
    constructor() { this.ready = false; this.levelListeners = []; this.session = 0; this.onended = null; this.chunks = []; this.compressed = []; }

    /** Ask for the microphone and build the audio graph. Calls never overlap: a second one waits for the first to finish. */
    open(opts) {
      const run = (this._opening || Promise.resolve()).catch(() => {}).then(() => this._open(opts));
      this._opening = run;
      return run;
    }

    async _open({ noiseSuppression = true, deviceId } = {}) {
      this.close();
      const stream = await navigator.mediaDevices.getUserMedia({ audio: {
        deviceId: deviceId ? { exact: deviceId } : undefined,
        echoCancellation: false, noiseSuppression, autoGainControl: false, channelCount: 1 } });
      let ac = null;
      try {
        ac = new AudioContext({ latencyHint: 'interactive' });
        const url = URL.createObjectURL(new Blob([WORKLET], { type: 'text/javascript' }));
        try { await ac.audioWorklet.addModule(url); } finally { URL.revokeObjectURL(url); }
        const src = ac.createMediaStreamSource(stream);
        const node = new AudioWorkletNode(ac, 'cueline-capture', { numberOfInputs: 1, numberOfOutputs: 1, channelCount: 1, channelCountMode: 'explicit' });
        const analyser = ac.createAnalyser(); analyser.fftSize = 1024;
        const mute = ac.createGain(); mute.gain.value = 0;
        src.connect(node).connect(mute).connect(ac.destination);
        src.connect(analyser);
        node.port.onmessage = e => this._onChunk(e.data);
        Object.assign(this, { stream, ac, src, node, analyser });
      } catch (e) {
        // half built: let the microphone go rather than leave it in use
        stream.getTracks().forEach(t => t.stop());
        if (ac) ac.close().catch(() => {});
        throw e;
      }
      const track = stream.getAudioTracks()[0];
      // An unplugged microphone, or one the system takes away (sleep, another app), ends its track.
      track.onended = () => {
        if (this.stream !== stream) return;
        this.ready = false;
        if (this._failFirst) this._failFirst(fail('no-mic', 'The microphone was disconnected.'));
        this.onended && this.onended();
      };
      this.ready = true;
      const s = track.getSettings();
      // Chrome reports the capture latency of the device; assume a typical 10 ms where it does not.
      this.inputLatency = typeof s.latency === 'number' ? s.latency : 0.01;
      this.label = track.label;
      return { sampleRate: ac.sampleRate, label: this.label, inputLatency: this.inputLatency };
    }

    close() {
      // a take that is starting or stopping must not wait for a graph that is about to go
      if (this._failFirst) this._failFirst(fail('no-mic', 'The microphone was closed.'));
      if (this._onDone) this._onDone();
      if (this.mr && this.mr.state !== 'inactive') { try { this.mr.stop(); } catch { /* already stopped */ } }
      if (this.stream) {
        const track = this.stream.getAudioTracks()[0];
        if (track) track.onended = null;
        this.stream.getTracks().forEach(t => t.stop());
      }
      if (this.ac && this.ac.state !== 'closed') this.ac.close().catch(() => {});
      this.stream = this.ac = this.src = this.node = this.analyser = null; this.ready = false;
      this.session++;   // anything still on its way from the old graph is ignored
    }

    /** True while the microphone is open and its track is still live. */
    live() {
      const track = this.stream && this.stream.getAudioTracks()[0];
      return !!(this.ready && track && track.readyState === 'live' && this.ac && this.ac.state !== 'closed');
    }

    /** Peak level 0..1 of the last few milliseconds, for a meter. */
    level() {
      if (!this.analyser) return 0;
      const b = this._lb || (this._lb = new Float32Array(this.analyser.fftSize));
      this.analyser.getFloatTimeDomainData(b);
      let pk = 0; for (const x of b) pk = Math.max(pk, Math.abs(x));
      return pk;
    }

    /** RMS level of the last few milliseconds, for telling speech from room tone. */
    rms() {
      if (!this.analyser) return 0;
      const b = this._lb || (this._lb = new Float32Array(this.analyser.fftSize));
      this.analyser.getFloatTimeDomainData(b);
      let s = 0; for (const x of b) s += x * x;
      return Math.sqrt(s / b.length);
    }

    /** Map an AudioContext frame number to performance.now() milliseconds. */
    _frameToPerf(frame) {
      const ts = this.ac.getOutputTimestamp();
      return ts.performanceTime + (frame / this.ac.sampleRate - ts.contextTime) * 1000;
    }

    /**
     * Start capturing. Resolves once the first samples have arrived. Never waits for ever: it rejects
     * with code 'no-mic' when the microphone is off or disconnected, and 'no-sound' when no samples
     * arrive within ms (the audio device stalled, say). Nothing is left running when it rejects.
     */
    async start(ms = 3000) {
      if (this._opening) await this._opening.catch(() => {});
      if (!this.live()) throw fail('no-mic', 'The microphone is off or was disconnected.');
      const id = ++this.session;
      this.chunks = []; this.firstFrame = null; this.firstPerf = null; this.peak = 0;
      this.compressed = []; this.rate = this.ac.sampleRate;
      const mime = ['audio/webm;codecs=opus', 'audio/mp4', 'audio/webm'].find(m => MediaRecorder.isTypeSupported(m)) || '';
      try {
        this.mr = new MediaRecorder(this.stream, mime ? { mimeType: mime, audioBitsPerSecond: 192000 } : {});
        this.mr.ondataavailable = e => e.data.size && this.compressed.push(e.data);
        this.mr.start(500);
      } catch (e) {
        this.mr = null;
        throw fail('no-mic', 'The microphone could not be recorded: ' + e.message);
      }
      const first = new Promise((res, rej) => {
        this._onFirst = v => { this._onFirst = this._failFirst = null; res(v); };
        this._failFirst = e => { this._onFirst = this._failFirst = null; rej(e); };
      });
      if (this.ac.state !== 'running') this.ac.resume().catch(() => {});
      this.node.port.postMessage({ start: id });
      try {
        return await within(first, ms, () => { throw fail('no-sound', 'No sound arrived from the microphone.'); });
      } catch (e) {
        if (this.session === id) this.abort();
        throw e;
      }
    }

    /** Give up on the take in progress: stop both recordings and keep nothing. */
    abort() {
      const id = this.session++;
      if (this._failFirst) this._failFirst(fail('cancelled', 'Cancelled.'));
      this._onDone = null;
      if (this.node) this.node.port.postMessage({ stop: id });
      if (this.mr && this.mr.state !== 'inactive') { try { this.mr.stop(); } catch { /* already stopped */ } }
    }

    _onChunk(msg) {
      if (msg.id !== this.session) return;   // from an earlier take that was abandoned
      if (msg.done) { this._onDone && this._onDone(); return; }
      if (this.firstFrame === null) {
        this.firstFrame = msg.frame;
        // when the first captured sample hit the microphone, on the performance.now() clock
        this.firstPerf = this._frameToPerf(msg.frame) - this.inputLatency * 1000;
        this._onFirst && this._onFirst(this.firstPerf);
      }
      for (let i = 0; i < msg.data.length; i += 16) this.peak = Math.max(this.peak, Math.abs(msg.data[i]));
      this.chunks.push(msg.data);
    }

    /**
     * Stop capturing. Resolves with the raw take: PCM, sample rate, the perf time of sample 0, and the
     * compressed backup. If the audio thread does not answer within ms, it resolves with what arrived.
     */
    stop(ms = 3000) {
      const id = this.session;
      return new Promise(res => {
        let done = false, t = 0;
        const finish = () => {
          if (done) return;
          done = true; clearTimeout(t); this._onDone = null;
          const n = this.chunks.reduce((a, c) => a + c.length, 0);
          const pcm = new Float32Array(n); let o = 0;
          for (const c of this.chunks) { pcm.set(c, o); o += c.length; }
          const mr = this.mr;
          const out = () => res({ pcm, sampleRate: this.rate, firstPerf: this.firstPerf,
            compressed: new Blob(this.compressed, { type: (mr && mr.mimeType) || 'audio/webm' }), inputLatency: this.inputLatency, device: this.label });
          if (mr && mr.state !== 'inactive') {
            mr.onstop = out;
            try { mr.stop(); } catch { out(); }
            setTimeout(out, 1000);   // the backup is optional: never wait long for it
          } else out();
        };
        this._onDone = finish;
        t = setTimeout(finish, ms);
        if (this.node) this.node.port.postMessage({ stop: id }); else finish();
      });
    }
  }

  /**
   * Cut a take so sample 0 is video time 0:00.
   * zeroPerf: performance.now() ms at which video time 0 was (or would have been) on screen.
   * nudge: extra seconds to shift the voice later (+) or earlier (-), from the take's sync slider.
   */
  function align(take, zeroPerf, nudge = 0) {
    const sr = take.sampleRate;
    const offset = (zeroPerf - take.firstPerf) / 1000 - nudge;   // seconds of audio before video 0:00
    const skip = Math.round(offset * sr);
    if (skip >= 0) return { pcm: take.pcm.subarray(Math.min(skip, take.pcm.length)), offset };
    const out = new Float32Array(take.pcm.length - skip);
    out.set(take.pcm, -skip);
    return { pcm: out, offset };
  }

  /**
   * The same sound at another sample rate (windowed sinc), so takes from two microphones fit in one track.
   * Exact zeros stay exact zeros: the final track reads them as "not recorded yet".
   */
  function resample(pcm, from, to) {
    if (from === to) return pcm;
    const gcd = (a, b) => (b ? gcd(b, a % b) : a), g = gcd(from, to), up = to / g, down = from / g;
    const cut = Math.min(1, to / from) * 0.95, half = Math.ceil(16 / cut), taps = half * 2;
    const table = new Float32Array(up * taps);      // one filter for each position between two input samples
    for (let p = 0; p < up; p++) {
      let sum = 0;
      for (let k = 0; k < taps; k++) {
        const x = k - half + 1 - p / up, a = Math.PI * x * cut;
        const w = Math.abs(x) >= half ? 0 : 0.42 + 0.5 * Math.cos(Math.PI * x / half) + 0.08 * Math.cos(2 * Math.PI * x / half);
        sum += (table[p * taps + k] = (a === 0 ? 1 : Math.sin(a) / a) * w);
      }
      for (let k = 0; k < taps; k++) table[p * taps + k] /= sum;
    }
    const out = new Float32Array(Math.round(pcm.length * to / from));
    for (let i = 0, at = 0, p = 0; i < out.length; i++) {
      const row = p * taps, first = at - half + 1;
      let s = 0;
      for (let k = Math.max(0, -first), end = Math.min(taps, pcm.length - first); k < end; k++) s += pcm[first + k] * table[row + k];
      out[i] = s;
      p += down;
      while (p >= up) { p -= up; at++; }
    }
    return out;
  }

  /** 16-bit PCM mono WAV */
  function wav(pcm, sampleRate) {
    const buf = new ArrayBuffer(44 + pcm.length * 2), v = new DataView(buf);
    const str = (o, s) => [...s].forEach((ch, i) => v.setUint8(o + i, ch.charCodeAt(0)));
    str(0, 'RIFF'); v.setUint32(4, 36 + pcm.length * 2, true); str(8, 'WAVE'); str(12, 'fmt ');
    v.setUint32(16, 16, true); v.setUint16(20, 1, true); v.setUint16(22, 1, true);
    v.setUint32(24, sampleRate, true); v.setUint32(28, sampleRate * 2, true); v.setUint16(32, 2, true); v.setUint16(34, 16, true);
    str(36, 'data'); v.setUint32(40, pcm.length * 2, true);
    for (let i = 0; i < pcm.length; i++) { const s = Math.max(-1, Math.min(1, pcm[i])); v.setInt16(44 + i * 2, s < 0 ? s * 0x8000 : s * 0x7fff, true); }
    return new Blob([buf], { type: 'audio/wav' });
  }

  C.Recorder = Recorder;
  C.audio = { align, resample, wav };
})();
