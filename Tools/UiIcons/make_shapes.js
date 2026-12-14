// usage: node Tools/UiIcons/make_shapes.js
// Draws the UI component masks (white, alpha = coverage) into Assets/DeepMinePrototype/Art/UIComponents and upserts their
// AssetCatalog.json entries (size and alphaZeroPixels must match the file or the batch setup reports an error).
// Run the batch setup afterwards (DeepMineSetup.RunBatch) so the atlas and DeepMineCatalog.asset pick them up.
const fs = require('fs');
const path = require('path');
const { writePNG, newImg } = require('../CharacterArt/png.js');

const ART = path.join(__dirname, '..', '..', 'Assets', 'DeepMinePrototype', 'Art');
const SS = 8; // sub-samples per axis: edges are coverage, not a hard pixel staircase

// Signed distance to a rounded box centred on (cx, cy) with half extents (hx, hy) and corner radius r.
function sdRoundBox(x, y, cx, cy, hx, hy, r) {
  const qx = Math.abs(x - cx) - (hx - r);
  const qy = Math.abs(y - cy) - (hy - r);
  const ox = Math.max(qx, 0), oy = Math.max(qy, 0);
  return Math.sqrt(ox * ox + oy * oy) + Math.min(Math.max(qx, qy), 0) - r;
}

// Distance to the segment a-b.
function sdSegment(x, y, ax, ay, bx, by) {
  const px = x - ax, py = y - ay, dx = bx - ax, dy = by - ay;
  const t = Math.max(0, Math.min(1, (px * dx + py * dy) / (dx * dx + dy * dy)));
  const ex = px - dx * t, ey = py - dy * t;
  return Math.sqrt(ex * ex + ey * ey);
}

// inside(x, y) -> true where the shape is; the pixel's alpha is the share of its sub-samples inside.
function coverage(w, h, inside) {
  const img = newImg(w, h);
  for (let y = 0; y < h; y++) {
    for (let x = 0; x < w; x++) {
      let n = 0;
      for (let j = 0; j < SS; j++) {
        for (let i = 0; i < SS; i++) {
          if (inside(x + (i + 0.5) / SS, y + (j + 0.5) / SS)) { n++; }
        }
      }
      put(img, x, y, n / (SS * SS));
    }
  }
  return img;
}

// alphaAt(x, y) -> 0..1 at the pixel centre (soft shapes that need no edge sampling).
function field(w, h, alphaAt) {
  const img = newImg(w, h);
  for (let y = 0; y < h; y++) {
    for (let x = 0; x < w; x++) { put(img, x, y, alphaAt(x + 0.5, y + 0.5)); }
  }
  return img;
}

function put(img, x, y, a) {
  const o = (y * img.w + x) * 4;
  img.d[o] = 255; img.d[o + 1] = 255; img.d[o + 2] = 255;
  img.d[o + 3] = Math.max(0, Math.min(255, Math.round(a * 255)));
}

function roundRect(size, r) {
  const c = size / 2;
  return coverage(size, size, (x, y) => sdRoundBox(x, y, c, c, c, c, r) <= 0);
}

// One pixel wide outline of the same rounded box (inner edge of the surface it is laid over).
function roundLine(size, r) {
  const c = size / 2;
  return coverage(size, size, (x, y) => { const d = sdRoundBox(x, y, c, c, c, c, r); return d <= 0 && d > -1; });
}

// The top left corner of a rounded box of radius r, r + 4 square: the r x r quarter is sliced off by a left and a top
// border of r (UiKit.Frame draws it at exactly r x r), and the 4 px beyond it keep bilinear sampling at its inner edges
// on the surface instead of on the atlas padding. line: its 1 px edge only.
function roundCorner(r, line) {
  const s = r + 4;
  return coverage(s, s, (x, y) => { const d = sdRoundBox(x, y, s, s, s, s, r); return line ? d <= 0 && d > -1 : d <= 0; });
}

function smooth(t) { t = Math.max(0, Math.min(1, t)); return t * t * (3 - 2 * t); }

