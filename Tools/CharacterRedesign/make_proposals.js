// Character redesign proposals A/B/C for the Player miner (experiment only: writes outside Assets).
// Head, eyes, helmet, antennae, neck, pelvis, hands and boots are the current Player pictures, unchanged.
// Torso (3/4 front), arms, legs, backpack and the three tools are drawn here on the same 3 px dot grid.
// usage: node Tools/CharacterRedesign/make_proposals.js [outDir]
const fs = require('fs');
const path = require('path');
const root = path.resolve(__dirname, '../..');
const { readPNG, writePNG, newImg } = require(path.join(root, 'Tools/CharacterArt/png.js'));
const out = process.argv[2] || path.join(root, 'Logs/Overhaul_v5/rig_redesign/art');
const src = path.join(root, 'Assets/DeepMinePrototype/Art/Characters/Player');
const DOT = 3;

// Palette of the current Player art (sampled from its PNGs).
const C = {
  a: '23212b', b: '26394a', c: 'e39325', d: '3c5a73', e: 'ffcb3b', f: '577d98', g: '84a2b4', h: 'ffe36e',
  i: '2c2934', j: 'b87940', k: 'e4aa63', l: '83503a', m: '54333a', s1: '949fae', s2: 'd1d9db', s3: '48424b',
  r1: 'c8352e', r2: 'ff6a4d', r3: '7a1f22'
};
function rgb(hex) { return [parseInt(hex.slice(0, 2), 16), parseInt(hex.slice(2, 4), 16), parseInt(hex.slice(4, 6), 16)]; }
// The far side is one step darker, a depth cue so the two arms and legs read as two.
function darker(hex, k) { const v = rgb(hex); return v.map(x => Math.round(x * k).toString(16).padStart(2, '0')).join(''); }

// ------------------------------------------------------------------ dot canvas
function grid(w, h) { return { w, h, px: new Array(w * h).fill(null) }; }
function set(g, x, y, col) { if (x >= 0 && y >= 0 && x < g.w && y < g.h) { g.px[y * g.w + x] = col; } }
function get(g, x, y) { return x >= 0 && y >= 0 && x < g.w && y < g.h ? g.px[y * g.w + x] : null; }
// Mask -> 1 dot outline where a filled dot touches an empty one (4-neighbour), like the current art.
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
function darkenImg(im, k) {
  const o = newImg(im.w, im.h);
  for (let i = 0; i < im.d.length; i += 4) {
    const isLine = im.d[i] === 0x23 && im.d[i + 1] === 0x21 && im.d[i + 2] === 0x2b;
    o.d[i] = isLine ? im.d[i] : Math.round(im.d[i] * k);
    o.d[i + 1] = isLine ? im.d[i + 1] : Math.round(im.d[i + 1] * k);
    o.d[i + 2] = isLine ? im.d[i + 2] : Math.round(im.d[i + 2] * k);
    o.d[i + 3] = im.d[i + 3];
  }
  return o;
}

// ------------------------------------------------------------------ limbs
// A capsule hanging straight down from its joint: the rounded cap reaches a radius past each joint, so the
// parts still overlap whatever angle the joint takes (no gap opens at the elbow or knee).
// Returns the picture and its pivot (the upper joint) in art pixels from the bottom-left, plus the lower joint.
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
  // Shading by column: light on the leading edge, shade on the trailing one.
  for (let y = 0; y < h; y++) {
    let x0 = -1;
    let x1 = -1;
    for (let x = 0; x < w; x++) { if (get(g, x, y) !== null) { if (x0 < 0) { x0 = x; } x1 = x; } }
    if (x0 < 0) { continue; }
    if (x1 - x0 >= 3) { set(g, x1 - 1, y, shade); }
    if (light && x1 - x0 >= 4) { set(g, x0 + 1, y, light); }
  }
  outline(g);
  return { g, pivot: [cx * DOT, (h - top) * DOT], child: [0, -len * DOT] };
}

