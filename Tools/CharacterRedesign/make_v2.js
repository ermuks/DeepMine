// Round 2 of the Player miner redesign (experiment only: writes outside Assets).
// Makes two rigs that share the same tools, grip points and strike tips, so the harness compares them fairly:
//   B  = round-1 proposal B unchanged (its parts are copied from the round-1 output), with the shared tools.
//   Bp = "B+": B torso and legs, 8+8 dot arms, restored overalls, attached original backpack, sleeves in the
//        orange/yellow family, far limbs from palette steps (no brightness multiply), separate fist and grip hands,
//        eyes moved one dot toward the facing (3/4).
// usage: node Tools/CharacterRedesign/make_v2.js
const fs = require('fs');
const path = require('path');
const root = path.resolve(__dirname, '../..');
const { readPNG, writePNG, newImg } = require(path.join(root, 'Tools/CharacterArt/png.js'));
const out = path.join(root, 'Logs/Overhaul_v5/rig_redesign/v2/art');
const v1 = path.join(root, 'Logs/Overhaul_v5/rig_redesign/art/B');
const src = path.join(root, 'Assets/DeepMinePrototype/Art/Characters/Player');
const DOT = 3;
const NL = String.fromCharCode(10);

// Palette of the current Player art.
const C = {
  a: '23212b', b: '26394a', c: 'e39325', d: '3c5a73', e: 'ffcb3b', f: '577d98', g: '84a2b4', h: 'ffe36e',
  i: '2c2934', j: 'b87940', k: 'e4aa63', l: '83503a', m: '54333a', s1: '949fae', s2: 'd1d9db', s3: '48424b'
};
function rgb(hex) { return [parseInt(hex.slice(0, 2), 16), parseInt(hex.slice(2, 4), 16), parseInt(hex.slice(4, 6), 16)]; }
function hex(r, g, b) { return [r, g, b].map(x => x.toString(16).padStart(2, '0')).join(''); }

// ------------------------------------------------------------------ dot canvas
function grid(w, h) { return { w, h, px: new Array(w * h).fill(null) }; }
function set(g, x, y, col) { if (x >= 0 && y >= 0 && x < g.w && y < g.h) { g.px[y * g.w + x] = col; } }
function get(g, x, y) { return x >= 0 && y >= 0 && x < g.w && y < g.h ? g.px[y * g.w + x] : null; }
function outline(g) {
  const o = g.px.slice();
  for (let y = 0; y < g.h; y++) {
    for (let x = 0; x < g.w; x++) {
      if (get(g, x, y) === null) { continue; }
      if (get(g, x - 1, y) === null || get(g, x + 1, y) === null || get(g, x, y - 1) === null || get(g, x, y + 1) === null) { o[y * g.w + x] = C.a; }
    }
  }
  g.px = o;
}
function toImg(g) {
  const im = newImg(g.w * DOT, g.h * DOT);
  for (let y = 0; y < g.h; y++) {
    for (let x = 0; x < g.w; x++) {
      const col = get(g, x, y);
      if (col === null) { continue; }
      const v = rgb(col);
      for (let dy = 0; dy < DOT; dy++) {
        for (let dx = 0; dx < DOT; dx++) {
          const o = ((y * DOT + dy) * im.w + x * DOT + dx) * 4;
          im.d[o] = v[0]; im.d[o + 1] = v[1]; im.d[o + 2] = v[2]; im.d[o + 3] = 255;
        }
      }
    }
  }
  return im;
}
// Far-side colours are the next darker step of the same palette ramp, never a multiplied colour.
const FAR_STEP = { [C.k]: C.j, [C.j]: C.l, [C.l]: C.m, [C.h]: C.e, [C.e]: C.c, [C.c]: C.j, [C.g]: C.f, [C.f]: C.d, [C.d]: C.b, [C.b]: C.a };
function remapImg(im, map) {
  const o = newImg(im.w, im.h);
  for (let i = 0; i < im.d.length; i += 4) {
    const k = hex(im.d[i], im.d[i + 1], im.d[i + 2]);
    const to = im.d[i + 3] > 0 && map[k] ? rgb(map[k]) : [im.d[i], im.d[i + 1], im.d[i + 2]];
    o.d[i] = to[0]; o.d[i + 1] = to[1]; o.d[i + 2] = to[2]; o.d[i + 3] = im.d[i + 3];
  }
  return o;
}