// Drop shadow of a 12 px rounded surface: the box sits `margin` px inside the image and is blurred with a Gaussian.
function shadow(size, margin, r, sigma) {
  const c = size / 2, half = c - margin;
  const src = new Float64Array(size * size);
  for (let y = 0; y < size; y++) {
    for (let x = 0; x < size; x++) {
      let n = 0;
      for (let j = 0; j < 4; j++) { for (let i = 0; i < 4; i++) { if (sdRoundBox(x + (i + 0.5) / 4, y + (j + 0.5) / 4, c, c, half, half, r) <= 0) { n++; } } }
      src[y * size + x] = n / 16;
    }
  }
  const rad = Math.ceil(sigma * 3);
  const k = [];
  let sum = 0;
  for (let i = -rad; i <= rad; i++) { const v = Math.exp(-(i * i) / (2 * sigma * sigma)); k.push(v); sum += v; }
  const tmp = new Float64Array(size * size), out = new Float64Array(size * size);
  for (let y = 0; y < size; y++) {
    for (let x = 0; x < size; x++) {
      let v = 0;
      for (let i = -rad; i <= rad; i++) { const xx = x + i; if (xx >= 0 && xx < size) { v += src[y * size + xx] * k[i + rad]; } }
      tmp[y * size + x] = v / sum;
    }
  }
  for (let y = 0; y < size; y++) {
    for (let x = 0; x < size; x++) {
      let v = 0;
      for (let i = -rad; i <= rad; i++) { const yy = y + i; if (yy >= 0 && yy < size) { v += tmp[yy * size + x] * k[i + rad]; } }
      out[y * size + x] = v / sum;
    }
  }
  // The outermost ring is forced clear so the stretched edges of the 9-slice end in nothing.
  return field(size, size, (x, y) => {
    const edge = Math.min(x, y, size - x, size - y);
    return out[Math.floor(y) * size + Math.floor(x)] * smooth(edge / 3);
  });
}

// Hollow frame for the screen edge: `solid` px opaque, then fading to nothing over `soft` px towards the middle.
function edgeFrame(size, solid, soft) {
  return field(size, size, (x, y) => {
    const d = Math.min(x, y, size - x, size - y);
    return d <= solid ? 1 : 1 - smooth((d - solid) / soft);
  });
}

function strokes(size, width, segs) {
  return coverage(size, size, (x, y) => {
    for (const s of segs) { if (sdSegment(x, y, s[0], s[1], s[2], s[3]) <= width / 2) { return true; } }
    return false;
  });
}

// Padlock on a 48 grid, drawn heavy: it is shown at 12 px.
function lock() {
  return coverage(48, 48, (x, y) => {
    if (sdRoundBox(x, y, 24, 31, 15, 11, 4) <= 0) { return !(sdRoundBox(x, y, 24, 31, 2.6, 4.2, 2.4) <= 0); }
    const dx = x - 24, dy = y - 19;
    const ring = Math.sqrt(dx * dx + dy * dy);
    if (y <= 19) { return ring <= 11 && ring >= 6; }
    return y <= 24 && Math.abs(dx) <= 11 && Math.abs(dx) >= 6;
  });
}

// Outline `width` px thick of the same rounded box (the frame of a checkbox).
function roundRing(size, r, width) {
  const c = size / 2;
  return coverage(size, size, (x, y) => { const d = sdRoundBox(x, y, c, c, c, c, r); return d <= 0 && d > -width; });
}

// One helmeted miner on a 96 grid, in the manner of the icon set's crew glyphs: dome, brim, face, shoulders.
function miner() {
  return coverage(96, 96, (x, y) => {
    const dx = x - 48;
    if (y <= 35 && dx * dx + (y - 35) * (y - 35) <= 20 * 20) { return true; }
    if (sdRoundBox(x, y, 48, 38.5, 27, 4.5, 4.5) <= 0) { return true; }
    if (y >= 46 && dx * dx + (y - 43.5) * (y - 43.5) <= 16.5 * 16.5) { return true; }
    return y <= 90 && sdRoundBox(x, y, 48, 96, 27, 29, 22) <= 0;
  });
}

