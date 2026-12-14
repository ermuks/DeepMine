// Calibrates the income model on a measured run: median of (measured gross income per earner) / (model canonical income
// per earner) per depth bin, written to calibration.json, which econ_model.js applies to its prices from zone 1 down.
// The measured runs start with a pre-bought kit (-dmAutoUpgrades) and spread the crew over lifts and sale points, so the
// model's single-miner trip time is off by a depth-dependent factor; this file is that factor.
// usage: node Tools/Economy/calibrate.js <runDir> [<runDir> ...]   (runs made with the data the model wrote)
'use strict';
const fs = require('fs');
const path = require('path');
const M = require('./econ_model.js');

const BINS = [50, 75, 100, 150, 200, 275, 350, 450, 550, 700, 850, 1016];
const raw = M.build({ uncalibrated: true });
const p = raw.crew.path;
// Model income per earner at depth d along the canonical path (interpolated between purchases).
function modelAt(d) {
  if (d <= p[0].d) return p[0].inc;
  for (let i = 1; i < p.length; i++) {
    if (d <= p[i].d) return p[i - 1].inc + (p[i].inc - p[i - 1].inc) * (d - p[i - 1].d) / (p[i].d - p[i - 1].d);
  }
  return p[p.length - 1].inc;
}
const ratios = BINS.map(() => []);
for (const dir of process.argv.slice(2)) {
  const lines = fs.readFileSync(path.join(dir, 'econ.csv'), 'utf8').trim().split('\n');
  const h = lines[0].split(',');
  const col = (n) => h.indexOf(n);
  for (const l of lines.slice(1)) {
    const c = l.split(',');
    const d = +c[col('depth_m')];
    const inc = +c[col('income_per_min_cents')];
    const crew = +c[col('crew')];
    if (d < 40 || inc <= 0) continue;
    let b = 0;
    let best = 1e9;
    BINS.forEach((x, i) => { if (Math.abs(x - d) < best) { best = Math.abs(x - d); b = i; } });
    ratios[b].push(inc / (crew + 1) / modelAt(d));
  }
}
const pts = [];
BINS.forEach((x, i) => {
  if (ratios[i].length < 3) return;
  const s = ratios[i].slice().sort((a, b) => a - b);
  pts.push([x, +s[Math.floor(s.length / 2)].toFixed(3)]);
});
const out = path.join(__dirname, 'calibration.json');
fs.writeFileSync(out, JSON.stringify({ note: 'measured / model income per earner by depth; runs: ' + process.argv.slice(2).map((d) => path.basename(d)).join(' '), points: pts }, null, 1) + '\n');
console.log(pts.map((q) => q[0] + ' m x' + q[1]).join('\n'));
