// Picture-based checks for the pixel review (critique X2): positions and shapes read back from captured PNGs, not from the
// numbers the code wrote. Uses pxstat.js for PNG decoding. PXTOL=n ignores per-channel differences of n or less.
//   node pxiso.js track <dir> <scene>              isolated scenes (flat magenta background): the body's box per frame,
//                                                  its screen motion, whether its shape changed, the mark over its head
//   node pxiso.js still <dir> <scene> x y w h      camera still: share of pixels that change between consecutive frames
//   node pxiso.js dirdiff <dirA> <dirB>            same-named PNGs: how many differ and by how many pixels
//   node pxiso.js pan <dir> <scene> x y w h mx my  camera pan: best whole-pixel shift per frame pair (|dx| <= mx, |dy| <= my)
//                                                  and the share of the region that still differs after it
//   node pxiso.js crowd <dir> <scene> [minPx]     isolated crowd, camera still: each character matched to itself in the
//                                                  next frame; how often its outline or pixels change (critique X1)
//   node pxiso.js flicker <dir> <scene> [minPx]   isolated crowd, camera still: pixels that go A, B, A over three frames
//                                                  on a character aligned on its feet (shimmer, QA X1 fix round 1);
//                                                  smooth motion changes pixels one way, shimmer flips them back
const fs = require('fs');
const path = require('path');
const { decode, px, same } = require('./pxstat.js');

const BG = 0xff00ff;
function isBg(c) {
  const r = (c >> 16) & 255, g = (c >> 8) & 255, b = c & 255;
  return Math.abs(r - 255) <= 24 && g <= 24 && Math.abs(b - 255) <= 24;
}
function frames(dir, scene) {
  return fs.readdirSync(dir).filter(f => f.startsWith(scene + '_') && /_\d{3}\.png$/.test(f) && f.slice(scene.length + 1, -4).length === 3).sort();
}
// The HUD's "show interface" hint sits in the top right corner of every capture: never part of the world.
// A few pixels of interface also sit in the bottom left corner.
function hudCorner(img, x, y) { return (x >= img.w - 220 && y < 100) || (x < 24 && y >= img.h - 24); }

function parts(img, minPx) {
  // Every connected foreground part of at least minPx pixels, with its box.
  const W = img.w, H = img.h, lab = new Int32Array(W * H).fill(-1), stack = new Int32Array(W * H);
  const out = [];
  let id = 0;
  for (let s = 0; s < W * H; s++) {
    if (lab[s] !== -1) { continue; }
    const sx = s % W, sy = (s - sx) / W;
    if (hudCorner(img, sx, sy) || isBg(px(img, sx, sy))) { lab[s] = -2; continue; }
    const p = { n: 0, x0: sx, x1: sx, y0: sy, y1: sy };
    let top = 0; stack[top++] = s; lab[s] = id;
    while (top > 0) {
      const c = stack[--top], cx = c % W, cy = (c - cx) / W;
      p.n++; if (cx < p.x0) { p.x0 = cx; } if (cx > p.x1) { p.x1 = cx; } if (cy < p.y0) { p.y0 = cy; } if (cy > p.y1) { p.y1 = cy; }
      const nb = [cx > 0 ? c - 1 : -1, cx < W - 1 ? c + 1 : -1, cy > 0 ? c - W : -1, cy < H - 1 ? c + W : -1];
      for (const q of nb) {
        if (q < 0 || lab[q] !== -1) { continue; }
        const qx = q % W, qy = (q - qx) / W;
        if (hudCorner(img, qx, qy) || isBg(px(img, qx, qy))) { lab[q] = -2; continue; }
        lab[q] = id; stack[top++] = q;
      }
    }
    id++;
    if (p.n >= minPx) { out.push(p); }
  }
  return out;
}