// Bookmark on a 48 grid: "keep this one".
function bookmark() {
  return coverage(48, 48, (x, y) => sdRoundBox(x, y, 24, 24, 11, 17, 3) <= 0 && y <= 41 - (11 - Math.abs(x - 24)) * 0.82);
}

// "No" sign on a 48 grid: a ring with a bar across it.
function ban() {
  return coverage(48, 48, (x, y) => {
    const d = Math.sqrt((x - 24) * (x - 24) + (y - 24) * (y - 24));
    if (d <= 17 && d >= 12) { return true; }
    return d <= 14 && sdSegment(x, y, 14, 14, 34, 34) <= 2.5;
  });
}

// ---- glyphs drawn after critique round 1 (96 grid like the icon set, strokes of 7-8 = 2 px at 24) ----

function box(x, y, x0, y0, x1, y1, r) {
  return sdRoundBox(x, y, (x0 + x1) / 2, (y0 + y1) / 2, (x1 - x0) / 2, (y1 - y0) / 2, r || 0) <= 0;
}

// A plain heart (the set's "heart" has a bolt in it and read as "energy").
function heart() {
  return coverage(96, 96, (x, y) => {
    const X = (x - 48) / 31, Y = -(y - 45) / 31;
    const a = X * X + Y * Y - 1;
    return a * a * a - X * X * Y * Y * Y <= 0;
  });
}

// Selling: a market stall (awning with a scalloped edge, two posts, a counter) with a coin on it.
function stall() {
  return coverage(96, 96, (x, y) => {
    if (box(x, y, 8, 10, 88, 34, 6)) { return true; }
    for (const cx of [21.3, 48, 74.7]) { if ((x - cx) * (x - cx) + (y - 34) * (y - 34) <= 13.3 * 13.3 && y >= 30) { return true; } }
    if (box(x, y, 12, 34, 20, 86, 0) || box(x, y, 76, 34, 84, 86, 0)) { return true; }
    if (box(x, y, 8, 80, 88, 88, 3)) { return true; }
    const d = Math.sqrt((x - 48) * (x - 48) + (y - 64) * (y - 64));
    return d <= 13 && !box(x, y, 45.5, 57, 50.5, 71, 2.5);
  });
}

// A lift: a cab with a door line hanging on its cable between two rails (the set's glyph read as a bin).
function liftCab() {
  return coverage(96, 96, (x, y) => {
    if (box(x, y, 12, 8, 20, 88, 3) || box(x, y, 76, 8, 84, 88, 3)) { return true; }
    if (box(x, y, 44.5, 8, 51.5, 36, 0)) { return true; }
    const d = sdRoundBox(x, y, 48, 58, 19, 22, 6);
    if (d <= 0 && d > -8) { return true; }
    return d <= 0 && Math.abs(x - 48) <= 3;
  });
}

// Building: a tower crane (mast, jib with its counterweight, a brace, a hook on its line, a base).
function crane() {
  return coverage(96, 96, (x, y) => {
    if (box(x, y, 28, 18, 38, 84, 0)) { return true; }
    if (box(x, y, 8, 14, 90, 24, 3)) { return true; }
    if (box(x, y, 8, 14, 22, 38, 3)) { return true; }
    if (sdSegment(x, y, 38, 44, 64, 24) <= 3.6) { return true; }
    if (box(x, y, 69, 24, 75, 52, 0)) { return true; }
    if (box(x, y, 62, 50, 82, 66, 4)) { return true; }
    return box(x, y, 14, 80, 52, 88, 3);
  });
}

// Facilities: a factory (saw-tooth roof, chimney, three windows).
function factory() {
  return coverage(96, 96, (x, y) => {
    if (box(x, y, 22, 60, 32, 72, 1) || box(x, y, 43, 60, 53, 72, 1) || box(x, y, 64, 60, 74, 72, 1)) { return false; }
    if (box(x, y, 10, 48, 86, 88, 3)) { return true; }
    if (box(x, y, 68, 10, 80, 50, 2)) { return true; }
    for (const x0 of [10, 34]) { if (x >= x0 && x <= x0 + 24 && y <= 50 && y >= 28 + (x - x0) * 22 / 24) { return true; } }
    return false;
  });
}

