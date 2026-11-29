// "Download video with voice": puts a take (or the stitched track) onto the video, in the browser.
// The video's own frames are copied untouched (no re-encode, so no quality loss and it is fast);
// only the voice is encoded, to AAC in MP4 (Opus in WebM for VP8 video). The voice gets the same
// kind of clean-up as tools/merge.sh: a high-pass for rumble, gentle compression, then a level
// set for loudness with a peak ceiling. Mediabunny is loaded from jsDelivr the first time only.
(function () {
  const C = (window.Cueline = window.Cueline || {});
  const LIB = 'https://cdn.jsdelivr.net/npm/mediabunny@1.65.2/dist/bundles/mediabunny.min.mjs';
  let lib = null;
  const load = () => lib || (lib = import(LIB).catch(e => { lib = null; throw new Error('Could not load the video tools (needs internet the first time).'); }));

  /** Gain that brings speech to about -19 dBFS RMS (roughly -16 LUFS for a voice), never past a -1 dBFS peak.
   *  Quiet 50 ms blocks (pauses) are left out of the average so silence does not make it louder. */
  function loudnessGain(pcm, sampleRate, { target = -19, ceiling = -1 } = {}) {
    const block = Math.max(1, Math.round(sampleRate * 0.05));
    let sum = 0, n = 0, peak = 0;
    for (let i = 0; i < pcm.length; i += block) {
      let s = 0; const end = Math.min(pcm.length, i + block);
      for (let j = i; j < end; j++) { const x = pcm[j]; s += x * x; if (Math.abs(x) > peak) peak = Math.abs(x); }
      const ms = s / (end - i);
      if (ms > 1e-5) { sum += ms; n++; }                  // above about -50 dBFS: speech, not room tone
    }
    if (!n || !peak) return 1;
    const rms = Math.sqrt(sum / n);
    const want = Math.pow(10, target / 20) / rms, cap = Math.pow(10, ceiling / 20) / peak;
    return Math.min(want, cap);
  }

  // ---------- loudness (ITU-R BS.1770: K-weighting, 400 ms blocks, gated) and a peak limiter ----------
  function biquad(x, b0, b1, b2, a0, a1, a2) {
    b0 /= a0; b1 /= a0; b2 /= a0; a1 /= a0; a2 /= a0;
    const y = new Float32Array(x.length);
    let x1 = 0, x2 = 0, y1 = 0, y2 = 0;
    for (let i = 0; i < x.length; i++) {
      const v = b0 * x[i] + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
      x2 = x1; x1 = x[i]; y2 = y1; y1 = v; y[i] = v;
    }
    return y;
  }
  /** The K-weighting curve (a high shelf, then a high-pass), for any sample rate: the standard's
   *  48 kHz filters re-derived for the rate in hand (as libebur128 does). */
  function kWeight(pcm, sr) {
    let K = Math.tan(Math.PI * 1681.974450955533 / sr), Q = 0.7071752369554196;
    const Vh = Math.pow(10, 3.999843853973347 / 20), Vb = Math.pow(Vh, 0.4996667741545416);
    let a0 = 1 + K / Q + K * K;
    const y = biquad(pcm, Vh + Vb * K / Q + K * K, 2 * (K * K - Vh), Vh - Vb * K / Q + K * K, a0, 2 * (K * K - 1), 1 - K / Q + K * K);
    K = Math.tan(Math.PI * 38.13547087602444 / sr); Q = 0.5003270373238773;
    a0 = 1 + K / Q + K * K;
    return biquad(y, a0, -2 * a0, a0, a0, 2 * (K * K - 1), 1 - K / Q + K * K);   // b = 1, -2, 1 (a0 cancels)
  }
  /** Integrated loudness in LUFS (-Infinity for silence). */
  function loudness(pcm, sr) {
    const y = kWeight(pcm, sr), block = Math.round(0.4 * sr), step = Math.round(0.1 * sr);
    const sq = new Float64Array(y.length + 1);
    for (let i = 0; i < y.length; i++) sq[i + 1] = sq[i] + y[i] * y[i];
    const z = [];
    for (let i = 0; i + block <= y.length; i += step) z.push((sq[i + block] - sq[i]) / block);
    const L = v => -0.691 + 10 * Math.log10(v);
    const mean = a => a.reduce((s, v) => s + v, 0) / a.length;
    const abs = z.filter(v => v > 0 && L(v) > -70);
    if (!abs.length) return -Infinity;
    const rel = L(mean(abs)) - 10, gated = abs.filter(v => L(v) > rel);
    return L(mean(gated.length ? gated : abs));
  }
  /**
   * A look-ahead peak limiter: no sample comes out above `ceiling` dBFS. The gain starts falling 5 ms
   * before a peak and recovers over about 80 ms, so it does not click or pump on speech.
   */
  function limit(pcm, sr, ceiling = -1.5) {
    const c = Math.pow(10, ceiling / 20), n = pcm.length, L = Math.max(1, Math.round(0.005 * sr));
    const need = new Float32Array(n);
    for (let i = 0; i < n; i++) { const a = Math.abs(pcm[i]); need[i] = a > c ? c / a : 1; }
    // smallest gain needed anywhere within L samples either side (a sliding minimum)
    const lo = new Float32Array(n), q = new Int32Array(n); let h = 0, t = 0;
    for (let i = 0, j = 0; i < n; i++) {
      for (; j < n && j <= i + L; j++) { while (t > h && need[q[t - 1]] >= need[j]) t--; q[t++] = j; }
      while (q[h] < i - L) h++;
      lo[i] = need[q[h]];
    }
    // average over L samples (still never above what any peak in reach needs), then a slow release
    const ps = new Float64Array(n + 1);
    for (let i = 0; i < n; i++) ps[i + 1] = ps[i] + lo[i];
    const half = L >> 1, rel = 1 - Math.exp(-1 / (0.08 * sr)), out = new Float32Array(n);
    let g = 1;
    for (let i = 0; i < n; i++) {
      const a = Math.max(0, i - half), b = Math.min(n, i + half + 1), sm = (ps[b] - ps[a]) / (b - a);
      g = Math.min(sm, g + (1 - g) * rel);
      out[i] = pcm[i] * g;
    }
    return out;
  }
  /** Bring speech to `target` LUFS with peaks no higher than `ceiling` dBFS. */
  function level(pcm, sr, { target = -16, ceiling = -1.5, maxGain = 30 } = {}) {
    let out = pcm;
    for (let pass = 0; pass < 3; pass++) {
      const l = loudness(out, sr);
      if (!isFinite(l) || Math.abs(target - l) < 0.3) break;
      const g = Math.pow(10, Math.min(maxGain, target - l) / 20);
      out = Float32Array.from(out, v => v * g);
      out = limit(out, sr, ceiling);
    }
    return out;
  }

  /** Change the sample rate (a 16 or 24 kHz headset microphone cannot go into AAC as it is). */
  async function resample(pcm, from, to) {
    const ctx = new OfflineAudioContext(1, Math.ceil(pcm.length * to / from), to);
    const buf = ctx.createBuffer(1, pcm.length, from); buf.copyToChannel(pcm, 0);
    const src = ctx.createBufferSource(); src.buffer = buf; src.connect(ctx.destination); src.start();
    return (await ctx.startRendering()).getChannelData(0);
  }

  /** Pad with silence or cut so the track is exactly n samples. */
  function fitLength(pcm, n) {
    if (pcm.length === n) return pcm;
    if (pcm.length > n) return pcm.subarray(0, n);
    const out = new Float32Array(n); out.set(pcm); return out;
  }

  /** Render pcm through a high-pass at 80 Hz and gentle compression. */
  async function chain(pcm, sampleRate) {
    const ctx = new OfflineAudioContext(1, pcm.length, sampleRate);
    const buf = ctx.createBuffer(1, pcm.length, sampleRate); buf.copyToChannel(pcm, 0);
    const src = ctx.createBufferSource(); src.buffer = buf;
    const hp = ctx.createBiquadFilter(); hp.type = 'highpass'; hp.frequency.value = 80; hp.Q.value = 0.7;
    const comp = ctx.createDynamicsCompressor();
    comp.threshold.value = -24; comp.knee.value = 8; comp.ratio.value = 3; comp.attack.value = 0.005; comp.release.value = 0.2;
    src.connect(hp).connect(comp).connect(ctx.destination); src.start();
    return (await ctx.startRendering()).getChannelData(0);
  }

  /** The compressor looks ahead, which delays its output (6 ms in Chrome). Measure it with a click
   *  so the cleaned voice can be pulled back into sync, whatever the browser's figure is. */
  async function chainDelay(sampleRate) {
    const at = Math.round(sampleRate * 0.05), probe = new Float32Array(Math.round(sampleRate * 0.2));
    probe[at] = 0.01;   // quiet, so the compressor does not act on it
    const out = await chain(probe, sampleRate);
    let best = at;
    for (let i = at; i < out.length; i++) if (Math.abs(out[i]) > Math.abs(out[best])) best = i;
    return best - at;
  }

  /** High-pass and compression, pulled back by the chain's delay, then levelled to -16 LUFS with a -1.5 dBFS ceiling. */
  async function cleanVoice(pcm, sampleRate) {
    const delay = await chainDelay(sampleRate);
    const padded = new Float32Array(pcm.length + delay); padded.set(pcm);
    const out = (await chain(padded, sampleRate)).slice(delay);
    return level(out, sampleRate);
  }

  /**
   * videoFile: the user's video (File or Blob). pcm: mono Float32 voice whose sample 0 is video 0:00.
   * Returns { blob, ext }. onProgress(0..1, label) reports what it is doing.
   */
  async function videoWithVoice(videoFile, pcm, sampleRate, { clean = true, onProgress = () => {} } = {}) {
    onProgress(0, 'Loading the video tools');
    const M = await load();
    if (sampleRate !== 44100 && sampleRate !== 48000) { pcm = await resample(pcm, sampleRate, 48000); sampleRate = 48000; }
    const input = new M.Input({ formats: M.ALL_FORMATS, source: new M.BlobSource(videoFile) });
    try {
      const vt = await input.getPrimaryVideoTrack();
      if (!vt || !vt.codec) throw new Error('This video has no track the browser can copy. Use tools/merge.sh instead.');
      const duration = await input.computeDuration([vt]);
      const webm = vt.codec === 'vp8';
      const format = webm ? new M.WebMOutputFormat() : new M.Mp4OutputFormat({ fastStart: 'in-memory' });
      let audioCodec = webm ? 'opus' : 'aac';
      if (!(await M.canEncodeAudio(audioCodec, { numberOfChannels: 1, sampleRate }))) {
        audioCodec = format.getSupportedAudioCodecs().includes('opus') && await M.canEncodeAudio('opus', { numberOfChannels: 1, sampleRate }) ? 'opus' : null;
        if (!audioCodec) throw new Error('This browser cannot encode audio for a video file. Use tools/merge.sh instead.');
      }

      onProgress(0.05, 'Cleaning up the voice');
      let voice = fitLength(pcm, Math.round(duration * sampleRate));
      if (clean) voice = await cleanVoice(voice, sampleRate);

      const output = new M.Output({ format, target: new M.BufferTarget() });
      const vsrc = new M.EncodedVideoPacketSource(vt.codec);
      output.addVideoTrack(vsrc, { rotation: vt.rotation });
      const asrc = new M.AudioBufferSource({ codec: audioCodec, bitrate: 192000 });
      output.addAudioTrack(asrc);
      await output.start();

      onProgress(0.1, 'Adding the voice');
      const sec = sampleRate;   // one second of samples per AudioBuffer
      for (let i = 0; i < voice.length; i += sec) {
        const part = voice.subarray(i, Math.min(voice.length, i + sec));
        const ab = new AudioBuffer({ length: part.length, numberOfChannels: 1, sampleRate });
        ab.copyToChannel(part, 0);
        await asrc.add(ab);
        onProgress(0.1 + 0.3 * (i / voice.length), 'Adding the voice');
      }
      asrc.close();

      const decoderConfig = await vt.getDecoderConfig();
      let first = true;
      for await (const packet of new M.EncodedPacketSink(vt).packets()) {
        await vsrc.add(packet, first ? { decoderConfig } : undefined);
        first = false;
        if (duration) onProgress(0.4 + 0.55 * Math.min(1, packet.timestamp / duration), 'Copying the video');
      }
      vsrc.close();

      onProgress(0.97, 'Writing the file');
      await output.finalize();
      onProgress(1, 'Done');
      return { blob: new Blob([output.target.buffer], { type: webm ? 'video/webm' : 'video/mp4' }), ext: webm ? 'webm' : 'mp4' };
    } finally {
      try { input.dispose && input.dispose(); } catch { /* already closed */ }
    }
  }

  C.merge = { videoWithVoice, loudnessGain, fitLength, loudness, limit, level };
})();
