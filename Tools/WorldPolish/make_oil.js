// Deep Mine - oil field textures: the terrain materials "OilShale" (id 19) and "CrudeOil" (id 20) of the 1,000 m oil field.
//
//   node Tools/WorldPolish/make_oil.js      (run from anywhere; then DeepMineSetup.RunBatch imports them)
//
// The terrain renderer samples a 64 x 64 texture per material at 1 texel = 1 cm, anchored to the world (the same
// contract as make_bridge.js). Oil shale: layered dark grey-brown bands with thin tan streaks (a sedimentary rock that
// reads as different from basalt above it). Crude oil: near-black with a blue-green sheen and glossy highlight blobs.
// Two variants each, with different band phases and blob seeds, so the tile hash never lines them up into a grid.
'use strict';
const fs = require('fs');
const path = require('path');
const zlib = require('zlib');

const ROOT = path.resolve(__dirname, '..', '..');
const ART = path.join(ROOT, 'Assets', 'DeepMinePrototype', 'Art');
const SIZE = 64;

function crc32(buf) {
  let c, crc = ~0;
  for (let n = 0; n < buf.length; n++) {
    c = (crc ^ buf[n]) & 0xff;
    for (let k = 0; k < 8; k++) { c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1; }
    crc = (crc >>> 8) ^ c;
  }
  return ~crc >>> 0;
}

function encodePng(w, h, px) {
  const raw = Buffer.alloc((w * 4 + 1) * h);
  for (let y = 0; y < h; y++) {
    raw[y * (w * 4 + 1)] = 0;
    px.copy(raw, y * (w * 4 + 1) + 1, y * w * 4, (y + 1) * w * 4);
  }
  const chunk = (tag, body) => {
    const out = Buffer.alloc(12 + body.length);
    out.writeUInt32BE(body.length, 0);
    out.write(tag, 4, 'latin1');
    body.copy(out, 8);
    out.writeUInt32BE(crc32(out.subarray(4, 8 + body.length)), 8 + body.length);
    return out;
  };
  const ihdr = Buffer.alloc(13);
  ihdr.writeUInt32BE(w, 0); ihdr.writeUInt32BE(h, 4); ihdr[8] = 8; ihdr[9] = 6;
  return Buffer.concat([Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]), chunk('IHDR', ihdr), chunk('IDAT', zlib.deflateSync(raw, { level: 9 })), chunk('IEND', Buffer.alloc(0))]);
}


// Small deterministic hash noise (no Math.random: the files are the same on every run).
function hash(x, y, s) {
  let h = (x * 374761393 + y * 668265263 + s * 2147483647) | 0;
  h = Math.imul(h ^ (h >>> 13), 1274126177);
  return ((h ^ (h >>> 16)) >>> 0) / 4294967296;
}

function clamp(v) {
  return Math.max(0, Math.min(255, Math.round(v)));
}

// Smooth value noise on a wrapped 64 x 64 lattice (the texture tiles).
function smooth(x, y, cell, seed) {
  const gx = Math.floor(x / cell);
  const gy = Math.floor(y / cell);
  const fx = x / cell - gx;
  const fy = y / cell - gy;
  const n = SIZE / cell;
  const v = (i, j) => hash(((i % n) + n) % n, ((j % n) + n) % n, seed);
  const sx = fx * fx * (3 - 2 * fx);
  const sy = fy * fy * (3 - 2 * fy);
  const a = v(gx, gy) + (v(gx + 1, gy) - v(gx, gy)) * sx;
  const b = v(gx, gy + 1) + (v(gx + 1, gy + 1) - v(gx, gy + 1)) * sx;
  return a + (b - a) * sy;
}

