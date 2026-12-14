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

// ---------------------------------------------------------------------------------------------------------------
// Deep Mine - placeholder tiles for the 22-stage geology (Phase 1). Minimal on purpose: each tile only has to tell its
// material apart (host rock pattern + the resource's colour and a shape per kind). Phase 2 replaces the PNGs; the game
// reads them by path from MaterialCatalog.json, so no code changes when it does.
//
//   node Tools/WorldPolish/make_strata.js      (then Tools > Deep Mine > Setup Prototype imports them)
// ---------------------------------------------------------------------------------------------------------------

const hex = h => [parseInt(h.slice(0, 2), 16), parseInt(h.slice(2, 4), 16), parseInt(h.slice(4, 6), 16)];
const mixc = (a, b, t) => [a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t, a[2] + (b[2] - a[2]) * t];
const shade = (c, k) => [c[0] * k, c[1] * k, c[2] * k];

// Host rocks: each its own grain, not only its own colour.
const ROCKS = {
  // Sandstone: tan, horizontal bedding lines, sand-fine grain.
  Sandstone: (x, y, s) => {
    const base = hex('B49A72');
    const bed = Math.sin((y + smooth(x, y, 16, s) * 6) * Math.PI / 8) * 0.5 + 0.5;
    const g = (hash(x, y, s) - 0.5) * 18;
    return mixc(shade(base, 0.86), shade(base, 1.08), bed).map(v => v + g);
  },
  // Limestone: pale grey-white, fine grain and soft blotches, rare small dark specks.
  Limestone: (x, y, s) => {
    const base = hex('B1B0A0');
    const blot = smooth(x, y, 16, s) * 0.6 + smooth(x, y, 8, s + 1) * 0.4;
    let c = shade(base, 0.9 + blot * 0.16);
    if (hash(x, y, s + 3) > 0.985) { c = shade(base, 0.62); }
    const g = (hash(x, y, s + 7) - 0.5) * 10;
    return c.map(v => v + g);
  },
  // Granite host (for the crystals of stages 11-15): grey-pink with black and white grains.
  Granite: (x, y, s) => {
    const base = hex('898080');
    let c = shade(base, 0.92 + smooth(x, y, 8, s) * 0.14);
    const h = hash(x >> 1, y >> 1, s + 5);
    if (h > 0.965) { c = [180, 174, 170]; } else if (h < 0.03) { c = [70, 64, 66]; } else if (h > 0.92) { c = [160, 124, 120]; }
    return c;
  },
  // Gneiss: wavy light and dark bands.
  Gneiss: (x, y, s) => {
    const base = hex('5C626D');
    const wave = Math.sin((y + Math.sin(x * Math.PI / 16 + s) * 4 + smooth(x, y, 16, s) * 5) * Math.PI / 6);
    const c = wave > 0.35 ? shade(base, 1.2) : (wave < -0.5 ? shade(base, 0.86) : base);
    const g = (hash(x, y, s + 9) - 0.5) * 12;
    return c.map(v => v + g);
  },
  // Peridotite: dark olive, dense, with scattered green mineral grains.
  Peridotite: (x, y, s) => {
    const base = hex('505B39');
    let c = shade(base, 0.9 + smooth(x, y, 8, s) * 0.2);
    if (hash(x >> 1, y >> 1, s + 2) > 0.9) { c = [104, 138, 64]; }
    const g = (hash(x, y, s + 4) - 0.5) * 10;
    return c.map(v => v + g);
  },
};

// Resources inside a host rock. kind: vein (metal), prism (long crystal), hex, octa (diamond), round (glassy).
const ORES = {
  Tin: { host: 'Limestone', color: '6E6460', kind: 'vein' },
  Zinc: { host: 'Limestone', color: 'AF9167', kind: 'vein' },
  Nickel: { host: 'Limestone', color: '98A99C', kind: 'vein' },
  Topaz: { host: 'Granite', color: 'E4AA46', kind: 'prism' },
  Aquamarine: { host: 'Granite', color: '78D3DC', kind: 'prism', slim: true, big: 2 },
  Platinum: { host: 'Granite', color: 'D6DCE3', kind: 'vein', fine: true },
  Sapphire: { host: 'Gneiss', color: '3159D1', kind: 'hex' },
  Peridot: { host: 'Peridotite', color: 'B3D14B', kind: 'round' },
  BlueDiamond: { host: 'Peridotite', color: '58AFFF', kind: 'octa' },
  RedDiamond: { host: 'Peridotite', color: 'F34B63', kind: 'octa' },
};