// A team: a pennant on a pole.
function pennant() {
  return coverage(96, 96, (x, y) => {
    if (box(x, y, 18, 8, 27, 90, 3)) { return true; }
    return x >= 27 && x <= 84 && y >= 12 + (x - 27) * 19 / 57 && y <= 50 - (x - 27) * 19 / 57;
  });
}

// A mouse in three parts so the tutorial can light the button it asks for: outline with the button split, and each button filled.
function mouseBody(wheel) {
  return coverage(96, 96, (x, y) => {
    const d = sdRoundBox(x, y, 48, 50, 24, 36, 24);
    if (d <= 0 && d > -7.5) { return true; }
    if (wheel) { return box(x, y, 42.5, 20, 53.5, 44, 5.5); }
    if (d <= 0 && Math.abs(y - 46) <= 3.5) { return true; }
    return d <= 0 && y <= 46 && Math.abs(x - 48) <= 3.5;
  });
}

function mouseFill(right) {
  return coverage(96, 96, (x, y) => sdRoundBox(x, y, 48, 50, 24, 36, 24) <= 0 && y <= 46 && (right ? x >= 48 : x <= 48));
}

// The "DEEP MINE" wordmark as pixel art: 5 x 7 letters of 7 px cells in the helmet's yellows, a darker side below and a dark edge around.
function wordmark() {
  const font = {
    D: ['11110', '10001', '10001', '10001', '10001', '10001', '11110'],
    E: ['11111', '10000', '10000', '11110', '10000', '10000', '11111'],
    P: ['11110', '10001', '10001', '11110', '10000', '10000', '10000'],
    M: ['10001', '11011', '10101', '10101', '10001', '10001', '10001'],
    I: ['11111', '00100', '00100', '00100', '00100', '00100', '11111'],
    N: ['10001', '11001', '10101', '10011', '10001', '10001', '10001'],
  };
  const cell = 7, edge = 3, depth = 5, w = 360, h = 72;
  const face = new Uint8Array(w * h);
  let penX = edge;
  for (const ch of 'DEEP MINE') {
    if (ch === ' ') { penX += 3 * cell; continue; }
    const rows = font[ch];
    for (let r = 0; r < 7; r++) {
      for (let c = 0; c < 5; c++) {
        if (rows[r][c] !== '1') { continue; }
        for (let yy = 0; yy < cell; yy++) { for (let xx = 0; xx < cell; xx++) { face[(edge + r * cell + yy) * w + penX + c * cell + xx] = r + 1; } }
      }
    }
    penX += 6 * cell;
  }
  const at = (x, y) => (x < 0 || y < 0 || x >= w || y >= h) ? 0 : face[y * w + x];
  const solid = (x, y) => { if (at(x, y)) { return true; } for (let k = 1; k <= depth; k++) { if (at(x, y - k)) { return true; } } return false; };
  const img = newImg(w, h);
  const set = (x, y, rgb, a) => { const o = (y * w + x) * 4; img.d[o] = rgb >> 16; img.d[o + 1] = (rgb >> 8) & 255; img.d[o + 2] = rgb & 255; img.d[o + 3] = a; };
  for (let y = 0; y < h; y++) {
    for (let x = 0; x < w; x++) {
      const row = at(x, y);
      if (row) {
        // Lit from above: a light top row and top edge, the helmet's yellow, a deeper foot.
        const lit = !at(x, y - 1);
        set(x, y, lit ? 0xFFF1B8 : (row <= 2 ? 0xFFDD7A : (row <= 5 ? 0xF0B43C : 0xD9952B)), 255);
      } else if (solid(x, y)) {
        set(x, y, 0x8A5A1C, 255);
      } else {
        let near = false;
        for (let dy = -edge; dy <= edge && !near; dy++) { for (let dx = -edge; dx <= edge && !near; dx++) { if (dx * dx + dy * dy <= edge * edge + 1 && solid(x + dx, y + dy)) { near = true; } } }
        set(x, y, 0x0B0E13, near ? 255 : 0);
      }
    }
  }
  return img;
}

