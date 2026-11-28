#!/usr/bin/env node
// Draws Cueline's app icons (the three-bar mark) as PNGs, with no dependencies.
// Run: node tools/icons.js   -> assets/icon-192.png, icon-512.png, icon-maskable-512.png, apple-touch-icon.png
const fs = require('fs'), path = require('path'), zlib = require('zlib');

const INK = [0x1B, 0x1F, 0x2A], BAR = [0x8D, 0x8F, 0x94], HOT = [0xE3, 0x6B, 0x47];

/** size px square; full = paint the whole square (maskable / Apple), else a rounded tile with clear corners. */
function draw(size, full) {
  const px = new Uint8Array(size * size * 4);
  const S = 4;   // 4x4 supersampling for smooth edges
  const inRound = (x, y, x0, y0, w, h, r) => {
    if (x < x0 || y < y0 || x > x0 + w || y > y0 + h) return false;
    const cx = Math.min(Math.max(x, x0 + r), x0 + w - r), cy = Math.min(Math.max(y, y0 + r), y0 + h - r);
    return (x - cx) ** 2 + (y - cy) ** 2 <= r * r;
  };
  // the mark, in a 32-unit box like the favicon: tile, then bars at y 9, 15, 21, 3 units tall
  const pad = full ? 0.14 : 0;                     // maskable icons keep content inside the safe zone
  const u = size * (1 - pad * 2) / 32, o = size * pad;
  const bars = [[7, 9, 18, BAR], [7, 15, 14, HOT], [7, 21, 16, BAR]];
  for (let y = 0; y < size; y++) for (let x = 0; x < size; x++) {
    let acc = [0, 0, 0, 0];
    for (let sy = 0; sy < S; sy++) for (let sx = 0; sx < S; sx++) {
      const X = x + (sx + 0.5) / S, Y = y + (sy + 0.5) / S;
      let c = null;
      if (full || inRound(X, Y, 0, 0, size, size, size * 0.25)) c = INK;
      if (c) for (const [bx, by, bw, col] of bars) if (inRound(X, Y, o + bx * u, o + by * u, bw * u, 3 * u, 1.5 * u)) c = col;
      if (c) { acc[0] += c[0]; acc[1] += c[1]; acc[2] += c[2]; acc[3] += 255; }
    }
    const n = S * S, i = (y * size + x) * 4;
    px[i + 3] = acc[3] / n;
    if (acc[3]) { const k = 255 / acc[3]; px[i] = acc[0] * k; px[i + 1] = acc[1] * k; px[i + 2] = acc[2] * k; }
  }
  return png(size, px);
}

function png(size, rgba) {
  const crcTable = Array.from({ length: 256 }, (_, n) => { let c = n; for (let k = 0; k < 8; k++) c = c & 1 ? 0xEDB88320 ^ (c >>> 1) : c >>> 1; return c >>> 0; });
  const crc = b => { let c = 0xFFFFFFFF; for (const x of b) c = crcTable[(c ^ x) & 255] ^ (c >>> 8); return (c ^ 0xFFFFFFFF) >>> 0; };
  const chunk = (type, data) => {
    const len = Buffer.alloc(4); len.writeUInt32BE(data.length);
    const td = Buffer.concat([Buffer.from(type), data]), c = Buffer.alloc(4); c.writeUInt32BE(crc(td));
    return Buffer.concat([len, td, c]);
  };
  const ihdr = Buffer.alloc(13);
  ihdr.writeUInt32BE(size, 0); ihdr.writeUInt32BE(size, 4); ihdr[8] = 8; ihdr[9] = 6;   // 8-bit RGBA
  const raw = Buffer.alloc((size * 4 + 1) * size);
  for (let y = 0; y < size; y++) { raw[y * (size * 4 + 1)] = 0; Buffer.from(rgba.buffer, y * size * 4, size * 4).copy(raw, y * (size * 4 + 1) + 1); }
  return Buffer.concat([Buffer.from([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]), chunk('IHDR', ihdr), chunk('IDAT', zlib.deflateSync(raw, { level: 9 })), chunk('IEND', Buffer.alloc(0))]);
}

const out = path.join(__dirname, '..', 'assets');
for (const [name, size, full] of [['icon-192.png', 192, false], ['icon-512.png', 512, false], ['icon-maskable-512.png', 512, true], ['apple-touch-icon.png', 180, true]]) {
  fs.writeFileSync(path.join(out, name), draw(size, full));
  console.log('wrote assets/' + name);
}
