// Chart data for the report: one row per window with money, depth, income and next-purchase minutes of two runs side by side.
// usage: node Tools/Economy/chart_data.js <beforeRun> <afterRun> [windowMinutes=10] > chart.csv
'use strict';
const fs = require('fs');
const path = require('path');
const [a, b, winArg] = process.argv.slice(2);
const win = +(winArg || 10);
function load(dir) {
  const lines = fs.readFileSync(path.join(dir, 'econ.csv'), 'utf8').trim().split('\n');
  const h = lines[0].split(',');
  return lines.slice(1).map((l) => { const c = l.split(','); const o = {}; h.forEach((k, i) => { o[k] = c[i]; }); return o; });
}
function at(rows, m) {
  let best = null;
  for (const r of rows) { if (+r.minute <= m + 1e-6) best = r; }
  return best;
}
const A = load(a);
const B = load(b);
const end = Math.max(+A[A.length - 1].minute, +B[B.length - 1].minute);
console.log('minute,money_before_usd,money_after_usd,depth_before_m,depth_after_m,income_before_usd_min,income_after_usd_min,ttn_next_before_min,ttn_next_after_min,upkeep_after_usd_min');
for (let m = win; m <= end + 1e-6; m += win) {
  const x = at(A, m);
  const y = at(B, m);
  const v = (r, k, d) => (r && r[k] !== undefined ? (d ? (+r[k] / 100).toFixed(0) : r[k]) : '');
  console.log([m, v(x, 'money_cents', 1), v(y, 'money_cents', 1), v(x, 'depth_m'), v(y, 'depth_m'), v(x, 'income_per_min_cents', 1), v(y, 'income_per_min_cents', 1),
    v(x, 'ttn_next_min'), v(y, 'ttn_next_min'), v(y, 'upkeep_per_min_cents', 1)].join(','));
}