const SHAPES = [
  { file: 'Heart.png', img: heart(), border: 0, group: 'UIIcon' },
  { file: 'Sell.png', img: stall(), border: 0, group: 'UIIcon' },
  { file: 'Lift.png', img: liftCab(), border: 0, group: 'UIIcon' },
  { file: 'Crane.png', img: crane(), border: 0, group: 'UIIcon' },
  { file: 'Facility.png', img: factory(), border: 0, group: 'UIIcon' },
  { file: 'Team.png', img: pennant(), border: 0, group: 'UIIcon' },
  { file: 'MouseBody.png', img: mouseBody(false), border: 0, group: 'UIIcon' },
  { file: 'MouseWheel.png', img: mouseBody(true), border: 0, group: 'UIIcon' },
  { file: 'MouseFillLeft.png', img: mouseFill(false), border: 0, group: 'UIIcon' },
  { file: 'MouseFillRight.png', img: mouseFill(true), border: 0, group: 'UIIcon' },
  { file: 'Diamond.png', img: coverage(48, 48, (x, y) => Math.abs(x - 24) + Math.abs(y - 24) <= 21), border: 0, group: 'UIIcon' },
  { file: 'Wordmark.png', img: wordmark(), border: 0, group: 'UIIcon', filter: 'Point' },
  // The inverse of R8: laid over a picture (the map) in the sheet's colour, it cuts the picture's corners round.
  { file: 'R8Cut.png', img: coverage(24, 24, (x, y) => sdRoundBox(x, y, 12, 12, 12, 12, 8) > 0), border: 9 },
  { file: 'R4.png', img: roundRect(16, 4), border: 5 },
  { file: 'R8.png', img: roundRect(24, 8), border: 9 },
  { file: 'R12.png', img: roundRect(32, 12), border: 13 },
  { file: 'R4Ring.png', img: roundRing(16, 4, 2), border: 5 },
  { file: 'R8Line.png', img: roundLine(24, 8), border: 9 },
  { file: 'R12Line.png', img: roundLine(32, 12), border: 13 },
  // Critique round 4 (F1): the corners of UiKit.Frame, so that no two of its pieces overlap (borders left, bottom, right, top).
  { file: 'Q8.png', img: roundCorner(8, false), borders: [8, 0, 0, 8] },
  { file: 'Q12.png', img: roundCorner(12, false), borders: [12, 0, 0, 12] },
  { file: 'Q8Line.png', img: roundCorner(8, true), borders: [8, 0, 0, 8] },
  { file: 'Q12Line.png', img: roundCorner(12, true), borders: [12, 0, 0, 12] },
  { file: 'Circle.png', img: coverage(64, 64, (x, y) => (x - 32) * (x - 32) + (y - 32) * (y - 32) <= 32 * 32), border: 0 },
  { file: 'Shadow12.png', img: shadow(96, 24, 12, 8), border: 44 },
  // 5 px in all (2 solid, 3 fading inwards): the first 11 px band read as a window border on unlit rock.
  { file: 'EdgeFrame.png', img: edgeFrame(48, 2, 3), border: 12 },
  { file: 'Dash.png', img: coverage(12, 4, (x, y) => x < 8), border: 0 },
  // Critique round 2: the pulse that shows a tutorial step's target (a 2 px ring, drawn 1:1 at 56 px before it swells),
  // and the 6 px step dots of the tutorial card as whole pixels in an 8 px image (the 64 px circle shrunk to 6 px read
  // as 4 px).
  // The faint 1 px edge of the 44 px marker bubble over a building: it keeps its round shape on the night sky.
  { file: 'Ring44.png', img: coverage(44, 44, (x, y) => { const d = Math.hypot(x - 22, y - 22); return d <= 22 && d >= 21; }), border: 0, group: 'UIIcon' },
  { file: 'Ring56.png', img: coverage(56, 56, (x, y) => { const d = Math.hypot(x - 28, y - 28); return d <= 28 && d >= 26; }), border: 0, group: 'UIIcon' },
  // Critique round 3 (C5): the tutorial pulse round a marker's name plate alone (40) and round bubble and plate (88).
  { file: 'Ring40.png', img: coverage(40, 40, (x, y) => { const d = Math.hypot(x - 20, y - 20); return d <= 20 && d >= 18; }), border: 0, group: 'UIIcon' },
  { file: 'Ring88.png', img: coverage(88, 88, (x, y) => { const d = Math.hypot(x - 44, y - 44); return d <= 44 && d >= 42; }), border: 0, group: 'UIIcon' },
  { file: 'Dot6.png', img: coverage(8, 8, (x, y) => { const dx = Math.abs(x - 4), dy = Math.abs(y - 4); return dx < 3 && dy < 3 && !(dx > 2 && dy > 2); }), border: 0, group: 'UIIcon', filter: 'Point' },
  // Stand-ins for glyphs the old icon set never had; UiKit.Ic falls back to them until UI/Icons/<name>.png exists.
  { file: 'Lock.png', img: lock(), border: 0, group: 'UIIcon' },
  { file: 'Close.png', img: strokes(48, 5, [[13, 13, 35, 35], [35, 13, 13, 35]]), border: 0, group: 'UIIcon' },
  { file: 'Check.png', img: strokes(48, 5.5, [[11, 25, 20, 34], [20, 34, 37, 14]]), border: 0, group: 'UIIcon' },
  { file: 'ChevronDown.png', img: strokes(48, 5, [[13, 19, 24, 30], [24, 30, 35, 19]]), border: 0, group: 'UIIcon' },
  // Glyphs the icon set has no drawing for (UiKit.Ic: miner, hold, reject, swap, fit).
  { file: 'Fit.png', img: strokes(48, 5, [[11, 19, 11, 11], [11, 11, 19, 11], [29, 11, 37, 11], [37, 11, 37, 19], [37, 29, 37, 37], [37, 37, 29, 37], [19, 37, 11, 37], [11, 37, 11, 29]]), border: 0, group: 'UIIcon' },
  { file: 'Miner.png', img: miner(), border: 0, group: 'UIIcon' },
  { file: 'Hold.png', img: bookmark(), border: 0, group: 'UIIcon' },
  { file: 'Reject.png', img: ban(), border: 0, group: 'UIIcon' },
  { file: 'Swap.png', img: strokes(48, 5, [[9, 17, 37, 17], [30, 10, 37, 17], [37, 17, 30, 24], [11, 31, 39, 31], [18, 24, 11, 31], [11, 31, 18, 38]]), border: 0, group: 'UIIcon' },
];

