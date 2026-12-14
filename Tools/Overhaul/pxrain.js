// Rain streak widths with the camera still (QA C17, fix round 1).
//   node pxrain.js <dir> <scene> [x y w h]
// A pixel is rain in a frame when it differs (max channel > 6) from that pixel's median over the scene's frames
// (drops move, the still picture does not). Per frame and row, each run of rain pixels is one streak crossing: its
// width is the run length. Also: rain pixels whose change is under half of their row run's strongest change (soft,
// partly covered edge pixels; a 1:1 streak has none), and the share of frames each width shows up in.
const fs = require('fs');
const path = require('path');
const { decode } = require('./pxstat.js');
const [dir, scene, xs, ys, ws, hs] = process.argv.slice(2);
const list = fs.readdirSync(dir).filter(f => f.startsWith(scene + '_') && /_\d{3}\.png$/.test(f) && f.slice(scene.length + 1, -4).length === 3).sort();
const imgs = list.map(f => decode(path.join(dir, f)));
const W0 = imgs[0].w, H0 = imgs[0].h;
const X = xs ? +xs : 0, Y = ys ? +ys : 120, W = ws ? +ws : W0, H = hs ? +hs : Math.round(H0 * 0.45);
const n = imgs.length, med = new Uint8Array(W * H * 3), tmp = new Uint8Array(n);
for (let y = 0; y < H; y++) {
  for (let x = 0; x < W; x++) {
    for (let c = 0; c < 3; c++) {
      for (let i = 0; i < n; i++) { tmp[i] = imgs[i].d[((Y + y) * W0 + X + x) * 3 + c]; }
      tmp.sort();
      med[(y * W + x) * 3 + c] = tmp[n >> 1];
    }
  }
}
const widths = {}, soft = { px: 0, of: 0 };
for (const img of imgs) {
  for (let y = 0; y < H; y++) {
    let run = 0, runMax = 0, runD = [];
    const flush = () => {
      if (run > 0) {
        widths[run] = (widths[run] || 0) + 1;
        for (const d of runD) { soft.of++; if (d < runMax * 0.5) { soft.px++; } }
      }
      run = 0; runMax = 0; runD = [];
    };
    for (let x = 0; x < W; x++) {
      const o = ((Y + y) * W0 + X + x) * 3, m = (y * W + x) * 3;
      let d = 0;
      for (let c = 0; c < 3; c++) { d = Math.max(d, Math.abs(img.d[o + c] - med[m + c])); }
      if (d > 6) { run++; runD.push(d); runMax = Math.max(runMax, d); } else { flush(); }
    }
    flush();
  }
}
const total = Object.values(widths).reduce((s, v) => s + v, 0);
const share = {};
for (const k of Object.keys(widths)) { share[k] = +(widths[k] / Math.max(1, total) * 100).toFixed(1); }
console.log(JSON.stringify({ dir: path.basename(dir), scene, frames: n, region: [X, Y, W, H], crossings: total, widthSharePct: share, softPxPct: +(soft.px / Math.max(1, soft.of) * 100).toFixed(1) }));