function crowd(dir, scene, minPx) {
  // Characters are matched to the nearest part of the previous frame (feet centre within 12 px). For each match: did
  // the box size change, and how many pixels differ inside the box once both crops are aligned on their feet centre.
  const list = frames(dir, scene);
  let prev = null, prevImg = null, pairs = 0, sizeChanged = 0, heightChanged = 0, anyChanged = 0, changedPx = 0, areaPx = 0, chars = 0, moved = 0;
  for (const f of list) {
    const img = decode(path.join(dir, f));
    const cur = parts(img, minPx);
    chars += cur.length;
    if (prev) {
      for (const c of cur) {
        const fx = (c.x0 + c.x1) / 2, fy = c.y1;
        let best = null, bd = 1e9;
        for (const p of prev) { const d = Math.abs((p.x0 + p.x1) / 2 - fx) + Math.abs(p.y1 - fy); if (d < bd) { bd = d; best = p; } }
        if (!best || bd > 12) { continue; }
        pairs++;
        const w = c.x1 - c.x0 + 1, h = c.y1 - c.y0 + 1, pw = best.x1 - best.x0 + 1, ph = best.y1 - best.y0 + 1;
        if (w !== pw || h !== ph) { sizeChanged++; }
        if (h !== ph) { heightChanged++; }
        if (bd > 0) { moved++; }
        // Compare on the union box, shifted by the feet-centre offset so pure translation counts as no change.
        const dx = Math.round((best.x0 + best.x1) / 2 - fx), dy = best.y1 - c.y1;
        const x0 = Math.min(c.x0, best.x0 - dx), x1 = Math.max(c.x1, best.x1 - dx), y0 = Math.min(c.y0, best.y0 - dy), y1 = Math.max(c.y1, best.y1 - dy);
        let d = 0;
        for (let y = y0; y <= y1; y++) {
          for (let x = x0; x <= x1; x++) {
            const a = (x >= 0 && y >= 0 && x < img.w && y < img.h) ? px(img, x, y) : BG;
            const bx = x + dx, by = y + dy;
            const b = (bx >= 0 && by >= 0 && bx < img.w && by < img.h) ? px(prevImg, bx, by) : BG;
            if (isBg(a) && isBg(b)) { continue; }
            if (!same(a, b)) { d++; }
          }
        }
        if (d > 0) { anyChanged++; }
        changedPx += d; areaPx += c.n;
      }
    }
    prev = cur; prevImg = img;
  }
  return {
    scene, frames: list.length, minPx, meanCharacters: +(chars / Math.max(1, list.length)).toFixed(2), pairs, movedPairs: moved,
    changedPairsPct: +(anyChanged / Math.max(1, pairs) * 100).toFixed(1), sizeChangedPct: +(sizeChanged / Math.max(1, pairs) * 100).toFixed(1),
    heightChangedPct: +(heightChanged / Math.max(1, pairs) * 100).toFixed(1), changedPxPerPair: +(changedPx / Math.max(1, pairs)).toFixed(1),
    changedOfBodyPct: +(changedPx / Math.max(1, areaPx) * 100).toFixed(2)
  };
}

function flicker(dir, scene, minPx) {
  // Each character of frame t is matched to the nearest part (feet centre within 12 px) of t-1 and of t+1. A pixel of
  // the union box flickers when t-1 and t+1 agree and t differs from both. Triples with a flicker and flicker pixels
  // per triple; also the triples whose whole change t-1 -> t is 1..8 pixels (edge boiling).
  const list = frames(dir, scene);
  const imgs = [], cuts = [];
  let triples = 0, flickTriples = 0, flickPx = 0, areaPx = 0, small = 0, changed = 0;
  // The same over characters whose box did not move or change size in the three frames (standing still): there any
  // change is the pose itself, so A, B, A is shimmer or a turning point of the animation.
  let still = 0, stillFlick = 0, stillFlickPx = 0, stillArea = 0, stillChanged = 0;
  function match(list2, fx, fy) {
    let best = null, bd = 1e9;
    for (const p of list2) { const d = Math.abs((p.x0 + p.x1) / 2 - fx) + Math.abs(p.y1 - fy); if (d < bd) { bd = d; best = p; } }
    return bd <= 12 ? best : null;
  }
  for (let i = 0; i < list.length; i++) {
    imgs.push(decode(path.join(dir, list[i])));
    cuts.push(parts(imgs[i], minPx));
    if (i < 2) { continue; }
    const A = imgs[i - 2], B = imgs[i - 1], C = imgs[i];
    for (const b of cuts[i - 1]) {
      const fx = (b.x0 + b.x1) / 2, fy = b.y1;
      const a = match(cuts[i - 2], fx, fy), c = match(cuts[i], fx, fy);
      if (!a || !c) { continue; }
      triples++;
      const ax = Math.round((a.x0 + a.x1) / 2 - fx), ay = a.y1 - fy, cx = Math.round((c.x0 + c.x1) / 2 - fx), cy = c.y1 - fy;
      const x0 = Math.min(b.x0, a.x0 - ax, c.x0 - cx), x1 = Math.max(b.x1, a.x1 - ax, c.x1 - cx);
      const y0 = Math.min(b.y0, a.y0 - ay, c.y0 - cy), y1 = Math.max(b.y1, a.y1 - ay, c.y1 - cy);
      let f = 0, d = 0;
      const at = (img, x, y) => (x >= 0 && y >= 0 && x < img.w && y < img.h) ? px(img, x, y) : BG;
      for (let y = y0; y <= y1; y++) {
        for (let x = x0; x <= x1; x++) {
          const pa = at(A, x + ax, y + ay), pb = at(B, x, y), pc = at(C, x + cx, y + cy);
          if (isBg(pa) && isBg(pb) && isBg(pc)) { continue; }
          const ab = !same(pa, pb);
          if (ab) { d++; }
          if (ab && same(pa, pc)) { f++; }
        }
      }
      const fixed = [a, c].every(q => q.x0 === b.x0 && q.x1 === b.x1 && q.y0 === b.y0 && q.y1 === b.y1);
      if (fixed) {
        still++; stillArea += b.n; stillFlickPx += f;
        if (f > 0) { stillFlick++; }
        if (d > 0) { stillChanged++; }
      }
      if (f > 0) { flickTriples++; }
      if (d > 0) { changed++; }
      if (d > 0 && d <= 8) { small++; }
      flickPx += f; areaPx += b.n;
    }
    imgs[i - 2] = null;
  }
  return {
    scene, frames: list.length, minPx, triples, changedPct: +(changed / Math.max(1, triples) * 100).toFixed(1),
    flickerTriplesPct: +(flickTriples / Math.max(1, triples) * 100).toFixed(1), flickerPxPerTriple: +(flickPx / Math.max(1, triples)).toFixed(1),
    flickerOfBodyPct: +(flickPx / Math.max(1, areaPx) * 100).toFixed(3), smallChangePct: +(small / Math.max(1, triples) * 100).toFixed(1),
    stillTriples: still, stillChangedPct: +(stillChanged / Math.max(1, still) * 100).toFixed(1), stillFlickerPct: +(stillFlick / Math.max(1, still) * 100).toFixed(1),
    stillFlickerOfBodyPct: +(stillFlickPx / Math.max(1, stillArea) * 100).toFixed(3)
  };
}