// ------------------------------------------------------------------ torso, 3/4 front, facing right
function torso(H, W) {
  const m = 1;
  const g = grid(W + 2 * m, H + 2 * m);
  for (let y = 0; y < H; y++) {
    const cut = y === 0 ? 3 : (y === 1 ? 1 : (y === H - 1 ? 2 : 0));
    for (let x = cut; x < W - cut; x++) { set(g, m + x, m + y, C.d); }
  }
  // Turned side (the back) in shadow, chest light catching the front edge.
  for (let y = 1; y < H - 1; y++) {
    set(g, m + 1, m + y, C.b); set(g, m + 2, m + y, C.b);
    set(g, m + W - 2, m + y, C.f);
  }
  // Collar band.
  for (let x = 4; x < W - 3; x++) { set(g, m + x, m + 1, C.b); }
  // Bib of the overalls, shifted toward the front (3/4 view).
  const bibTop = Math.max(5, Math.round(H * 0.33));
  const bibL = Math.round(W * 0.36);
  const bibR = W - 3;
  for (let y = bibTop; y < H - 2; y++) {
    for (let x = bibL; x < bibR; x++) { set(g, m + x, m + y, C.f); }
  }
  for (let x = bibL + 1; x < bibR - 1; x++) { set(g, m + x, m + bibTop + 2, C.g); }
  // Straps: the near one full width, the far one narrowed by the turn.
  for (let y = 2; y < bibTop; y++) {
    set(g, m + bibR - 3, m + y, C.l);
    set(g, m + bibL, m + y, C.l);
  }
  set(g, m + bibR - 3, m + bibTop, C.h); set(g, m + bibL, m + bibTop, C.h);
  // Belt line.
  for (let x = 3; x < W - 2; x++) { set(g, m + x, m + H - 2, C.b); }
  outline(g);
  return g;
}
function torsoBack(H, W) {
  const m = 1;
  const g = grid(W + 2 * m, H + 2 * m);
  for (let y = 0; y < H; y++) {
    const cut = y === 0 ? 3 : (y === 1 ? 1 : (y === H - 1 ? 2 : 0));
    for (let x = cut; x < W - cut; x++) { set(g, m + x, m + y, C.d); }
  }
  for (let y = 1; y < H - 1; y++) { set(g, m + 1, m + y, C.b); set(g, m + W - 2, m + y, C.b); }
  // Crossed straps on the back.
  const top = 2;
  const bot = Math.round(H * 0.62);
  for (let y = top; y <= bot; y++) {
    const t = (y - top) / (bot - top);
    const xl = Math.round(3 + t * (W / 2 - 4));
    const xr = Math.round(W - 4 - t * (W / 2 - 4));
    set(g, m + xl, m + y, C.c); set(g, m + xl + 1, m + y, C.c);
    set(g, m + xr, m + y, C.c); set(g, m + xr - 1, m + y, C.c);
  }
  for (let x = 3; x < W - 2; x++) { set(g, m + x, m + H - 2, C.b); }
  outline(g);
  return g;
}
// A smaller pack that sits behind the back: it shows as a bump behind the far shoulder, never over the arm.
function backpack(w, h) {
  const m = 1;
  const g = grid(w + 2 * m, h + 2 * m);
  for (let y = 0; y < h; y++) {
    const cut = (y === 0 || y === h - 1) ? 1 : 0;
    for (let x = cut; x < w - cut; x++) { set(g, m + x, m + y, C.k); }
  }
  for (let y = 1; y < h - 1; y++) { set(g, m + 1, m + y, C.l); set(g, m + w - 2, m + y, C.j); }
  for (let x = 1; x < w - 1; x++) { set(g, m + x, m + 1, C.l); set(g, m + x, m + h - 2, C.l); }
  const fy = Math.round(h * 0.55);
  for (let x = 2; x < w - 2; x++) { set(g, m + x, m + fy, C.j); }
  set(g, m + Math.floor(w / 2), m + fy + 1, C.m);
  outline(g);
  return g;
}

