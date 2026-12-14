// Deep Mine - World Polish v1: builds the runtime sprites from the untouched master PNGs.
//
//   node Tools/WorldPolish/derive.js            (run from the project root)
//
// Masters (ArtSource/WorldPolish_v1, never edited, never in the build) are large generated images. The game draws
// world art at 1 px = 1 cm with Point filtering, so each facility is cropped to its body, reduced with an
// alpha-weighted box filter to its size in the world and written to Assets/DeepMinePrototype/Art/WorldPolish.
// Background bands keep their soft edges and go to Art/Backdrops. Art/AssetCatalog.json gets one entry per file
// (size, pivot, alpha count); after that run Tools > Deep Mine > Setup Prototype (or DeepMineSetup.RunBatch).
'use strict';
const fs = require('fs');
const path = require('path');
const zlib = require('zlib');

const ROOT = path.resolve(__dirname, '..', '..');
const SRC = path.join(ROOT, 'ArtSource', 'WorldPolish_v1');
const ART = path.join(ROOT, 'Assets', 'DeepMinePrototype', 'Art');

// crop: master pixels, top-left origin. out: runtime pixels (= centimetres for facilities).
// anchor: master pixel that becomes the sprite pivot (where the thing stands, top-left origin).
// alpha: 'hard' = every pixel fully opaque or fully clear (matches the existing Point-filtered pixel art),
//        'soft' = keep the antialiased edge (backgrounds, drawn smooth and far away).
// dot: the facility is redrawn on a grid of DOT x DOT cm squares, so every facility has the same pixel size on
//      screen whatever the dot size of its master was (they ranged from 3 cm to 6.5 cm). Sizes must be multiples of DOT.
// The lift platform is the exception: its hand rail is thinner than a 4 cm square and broke into dashes, so it is
// drawn on 2 cm squares, the size the miners standing on it are drawn with.
const DOT = 4;
const ASSETS = [
  { src: 'Art/Facilities/HQ_SaleCamp.png', out: 'WorldPolish/HQ_SaleCamp.png', crop: [284, 177, 1206, 575], size: [560, 268], anchor: [887, 748], alpha: 'hard', group: 'Facility', dot: DOT, decor: 'saleSign' },
  { src: 'Art/Facilities/UpgradeTerminal.png', out: 'WorldPolish/UpgradeTerminal.png', crop: [217, 213, 995, 752], size: [180, 136], anchor: [715, 962], alpha: 'hard', group: 'Facility', dot: DOT, decor: 'upgradeScreen' },
  { src: 'Art/Facilities/UndergroundOutpost.png', out: 'WorldPolish/UndergroundOutpost.png', crop: [360, 191, 816, 653], size: [276, 220], anchor: [768, 841], alpha: 'hard', group: 'Facility', dot: DOT },
  { src: 'Art/Facilities/LiftPlatform_Open.png', out: 'WorldPolish/LiftPlatform_Open.png', crop: [141, 400, 1890, 255], size: [320, 44], anchor: [1086, 545], alpha: 'hard', group: 'Facility', dot: DOT / 2 },
  { src: 'Art/Facilities/WorkLamp.png', out: 'WorldPolish/WorkLamp.png', crop: [162, 295, 560, 1211], size: [60, 132], anchor: [298, 1503], alpha: 'hard', group: 'Facility', dot: DOT },
  { src: 'Art/Backgrounds/Cloud_Soft.png', out: 'WorldPolish/Cloud_Soft.png', crop: [806, 294, 560, 137], size: [224, 55], anchor: [1086, 362], alpha: 'hard', group: 'Environment' },
  { src: 'Art/Backgrounds/Mountains_Far.png', out: 'Backdrops/Mountains_Far.png', crop: [18, 512, 2136, 184], size: [1068, 92], anchor: [1086, 694], alpha: 'soft', group: 'Backdrop', smooth: true },
  { src: 'Art/Backgrounds/Forest_Mid.png', out: 'Backdrops/Forest_Mid.png', crop: [22, 484, 2128, 212], size: [1064, 106], anchor: [1086, 694], alpha: 'soft', group: 'Backdrop', smooth: true },
];

// ---------------------------------------------------------------- PNG (8-bit RGB/RGBA, non-interlaced)

function crc32(buf) {
  let c, crc = ~0;
  for (let n = 0; n < buf.length; n++) {
    c = (crc ^ buf[n]) & 0xff;
    for (let k = 0; k < 8; k++) { c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1; }
    crc = (crc >>> 8) ^ c;
  }
  return ~crc >>> 0;
}