function pan(dir, scene, x0, y0, w, h, mx, my) {
  const list = frames(dir, scene);
  let prev = null, sum = 0, worst = 0, n = 0, clean = 0;
  const shifts = {};
  for (const f of list) {
    const img = decode(path.join(dir, f));
    if (prev) {
      let best = null;
      for (let dy = -my; dy <= my; dy++) {
        for (let dx = -mx; dx <= mx; dx++) {
          let bad = 0;
          const limit = best ? best.bad : Infinity;
          for (let y = y0; y < y0 + h && bad < limit; y++) {
            for (let x = x0; x < x0 + w; x++) { if (!same(px(img, x, y), px(prev, x - dx, y - dy))) { bad++; } }
          }
          if (!best || bad < best.bad) { best = { dx, dy, bad }; }
        }
      }
      const share = best.bad / (w * h);
      sum += share; worst = Math.max(worst, share); n++; if (best.bad === 0) { clean++; }
      const k = best.dx + ',' + best.dy; shifts[k] = (shifts[k] || 0) + 1;
    }
    prev = img;
  }
  return { scene, region: [x0, y0, w, h], pairs: n, cleanPairs: clean, shifts, meanResidualPct: +(sum / Math.max(1, n) * 100).toFixed(4), worstResidualPct: +(worst * 100).toFixed(4) };
}

function boxes(img) {
  // Connected parts of the foreground: the body is the largest (the move leash and target box are thin and apart), the
  // mark is a small part just over the body.
  const W = img.w, H = img.h, lab = new Int32Array(W * H).fill(-1), stack = new Int32Array(W * H);
  const parts = [];
  for (let s = 0; s < W * H; s++) {
    if (lab[s] !== -1) { continue; }
    const sx = s % W, sy = (s - sx) / W;
    if (hudCorner(img, sx, sy) || isBg(px(img, sx, sy))) { lab[s] = -2; continue; }
    const id = parts.length, p = { n: 0, x0: sx, x1: sx, y0: sy, y1: sy };
    let top = 0; stack[top++] = s; lab[s] = id;
    while (top > 0) {
      const c = stack[--top], cx = c % W, cy = (c - cx) / W;
      p.n++; if (cx < p.x0) { p.x0 = cx; } if (cx > p.x1) { p.x1 = cx; } if (cy < p.y0) { p.y0 = cy; } if (cy > p.y1) { p.y1 = cy; }
      const nb = [cx > 0 ? c - 1 : -1, cx < W - 1 ? c + 1 : -1, cy > 0 ? c - W : -1, cy < H - 1 ? c + W : -1];
      for (const q of nb) {
        if (q < 0 || lab[q] !== -1) { continue; }
        const qx = q % W, qy = (q - qx) / W;
        if (hudCorner(img, qx, qy) || isBg(px(img, qx, qy))) { lab[q] = -2; continue; }
        lab[q] = id; stack[top++] = q;
      }
    }
    parts.push(p);
  }
  if (parts.length === 0) { return null; }
  let body = parts[0];
  for (const p of parts) { if (p.n > body.n) { body = p; } }
  let mark = null;
  for (const p of parts) {
    if (p === body || p.n > 600 || p.y1 >= body.y0 || body.y0 - p.y1 > 40 || p.x1 < body.x0 || p.x0 > body.x1) { continue; }
    if (!mark || p.n > mark.n) { mark = p; }
  }
  return { body, mark };
}