// ------------------------------------------------------------------ tools, 3 px dots
// Each tool: picture, pivot = handle end (far-hand side), axis angle of the handle in the picture, grip spacing.
function line(g, x0, y0, x1, y1, col, w) {
  const n = Math.ceil(Math.max(Math.abs(x1 - x0), Math.abs(y1 - y0)) * 2) + 1;
  for (let i = 0; i <= n; i++) {
    const x = x0 + (x1 - x0) * i / n;
    const y = y0 + (y1 - y0) * i / n;
    for (let dy = 0; dy < w; dy++) { for (let dx = 0; dx < w; dx++) { set(g, Math.round(x - (w - 1) / 2) + dx, Math.round(y - (w - 1) / 2) + dy, col); } }
  }
}
// Shovel drawn along +x (handle end at left): D grip, shaft, blade.
function shovel() {
  const g = grid(33, 11);
  const cy = 5;
  for (let x = 4; x < 22; x++) { set(g, x, cy, C.j); set(g, x, cy + 1, C.l); }
  // D grip at the end.
  for (let y = cy - 2; y <= cy + 3; y++) { set(g, 1, y, C.j); }
  for (let x = 1; x <= 4; x++) { set(g, x, cy - 2, C.k); set(g, x, cy + 3, C.j); }
  // Blade.
  for (let x = 21; x < 31; x++) {
    const half = x < 23 ? 3 : (x < 29 ? 4 : 3);
    for (let y = cy - half + 1; y <= cy + half; y++) { set(g, x, y, C.s2); }
  }
  for (let x = 22; x < 30; x++) { set(g, x, cy + 4, C.s1); }
  for (let y = cy - 2; y <= cy + 3; y++) { set(g, 30, y, C.s1); }
  outline(g);
  // Handle end at dot (1.5, cy+0.5) from the top-left.
  return { g, end: [1.5, cy + 1], axisDeg: 0 };
}
function drill() {
  const g = grid(26, 13);
  // Body.
  for (let y = 2; y < 7; y++) { for (let x = 3; x < 15; x++) { set(g, x, y, C.c); } }
  for (let x = 4; x < 14; x++) { set(g, x, 3, C.e); }
  for (let x = 3; x < 15; x++) { set(g, x, 6, C.l); }
  // Pistol grip under the back of the body (near hand) and the side handle on top (far hand).
  for (let y = 7; y < 12; y++) { set(g, 4, y, C.s3); set(g, 5, y, C.s3); set(g, 6, y, C.i); }
  for (let y = 0; y < 2; y++) { for (let x = 9; x < 12; x++) { set(g, x, y, C.s3); } }
  // Chuck and bit.
  for (let y = 3; y < 6; y++) { for (let x = 15; x < 18; x++) { set(g, x, y, C.s1); } }
  for (let x = 18; x < 25; x++) { set(g, x, 4, C.s2); }
  set(g, 19, 3, C.s1); set(g, 21, 5, C.s1); set(g, 23, 3, C.s1);
  outline(g);
  return { g };
}
function sack() {
  const g = grid(17, 15);
  for (let y = 2; y < 14; y++) {
    const half = y < 4 ? 4 : 7;
    for (let x = 8 - half; x <= 8 + half; x++) { set(g, x, y, C.k); }
  }
  for (let x = 5; x <= 11; x++) { set(g, x, 1, C.j); set(g, x, 4, C.l); }
  for (let y = 5; y < 13; y++) { set(g, 14, y, C.j); }
  set(g, 6, 8, C.s1); set(g, 9, 9, C.s2); set(g, 8, 11, C.s1); set(g, 11, 7, C.s1);
  outline(g);
  return g;
}
function dynamite() {
  const g = grid(5, 9);
  for (let y = 2; y < 8; y++) { set(g, 1, y, C.r1); set(g, 2, y, C.r2); set(g, 3, y, C.r1); }
  set(g, 2, 1, C.h); set(g, 2, 0, C.e);
  outline(g);
  return g;
}

// ------------------------------------------------------------------ proposals
// Dots. arm/leg lengths are joint to joint; the fist centre sits on the end of the forearm (the current rig does the same).
const P = {
  A: { title: 'A keep proportions', upper: 5, fore: 5, thigh: 3, shin: 3, torsoH: 17, torsoW: 19, armW: 6, foreW: 5, legW: 6, pack: [11, 13], grip: { pickaxe: 7, shovel: 8, drill: 5 } },
  B: { title: 'B balanced', upper: 7, fore: 7, thigh: 4, shin: 4, torsoH: 18, torsoW: 19, armW: 6, foreW: 5, legW: 6, pack: [12, 14], grip: { pickaxe: 9, shovel: 10, drill: 5 } },
  C: { title: 'C work first', upper: 9, fore: 9, thigh: 5, shin: 5, torsoH: 20, torsoW: 19, armW: 6, foreW: 5, legW: 6, pack: [13, 15], grip: { pickaxe: 10, shovel: 12, drill: 5 } }
};

function pivotOf(file) {
  const meta = fs.readFileSync(file + '.meta', 'utf8');
  const m = /spritePivot: \{x: ([\d.\-e]+), y: ([\d.\-e]+)\}/.exec(meta);
  return [parseFloat(m[1]), parseFloat(m[2])];
}
function copyPart(dir, name, newName, k) {
  const file = path.join(src, name + '.png');
  let im = readPNG(file);
  if (k) { im = darkenImg(im, k); }
  writePNG(path.join(dir, (newName || name) + '.png'), im);
  const pv = pivotOf(file);
  return { file: (newName || name) + '.png', pivot: [pv[0] * im.w, pv[1] * im.h], size: [im.w, im.h] };
}
function savePart(dir, name, g, pivotPx) {
  const im = toImg(g);
  writePNG(path.join(dir, name + '.png'), im);
  return { file: name + '.png', pivot: pivotPx, size: [im.w, im.h] };
}
const FAR = 0.78;