function main() {
  const catalogFile = path.join(ART, 'AssetCatalog.json');
  const raw = fs.readFileSync(catalogFile, 'utf8');
  const catalog = JSON.parse(raw);
  for (const s of SHAPES) {
    const rel = 'UIComponents/' + s.file;
    writePNG(path.join(ART, rel), s.img);
    let zero = 0, max = 0;
    for (let i = 3; i < s.img.d.length; i += 4) { if (s.img.d[i] === 0) { zero++; } if (s.img.d[i] > max) { max = s.img.d[i]; } }
    if (zero === 0) { throw new Error(rel + ' has no fully clear pixel: the setup would reject it'); }
    const w = s.img.w, h = s.img.h;
    const entry = {
      path: rel, kind: 'Sprite', pixelsPerUnit: 100, filterMode: s.filter || 'Bilinear', compression: 'None', mipmaps: true, size: [w, h],
      pivotPixelsTopLeft: [w / 2, h / 2], pivotNormalizedUnity: [0.5, 0.5], group: s.group || 'UISlicedMask', alphaZeroPixels: zero, alphaMax: max,
    };
    if (s.borders) { entry.borderPixelsUnity = s.borders; } else if (s.border > 0) { entry.borderPixelsUnity = [s.border, s.border, s.border, s.border]; }
    const at = catalog.assets.findIndex(e => e.path === rel);
    if (at >= 0) { catalog.assets[at] = entry; } else { catalog.assets.push(entry); }
    console.log(rel + '  ' + w + 'x' + h + '  border ' + (s.borders ? s.borders.join(',') : s.border) + '  alpha0 ' + zero);
  }
  fs.writeFileSync(catalogFile, JSON.stringify(catalog, null, 2) + (raw.endsWith('\n') ? '\n' : ''));
}

if (require.main === module) { main(); }
