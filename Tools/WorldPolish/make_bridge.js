// Deep Mine - bridge plank textures: the terrain material "Bridge" (Art/MaterialCatalog.json id 18).
//
//   node Tools/WorldPolish/make_bridge.js      (run from anywhere; then DeepMineSetup.RunBatch imports them)
//
// The terrain renderer samples a 64 x 64 texture per material at 1 texel = 1 cm, anchored to the world, so a deck
// (8 cm thick) shows any 8 rows of it. Every row therefore reads as wood on its own: light brown with grain streaks,
// and plank joints (a dark seam with a lit end-grain edge and two nails) running the full height. The two variants put
// their joints at different places, so the tile hash never lines the joints up into a grid.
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

function plank(seed, joints) {
  const px = Buffer.alloc(SIZE * SIZE * 4);
  const base = [178, 128, 76];
  // A grain value per row (streaks run along the plank) and a slow wobble along x.
  const rowTone = [];
  for (let y = 0; y < SIZE; y++) {
    const r = hash(0, y, seed);
    rowTone.push(r < 0.18 ? -22 : (r > 0.86 ? 14 : (r - 0.5) * 10));
  }
  for (let y = 0; y < SIZE; y++) {
    for (let x = 0; x < SIZE; x++) {
      let t = rowTone[y] + Math.sin((x + seed * 13) * 0.21 + y * 0.9) * 4 + (hash(x, y, seed + 7) - 0.5) * 8;
      let c = [base[0] + t, base[1] + t * 0.78, base[2] + t * 0.55];
      for (const j of joints) {
        const d = ((x - j) % SIZE + SIZE) % SIZE;
        if (d === 0) {
          c = [86, 54, 30];
        } else if (d === 1) {
          c = [c[0] + 20, c[1] + 15, c[2] + 9];
        } else if (d === SIZE - 1) {
          c = [c[0] - 26, c[1] - 20, c[2] - 13];
        }
        // Nails beside the joint every 8 rows, so any 8-row deck shows one pair.
        if ((d === 3 || d === SIZE - 3) && (y % 8 === 3)) {
          c = [70, 66, 62];
        }
      }
      const i = (y * SIZE + x) * 4;
      px[i] = Math.max(0, Math.min(255, Math.round(c[0])));
      px[i + 1] = Math.max(0, Math.min(255, Math.round(c[1])));
      px[i + 2] = Math.max(0, Math.min(255, Math.round(c[2])));
      px[i + 3] = 255;
    }
  }
  return px;
}

const OUT = [
  { path: 'Terrain/Bridge_01.png', seed: 3, joints: [0, 34] },
  { path: 'Terrain/Bridge_02.png', seed: 11, joints: [18, 50] },
];
const catalogFile = path.join(ART, 'AssetCatalog.json');
const catalog = JSON.parse(fs.readFileSync(catalogFile, 'utf8'));
for (const o of OUT) {
  fs.writeFileSync(path.join(ART, o.path), encodePng(SIZE, SIZE, plank(o.seed, o.joints)));
  const entry = {
    path: o.path, kind: 'TerrainTexture', size: [SIZE, SIZE], pixelsPerUnit: 100, filterMode: 'Point', compression: 'None', mipmaps: false,
    group: 'Terrain', materialId: 18, readable: true, wrapMode: 'Repeat', sRGB: true, alphaZeroPixels: 0, alphaMax: 255,
  };
  const at = catalog.assets.findIndex(e => e.path === o.path);
  if (at >= 0) { catalog.assets[at] = entry; } else { catalog.assets.push(entry); }
  console.log(o.path);
}
fs.writeFileSync(catalogFile, JSON.stringify(catalog, null, 2) + '\n');