function decodePng(file) {
  const d = fs.readFileSync(file);
  let p = 8, w = 0, h = 0, depth = 0, type = 0, interlace = 0;
  const idat = [];
  while (p < d.length) {
    const len = d.readUInt32BE(p);
    const tag = d.toString('latin1', p + 4, p + 8);
    const body = d.subarray(p + 8, p + 8 + len);
    if (tag === 'IHDR') { w = body.readUInt32BE(0); h = body.readUInt32BE(4); depth = body[8]; type = body[9]; interlace = body[12]; }
    if (tag === 'IDAT') { idat.push(body); }
    p += 12 + len;
  }
  if (depth !== 8 || (type !== 6 && type !== 2) || interlace !== 0) { throw new Error('unsupported PNG format in ' + file + ' (depth ' + depth + ', type ' + type + ')'); }
  const bpp = type === 6 ? 4 : 3;
  const raw = zlib.inflateSync(Buffer.concat(idat));
  const stride = w * bpp;
  const px = Buffer.alloc(w * h * 4);
  let prev = Buffer.alloc(stride);
  for (let y = 0; y < h; y++) {
    const f = raw[y * (stride + 1)];
    const line = Buffer.from(raw.subarray(y * (stride + 1) + 1, (y + 1) * (stride + 1)));
    for (let i = 0; i < stride; i++) {
      const a = i >= bpp ? line[i - bpp] : 0, b = prev[i], c = i >= bpp ? prev[i - bpp] : 0;
      let v = line[i];
      if (f === 1) { v += a; } else if (f === 2) { v += b; } else if (f === 3) { v += (a + b) >> 1; } else if (f === 4) {
        const pa = Math.abs(b - c), pb = Math.abs(a - c), pc = Math.abs(a + b - 2 * c);
        v += pa <= pb && pa <= pc ? a : (pb <= pc ? b : c);
      }
      line[i] = v & 0xff;
    }
    for (let x = 0; x < w; x++) {
      px[(y * w + x) * 4] = line[x * bpp];
      px[(y * w + x) * 4 + 1] = line[x * bpp + 1];
      px[(y * w + x) * 4 + 2] = line[x * bpp + 2];
      px[(y * w + x) * 4 + 3] = bpp === 4 ? line[x * bpp + 3] : 255;
    }
    prev = line;
  }
  return { w, h, px };
}

function encodePng(img) {
  const raw = Buffer.alloc((img.w * 4 + 1) * img.h);
  for (let y = 0; y < img.h; y++) {
    img.px.copy(raw, y * (img.w * 4 + 1) + 1, y * img.w * 4, (y + 1) * img.w * 4);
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
  ihdr.writeUInt32BE(img.w, 0); ihdr.writeUInt32BE(img.h, 4); ihdr[8] = 8; ihdr[9] = 6;
  return Buffer.concat([Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]), chunk('IHDR', ihdr), chunk('IDAT', zlib.deflateSync(raw, { level: 9 })), chunk('IEND', Buffer.alloc(0))]);
}

// ---------------------------------------------------------------- resize

/** Alpha-weighted box filter of a crop: colours never pick up the (invisible) colour of clear pixels. */
function reduce(src, crop, size, alphaMode) {
  const [cx, cy, cw, ch] = crop;
  const [ow, oh] = size;
  const out = { w: ow, h: oh, px: Buffer.alloc(ow * oh * 4) };
  const sx = cw / ow, sy = ch / oh;
  for (let y = 0; y < oh; y++) {
    const y0 = cy + y * sy, y1 = cy + (y + 1) * sy;
    for (let x = 0; x < ow; x++) {
      const x0 = cx + x * sx, x1 = cx + (x + 1) * sx;
      let r = 0, g = 0, b = 0, a = 0, area = 0;
      for (let yy = Math.floor(y0); yy < Math.ceil(y1); yy++) {
        const wy = Math.min(yy + 1, y1) - Math.max(yy, y0);
        for (let xx = Math.floor(x0); xx < Math.ceil(x1); xx++) {
          const wgt = wy * (Math.min(xx + 1, x1) - Math.max(xx, x0));
          area += wgt;
          if (xx < 0 || yy < 0 || xx >= src.w || yy >= src.h) { continue; }
          const i = (yy * src.w + xx) * 4;
          const al = src.px[i + 3] * wgt;
          r += src.px[i] * al; g += src.px[i + 1] * al; b += src.px[i + 2] * al; a += al;
        }
      }
      const o = (y * ow + x) * 4;
      let alpha = a / area;
      if (alphaMode === 'hard') { alpha = alpha >= 128 ? 255 : 0; } else if (alpha < 6) { alpha = 0; }
      if (alpha > 0 && a > 0) {
        out.px[o] = Math.round(r / a); out.px[o + 1] = Math.round(g / a); out.px[o + 2] = Math.round(b / a); out.px[o + 3] = Math.round(alpha);
      }
    }
  }
  return out;
}