function boxesByRows(img) {
  // Rows of foreground; the mark over the head is the topmost band separated from the body by an empty row.
  const rowHas = new Array(img.h).fill(false);
  let x0 = 1e9, x1 = -1, y0 = 1e9, y1 = -1;
  for (let y = 0; y < img.h; y++) {
    for (let x = 0; x < img.w; x++) {
      if (hudCorner(img, x, y)) { continue; }
      if (!isBg(px(img, x, y))) { rowHas[y] = true; if (x < x0) { x0 = x; } if (x > x1) { x1 = x; } if (y < y0) { y0 = y; } if (y > y1) { y1 = y; } }
    }
  }
  if (x1 < 0) { return null; }
  let split = -1;
  for (let y = y0; y <= y1; y++) { if (!rowHas[y]) { split = y; break; } }
  const bandBox = (ya, yb) => {
    let a = 1e9, b = -1;
    for (let y = ya; y <= yb; y++) { for (let x = 0; x < img.w; x++) { if (!hudCorner(img, x, y) && !isBg(px(img, x, y))) { if (x < a) { a = x; } if (x > b) { b = x; } } } }
    return { x0: a, x1: b, y0: ya, y1: yb };
  };
  if (split < 0 || split - y0 > 40) { return { body: { x0, x1, y0, y1 }, mark: null }; }
  let bodyTop = split;
  while (bodyTop <= y1 && !rowHas[bodyTop]) { bodyTop++; }
  return { body: bandBox(bodyTop, y1), mark: bandBox(y0, split - 1) };
}

function crop(img, b) {
  const w = b.x1 - b.x0 + 1, h = b.y1 - b.y0 + 1, out = new Int32Array(w * h);
  for (let y = 0; y < h; y++) { for (let x = 0; x < w; x++) { const c = px(img, b.x0 + x, b.y0 + y); out[y * w + x] = isBg(c) ? -1 : c; } }
  return { w, h, d: out };
}

function track(dir, scene) {
  const list = frames(dir, scene);
  const rec = [];
  let prevCrop = null, shapeChanged = 0, shapeMaxPx = 0;
  for (const f of list) {
    const img = decode(path.join(dir, f));
    const b = boxes(img);
    if (!b) { rec.push(null); continue; }
    const c = crop(img, b.body);
    if (prevCrop) {
      let diff = 0;
      if (prevCrop.w !== c.w || prevCrop.h !== c.h) { diff = Math.max(prevCrop.w * prevCrop.h, c.w * c.h); }
      else { for (let i = 0; i < c.d.length; i++) { if (c.d[i] !== prevCrop.d[i] && !(c.d[i] >= 0 && prevCrop.d[i] >= 0 && same(c.d[i], prevCrop.d[i]))) { diff++; } } }
      if (diff > 0) { shapeChanged++; }
      shapeMaxPx = Math.max(shapeMaxPx, diff);
    }
    prevCrop = c;
    rec.push(b);
  }
  const ok = rec.filter(r => r);
  const xs = ok.map(r => r.body.x0), ys = ok.map(r => r.body.y1);
  const widths = new Set(ok.map(r => r.body.x1 - r.body.x0 + 1)), heights = new Set(ok.map(r => r.body.y1 - r.body.y0 + 1));
  const rev = seq => { let n = 0, last = 0; for (let i = 1; i < seq.length; i++) { const d = Math.sign(seq[i] - seq[i - 1]); if (d) { if (last && d !== last) { n++; } last = d; } } return n; };
  const tail = (seq, k) => { const t = seq.slice(Math.max(0, seq.length - k)); return Math.max(...t) - Math.min(...t); };
  const steps = {}; for (let i = 1; i < xs.length; i++) { const d = xs[i] - xs[i - 1]; steps[d] = (steps[d] || 0) + 1; }
  const marks = ok.filter(r => r.mark);
  const mdx = new Set(marks.map(r => ((r.mark.x0 + r.mark.x1) - (r.body.x0 + r.body.x1)) / 2));
  const mdy = new Set(marks.map(r => r.body.y0 - r.mark.y1));
  return {
    scene, frames: list.length, found: ok.length,
    screenXRange: Math.max(...xs) - Math.min(...xs), screenXReversals: rev(xs), screenXTail20: tail(xs, 20), screenXSteps: steps,
    feetYRange: Math.max(...ys) - Math.min(...ys), feetYReversals: rev(ys),
    widths: [...widths].sort((a, b) => a - b), heights: [...heights].sort((a, b) => a - b),
    shapeChangedFrames: shapeChanged, shapeMaxPx,
    markFrames: marks.length, markOffsetX: [...mdx].sort((a, b) => a - b), markGapY: [...mdy].sort((a, b) => a - b)
  };
}