// ------------------------------------------------------------------ limbs (capsule hanging down from its joint)
function capsule(len, wid, fill, shade, light) {
  const r = wid / 2;
  const m = 1;
  const w = wid + 2 * m;
  const h = Math.ceil(len + wid) + 2 * m;
  const g = grid(w, h);
  const cx = m + r;
  const top = m + r;
  for (let y = 0; y < h; y++) {
    for (let x = 0; x < w; x++) {
      const px = x + 0.5;
      const py = y + 0.5;
      const sy = Math.max(top, Math.min(top + len, py));
      if ((px - cx) * (px - cx) + (py - sy) * (py - sy) <= r * r + 0.15) { set(g, x, y, fill); }
    }
  }
  for (let y = 0; y < h; y++) {
    let x0 = -1;
    let x1 = -1;
    for (let x = 0; x < w; x++) { if (get(g, x, y) !== null) { if (x0 < 0) { x0 = x; } x1 = x; } }
    if (x0 < 0) { continue; }
    if (x1 - x0 >= 3) { set(g, x1 - 1, y, shade); }
    if (light && x1 - x0 >= 4) { set(g, x0 + 1, y, light); }
  }
  outline(g);
  return { g, pivot: [cx * DOT, (h - top) * DOT] };
}

// ------------------------------------------------------------------ B+ torso: the current overalls in 3/4
function torsoBp(H, W) {
  const m = 1;
  const g = grid(W + 2 * m, H + 2 * m);
  for (let y = 0; y < H; y++) {
    const cut = y === 0 ? 3 : (y === 1 ? 1 : (y === H - 1 ? 2 : 0));
    for (let x = cut; x < W - cut; x++) { set(g, m + x, m + y, C.d); }
  }
  // Turned side (back) in shadow, front edge catching light.
  for (let y = 1; y < H - 1; y++) { set(g, m + 1, m + y, C.b); set(g, m + 2, m + y, C.b); set(g, m + W - 2, m + y, C.f); }
  // Dark shirt band at the top, like the current torso.
  for (let y = 1; y < 4; y++) { for (let x = 3; x < W - 2; x++) { set(g, m + x, m + y, C.b); } }
  // Bib shifted toward the facing; its lower band lighter, as in the current art.
  const bibTop = 6;
  const bibL = 8;
  const bibR = W - 3;
  for (let y = bibTop; y < H - 2; y++) { for (let x = bibL; x < bibR; x++) { set(g, m + x, m + y, C.f); } }
  for (let x = bibL; x < bibR; x++) { set(g, m + x, m + H - 4, C.g); set(g, m + x, m + H - 3, C.g); }
  // Straps: the near one two dots wide with a highlight, the far one foreshortened to one dot.
  for (let y = 1; y < bibTop; y++) {
    set(g, m + bibR - 2, m + y, C.e); set(g, m + bibR - 1, m + y, C.c);
    set(g, m + bibL, m + y, C.c);
  }
  // Buckles at the strap ends and the yellow pocket bar in the middle of the bib.
  set(g, m + bibR - 2, m + bibTop, C.h); set(g, m + bibR - 1, m + bibTop, C.h); set(g, m + bibL, m + bibTop, C.e);
  const mid = Math.round((bibL + bibR) / 2);
  for (let x = mid - 2; x <= mid; x++) { set(g, m + x, m + bibTop + 2, C.h); set(g, m + x, m + bibTop + 3, C.e); }
  // Backpack shoulder strap running down the turned side, so the pack reads as worn.
  for (let y = 1; y < 10; y++) { set(g, m + 3, m + y, C.l); }
  set(g, m + 3, m + 10, C.j);
  // Belt line.
  for (let x = 3; x < W - 2; x++) { set(g, m + x, m + H - 2, C.b); }
  outline(g);
  return g;
}
function torsoBackBp(H, W) {
  const m = 1;
  const g = grid(W + 2 * m, H + 2 * m);
  for (let y = 0; y < H; y++) {
    const cut = y === 0 ? 3 : (y === 1 ? 1 : (y === H - 1 ? 2 : 0));
    for (let x = cut; x < W - cut; x++) { set(g, m + x, m + y, C.d); }
  }
  for (let y = 1; y < H - 1; y++) { set(g, m + 1, m + y, C.b); set(g, m + W - 2, m + y, C.b); }
  const top = 2;
  const bot = Math.round(H * 0.62);
  for (let y = top; y <= bot; y++) {
    const t = (y - top) / (bot - top);
    const xl = Math.round(3 + t * (W / 2 - 4));
    const xr = Math.round(W - 4 - t * (W / 2 - 4));
    set(g, m + xl, m + y, C.c); set(g, m + xl + 1, m + y, C.e);
    set(g, m + xr, m + y, C.c); set(g, m + xr - 1, m + y, C.e);
  }
  for (let x = 3; x < W - 2; x++) { set(g, m + x, m + H - 2, C.b); }
  outline(g);
  return g;
}