function shale(seed) {
  const px = Buffer.alloc(SIZE * SIZE * 4);
  for (let y = 0; y < SIZE; y++) {
    for (let x = 0; x < SIZE; x++) {
      // Bands run along x and wave a little; every band row has its own tone.
      const wave = smooth(x, y, 16, seed + 3) * 5;
      const band = Math.floor((y + wave + seed * 7) / 4) & 15;
      const tone = (hash(band, 0, seed) - 0.5) * 26;
      let c = [62 + tone, 56 + tone * 0.9, 50 + tone * 0.8];
      // Thin tan streaks (oil-stained silt) in a few bands.
      const streak = hash(band, 1, seed) > 0.72 && ((y + Math.round(wave)) & 3) === 1;
      if (streak) {
        c = [c[0] + 46, c[1] + 34, c[2] + 18];
      }
      const grain = (hash(x, y, seed + 9) - 0.5) * 12;
      c = [c[0] + grain, c[1] + grain, c[2] + grain];
      const i = (y * SIZE + x) * 4;
      px[i] = clamp(c[0]);
      px[i + 1] = clamp(c[1]);
      px[i + 2] = clamp(c[2]);
      px[i + 3] = 255;
    }
  }
  return px;
}

function crude(seed) {
  const px = Buffer.alloc(SIZE * SIZE * 4);
  for (let y = 0; y < SIZE; y++) {
    for (let x = 0; x < SIZE; x++) {
      const n = smooth(x, y, 16, seed) * 0.6 + smooth(x, y, 8, seed + 5) * 0.4;
      // Near black with a blue-green sheen where the noise is high.
      const sheen = Math.max(0, n - 0.55) * 2.2;
      let c = [16 + n * 10, 18 + n * 14 + sheen * 40, 20 + n * 16 + sheen * 46];
      // Glossy highlight blobs: a few soft round spots (wrapped, so they tile), brightest at an off-centre point.
      for (let k = 0; k < 7; k++) {
        const bx = hash(k, 0, seed + 13) * SIZE;
        const by = hash(k, 1, seed + 13) * SIZE;
        const r = 1.6 + hash(k, 2, seed + 13) * 2.2;
        let dx = Math.abs(x - bx);
        let dy = Math.abs(y - by);
        dx = Math.min(dx, SIZE - dx);
        dy = Math.min(dy, SIZE - dy);
        const d = Math.sqrt(dx * dx + dy * dy) / r;
        if (d < 1) {
          const g = (1 - d) * (1 - d);
          c = [c[0] + g * 60, c[1] + g * 78, c[2] + g * 84];
        }
      }
      const grain = (hash(x, y, seed + 2) - 0.5) * 6;
      const i = (y * SIZE + x) * 4;
      px[i] = clamp(c[0] + grain);
      px[i + 1] = clamp(c[1] + grain);
      px[i + 2] = clamp(c[2] + grain);
      px[i + 3] = 255;
    }
  }
  return px;
}

const OUT = [
  { path: 'Terrain/OilShale_01.png', id: 19, px: () => shale(5) },
  { path: 'Terrain/OilShale_02.png', id: 19, px: () => shale(17) },
  { path: 'Terrain/CrudeOil_01.png', id: 20, px: () => crude(7) },
  { path: 'Terrain/CrudeOil_02.png', id: 20, px: () => crude(23) },
];
const catalogFile = path.join(ART, 'AssetCatalog.json');
const catalog = JSON.parse(fs.readFileSync(catalogFile, 'utf8'));
for (const o of OUT) {
  fs.writeFileSync(path.join(ART, o.path), encodePng(SIZE, SIZE, o.px()));
  const entry = {
    path: o.path, kind: 'TerrainTexture', size: [SIZE, SIZE], pixelsPerUnit: 100, filterMode: 'Point', compression: 'None', mipmaps: false,
    group: 'Terrain', materialId: o.id, readable: true, wrapMode: 'Repeat', sRGB: true, alphaZeroPixels: 0, alphaMax: 255,
  };
  const at = catalog.assets.findIndex(e => e.path === o.path);
  if (at >= 0) { catalog.assets[at] = entry; } else { catalog.assets.push(entry); }
  console.log(o.path);
}
fs.writeFileSync(catalogFile, JSON.stringify(catalog, null, 2) + '\n');