for (const id of Object.keys(P)) {
  const p = P[id];
  const dir = path.join(out, id);
  fs.mkdirSync(dir, { recursive: true });
  const parts = {};
  for (const n of ['Head', 'Helmet', 'AntennaFar', 'AntennaNear', 'Neck', 'Pelvis', 'NearHand', 'NearBoot', 'HeadBack', 'HelmetBack', 'AntennaFarBack', 'BackpackBack']) {
    parts[n] = copyPart(dir, n);
  }
  parts.FarHand = copyPart(dir, 'NearHand', 'FarHand', FAR);
  parts.FarBoot = copyPart(dir, 'NearBoot', 'FarBoot', FAR);
  const up = capsule(p.upper, p.armW, C.c, C.l, C.e);
  // Forearm in the ant's own dark colour: it stands out on the blue overalls (a blue sleeve vanished on the chest).
  const fo = capsule(p.fore, p.foreW, C.i, C.a, C.s3);
  const th = capsule(p.thigh, p.legW, C.f, C.d, C.g);
  const sh = capsule(p.shin, p.legW, C.d, C.b, C.f);
  parts.NearUpperArm = savePart(dir, 'NearUpperArm', up.g, up.pivot);
  parts.NearForearm = savePart(dir, 'NearForearm', fo.g, fo.pivot);
  parts.NearUpperLeg = savePart(dir, 'NearUpperLeg', th.g, th.pivot);
  parts.NearLowerLeg = savePart(dir, 'NearLowerLeg', sh.g, sh.pivot);
  for (const n of ['UpperArm', 'Forearm', 'UpperLeg', 'LowerLeg']) {
    const im = darkenImg(readPNG(path.join(dir, 'Near' + n + '.png')), FAR);
    writePNG(path.join(dir, 'Far' + n + '.png'), im);
    parts['Far' + n] = { file: 'Far' + n + '.png', pivot: parts['Near' + n].pivot, size: parts['Near' + n].size };
  }
  const tg = torso(p.torsoH, p.torsoW);
  // Torso pivot = hip joint, 2 dots above the torso's bottom edge (plus the 1 dot margin).
  parts.Torso = savePart(dir, 'Torso', tg, [(1 + p.torsoW / 2) * DOT, 3 * DOT]);
  parts.TorsoBack = savePart(dir, 'TorsoBack', torsoBack(p.torsoH, p.torsoW), [(1 + p.torsoW / 2) * DOT, 3 * DOT]);
  const pk = backpack(p.pack[0], p.pack[1]);
  parts.Backpack = savePart(dir, 'Backpack', pk, [(1 + p.pack[0] / 2) * DOT, (1 + p.pack[1] / 2) * DOT]);
  // Tools.
  const pick = copyPart(dir, 'Pickaxe');
  // Handle end of the rig pickaxe: dot (3.5, 30.5) from the top-left of a 36x31 dot picture, axis 50 deg.
  pick.pivot = [3.5 * DOT, (31 - 30.5) * DOT];
  pick.axisDeg = 50;
  const shv = shovel();
  const shPart = savePart(dir, 'Shovel', shv.g, [shv.end[0] * DOT, (shv.g.h - shv.end[1]) * DOT]);
  shPart.axisDeg = 0;
  const dr = drill();
  // Drill pivot = pistol grip (near hand); side handle = far hand; the bit points along +x.
  const drPart = savePart(dir, 'Drill', dr.g, [5 * DOT, (13 - 10) * DOT]);
  drPart.axisDeg = 0;
  // Relative to the pivot, art px: the far hand supports the body from below, under the chuck (dot (13, 7.5)),
  // and the bit tip is at dot (25, 4.5) from the top-left.
  drPart.farGrip = [(13 - 5) * DOT, (10 - 7.5) * DOT];
  drPart.tip = [(25 - 5) * DOT, (10 - 4.5) * DOT];
  parts.Pickaxe = pick;
  parts.Shovel = shPart;
  parts.Drill = drPart;
  parts.Sack = savePart(dir, 'Sack', sack(), [8.5 * DOT, 7.5 * DOT]);
  parts.Dynamite = savePart(dir, 'Dynamite', dynamite(), [2.5 * DOT, 4.5 * DOT]);
  // Rear boots: the side boot is kept (a heel view is a later art task).
  // ---------------------------------------------------------------- skeleton (art px, y up, x = facing)
  const ankle = 3;
  const hip = ankle + p.shin + p.thigh;
  const torsoTop = hip + p.torsoH - 2;
  const shoulderY = torsoTop - 5;
  const neckY = torsoTop - 3;
  const px = v => v * DOT;
  const J = [];
  function j(name, parent, x, y, order, part) { J.push({ name, parent, pos: [x, y], order, part }); }
  // Sorting: legs and pack at the back, far upper arm behind the torso, far forearm and hand in front of it
  // (they cross the chest when reaching forward), tool between the hands, every arm below the head.
  j('Pelvis', 'Visual', 0, px(hip), 7, 'Pelvis');
  j('FarUpperLeg', 'Pelvis', px(-4), 0, 0, 'FarUpperLeg');
  j('FarLowerLeg', 'FarUpperLeg', 0, -px(p.thigh), 1, 'FarLowerLeg');
  j('FarBoot', 'FarLowerLeg', 0, -px(p.shin), 2, 'FarBoot');
  j('NearUpperLeg', 'Pelvis', px(4), 0, 4, 'NearUpperLeg');
  j('NearLowerLeg', 'NearUpperLeg', 0, -px(p.thigh), 5, 'NearLowerLeg');
  j('NearBoot', 'NearLowerLeg', 0, -px(p.shin), 6, 'NearBoot');
  j('Torso', 'Pelvis', 0, 0, 9, 'Torso');
  j('Backpack', 'Torso', px(-11), px(shoulderY - hip - 3), 3, 'Backpack');
  // 3/4 front: the far shoulder sits nearer the middle than the near one (the chest is turned toward the facing).
  j('FarUpperArm', 'Torso', px(-5), px(shoulderY - hip), 8, 'FarUpperArm');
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
  // Ladder (seen from behind): pack over the back, both arms over the pack, head and helmet backs on top.
  const back = {
    Torso: { part: 'TorsoBack', order: 9 }, Backpack: { part: 'BackpackBack', order: 12, pos: [0, px(shoulderY - hip - 2)] },
    Head: { part: 'HeadBack', order: 17 }, Helmet: { part: 'HelmetBack', order: 18 }, AntennaFar: { part: 'AntennaFarBack', order: 19 },
    FarUpperArm: { order: 13 }, FarForearm: { order: 14 }, FarHand: { order: 15 }, NearUpperArm: { order: 13 }, NearForearm: { order: 14 }, NearHand: { order: 15 },
    FarUpperLeg: { order: 4 }, FarLowerLeg: { order: 5 }, FarBoot: { order: 6 }
  };
  const rig = {
    id, title: p.title, dot: DOT, dims: p, parts, joints: J, back,
    lengths: { upper: px(p.upper), fore: px(p.fore), thigh: px(p.thigh), shin: px(p.shin) },
    grip: { pickaxe: px(p.grip.pickaxe), shovel: px(p.grip.shovel), drill: px(p.grip.drill) },
    heights: { ankle: px(ankle), hip: px(hip), shoulder: px(shoulderY), torsoTop: px(torsoTop), helmetTop: px(neckY + 2) + 57 + 60 }
  };
  fs.writeFileSync(path.join(dir, 'rig.json'), JSON.stringify(rig, null, 1));
  // The same in lines, for the Unity test harness (no JSON dictionaries there).
  const L = [];
  for (const n of Object.keys(parts)) {
    const q = parts[n];
    L.push(['part', n, q.file, q.pivot[0], q.pivot[1], q.axisDeg || 0, (q.farGrip || [0, 0])[0], (q.farGrip || [0, 0])[1], (q.tip || [0, 0])[0], (q.tip || [0, 0])[1]].join(' '));
  }
  for (const q of J) { L.push(['joint', q.name, q.parent, q.pos[0], q.pos[1], q.order, q.part].join(' ')); }
  for (const n of Object.keys(back)) {
    const q = back[n];
    L.push(['back', n, q.part || '-', q.order, q.pos ? q.pos[0] : 'x', q.pos ? q.pos[1] : 'x'].join(' '));
  }
  L.push(['len', rig.lengths.upper, rig.lengths.fore, rig.lengths.thigh, rig.lengths.shin].join(' '));
  L.push(['grip', rig.grip.pickaxe, rig.grip.shovel, rig.grip.drill].join(' '));
  L.push(['height', rig.heights.ankle, rig.heights.hip, rig.heights.shoulder, rig.heights.torsoTop, rig.heights.helmetTop].join(' '));
  fs.writeFileSync(path.join(dir, 'rig.txt'), L.join(String.fromCharCode(10)) + String.fromCharCode(10));
  console.log(id, 'hip', px(hip), 'shoulder', px(shoulderY), 'helmetTop', rig.heights.helmetTop, 'reach', px(p.upper + p.fore));
}