/**
 * Redraws a crop as pixel art on a coarser grid: size/dot squares, each filled with the colour most of its master
 * pixels have (not their average, which would turn outlines into in-between greys), then every square written as
 * dot x dot runtime pixels. A square less than half covered is left clear.
 */
function redraw(src, crop, size, dot) {
  const [cx, cy, cw, ch] = crop;
  const gw = size[0] / dot, gh = size[1] / dot;
  if (gw !== Math.floor(gw) || gh !== Math.floor(gh)) { throw new Error('size ' + size.join('x') + ' is not a multiple of the dot size ' + dot); }
  const out = { w: size[0], h: size[1], px: Buffer.alloc(size[0] * size[1] * 4) };
  const sx = cw / gw, sy = ch / gh;
  for (let gy = 0; gy < gh; gy++) {
    for (let gx = 0; gx < gw; gx++) {
      const x0 = Math.round(cx + gx * sx), x1 = Math.round(cx + (gx + 1) * sx), y0 = Math.round(cy + gy * sy), y1 = Math.round(cy + (gy + 1) * sy);
      const bins = new Map();
      let opaque = 0, total = 0;
      for (let yy = y0; yy < y1; yy++) {
        for (let xx = x0; xx < x1; xx++) {
          total++;
          if (xx < 0 || yy < 0 || xx >= src.w || yy >= src.h) { continue; }
          const i = (yy * src.w + xx) * 4;
          if (src.px[i + 3] < 128) { continue; }
          opaque++;
          const key = ((src.px[i] >> 4) << 8) | ((src.px[i + 1] >> 4) << 4) | (src.px[i + 2] >> 4);
          let b = bins.get(key);
          if (!b) { b = [0, 0, 0, 0]; bins.set(key, b); }
          b[0]++; b[1] += src.px[i]; b[2] += src.px[i + 1]; b[3] += src.px[i + 2];
        }
      }
      if (opaque * 2 < total) { continue; }
      let best = null, second = null;
      for (const b of bins.values()) {
        if (!best || b[0] > best[0]) { second = best; best = b; } else if (!second || b[0] > second[0]) { second = b; }
      }
      // A square that two colours share almost evenly takes the darker one: an outline that falls across the grid
      // then stays a continuous line instead of breaking up square by square.
      if (second && second[0] >= best[0] * 0.6 && (second[1] + second[2] + second[3]) / second[0] < (best[1] + best[2] + best[3]) / best[0]) { best = second; }
      const r = Math.round(best[1] / best[0]), g = Math.round(best[2] / best[0]), bl = Math.round(best[3] / best[0]);
      for (let yy = 0; yy < dot; yy++) {
        for (let xx = 0; xx < dot; xx++) {
          const o = ((gy * dot + yy) * out.w + gx * dot + xx) * 4;
          out.px[o] = r; out.px[o + 1] = g; out.px[o + 2] = bl; out.px[o + 3] = 255;
        }
      }
    }
  }
  return out;
}

// ---------------------------------------------------------------- role signs
// The masters do not say what a building is for. Two small pieces of pixel art are painted onto the redrawn sprites, on
// the same DOT grid and with the buildings' own colours, so a first-time player can tell them apart at a glance:
// a hanging board with a gold coin over the sale bay of the camp (ore is SOLD here), and an anvil on the screen of the
// terminal (things are UPGRADED here: the glyph of the 강화 button). A wrench read as 'repair', an up arrow as 'lift'.
const INK = [22, 29, 38], WOOD = [181, 128, 72], GOLD = [245, 196, 66], GOLD_HI = [255, 226, 138], GOLD_LO = [214, 160, 44], GOLD_INK = [168, 106, 18];
const SCREEN = [24, 65, 67], GLYPH = [252, 242, 214];

function paintDots(img, px, py, rows, palette) {
  for (let r = 0; r < rows.length; r++) {
    for (let c = 0; c < rows[r].length; c++) {
      const col = palette[rows[r][c]];
      if (!col) { continue; }
      for (let yy = 0; yy < DOT; yy++) {
        for (let xx = 0; xx < DOT; xx++) {
          const x = px + c * DOT + xx, y = py + r * DOT + yy;
          if (x < 0 || y < 0 || x >= img.w || y >= img.h) { continue; }
          const o = (y * img.w + x) * 4;
          img.px[o] = col[0]; img.px[o + 1] = col[1]; img.px[o + 2] = col[2]; img.px[o + 3] = 255;
        }
      }
    }
  }
}