// ------------------------------------------------------------------ hands
// Fist (empty hand): a 7-dot glove, smaller than the current 9-dot fist so two hands on a handle stay apart.
function fist(fill, light, shade) {
  const g = grid(9, 9);
  for (let y = 1; y < 8; y++) {
    for (let x = 1; x < 8; x++) {
      const cx = x - 4;
      const cy = y - 4;
      if (cx * cx + cy * cy <= 11) { set(g, x, y, fill); }
    }
  }
  for (let x = 3; x < 6; x++) { set(g, x, 2, light); }
  set(g, 2, 3, light);
  for (let y = 4; y < 7; y++) { set(g, 6, y, shade); }
  set(g, 4, 5, shade);
  outline(g);
  return g;
}
// Grip hand, drawn with the handle along +x through its middle: 5 dots along the handle, 7 across, with the
// finger wrap as a dark seam. The pivot is the grip point (middle of the hand on the handle line).
function gripHand(fill, light, shade) {
  const g = grid(8, 9);
  for (let y = 1; y < 8; y++) {
    for (let x = 1; x < 7; x++) {
      const corner = (y === 1 || y === 7) && (x === 1 || x === 6);
      if (!corner) { set(g, x, y, fill); }
    }
  }
  // Thumb knuckle on top, light along the top edge, finger seams across the handle, shade below.
  set(g, 3, 0, fill); set(g, 4, 0, fill);
  for (let x = 2; x < 6; x++) { set(g, x, 2, light); }
  for (let y = 3; y < 7; y++) { set(g, 3, y, shade); set(g, 5, y, shade); }
  for (let x = 2; x < 6; x++) { set(g, x, 7, shade); }
  outline(g);
  return g;
}

