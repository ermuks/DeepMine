// Deep Mine - comparison of -dmAutoRun runs (AUTOMATION_SPEC §13.2/13.3): A0 / A1 / B / BI on the same setup and time.
//
//   node Tools/Automation/compare.js <out.md> <label>=<runDir>[+<runDir>...] [...]   (several runs: mean and min-max)
//
// Reads each run's auto_run.csv (one row per game minute) and auto_run.txt (summary) and writes a Markdown table with the
// owner's comparison: player interventions, worker mining-time share, haul time per trip, facilities built (by the crew /
// by hand), money per minute (whole run and the last 20 minutes), depth over time, galleries, worst director tick, and a
// link to each run's last whole-mine map. Numbers come only from the files; nothing is estimated.
'use strict';
const fs = require('fs');
const path = require('path');

function readCsv(file) {
  const lines = fs.readFileSync(file, 'utf8').trim().split(/\r?\n/);
  const head = lines[0].split(',');
  return lines.slice(1).map(l => {
    const c = l.split(',');
    const o = {};
    head.forEach((h, i) => { o[h] = c[i]; });
    return o;
  });
}

function num(v) {
  const n = Number(v);
  return Number.isFinite(n) ? n : 0;
}

function mean(rows, key, from) {
  const r = rows.filter(x => num(x.minute) >= from);
  if (r.length === 0) { return 0; }
  return r.reduce((s, x) => s + num(x[key]), 0) / r.length;
}

function money(cents) {
  const d = cents / 100;
  if (Math.abs(d) >= 1e6) { return '$' + (d / 1e6).toFixed(2) + 'M'; }
  if (Math.abs(d) >= 1e3) { return '$' + (d / 1e3).toFixed(1) + 'K'; }
  return '$' + d.toFixed(0);
}

function foremanCounts(txt) {
  const m = /Scripted foreman: (\d+) looks; lifts (\d+), extensions (\d+), sale points (\d+), bridges (\d+), zone orders (\d+), upgrades (\d+), hires (\d+), refused placements (\d+)/.exec(txt);
  if (!m) { return null; }
  return { looks: +m[1], lifts: +m[2], ext: +m[3], outposts: +m[4], bridges: +m[5], zones: +m[6], upgrades: +m[7], hires: +m[8], refused: +m[9] };
}

function summarize(label, dir) {
  const rows = readCsv(path.join(dir, 'auto_run.csv'));
  const txt = fs.existsSync(path.join(dir, 'auto_run.txt')) ? fs.readFileSync(path.join(dir, 'auto_run.txt'), 'utf8') : '';
  const last = rows[rows.length - 1];
  const minutes = num(last.minute);
  const earned0 = num(rows[0].earned_cents);
  const earnedEnd = num(last.earned_cents);
  const back = rows.find(r => num(r.minute) >= minutes - 20) || rows[0];
  const fm = foremanCounts(txt);
  const depthAt = m => {
    const r = rows.find(x => num(x.minute) >= m);
    return r ? num(r.front_depth_m) : num(last.front_depth_m);
  };
  const maps = fs.readdirSync(dir).filter(f => /^map_\d+\.png$/.test(f)).sort();
  return {
    label, dir, minutes,
    interventions: num(last.interventions),
    upgradesBought: num(last.i_upgrade) + num(last.i_hire),
    investBuys: num(last.invest_buys) + num(last.invest_hires),
    mining: mean(rows, 'mining_share', 3),
    travel: mean(rows, 'travel_share', 3),
    haul: mean(rows.filter(r => num(r.haul_s_per_trip) > 0), 'haul_s_per_trip', 3),
    saleLeg: mean(rows.filter(r => num(r.sale_leg_s) > 0), 'sale_leg_s', 3),
    autoLifts: num(last.auto_lifts), liftExt: num(last.lift_extensions), lifts: num(last.lifts),
    outAuto: num(last.outposts_auto), outManual: num(last.outposts_manual),
    brAuto: num(last.bridges_auto), brManual: num(last.bridges_manual),
    galleries: num(last.galleries),
    fm,
    moneyPerMin: (earnedEnd - earned0) / Math.max(1, minutes),
    moneyLast20: (earnedEnd - num(back.earned_cents)) / Math.max(1, minutes - num(back.minute)),
    depth20: depthAt(20), depth40: depthAt(40), depthEnd: num(last.front_depth_m),
    shaft: num(last.shaft_bottom_m),
    cells: num(last.cells_mined),
    crew: num(last.crew),
    worstTick: Math.max(...rows.map(r => num(r.director_ms_max_min))),
    rescues: num(last.rescues),
    map: maps.length ? path.join(dir, maps[maps.length - 1]) : null,
  };
}

