// Far-band motion quality, the two measures critique X5 proposed for C2/C3 (fix round 1):
//   node pxband.js <dir> <scene> x y w h [m] [idealCsv]   (idealCsv: the intended continuous band motion from another
//   run's frames.csv of the same scene, e.g. the default run when <dir> is the integer-step A/B)
// 1. jitter: the band's sub-pixel shift between frames from 1D cross-correlation of the region's column profile
//    (SSD minimum, parabola refined, |shift| <= m), minus the shift the CSV says the band made (bandPx, frame to
//    frame; both the same-row and the one-row-late pairing are tried, the better one is kept). Reported as the
//    frame-to-frame standard deviation of that error and its largest value, in px. 0 = moves exactly as intended.
// 2. pulsation: horizontal gradient energy of the region per frame (sharpness); its coefficient of variation and the
//    mean frame-to-frame change, both in %. 0 = sharpness constant.
const fs = require('fs');
const path = require('path');
const { decode } = require('./pxstat.js');
const [dir, scene, xs, ys, ws, hs, ms, idealCsv] = process.argv.slice(2);
const X = +xs, Y = +ys, W = +ws, H = +hs, M = ms ? +ms : 5;
const list = fs.readdirSync(dir).filter(f => f.startsWith(scene + '_') && /_\d{3}\.png$/.test(f) && f.slice(scene.length + 1, -4).length === 3).sort();
const csv = fs.readFileSync(idealCsv || path.join(dir, 'frames.csv'), 'utf8').trim().split(/\r?\n/);
const head = csv[0].split(',');
const ixFile = head.indexOf('file'), ixBand = head.indexOf('bandPx');
const bandOf = {};
for (const l of csv.slice(1)) { const r = l.split(','); bandOf[r[ixFile]] = parseFloat(r[ixBand]); }
const prof = [], energy = [], band = [];
for (const f of list) {
  const img = decode(path.join(dir, f));
  const p = new Float64Array(W);
  let e = 0;
  for (let y = Y; y < Y + H; y++) {
    let prev = -1;
    for (let x = X; x < X + W; x++) {
      const o = (y * img.w + x) * 3;
      const l = 0.299 * img.d[o] + 0.587 * img.d[o + 1] + 0.114 * img.d[o + 2];
      p[x - X] += l / H;
      if (prev >= 0) { e += (l - prev) * (l - prev); }
      prev = l;
    }
  }
  prof.push(p); energy.push(e); band.push(bandOf[f]);
}
function shift(a, b) {
  // Content of a found in b moved by s: b(x + s) = a(x). SSD over the overlap, normalised by its length.
  const ssd = s => { let t = 0, n = 0; for (let x = M; x < W - M; x++) { const d = b[x + s] - a[x]; t += d * d; n++; } return t / n; };
  let best = 0, bv = Infinity;
  for (let s = -M; s <= M; s++) { const v = ssd(s); if (v < bv) { bv = v; best = s; } }
  if (best <= -M || best >= M) { return best; }
  const l = ssd(best - 1), c = bv, r = ssd(best + 1), den = l - 2 * c + r;
  return den > 1e-12 ? best + 0.5 * (l - r) / den : best;
}
const meas = [];
for (let i = 1; i < prof.length; i++) { meas.push(shift(prof[i - 1], prof[i])); }
function errs(lag) {
  const out = [];
  for (let i = 1; i < prof.length; i++) {
    const j = i - lag;
    if (j < 1 || isNaN(band[j]) || isNaN(band[j - 1])) { continue; }
    out.push(meas[i - 1] - (band[j] - band[j - 1]));
  }
  return out;
}
const sd = a => { if (a.length < 2) { return 0; } const m = a.reduce((s, v) => s + v, 0) / a.length; return Math.sqrt(a.reduce((s, v) => s + (v - m) * (v - m), 0) / (a.length - 1)); };
let e0 = errs(0), e1 = errs(1);
const use = sd(e1) < sd(e0) ? e1 : e0, lag = use === e1 ? 1 : 0;
const em = energy.reduce((s, v) => s + v, 0) / Math.max(1, energy.length);
let dE = 0;
for (let i = 1; i < energy.length; i++) { dE += Math.abs(energy[i] - energy[i - 1]); }
const steps = {};
for (let i = 1; i < band.length; i++) { if (!isNaN(band[i]) && !isNaN(band[i - 1])) { const k = (band[i] - band[i - 1]).toFixed(2); steps[k] = (steps[k] || 0) + 1; } }
console.log(JSON.stringify({
  dir: path.basename(dir), scene, frames: list.length, region: [X, Y, W, H], lag,
  jitterSdPx: +sd(use).toFixed(3), jitterMaxPx: +Math.max(0, ...use.map(Math.abs)).toFixed(3),
  measuredMeanShift: +(meas.reduce((s, v) => s + v, 0) / Math.max(1, meas.length)).toFixed(3),
  pulsationCvPct: +(sd(energy) / Math.max(1e-9, em) * 100).toFixed(2), pulsationStepPct: +(dE / Math.max(1, energy.length - 1) / Math.max(1e-9, em) * 100).toFixed(2),
  csvBandSteps: steps
}));