// ------------------------------------------------------------------ tools
function line(g, x0, y0, x1, y1, col, w) {
  const n = Math.ceil(Math.max(Math.abs(x1 - x0), Math.abs(y1 - y0)) * 2) + 1;
  for (let i = 0; i <= n; i++) {
    const x = x0 + (x1 - x0) * i / n;
    const y = y0 + (y1 - y0) * i / n;
    for (let dy = 0; dy < w; dy++) { for (let dx = 0; dx < w; dx++) { set(g, Math.round(x - (w - 1) / 2) + dx, Math.round(y - (w - 1) / 2) + dy, col); } }
  }
}
// Shovel along +x (handle end at the left): D grip, wooden shaft, steel blade shaded like the pickaxe head.
function shovel() {
  const g = grid(34, 11);
  const cy = 5;
  // Shaft 4 dots tall so 2 dots of wood stay inside the outline, like the pickaxe handle.
  for (let x = 4; x < 22; x++) { set(g, x, cy - 1, C.k); set(g, x, cy, C.k); set(g, x, cy + 1, C.j); set(g, x, cy + 2, C.j); }
  // D grip: a solid wooden ring around the hand opening.
  for (let y = cy - 3; y <= cy + 4; y++) { set(g, 0, y, C.j); set(g, 1, y, C.k); set(g, 2, y, C.j); }
  for (let x = 0; x <= 4; x++) { set(g, x, cy - 3, C.k); set(g, x, cy - 2, C.k); set(g, x, cy + 3, C.j); set(g, x, cy + 4, C.l); }
  // Socket.
  for (let y = cy - 1; y <= cy + 2; y++) { set(g, 21, y, C.s3); set(g, 22, y, C.s1); }
  // Blade: light top edge, mid steel, dark lower edge, pointed tip.
  for (let x = 23; x < 32; x++) {
    const half = x < 30 ? 4 : (x === 30 ? 3 : 2);
    for (let y = cy - half + 1; y <= cy + half; y++) { set(g, x, y, C.s1); }
    set(g, x, cy - half + 1, C.s2);
    set(g, x, cy + half, C.s3);
  }
  for (let x = 24; x < 29; x++) { set(g, x, cy - 1, C.s2); }
  outline(g);
  return { g, end: [1.5, cy + 1] };
}

// Handle analysis on the real pixels: walk from the handle end along the axis while the pixel is wood or outline.
const WOOD = new Set([C.j, C.k, C.l, C.m, C.a]);
const METAL = new Set([C.s1, C.s2, C.s3]);
function pix(im, x, y) {
  const xi = Math.floor(x);
  const yi = Math.floor(y);
  if (xi < 0 || yi < 0 || xi >= im.w || yi >= im.h) { return null; }
  const o = (yi * im.w + xi) * 4;
  if (im.d[o + 3] === 0) { return null; }
  return hex(im.d[o], im.d[o + 1], im.d[o + 2]);
}
// Pivot and points are in art px from the bottom-left (Unity sprite space); the image rows run top-down.
function analyseTool(im, pivot, axisDeg, endInset, spacing, tipMode) {
  const ax = Math.cos(axisDeg * Math.PI / 180);
  const ay = Math.sin(axisDeg * Math.PI / 180);
  let len = 0;
  for (let s = 0; s < 400; s += 0.5) {
    const c = pix(im, pivot[0] + ax * s, im.h - (pivot[1] + ay * s));
    if (c !== null && METAL.has(c)) { break; }
    if (c !== null && WOOD.has(c)) { len = s; }
  }
  // Tip: the metal pixel furthest along the strike direction (clockwise of the handle for the pickaxe,
  // straight along the handle for the shovel).
  const dir = tipMode === 'cw' ? [ay, -ax] : [ax, ay];
  let best = -1e9;
  let tip = [0, 0];
  for (let y = 0; y < im.h; y++) {
    for (let x = 0; x < im.w; x++) {
      const c = pix(im, x + 0.5, y + 0.5);
      if (c === null || !METAL.has(c)) { continue; }
      const p = [x + 0.5 - pivot[0], im.h - (y + 0.5) - pivot[1]];
      const d = p[0] * dir[0] + p[1] * dir[1];
      if (d > best) { best = d; tip = p; }
    }
  }
  // Head (metal) centroid, for the tool-head visibility metric.
  let hx = 0; let hy = 0; let hn = 0;
  for (let y = 0; y < im.h; y++) {
    for (let x = 0; x < im.w; x++) {
      const c = pix(im, x + 0.5, y + 0.5);
      if (c !== null && METAL.has(c)) { hx += x + 0.5 - pivot[0]; hy += im.h - (y + 0.5) - pivot[1]; hn++; }
    }
  }
  return { len, endGrip: endInset, upGrip: endInset + spacing, tip, head: [hx / hn, hy / hn] };
}

