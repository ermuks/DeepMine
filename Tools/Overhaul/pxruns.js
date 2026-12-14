// Terrain run lengths across screen sizes (QA B1, C19; fix round 1). World boxes are mapped to each capture through its
// frames.csv (focus, pixels per cell, view size); runs are counted inside the box, the first and last run of every row
// and column dropped (cut by the box). Pixel-weighted: a run of length L counts L pixels.
//   node pxruns.js <ref dir> <dir> [<dir> ...] -- box=<name> zooms=z1p5,z1,... [scene=crowd_pan_{z}_slow_000] [mod=6]
// scene: the capture to read instead of the box's still_mine_{z} ({z} = zoom name); mod: also the share of run pixels
// whose length is a multiple of this (C19: blocks of 6 px from the old LOD).
// Boxes (metres, scene): wall = shaft back wall next to the lift line, rock = rock right of the shaft (both the QA's,
// near my miner's headlamp in the short set), wallLow / rockLow = the same 5 m lower (more than the headlamp's 3.2 m
// from where my miner stands in the short set).
// Per capture and zoom: k (pixels per texel), the share of run pixels whose length is a multiple of k (rounded k when k
// is not whole), the mean run length, and the largest difference in length share against the reference capture at
// the same zoom (only meaningful between captures with the same k).
const fs = require('fs');
const path = require('path');
const { decode, px } = require('./pxstat.js');
const BOXES = {
  wall: { scene: 'still_mine', x0: 9.4, x1: 10.4, y0: -9.6, y1: -8.4 },
  rock: { scene: 'still_mine', x0: 10.8, x1: 12.3, y0: -9.6, y1: -8.7 },
  wallLow: { scene: 'still_mine', x0: 9.4, x1: 10.4, y0: -14.6, y1: -13.4 },
  rockLow: { scene: 'still_mine', x0: 10.8, x1: 12.3, y0: -14.6, y1: -13.7 },
};
const args = process.argv.slice(2);
const cut = args.indexOf('--');
const dirs = args.slice(0, cut < 0 ? args.length : cut);
const opts = {};
for (const a of (cut < 0 ? [] : args.slice(cut + 1))) { const [k, v] = a.split('='); opts[k] = v; }
const box = BOXES[opts.box || 'wall'];
const zooms = (opts.zooms || 'z6,z4,z3,z2,z1p5,z1,z0p75,z0p5,z0p375,z0p25').split(',');
function rows(dir) {
  const lines = fs.readFileSync(path.join(dir, 'frames.csv'), 'utf8').trim().split(/\r?\n/);
  const h = lines[0].split(',');
  const m = {};
  for (const l of lines.slice(1)) { const c = l.split(','); const o = {}; h.forEach((k, i) => { o[k] = c[i]; }); m[o.file] = o; }
  return m;
}
function hist(img, x0, y0, w, h) {
  const out = {};
  const add = (L) => { out[L] = (out[L] || 0) + L; };
  for (let pass = 0; pass < 2; pass++) {
    const outer = pass === 0 ? h : w, inner = pass === 0 ? w : h;
    for (let o = 0; o < outer; o++) {
      const runs = [];
      let r = 1, c0 = pass === 0 ? px(img, x0, y0 + o) : px(img, x0 + o, y0);
      for (let i = 1; i < inner; i++) {
        const c = pass === 0 ? px(img, x0 + i, y0 + o) : px(img, x0 + o, y0 + i);
        if (c === c0) { r++; } else { runs.push(r); r = 1; c0 = c; }
      }
      runs.push(r);
      for (let j = 1; j < runs.length - 1; j++) { add(runs[j]); }
    }
  }
  return out;
}
function measure(dir, z) {
  const R = rows(dir);
  const file = (opts.scene ? opts.scene.replace('{z}', z) : box.scene + '_' + z) + '.png';
  const r = R[file];
  if (!r) { return null; }
  const W = +r.viewW, H = +r.viewH, p = +r.pxPerCell, ppm = p * 100, fx = +r.focusX, fy = +r.focusY;
  let sx0 = Math.round(W / 2 + (box.x0 - fx) * ppm), sx1 = Math.round(W / 2 + (box.x1 - fx) * ppm);
  let sy0 = Math.round(H / 2 - (box.y1 - fy) * ppm), sy1 = Math.round(H / 2 - (box.y0 - fy) * ppm);
  sx0 = Math.max(2, sx0); sy0 = Math.max(2, sy0); sx1 = Math.min(W - 2, sx1); sy1 = Math.min(H - 2, sy1);
  if (sx1 - sx0 < 12 || sy1 - sy0 < 12) { return null; }
  const img = decode(path.join(dir, file));
  const hs = hist(img, sx0, sy0, sx1 - sx0, sy1 - sy0);
  const L = +r.terrL || 1, k = p * L, kr = Math.max(1, Math.round(k));
  let tot = 0, ok = 0, n = 0, okm = 0;
  const md = opts.mod ? +opts.mod : 0;
  for (const key of Object.keys(hs)) { const len = +key, pxs = hs[key]; tot += pxs; n += pxs / len; if (len % kr === 0) { ok += pxs; } if (md && len % md === 0) { okm += pxs; } }
  const share = {};
  for (const key of Object.keys(hs)) { share[key] = hs[key] / Math.max(1, tot); }
  return { modN: md ? +(okm / Math.max(1, tot) * 100).toFixed(1) : null, k: +k.toFixed(3), L, modk: +(ok / Math.max(1, tot) * 100).toFixed(1), meanRun: +(tot / Math.max(1, n)).toFixed(2), share, box: [sx0, sy0, sx1 - sx0, sy1 - sy0], player: [+(+r.playerX).toFixed(2), +(+r.playerY).toFixed(2)] };
}
const ref = dirs[0];
for (const z of zooms) {
  const a = measure(ref, z);
  for (const d of dirs) {
    const b = measure(d, z);
    if (!b) { continue; }
    let diff = 0;
    if (a) {
      const keys = new Set([...Object.keys(a.share), ...Object.keys(b.share)]);
      for (const key of keys) { diff = Math.max(diff, Math.abs((a.share[key] || 0) - (b.share[key] || 0))); }
    }
    const top = Object.keys(b.share).sort((x, y) => b.share[y] - b.share[x]).slice(0, 4).map(key => key + ':' + (b.share[key] * 100).toFixed(0) + '%').join(' ');
    console.log([z, path.basename(d).padEnd(24), 'k=' + b.k + '(L' + b.L + ')', 'modk=' + b.modk + '%', 'meanRun=' + b.meanRun + (a ? ' (' + ((b.meanRun / a.meanRun - 1) * 100).toFixed(1) + '%)' : ''), b.modN === null ? '' : 'mod' + opts.mod + '=' + b.modN + '%', a ? 'maxShareDiff=' + (diff * 100).toFixed(1) + 'pp' + (a.k === b.k ? '' : ' (k differs)') : '', 'top ' + top, 'player ' + b.player.join(',')].join('  '));
  }
}