function rockTile(name, seed) {
  const px = Buffer.alloc(SIZE * SIZE * 4);
  for (let y = 0; y < SIZE; y++) { for (let x = 0; x < SIZE; x++) { put(px, x, y, ROCKS[name](x, y, seed)); } }
  return px;
}

function oreTile(name, seed) {
  const o = ORES[name];
  const px = rockTile(o.host, seed);
  const c = hex(o.color);
  if (o.kind === 'vein') {
    // Metal: irregular veins (a noise ridge) with bright metallic texels on them.
    for (let y = 0; y < SIZE; y++) {
      for (let x = 0; x < SIZE; x++) {
        const n = smooth(x, y, o.fine ? 8 : 16, seed + 31) * 0.7 + smooth(x, y, 4, seed + 32) * 0.3;
        if (n > (o.fine ? 0.62 : 0.58)) {
          const hi = hash(x, y, seed + 33) > 0.8;
          put(px, x, y, hi ? mixc(c, [255, 255, 255], 0.45) : shade(c, 0.85 + (n - 0.58) * 1.2));
        }
      }
    }
    return px;
  }
  // Crystals: a few bodies per tile, lit facet up-left, shaded facet down-right, dark rim.
  const count = o.kind === 'round' ? 5 : 4;
  for (let k = 0; k < count; k++) {
    const bx = Math.floor(hash(k, 1, seed + 41) * SIZE);
    const by = Math.floor(hash(k, 2, seed + 41) * SIZE);
    const r = 4 + Math.floor(hash(k, 3, seed + 41) * 3) + (o.big || 0);
    for (let y = -12; y <= 12; y++) {
      for (let x = -12; x <= 12; x++) {
        let d;
        if (o.kind === 'prism') { d = Math.abs(x) / (o.slim ? 0.45 : 0.6) + Math.abs(y) * 0.5; }
        else if (o.kind === 'hex') { d = Math.max(Math.abs(x) * 0.87 + Math.abs(y) * 0.5, Math.abs(y)); }
        else if (o.kind === 'octa') { d = Math.abs(x) + Math.abs(y); }
        else { d = Math.sqrt(x * x + y * y); }
        if (d > r) { continue; }
        const lit = (x + y) < 0;
        let col = d > r - 1 ? shade(c, 0.45) : (lit ? mixc(c, [255, 255, 255], 0.35) : shade(c, 0.8));
        if (d < 1.2 && o.kind !== 'round') { col = mixc(c, [255, 255, 255], 0.7); }
        put(px, ((bx + x) % SIZE + SIZE) % SIZE, ((by + y) % SIZE + SIZE) % SIZE, col);
      }
    }
  }
  return px;
}

const catalogMats = JSON.parse(fs.readFileSync(path.join(ART, 'MaterialCatalog.json'), 'utf8')).materials;
const idOf = k => { const m = catalogMats.find(e => e.key === k); if (!m) { throw new Error('not in MaterialCatalog: ' + k); } return m.id; };
const OUT = [];
['Sandstone', 'Limestone', 'Gneiss', 'Peridotite'].forEach((k, i) => {
  OUT.push({ path: `Terrain/${k}_01.png`, id: idOf(k), px: () => rockTile(k, 101 + i) });
  OUT.push({ path: `Terrain/${k}_02.png`, id: idOf(k), px: () => rockTile(k, 151 + i) });
});
Object.keys(ORES).forEach((k, i) => {
  OUT.push({ path: `Terrain/${k}_01.png`, id: idOf(k), px: () => oreTile(k, 201 + i * 7) });
  OUT.push({ path: `Terrain/${k}_02.png`, id: idOf(k), px: () => oreTile(k, 401 + i * 7) });
});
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
}
fs.writeFileSync(catalogFile, JSON.stringify(catalog, null, 2) + '\n');
console.log(OUT.length + ' tiles');

// Optional contact sheet for a look at the tiles: PREVIEW=<file.png> node Tools/WorldPolish/make_strata.js
if (process.env.PREVIEW) {
  const cols = 8, z = 2, cell = SIZE * z + 4;
  const rows = Math.ceil(OUT.length / cols);
  const W = cols * cell, H = rows * cell;
  const sheet = Buffer.alloc(W * H * 4, 20);
  OUT.forEach((o, n) => {
    const t = o.px();
    const ox = (n % cols) * cell, oy = Math.floor(n / cols) * cell;
    for (let y = 0; y < SIZE * z; y++) {
      for (let x = 0; x < SIZE * z; x++) {
        const si = (((y / z) | 0) * SIZE + ((x / z) | 0)) * 4, di = ((oy + y) * W + ox + x) * 4;
        t.copy(sheet, di, si, si + 4);
      }
    }
  });
  fs.writeFileSync(process.env.PREVIEW, encodePng(W, H, sheet));
}