const DECOR = {
  saleSign(img) {
    paintDots(img, 384, 88, [
      '...O......O...',
      'OOOOOOOOOOOOOO',
      'OwwwwwwwwwwwwO',
      'OwwwwOOOOwwwwO',
      'OwwwOGGggOwwwO',
      'OwwOGGgdggOwwO',
      'OwwOGggdggOwwO',
      'OwwOgggdgsOwwO',
      'OwwOgggdssOwwO',
      'OwwwOggssOwwwO',
      'OwwwwOOOOwwwwO',
      'OwwwwwwwwwwwwO',
      'OOOOOOOOOOOOOO',
    ], { O: INK, w: WOOD, G: GOLD_HI, g: GOLD, s: GOLD_LO, d: GOLD_INK });
  },
  upgradeScreen(img) {
    // Wipe the old glyph (the only cream pixels inside the screen), then draw the anvil.
    for (let y = 44; y < 88; y++) {
      for (let x = 32; x < 112; x++) {
        const o = (y * img.w + x) * 4;
        if (img.px[o] > 200 && img.px[o + 1] > 200 && img.px[o + 2] > 150) { img.px[o] = SCREEN[0]; img.px[o + 1] = SCREEN[1]; img.px[o + 2] = SCREEN[2]; }
      }
    }
    // The anvil of the upgrade glyph (the marker over the station and the rail's 강화 button show the same thing):
    // the up arrow read as "lift / go up" (critique round 2, W2).
    paintDots(img, 44, 52, [
      '..###########',
      '#############',
      '.############',
      '....#######..',
      '......###....',
      '....#######..',
      '..##########.',
    ], { '#': GLYPH });
  },
};

/** Removes specks: opaque pixels of a hard-alpha sprite that are not connected to a body of at least minPixels. */
function dropSpecks(img, minPixels) {
  const seen = new Uint8Array(img.w * img.h);
  let removed = 0;
  for (let s = 0; s < seen.length; s++) {
    if (seen[s] || img.px[s * 4 + 3] === 0) { continue; }
    const stack = [s], body = [];
    seen[s] = 1;
    while (stack.length) {
      const i = stack.pop();
      body.push(i);
      const x = i % img.w, y = (i - x) / img.w;
      const nb = [x > 0 ? i - 1 : -1, x < img.w - 1 ? i + 1 : -1, y > 0 ? i - img.w : -1, y < img.h - 1 ? i + img.w : -1];
      for (const n of nb) {
        if (n >= 0 && !seen[n] && img.px[n * 4 + 3] !== 0) { seen[n] = 1; stack.push(n); }
      }
    }
    if (body.length < minPixels) {
      for (const i of body) { img.px.fill(0, i * 4, i * 4 + 4); removed++; }
    }
  }
  return removed;
}

// ---------------------------------------------------------------- run

function main() {
const catalogFile = path.join(ART, 'AssetCatalog.json');
const catalog = JSON.parse(fs.readFileSync(catalogFile, 'utf8'));
const report = [];
for (const a of ASSETS) {
  const src = decodePng(path.join(SRC, a.src));
  const img = a.dot ? redraw(src, a.crop, a.size, a.dot) : reduce(src, a.crop, a.size, a.alpha);
  const specks = a.alpha === 'hard' ? dropSpecks(img, a.dot ? 3 * a.dot * a.dot : 12) : 0;
  if (a.decor) { DECOR[a.decor](img); }
  let zero = 0, max = 0;
  for (let i = 3; i < img.px.length; i += 4) { if (img.px[i] === 0) { zero++; } if (img.px[i] > max) { max = img.px[i]; } }
  const outFile = path.join(ART, a.out);
  fs.mkdirSync(path.dirname(outFile), { recursive: true });
  fs.writeFileSync(outFile, encodePng(img));
  const px = (a.anchor[0] - a.crop[0]) * a.size[0] / a.crop[2];
  const py = (a.anchor[1] - a.crop[1]) * a.size[1] / a.crop[3];
  const entry = {
    path: a.out, kind: 'Sprite', size: a.size, pixelsPerUnit: 100, filterMode: a.smooth ? 'Bilinear' : 'Point', compression: 'None', mipmaps: !!a.smooth,
    pivotPixelsTopLeft: [Math.round(px), Math.round(py)],
    pivotNormalizedUnity: [Number((px / a.size[0]).toFixed(6)), Number((1 - py / a.size[1]).toFixed(6))],
    group: a.group, alphaZeroPixels: zero, alphaMax: max,
  };
  const at = catalog.assets.findIndex(e => e.path === a.out);
  if (at >= 0) { catalog.assets[at] = entry; } else { catalog.assets.push(entry); }
  report.push(a.out + '  ' + a.size.join('x') + '  from ' + a.crop[2] + 'x' + a.crop[3] + '  pivot ' + entry.pivotNormalizedUnity.join(',') + '  specks removed ' + specks);
}
fs.writeFileSync(catalogFile, JSON.stringify(catalog, null, 2) + '\n');
console.log(report.join('\n'));
}

if (require.main === module) { main(); }
module.exports = { decodePng, encodePng, reduce };