// ------------------------------------------------------------------ helpers
function pivotOf(file) {
  const meta = fs.readFileSync(file + '.meta', 'utf8');
  const m = /spritePivot: \{x: ([\d.\-e]+), y: ([\d.\-e]+)\}/.exec(meta);
  return [parseFloat(m[1]), parseFloat(m[2])];
}
function fromSrc(dir, name, newName, map) {
  const file = path.join(src, name + '.png');
  let im = readPNG(file);
  if (map) { im = remapImg(im, map); }
  writePNG(path.join(dir, (newName || name) + '.png'), im);
  const pv = pivotOf(file);
  return { file: (newName || name) + '.png', pivot: [pv[0] * im.w, pv[1] * im.h], im };
}
function save(dir, name, g, pivotPx) {
  const im = toImg(g);
  writePNG(path.join(dir, name + '.png'), im);
  return { file: name + '.png', pivot: pivotPx, im };
}
// Eyes one dot toward the facing: move the cream eye pixels +3 px and fill where they were with the head colour
// found just outside each eye on the same row.
function headThreeQuarter(dir) {
  const file = path.join(src, 'Head.png');
  const im = readPNG(file);
  const o = newImg(im.w, im.h);
  o.d.set(im.d);
  const isEye = (x, y) => { const c = pix(im, x + 0.5, y + 0.5); if (!c) { return false; } const v = rgb(c); return v[0] > 220 && v[1] > 200 && v[2] > 150; };
  for (let y = 0; y < im.h; y++) {
    for (let x = 0; x < im.w; x++) {
      if (!isEye(x, y)) { continue; }
      let lx = x;
      while (lx > 0 && isEye(lx, y)) { lx--; }
      const s = (y * im.w + lx) * 4;
      const d = (y * im.w + x) * 4;
      o.d[d] = im.d[s]; o.d[d + 1] = im.d[s + 1]; o.d[d + 2] = im.d[s + 2];
    }
  }
  for (let y = 0; y < im.h; y++) {
    for (let x = 0; x < im.w; x++) {
      if (!isEye(x, y)) { continue; }
      const s = (y * im.w + x) * 4;
      const d = (y * im.w + x + DOT) * 4;
      o.d[d] = im.d[s]; o.d[d + 1] = im.d[s + 1]; o.d[d + 2] = im.d[s + 2]; o.d[d + 3] = 255;
    }
  }
  writePNG(path.join(dir, 'Head.png'), o);
  const pv = pivotOf(file);
  return { file: 'Head.png', pivot: [pv[0] * im.w, pv[1] * im.h], im: o };
}

// ------------------------------------------------------------------ shared tools (identical for B and Bp)
// Grip spacing: the grip hand is 6 dots (18 px) along the handle; 9 dots apart on the pickaxe leaves 3 dots (9 px)
// of handle showing, 11 dots on the shovel leaves 5 dots.
const GRIP = { Pickaxe: { inset: 9, spacing: 27 }, Shovel: { inset: 13.5, spacing: 33 } };
function writeTools(dir) {
  const tools = {};
  const pk = fromSrc(dir, 'Pickaxe');
  // Handle centre line fitted to the wood pixels of the rig pickaxe (principal axis): end (11.2, 10.8) px, 46.2 deg.
  pk.pivot = [11.2, 10.8];
  pk.axisDeg = 46.2;
  pk.tool = analyseTool(pk.im, pk.pivot, 46.2, GRIP.Pickaxe.inset, GRIP.Pickaxe.spacing, 'cw');
  tools.Pickaxe = pk;
  const sv = shovel();
  const sp = save(dir, 'Shovel', sv.g, [sv.end[0] * DOT, (sv.g.h - sv.end[1]) * DOT + 1.5]);
  sp.axisDeg = 0;
  sp.tool = analyseTool(sp.im, sp.pivot, 0, GRIP.Shovel.inset, GRIP.Shovel.spacing, 'axis');
  tools.Shovel = sp;
  return tools;
}

