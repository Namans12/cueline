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

  const WORKLET = `
  class CuelineCapture extends AudioWorkletProcessor {
    constructor() { super(); this.on = false; this.parts = []; this.n = 0; this.first = -1;
      this.port.onmessage = e => { if (e.data === 'start') this.on = true; if (e.data === 'stop') { this.on = false; this.flush(); this.port.postMessage({ done: true }); } }; }
    process(inputs) {
      const ch = inputs[0] && inputs[0][0];
      if (this.on && ch) { if (this.first < 0) this.first = currentFrame; this.parts.push(ch.slice(0)); this.n += ch.length; if (this.n >= 8192) this.flush(); }
      return true;
    }
    flush() {
      if (!this.n) return;
      const out = new Float32Array(this.n); let o = 0;
      for (const p of this.parts) { out.set(p, o); o += p.length; }
      this.port.postMessage({ frame: this.first, data: out }, [out.buffer]);
      this.parts = []; this.n = 0; this.first = -1;
    }
  }
  registerProcessor('cueline-capture', CuelineCapture);`;

  class Recorder {
    constructor() { this.ready = false; this.levelListeners = []; }

    /** Ask for the microphone and build the audio graph. */
    async open({ noiseSuppression = true, deviceId } = {}) {
      if (this.stream) this.close();
      this.stream = await navigator.mediaDevices.getUserMedia({ audio: {
        deviceId: deviceId ? { exact: deviceId } : undefined,
        echoCancellation: false, noiseSuppression, autoGainControl: false, channelCount: 1 } });
      this.ac = new AudioContext({ latencyHint: 'interactive' });
      const url = URL.createObjectURL(new Blob([WORKLET], { type: 'text/javascript' }));
      await this.ac.audioWorklet.addModule(url);
      URL.revokeObjectURL(url);
      this.src = this.ac.createMediaStreamSource(this.stream);
      this.node = new AudioWorkletNode(this.ac, 'cueline-capture', { numberOfInputs: 1, numberOfOutputs: 1, channelCount: 1, channelCountMode: 'explicit' });
      this.analyser = this.ac.createAnalyser(); this.analyser.fftSize = 1024;
      const mute = this.ac.createGain(); mute.gain.value = 0;
      this.src.connect(this.node).connect(mute).connect(this.ac.destination);
      this.src.connect(this.analyser);
      this.node.port.onmessage = e => this._onChunk(e.data);
      this.ready = true;
      const s = this.stream.getAudioTracks()[0].getSettings();
      // Chrome reports the capture latency of the device; assume a typical 10 ms where it does not.
      this.inputLatency = typeof s.latency === 'number' ? s.latency : 0.01;
      this.label = this.stream.getAudioTracks()[0].label;
      return { sampleRate: this.ac.sampleRate, label: this.label, inputLatency: this.inputLatency };
    }

    close() {
      this.stream && this.stream.getTracks().forEach(t => t.stop());
      this.ac && this.ac.close();
      this.stream = this.ac = null; this.ready = false;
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

    /** Start capturing. Resolves once the first samples have arrived. */
    start() {
      this.chunks = []; this.firstFrame = null; this.firstPerf = null;
      this.compressed = [];
      const mime = ['audio/webm;codecs=opus', 'audio/mp4', 'audio/webm'].find(m => MediaRecorder.isTypeSupported(m)) || '';
      this.mr = new MediaRecorder(this.stream, mime ? { mimeType: mime, audioBitsPerSecond: 192000 } : {});
      this.mr.ondataavailable = e => e.data.size && this.compressed.push(e.data);
      this.mr.start(500);
      if (this.ac.state === 'suspended') this.ac.resume();
      return new Promise(res => { this._onFirst = res; this.node.port.postMessage('start'); });
    }

    _onChunk(msg) {
      if (msg.done) { this._onDone && this._onDone(); return; }
      if (this.firstFrame === null) {
        this.firstFrame = msg.frame;
        // when the first captured sample hit the microphone, on the performance.now() clock
        this.firstPerf = this._frameToPerf(msg.frame) - this.inputLatency * 1000;
        this._onFirst && this._onFirst(this.firstPerf);
      }
      this.chunks.push(msg.data);
    }

    /** Stop capturing. Resolves with the raw take: PCM, sample rate, the perf time of sample 0, and the compressed backup. */
    stop() {
      return new Promise(res => {
        this._onDone = () => {
          const n = this.chunks.reduce((a, c) => a + c.length, 0);
          const pcm = new Float32Array(n); let o = 0;
          for (const c of this.chunks) { pcm.set(c, o); o += c.length; }
          const finish = () => res({ pcm, sampleRate: this.ac.sampleRate, firstPerf: this.firstPerf,
            compressed: new Blob(this.compressed, { type: this.mr.mimeType || 'audio/webm' }), inputLatency: this.inputLatency, device: this.label });
          if (this.mr.state !== 'inactive') { this.mr.onstop = finish; this.mr.stop(); } else finish();
        };
        this.node.port.postMessage('stop');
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
  C.audio = { align, wav };
})();
