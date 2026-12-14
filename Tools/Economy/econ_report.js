// Summarises econ.csv of one or more runs per 10-minute window (or per depth window with --depth):
// time to the next purchase (median / max of ttn_next_min = the buyer's own next pick, else ttn_upgrade_min = cheapest
// open level; minutes of current gross income; 'none' = rows where the investor saw nothing worth buying), purchases, money, income,
// depth, upkeep share, spending by kind.  usage: node econ_report.js [--depth] [--md] <runDir> [<runDir> ...]
'use strict';
const fs = require('fs');
const path = require('path');

const args = process.argv.slice(2);
const byDepth = args.includes('--depth');
const md = args.includes('--md');
const window = +(args.find((a) => a.startsWith('--win=')) || '--win=10').slice(6);
const runs = args.filter((a) => !a.startsWith('--'));
const DEPTHS = [0, 50, 150, 350, 700, 1016, 1e9];

function load(dir) {
  const text = fs.readFileSync(path.join(dir, 'econ.csv'), 'utf8').trim().split('\n');
  const h = text[0].split(',');
  return text.slice(1).map((l) => {
    const c = l.split(',');
    const o = {};
    h.forEach((k, i) => { o[k] = isNaN(+c[i]) ? c[i] : +c[i]; });
    return o;
  });
}
const median = (a) => { if (!a.length) return NaN; const s = a.slice().sort((x, y) => x - y); return s[Math.floor(s.length / 2)]; };
const money = (c) => {
  let v = c / 100;
  const u = ['', 'K', 'M', 'B', 'T', 'Qa'];
  let i = 0;
  while (Math.abs(v) >= 1000 && i < u.length - 1) { v /= 1000; i++; }
  return '$' + v.toFixed(Math.abs(v) >= 100 ? 0 : Math.abs(v) >= 10 ? 1 : 2) + u[i];
};
const f2 = (v) => (isNaN(v) ? '-' : v.toFixed(2));

for (const dir of runs) {
  const rows = load(dir);
  const name = path.basename(dir);
  const buckets = [];
  for (const r of rows) {
    let k;
    if (byDepth) { k = DEPTHS.findIndex((d, i) => r.depth_m >= d && r.depth_m < DEPTHS[i + 1]); } else { k = Math.floor(Math.max(0, r.minute - 1e-6) / window); }
    if (!buckets[k]) buckets[k] = [];
    buckets[k].push(r);
  }
  const head = byDepth ? 'depth window' : 'minutes';
  const out = [];
  out.push('## ' + name + (byDepth ? ' (by depth)' : ' (per ' + window + ' min)'));
  out.push('| ' + head + ' | depth at end m | crew | income/min | upkeep % | money at end | ttn median min | ttn max min | none rows | locked rows | purchases (upgr+hire) | next pick at end |');
  out.push('|---|---|---|---|---|---|---|---|---|---|---|---|');
  let prevUp = 0;
  let prevHire = 0;
  let prevT = 0;
  buckets.forEach((b, k) => {
    if (!b) return;
    const last = b[b.length - 1];
    const key = 'ttn_next_min' in b[0] ? 'ttn_next_min' : 'ttn_upgrade_min';
    const ttn = b.map((r) => r[key]).filter((v) => v >= 0);
    const none = b.length - ttn.length;
    const inc = median(b.map((r) => r.income_per_min_cents));
    const up = median(b.map((r) => (r.income_per_min_cents > 0 ? r.upkeep_per_min_cents / r.income_per_min_cents : 0)));
    const label = byDepth ? DEPTHS[k] + '–' + (DEPTHS[k + 1] > 1e8 ? '…' : DEPTHS[k + 1]) + ' m (' + b[0].minute.toFixed(0) + '–' + last.minute.toFixed(0) + ' min)' : (k * window) + '–' + ((k + 1) * window);
    const pu = last.purchases_upgrades - prevUp;
    const ph = last.purchases_hires - prevHire;
    prevUp = last.purchases_upgrades;
    prevHire = last.purchases_hires;
    const locked = b.filter((r) => r.available === 0 && r.locked > 0).length;
    out.push('| ' + [label, last.depth_m.toFixed(0), last.crew, money(inc), (up * 100).toFixed(1) + ' %', money(last.money_cents), f2(median(ttn)), f2(ttn.length ? Math.max(...ttn) : NaN), none + '/' + b.length, locked + '/' + b.length, pu + '+' + ph, last.next_id || last.cheapest_id].join(' | ') + ' |');
    prevT = last.minute;
  });
  const last = rows[rows.length - 1];
  out.push('');
  out.push('Spent: upgrades ' + money(last.spent_upgrades_cents) + ', hires ' + money(last.spent_hires_cents) + ', construction ' + money(last.spent_construction_cents) + ', upkeep ' + money(last.spent_upkeep_cents) + '; money at end ' + money(last.money_cents) + ', earned ' + money(last.earned_cents) + ', waived upkeep ' + money(last.waived_cents) + ', end ' + last.minute.toFixed(0) + ' min at ' + last.depth_m.toFixed(0) + ' m.');
  console.log(out.join('\n'));
  console.log();
}