const out = process.argv[2];
// <label>=<dir> or <label>=<dir1>+<dir2>+... (repeated runs: the table shows the mean and the spread min..max).
const groups = process.argv.slice(3).map(a => {
  const i = a.indexOf('=');
  const dirs = a.substring(i + 1).split('+');
  return { label: a.substring(0, i), runs: dirs.map(d => summarize(a.substring(0, i), d)) };
});
const pct = v => (v * 100).toFixed(1) + ' %';
const f1 = v => v.toFixed(1);
const f0 = v => v.toFixed(0);
const rowsOut = [
  ['Game minutes', r => r.minutes, f0],
  ['**Player interventions** (management, counted)', r => r.interventions, f0],
  ['  of which upgrades / hires by hand', r => r.upgradesBought, f0],
  ['Upgrades / hires by auto investment', r => r.investBuys, f0],
  ['**Worker mining-time share** (mean, from min 3)', r => r.mining, pct],
  ['Travel share (walk, haul, lift)', r => r.travel, pct],
  ['**Haul time per trip** (s, mean)', r => r.haul, f1],
  ['Sale leg: full backpack to sold (s, mean)', r => r.saleLeg, f1],
  ['**Lifts built + extensions** by the crew', r => r.autoLifts + r.liftExt, f0],
  ['Lifts built + extensions by hand', r => (r.fm ? r.fm.lifts + r.fm.ext : 0), f0],
  ['**Sale points built** by the crew', r => r.outAuto, f0],
  ['Sale points built by hand', r => r.outManual, f0],
  ['**Bridges built** (crew)', r => r.brAuto, f0],
  ['Bridges built by hand', r => r.brManual, f0],
  ['Galleries opened by the crew', r => r.galleries, f0],
  ['**Money per minute** (whole run)', r => r.moneyPerMin, money],
  ['Money per minute (last 20 min)', r => r.moneyLast20, money],
  ['Depth at 20 min (m)', r => r.depth20, f1],
  ['Depth at 40 min (m)', r => r.depth40, f1],
  ['**Depth at the end** (m)', r => r.depthEnd, f1],
  ['Main shaft bottom (m)', r => r.shaft, f1],
  ['Cells mined', r => r.cells, v => Math.round(v).toLocaleString('en-US')],
  ['Crew at the end', r => r.crew, f0],
  ['Safety-net returns (teleports)', r => r.rescues, f0],
  ['Worst director tick (ms)', r => r.worstTick, v => v.toFixed(2)],
];
const cell = (g, get, fmt) => {
  const v = g.runs.map(get);
  const m = v.reduce((s, x) => s + x, 0) / v.length;
  if (v.length === 1) { return fmt(m); }
  return fmt(m) + ' (' + fmt(Math.min(...v)) + '–' + fmt(Math.max(...v)) + ')';
};
let md = '| Metric | ' + groups.map(g => g.label + (g.runs.length > 1 ? ' (mean of ' + g.runs.length + ', min–max)' : '')).join(' | ') + ' |\n|---|' + groups.map(() => '---|').join('') + '\n';
for (const [name, get, fmt] of rowsOut) {
  md += '| ' + name + ' | ' + groups.map(g => cell(g, get, fmt)).join(' | ') + ' |\n';
}
md += '\nRun folders: ' + groups.map(g => '`' + g.label + '` = ' + g.runs.map(r => '`' + r.dir.replace(/\\/g, '/') + '`').join(', ')).join('; ') + '.\n';
md += '\nLast whole-mine maps (1 px = 0.5 m, black = dug, dark blue = caves, white = lifts, orange = sale points built by the crew, pink = by hand, green = landings, yellow = workers):\n\n';
for (const g of groups) {
  for (const r of g.runs) {
    if (r.map) { md += '- ' + g.label + ': `' + r.map.replace(/\\/g, '/') + '`\n'; }
  }
}
fs.writeFileSync(out, md);
console.log(md);