// ------------------------------------------------------------------ rigs
const R = {
  B: { upper: 7, fore: 7, thigh: 4, shin: 4, torsoH: 18, torsoW: 19 },
  Bp: { upper: 8, fore: 8, thigh: 4, shin: 4, torsoH: 18, torsoW: 19 }
};
for (const id of Object.keys(R)) {
  const p = R[id];
  const dir = path.join(out, id);
  fs.mkdirSync(dir, { recursive: true });
  const parts = {};
  const px = v => v * DOT;
  if (id === 'B') {
    // Round-1 B as it was: copy its parts and pivots from the round-1 rig.
    const lines = fs.readFileSync(path.join(v1, 'rig.txt'), 'utf8').split(NL);
    for (const l of lines) {
      const w = l.split(' ');
      if (w[0] !== 'part' || w[1] === 'Pickaxe' || w[1] === 'Shovel') { continue; }
      fs.copyFileSync(path.join(v1, w[2]), path.join(dir, w[2]));
      parts[w[1]] = { file: w[2], pivot: [parseFloat(w[3]), parseFloat(w[4])] };
    }
    // Round-1 hands are world-fixed fists; for the grip they stay fists (that is what B was).
    parts.NearGrip = parts.NearHand;
    parts.FarGrip = parts.FarHand;
  } else {
    for (const n of ['Helmet', 'AntennaFar', 'AntennaNear', 'Neck', 'Pelvis', 'NearBoot', 'HeadBack', 'HelmetBack', 'AntennaFarBack', 'BackpackBack', 'Backpack']) {
      parts[n] = fromSrc(dir, n);
    }
    parts.Head = headThreeQuarter(dir);
    parts.FarBoot = fromSrc(dir, 'NearBoot', 'FarBoot', FAR_STEP);
    // Sleeves: upper arm orange, forearm yellow (the current sleeve colours); far arm one palette step darker.
    const nu = capsule(p.upper, 6, C.c, C.l, C.e);
    const nf = capsule(p.fore, 5, C.e, C.c, C.h);
    const fu = capsule(p.upper, 6, C.j, C.l, C.c);
    const ff = capsule(p.fore, 5, C.c, C.j, C.e);
    parts.NearUpperArm = save(dir, 'NearUpperArm', nu.g, nu.pivot);
    parts.NearForearm = save(dir, 'NearForearm', nf.g, nf.pivot);
    parts.FarUpperArm = save(dir, 'FarUpperArm', fu.g, fu.pivot);
    parts.FarForearm = save(dir, 'FarForearm', ff.g, ff.pivot);
    const nth = capsule(p.thigh, 6, C.f, C.d, C.g);
    const nsh = capsule(p.shin, 6, C.d, C.b, C.f);
    const fth = capsule(p.thigh, 6, C.d, C.b, C.f);
    const fsh = capsule(p.shin, 6, C.b, C.a, C.d);
    parts.NearUpperLeg = save(dir, 'NearUpperLeg', nth.g, nth.pivot);
    parts.NearLowerLeg = save(dir, 'NearLowerLeg', nsh.g, nsh.pivot);
    parts.FarUpperLeg = save(dir, 'FarUpperLeg', fth.g, fth.pivot);
    parts.FarLowerLeg = save(dir, 'FarLowerLeg', fsh.g, fsh.pivot);
    parts.NearHand = save(dir, 'NearHand', fist(C.k, C.h, C.j), [4.5 * DOT, 4.5 * DOT]);
    parts.FarHand = save(dir, 'FarHand', fist(C.j, C.k, C.l), [4.5 * DOT, 4.5 * DOT]);
    parts.NearGrip = save(dir, 'NearGrip', gripHand(C.k, C.h, C.j), [4 * DOT, 4.5 * DOT]);
    parts.FarGrip = save(dir, 'FarGrip', gripHand(C.j, C.k, C.l), [4 * DOT, 4.5 * DOT]);
    parts.Torso = save(dir, 'Torso', torsoBp(p.torsoH, p.torsoW), [(1 + p.torsoW / 2) * DOT, 3 * DOT]);
    parts.TorsoBack = save(dir, 'TorsoBack', torsoBackBp(p.torsoH, p.torsoW), [(1 + p.torsoW / 2) * DOT, 3 * DOT]);
  }
  const tools = writeTools(dir);
  Object.assign(parts, tools);
  // ---------------------------------------------------------------- skeleton (art px, y up, x = facing)
  const ankle = 3;
  const hip = ankle + p.shin + p.thigh;
  const torsoTop = hip + p.torsoH - 2;
  const shoulderY = torsoTop - 5;
  const neckY = torsoTop - 3;
  const J = [];
  function j(name, parent, x, y, order, part) { J.push({ name, parent, pos: [x, y], order, part }); }
  j('Pelvis', 'Visual', 0, px(hip), 7, 'Pelvis');
  j('FarUpperLeg', 'Pelvis', px(-4), 0, 0, 'FarUpperLeg');
  j('FarLowerLeg', 'FarUpperLeg', 0, -px(p.thigh), 1, 'FarLowerLeg');
  j('FarBoot', 'FarLowerLeg', 0, -px(p.shin), 2, 'FarBoot');
  j('NearUpperLeg', 'Pelvis', px(4), 0, 4, 'NearUpperLeg');
  j('NearLowerLeg', 'NearUpperLeg', 0, -px(p.thigh), 5, 'NearLowerLeg');
  j('NearBoot', 'NearLowerLeg', 0, -px(p.shin), 6, 'NearBoot');
  j('Torso', 'Pelvis', 0, 0, 9, 'Torso');
  // B+: the original pack, pulled 2 dots into the back so it sits on the body (B keeps its round-1 place).
  j('Backpack', 'Torso', id === 'Bp' ? px(-9) : px(-11), px(shoulderY - hip - (id === 'Bp' ? 4 : 3)), 3, 'Backpack');
  // B+: far shoulder 2 dots further in (stronger 3/4 turn), so the far hand reaches the handle ahead of the body.
  j('FarUpperArm', 'Torso', id === 'Bp' ? px(-3) : px(-5), px(shoulderY - hip), 8, 'FarUpperArm');
  j('FarForearm', 'FarUpperArm', 0, -px(p.upper), 11, 'FarForearm');
  j('FarHand', 'FarForearm', 0, -px(p.fore), 12, 'FarHand');
  j('Neck', 'Torso', 0, px(neckY - hip), 10, 'Neck');
  j('Head', 'Neck', 0, px(2), 17, 'Head');
  j('Helmet', 'Head', 0, 57, 18, 'Helmet');
  j('AntennaFar', 'Helmet', -36, 36, 19, 'AntennaFar');
  j('AntennaNear', 'Helmet', 18, 39, 20, 'AntennaNear');
  j('NearUpperArm', 'Torso', px(7), px(shoulderY - hip), 14, 'NearUpperArm');
  j('NearForearm', 'NearUpperArm', 0, -px(p.upper), 15, 'NearForearm');
  j('NearHand', 'NearForearm', 0, -px(p.fore), 16, 'NearHand');
  j('Tool', 'Visual', 0, 0, 13, 'Pickaxe');
  const L = [];
  for (const n of Object.keys(parts)) {
    const q = parts[n];
    L.push(['part', n, q.file, q.pivot[0], q.pivot[1], q.axisDeg || 0].join(' '));
  }
  for (const n of Object.keys(tools)) {
    const t = tools[n].tool;
    L.push(['tool', n, t.len.toFixed(2), t.endGrip, t.upGrip, t.tip[0].toFixed(2), t.tip[1].toFixed(2), t.head[0].toFixed(2), t.head[1].toFixed(2)].join(' '));
  }
  for (const q of J) { L.push(['joint', q.name, q.parent, q.pos[0], q.pos[1], q.order, q.part].join(' ')); }
  L.push(['len', px(p.upper), px(p.fore), px(p.thigh), px(p.shin)].join(' '));
  L.push(['height', px(ankle), px(hip), px(shoulderY), px(torsoTop), px(neckY + 2) + 57 + 60].join(' '));
  fs.writeFileSync(path.join(dir, 'rig.txt'), L.join(NL) + NL);
  console.log(id, 'hip', px(hip), 'shoulder', px(shoulderY), 'helmetTop', px(neckY + 2) + 57 + 60, 'reach', px(p.upper + p.fore),
    'pick', JSON.stringify(tools.Pickaxe.tool), 'shovel', JSON.stringify(tools.Shovel.tool));
}
