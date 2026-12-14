// Deep Mine - rock textures: "Granite" (id 21), "Quartz" (id 22) and "Amethyst" (id 23), and the liquid "Magma" (id 24).
//
//   node Tools/WorldPolish/make_rocks.js      (then Tools > Deep Mine > Setup Prototype imports them)
//
// Same contract as make_oil.js: 64 x 64, 1 texel = 1 cm, tiles, two variants each, no Math.random.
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


function put(px, x, y, c) {
  const i = (y * SIZE + x) * 4;
  px[i] = clamp(c[0]);
  px[i + 1] = clamp(c[1]);
  px[i + 2] = clamp(c[2]);
  px[i + 3] = 255;
}

// Wrapped distance on the tile.
function wrapDist(x, y, bx, by) {
  let dx = Math.abs(x - bx);
  let dy = Math.abs(y - by);
  dx = Math.min(dx, SIZE - dx);
  dy = Math.min(dy, SIZE - dy);
  return [dx, dy];
}

// Granite: a soft grey-pink ground mottled at two sizes, with sparse low-contrast dark and pale flecks. Kept as calm
// as the stone and basalt tiles: it fills whole screens.
function granite(seed) {
  const px = Buffer.alloc(SIZE * SIZE * 4);
  for (let y = 0; y < SIZE; y++) {
    for (let x = 0; x < SIZE; x++) {
      const m = (smooth(x, y, 16, seed) - 0.5) * 0.5 + (smooth(x, y, 4, seed + 3) - 0.5) * 0.5;
      let c = [138 + m * 30, 122 + m * 24, 120 + m * 22];
      const fleck = hash(x >> 1, y >> 1, seed + 1);
      if (fleck > 0.95) {
        c = [c[0] - 34, c[1] - 30, c[2] - 26];
      } else if (fleck < 0.06) {
        c = [c[0] + 22, c[1] + 20, c[2] + 18];
      }
      const fine = (hash(x, y, seed + 9) - 0.5) * 6;
      put(px, x, y, [c[0] + fine, c[1] + fine, c[2] + fine]);
    }
  }
  return px;
}

// Quartz: milky pale grey-blue clouds with a few single bright sparkle texels. No lines: a regular vein reads as a
// drawn pattern when the tile repeats.
function quartz(seed) {
  const px = Buffer.alloc(SIZE * SIZE * 4);
  for (let y = 0; y < SIZE; y++) {
    for (let x = 0; x < SIZE; x++) {
      const cloud = smooth(x, y, 16, seed) * 0.55 + smooth(x, y, 8, seed + 5) * 0.3 + smooth(x, y, 4, seed + 6) * 0.15;
      let c = [164 + cloud * 44, 170 + cloud * 44, 184 + cloud * 40];
      if (hash(x, y, seed + 11) > 0.985) {
        c = [236, 240, 248];
      }
      const fine = (hash(x, y, seed + 2) - 0.5) * 6;
      put(px, x, y, [c[0] + fine, c[1] + fine, c[2] + fine]);
    }
  }
  return px;
}

// Amethyst: crystal points. Each texel belongs to the nearest of a set of seeds (wrapped); a crystal is lit on its
// upper-left half and dark on the other, with a pale core, so the rock reads as a bed of facets.
function amethyst(seed) {
  const px = Buffer.alloc(SIZE * SIZE * 4);
  const N = 24;
  const pts = [];
  for (let k = 0; k < N; k++) {
    pts.push([hash(k, 0, seed + 31) * SIZE, hash(k, 1, seed + 31) * SIZE, hash(k, 2, seed + 31)]);
  }
  for (let y = 0; y < SIZE; y++) {
    for (let x = 0; x < SIZE; x++) {
      let best = 1e9;
      let second = 1e9;
      let bi = 0;
      for (let k = 0; k < N; k++) {
        const d = wrapDist(x, y, pts[k][0], pts[k][1]);
        const dd = d[0] * d[0] + d[1] * d[1];
        if (dd < best) { second = best; best = dd; bi = k; } else if (dd < second) { second = dd; }
      }
      const p = pts[bi];
      let sx = x - p[0];
      let sy = y - p[1];
      if (sx > SIZE / 2) { sx -= SIZE; } else if (sx < -SIZE / 2) { sx += SIZE; }
      if (sy > SIZE / 2) { sy -= SIZE; } else if (sy < -SIZE / 2) { sy += SIZE; }
      const tone = p[2];
      let c = [112 + tone * 22, 64 + tone * 16, 164 + tone * 26];
      // Texture y grows downward in the file: the lit side is toward smaller x and smaller y.
      const lit = -(sx + sy);
      if (lit > 0.5) {
        c = [c[0] + 22, c[1] + 20, c[2] + 22];
      } else if (lit < -0.5) {
        c = [c[0] - 20, c[1] - 14, c[2] - 24];
      }
      if (best < 1.2) {
        c = [206, 176, 232];
      }
      if (Math.sqrt(second) - Math.sqrt(best) < 0.9) {
        c = [c[0] - 34, c[1] - 22, c[2] - 38];
      }
      const fine = (hash(x, y, seed + 2) - 0.5) * 8;
      put(px, x, y, [c[0] + fine, c[1] + fine, c[2] + fine]);
    }
  }
  return px;
}

// Magma: bright orange-yellow melt with slow darker red swirls and a few cooling dark skin flecks. The brightest
// tile underground on purpose: it has to read as hot and as a danger before anyone reaches it.
function magma(seed) {
  const px = Buffer.alloc(SIZE * SIZE * 4);
  for (let y = 0; y < SIZE; y++) {
    for (let x = 0; x < SIZE; x++) {
      // One continuous ramp from deep orange-red to yellow: hard-edged blobs read as camouflage, not as melt.
      const swirl = smooth(x, y, 32, seed) * 0.5 + smooth(x, y, 16, seed + 4) * 0.3 + smooth(x, y, 8, seed + 5) * 0.2;
      const t = Math.max(0, Math.min(1, (swirl - 0.25) / 0.5));
      let c = [206 + t * 49, 64 + t * 136, 20 + t * 60];
      if (hash(x >> 1, y, seed + 13) > 0.985 && t < 0.35) {
        c = [c[0] - 70, c[1] - 28, c[2] - 4];
      }
      const fine = (hash(x, y, seed + 2) - 0.5) * 8;
      put(px, x, y, [c[0] + fine, c[1] + fine, c[2] + fine]);
    }
  }
  return px;
}

const OUT = [
  { path: 'Terrain/Granite_01.png', id: 21, px: () => granite(3) },
  { path: 'Terrain/Granite_02.png', id: 21, px: () => granite(19) },
  { path: 'Terrain/Quartz_01.png', id: 22, px: () => quartz(5) },
  { path: 'Terrain/Quartz_02.png', id: 22, px: () => quartz(23) },
  { path: 'Terrain/Amethyst_01.png', id: 23, px: () => amethyst(7) },
  { path: 'Terrain/Amethyst_02.png', id: 23, px: () => amethyst(29) },
  { path: 'Terrain/Magma_01.png', id: 24, px: () => magma(11) },
  { path: 'Terrain/Magma_02.png', id: 24, px: () => magma(37) },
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
