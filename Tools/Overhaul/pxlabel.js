// The "me" plate (HUD) against the diamond over my miner (world sprite), read back from captured PNGs (QA C14b, D3).
//   node pxlabel.js <dir> <scene>
// Per frame: the diamond = the largest part of its green (#6ccb8b) nearest the screen centre; the plate = the
// plate colour (#161c25) in a box 80 px either side and 60 px above the diamond. Reports the plate centre minus the
// diamond centre (x) and the gap from the plate's bottom to the diamond's top (y): both must hold still while the
// miner walks, whatever the canvas scale.
const fs = require('fs');
const path = require('path');
const { decode } = require('./pxstat.js');
function near(img, x, y, rgb, tol) {
  const o = (y * img.w + x) * 3;
  return Math.abs(img.d[o] - rgb[0]) <= tol && Math.abs(img.d[o + 1] - rgb[1]) <= tol && Math.abs(img.d[o + 2] - rgb[2]) <= tol;
}
function measure(file) {
  const img = decode(file);
  const G = [0x6c, 0xcb, 0x8b], PL = [0x16, 0x1c, 0x25];
  const W = img.w, H = img.h, seen = new Uint8Array(W * H);
  let best = null, bestD = 1e9;
  for (let s = 0; s < W * H; s++) {
    if (seen[s]) { continue; }
    const sx = s % W, sy = (s - sx) / W;
    if (!near(img, sx, sy, G, 6)) { continue; }
    const st = [s]; seen[s] = 1; const b = { n: 0, x0: sx, x1: sx, y0: sy, y1: sy };
    while (st.length) {
      const c = st.pop(), cx = c % W, cy = (c - cx) / W;
      b.n++; b.x0 = Math.min(b.x0, cx); b.x1 = Math.max(b.x1, cx); b.y0 = Math.min(b.y0, cy); b.y1 = Math.max(b.y1, cy);
      for (const q of [cx > 0 ? c - 1 : -1, cx < W - 1 ? c + 1 : -1, cy > 0 ? c - W : -1, cy < H - 1 ? c + W : -1]) {
        if (q < 0 || seen[q]) { continue; }
        const qx = q % W, qy = (q - qx) / W;
        if (!near(img, qx, qy, G, 6)) { continue; }
        seen[q] = 1; st.push(q);
      }
    }
    if (b.n < 8 || b.n > 4000) { continue; }
    const d = Math.abs((b.x0 + b.x1) / 2 - W / 2) + Math.abs((b.y0 + b.y1) / 2 - H / 2);
    if (d < bestD) { bestD = d; best = b; }
  }
  if (!best) { return null; }
  const p = { n: 0, x0: 1e9, x1: -1, y0: 1e9, y1: -1 };
  const cx = Math.round((best.x0 + best.x1) / 2);
  for (let y = Math.max(0, best.y0 - 60); y < best.y0; y++) {
    for (let x = Math.max(0, cx - 80); x <= Math.min(W - 1, cx + 80); x++) {
      if (!near(img, x, y, PL, 2)) { continue; }
      p.n++; p.x0 = Math.min(p.x0, x); p.x1 = Math.max(p.x1, x); p.y0 = Math.min(p.y0, y); p.y1 = Math.max(p.y1, y);
    }
  }
  if (p.n < 20) { return { mark: best, plate: null }; }
  return { mark: best, plate: p };
}
const [dir, scene] = process.argv.slice(2);
const list = fs.readdirSync(dir).filter(f => f.startsWith(scene + '_') && /_\d{3}\.png$/.test(f)).sort();
const dx = {}, gap = {}, pw = {};
let frames = 0, withPlate = 0, markMoves = 0, prev = null, rel = [];
for (const f of list) {
  const m = measure(path.join(dir, f));
  frames++;
  if (!m || !m.plate) { rel.push(null); continue; }
  withPlate++;
  const a = (m.plate.x0 + m.plate.x1) / 2 - (m.mark.x0 + m.mark.x1) / 2, g = m.mark.y0 - m.plate.y1 - 1, w = m.plate.x1 - m.plate.x0 + 1;
  dx[a] = (dx[a] || 0) + 1; gap[g] = (gap[g] || 0) + 1; pw[w] = (pw[w] || 0) + 1;
  if (prev && (prev.x0 !== m.mark.x0 || prev.y0 !== m.mark.y0)) { markMoves++; }
  prev = m.mark;
  rel.push([a, g]);
}
let relSteps = 0;
for (let i = 1; i < rel.length; i++) {
  if (rel[i] && rel[i - 1] && (rel[i][0] !== rel[i - 1][0] || rel[i][1] !== rel[i - 1][1])) { relSteps++; }
}
const keys = o => Object.keys(o).map(Number);
const range = o => keys(o).length ? Math.max(...keys(o)) - Math.min(...keys(o)) : 0;
console.log(JSON.stringify({ dir: path.basename(dir), scene, frames, withPlate, markMoves, plateMinusMarkX: dx, gapY: gap, plateWidth: pw, rangeX: range(dx), rangeY: range(gap), relativeSteps: relSteps }));
