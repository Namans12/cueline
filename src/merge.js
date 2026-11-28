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

  /** High-pass and compression, pulled back by the chain's delay, then the loudness gain. */
  async function cleanVoice(pcm, sampleRate) {
    const delay = await chainDelay(sampleRate);
    const padded = new Float32Array(pcm.length + delay); padded.set(pcm);
    const out = (await chain(padded, sampleRate)).slice(delay);
    const g = loudnessGain(out, sampleRate);
    for (let i = 0; i < out.length; i++) out[i] *= g;
    return out;
  }

  /**
   * videoFile: the user's video (File or Blob). pcm: mono Float32 voice whose sample 0 is video 0:00.
   * Returns { blob, ext }. onProgress(0..1, label) reports what it is doing.
   */
  async function videoWithVoice(videoFile, pcm, sampleRate, { clean = true, onProgress = () => {} } = {}) {
    onProgress(0, 'Loading the video tools');
    const M = await load();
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

  C.merge = { videoWithVoice, loudnessGain, fitLength };
})();