function still(dir, scene, x0, y0, w, h) {
  const list = frames(dir, scene);
  let prev = null, sum = 0, worst = 0, n = 0, changedFrames = 0;
  const shares = [];
  for (const f of list) {
    const img = decode(path.join(dir, f));
    if (prev) {
      let d = 0, fg = 0;
      for (let y = y0; y < y0 + h; y++) { for (let x = x0; x < x0 + w; x++) { const a = px(prev, x, y), b = px(img, x, y); if (!isBg(a) || !isBg(b)) { fg++; } if (!same(a, b)) { d++; } } }
      const share = d / (w * h);
      sum += share; worst = Math.max(worst, share); n++; if (d > 0) { changedFrames++; }
      shares.push(share);
    }
    prev = img;
  }
  shares.sort((p, q) => p - q);
  const med = shares.length ? shares[shares.length >> 1] : 0;
  return { scene, region: [x0, y0, w, h], pairs: n, changedPairs: changedFrames, meanChangedPct: +(sum / Math.max(1, n) * 100).toFixed(3), medianChangedPct: +(med * 100).toFixed(3), worstChangedPct: +(worst * 100).toFixed(3) };
}

function dirdiff(a, b) {
  const names = fs.readdirSync(a).filter(f => f.endsWith('.png') && fs.existsSync(path.join(b, f)));
  let identical = 0, worst = 0, worstName = '';
  const differing = [];
  for (const f of names) {
    const A = decode(path.join(a, f)), B = decode(path.join(b, f));
    if (A.w !== B.w || A.h !== B.h) { differing.push(f + ':size'); continue; }
    let d = 0;
    for (let i = 0; i < A.w * A.h; i++) {
      const ca = (A.d[i * 3] << 16) | (A.d[i * 3 + 1] << 8) | A.d[i * 3 + 2];
      const cb = (B.d[i * 3] << 16) | (B.d[i * 3 + 1] << 8) | B.d[i * 3 + 2];
      if (!same(ca, cb)) { d++; }
    }
    if (d === 0) { identical++; } else { differing.push(f + ':' + d); }
    const s = d / (A.w * A.h);
    if (s > worst) { worst = s; worstName = f; }
  }
  return { compared: names.length, identical, differing: differing.length, worstPct: +(worst * 100).toFixed(4), worstName, sample: differing.slice(0, 12) };
}

const [cmd, ...a] = process.argv.slice(2);
if (cmd === 'track') { console.log(JSON.stringify(track(a[0], a[1]))); }
else if (cmd === 'still') { console.log(JSON.stringify(still(a[0], a[1], +a[2], +a[3], +a[4], +a[5]))); }
else if (cmd === 'pan') { console.log(JSON.stringify(pan(a[0], a[1], +a[2], +a[3], +a[4], +a[5], +a[6], +a[7]))); }
else if (cmd === 'flicker') { console.log(JSON.stringify(flicker(a[0], a[1], a[2] ? +a[2] : 1500))); }
else if (cmd === 'crowd') { console.log(JSON.stringify(crowd(a[0], a[1], a[2] ? +a[2] : 1500))); }
else if (cmd === 'dirdiff') { console.log(JSON.stringify(dirdiff(a[0], a[1]))); }
else { console.log('usage: node pxiso.js track|still|crowd|pan|dirdiff ...'); }
