// HUD panel regions, before against after (QA D2, fix round 1): only the opaque panels, found in the first picture as
// connected areas of the panel colour (#141922) of at least 2000 pixels, each box shrunk by 3 px (rounded corners).
// Semi-transparent panels show the sky behind them, whose time of day differs between runs, so they are left out.
//   node pxhud.js <a.png> <b.png>          (PXTOL=n: per-channel tolerance, default 2)
const { decode, px } = require('./pxstat.js');
const [fa, fb] = process.argv.slice(2);
const A = decode(fa), B = decode(fb);
const tol = +(process.env.PXTOL || 2);
const W = A.w, H = A.h, PANEL = 0x141922;
const seen = new Uint8Array(W * H), boxes = [];
for (let s = 0; s < W * H; s++) {
  if (seen[s]) { continue; }
  const sx = s % W, sy = (s - sx) / W;
  if (px(A, sx, sy) !== PANEL) { continue; }
  const st = [s]; seen[s] = 1; const b = { n: 0, x0: sx, x1: sx, y0: sy, y1: sy };
  while (st.length) {
    const c = st.pop(), cx = c % W, cy = (c - cx) / W;
    b.n++; b.x0 = Math.min(b.x0, cx); b.x1 = Math.max(b.x1, cx); b.y0 = Math.min(b.y0, cy); b.y1 = Math.max(b.y1, cy);
    for (const q of [cx > 0 ? c - 1 : -1, cx < W - 1 ? c + 1 : -1, cy > 0 ? c - W : -1, cy < H - 1 ? c + W : -1]) {
      if (q < 0 || seen[q]) { continue; }
      const qx = q % W, qy = (q - qx) / W;
      if (px(A, qx, qy) !== PANEL) { continue; }
      seen[q] = 1; st.push(q);
    }
  }
  if (b.n >= 2000) { boxes.push(b); }
}
let all = 0, allDiff = 0;
const out = [];
for (const b of boxes) {
  let n = 0, d = 0, maxd = 0;
  for (let y = b.y0 + 3; y <= b.y1 - 3; y++) {
    for (let x = b.x0 + 3; x <= b.x1 - 3; x++) {
      const p = px(A, x, y), q = px(B, x, y);
      let m = 0;
      for (let s = 0; s < 24; s += 8) { m = Math.max(m, Math.abs(((p >> s) & 255) - ((q >> s) & 255))); }
      n++;
      if (m > tol) { d++; }
      maxd = Math.max(maxd, m);
    }
  }
  all += n; allDiff += d;
  out.push({ box: [b.x0, b.y0, b.x1 - b.x0 + 1, b.y1 - b.y0 + 1], diffPct: +(d / Math.max(1, n) * 100).toFixed(4), maxd });
}
console.log(JSON.stringify({ panels: out.length, diffPct: +(allDiff / Math.max(1, all) * 100).toFixed(4), pixels: all, detail: out }));
