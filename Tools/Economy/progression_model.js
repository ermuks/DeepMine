// DeepMine Overhaul v5, WP6m: offline progression model (node, no packages, reads only, writes nothing).
// 1) Reproduces the XP table sums from Logs/Overhaul_v5/pack/data/level_xp.json (exit 2 on any mismatch).
// 2) Takes the measured first sale / recruit / hire timings of a baseline first-run log as inputs (CLI overrides).
// 3) Estimates time-to-Lv10 per worker for crew backpack levels and T1 bands, from a trip model calibrated on i2_FR.
// 4) Measures T1 supply in the 0-7 m band around the camp with a port of Terrain/WorldGenerator.cs (validated on run saves).
// 5) Dates the first removal of each tier in the A baseline from its snapshots and derives the A unlock floors (section 13).
// Usage: node Tools/Economy/progression_model.js [--seeds 20261127,1,2,9173] [--stride 4] [--half 60]
//        [--baseline Logs/Economy/runs/i2_FR] [--arun Logs/Economy/runs/i2_C] [--first-sale m:ss] [--recruit m:ss]
//        [--hire1 m:ss] [--hire2 m:ss] [--resume mineRate,kmh,stamina] [--descent climb|fall] [--no-load]
//        [--no-supply] [--no-validate] [--no-onset]
// Labels in the output: [data] file value, [meas] measured run log/CSV/save, [calc] deterministic from data, [est] model.
'use strict';
const fs = require('fs');
const path = require('path');
const ROOT = path.resolve(__dirname, '..', '..');
const P = (...a) => path.join(ROOT, ...a);
const ARGS = parseArgs(process.argv.slice(2));
let exitCode = 0;

function parseArgs(a) {
  const o = {};
  for (let i = 0; i < a.length; i++) {
    const s = a[i];
    if (!s.startsWith('--')) {
      continue;
    }
    const eq = s.indexOf('=');
    if (eq > 0) {
      o[s.slice(2, eq)] = s.slice(eq + 1);
    } else if (i + 1 < a.length && !a[i + 1].startsWith('--')) {
      o[s.slice(2)] = a[++i];
    } else {
      o[s.slice(2)] = true;
    }
  }
  return o;
}
function readJson(f) {
  return JSON.parse(fs.readFileSync(f, 'utf8'));
}
function csv(file) {
  const lines = fs.readFileSync(file, 'utf8').trim().split(/\r?\n/);
  const head = lines[0].split(',');
  return lines.slice(1).map((l) => {
    const v = l.split(',');
    const o = {};
    head.forEach((h, i) => { o[h] = v[i]; });
    return o;
  });
}
function mmss(s) {
  const m = Math.floor(s / 60);
  const r = Math.round(s - m * 60);
  return r === 60 ? (m + 1) + ':00' : m + ':' + String(r).padStart(2, '0');
}
function parseMmss(t) {
  const p = String(t).split(':').map(Number);
  return p.length === 2 ? p[0] * 60 + p[1] : p[0] * 3600 + p[1] * 60 + p[2];
}
function fx(v, d) {
  return Number.isFinite(v) ? v.toFixed(d) : '-';
}
function table(head, rows) {
  console.log('| ' + head.join(' | ') + ' |');
  console.log('|' + head.map((h, i) => (i === 0 ? '---' : '---:')).join('|') + '|');
  for (const r of rows) {
    console.log('| ' + r.join(' | ') + ' |');
  }
  console.log('');
}
const rel = (f) => path.relative(ROOT, f).split(path.sep).join('/');

// ------------------------------------------------------------------ 1. XP table
const LEVEL_XP = P('Logs/Overhaul_v5/pack/data/level_xp.json');
const EXPECTED = [1450, 4630, 13890, 41660, 125000, 374980];
const xpDoc = readJson(LEVEL_XP);
const REQ = {};
const CUM = {};
let formulaMismatch = 0;
let cumMismatch = 0;
{
  let cum = 0;
  for (const e of xpDoc.levels) {
    if (e.cumulative_xp_at_level !== undefined && e.cumulative_xp_at_level !== cum) {
      cumMismatch++;
    }
    CUM[e.level] = e.cumulative_xp_at_level;
    if (e.xp_to_next === undefined || e.xp_to_next === null) {
      continue;
    }
    // Spec 3.2: RoundToNearest10(100 * 3^((L-1)/10)), exact halves round up.
    const f = Math.floor(100 * Math.pow(3, (e.level - 1) / 10) / 10 + 0.5) * 10;
    if (f !== e.xp_to_next) {
      formulaMismatch++;
    }
    REQ[e.level] = e.xp_to_next;
    cum += e.xp_to_next;
  }
}
const seg = (a, b) => {
  let s = 0;
  for (let l = a; l < b; l++) {
    if (REQ[l] === undefined) {
      return NaN;
    }
    s += REQ[l];
  }
  return s;
};
const XP_LV10 = seg(1, 10);
const XP_LV2 = seg(1, 2);
console.log('# WP6m progression model (' + rel(__filename) + ')');
console.log('');
console.log('## 1. XP table [data] ' + rel(LEVEL_XP));
console.log('');
{
  const rows = [];
  const tierXpKg = [1, 2, 4, 8, 16, 32];
  let segMismatch = 0;
  for (let k = 0; k < 6; k++) {
    const from = k === 0 ? 1 : 10 * k;
    const s = seg(from, 10 * (k + 1));
    const segDoc = (xpDoc.stage_requirements || []).find((x) => x.from_level === from);
    const docOk = segDoc && segDoc.xp_required === s && segDoc.xp_per_kg === tierXpKg[k];
    if (s !== EXPECTED[k] || !docOk) {
      segMismatch++;
    }
    rows.push(['Lv' + from + '->' + 10 * (k + 1), s.toLocaleString('en-US'), EXPECTED[k].toLocaleString('en-US'), s === EXPECTED[k] ? 'OK' : 'MISMATCH',
      segDoc ? (docOk ? 'OK (' + segDoc.xp_per_kg + ' XP/kg)' : 'MISMATCH ' + segDoc.xp_required) : 'missing', (s / tierXpKg[k]).toLocaleString('en-US')]);
  }
  // Lv60 has no xp_to_next in the file; its cumulative value is the top-level cumulative_xp_at_level_60.
  CUM[60] = xpDoc.cumulative_xp_at_level_60;
  if (CUM[59] + REQ[59] !== CUM[60]) {
    cumMismatch++;
  }
  table(['segment', 'sum of xp_to_next', 'expected (task)', 'check', 'stage_requirements entry', 'kg if top tier only'], rows);
  console.log('- levels in file: ' + xpDoc.levels.length + ' (Lv1-59 with xp_to_next), formula mismatches: ' + formulaMismatch + ', cumulative mismatches: ' + cumMismatch);
  console.log('- cumulative XP at Lv10/20/30/40/50/60: ' + [10, 20, 30, 40, 50, 60].map((l) => CUM[l].toLocaleString('en-US')).join(' / '));
  console.log('');
  if (segMismatch > 0 || formulaMismatch > 0 || cumMismatch > 0) {
    console.log('**XP TABLE MISMATCH -> exit 2**');
    exitCode = 2;
  }
}

// ------------------------------------------------------------------ game data
const DATA = (f) => P('Assets/DeepMinePrototype/Data', f);
const BAL = readJson(DATA('Balance.json'));
const REC = readJson(DATA('Recruitment.json'));
const WG = readJson(DATA('WorldGen.json'));
const UPG = {};
for (const u of readJson(DATA('Upgrades.json')).upgrades) {
  UPG[u.id] = u;
}
const TOOLS = readJson(DATA('Tools.json')).tools;
const PICK = TOOLS.find((t) => t.id === 'pickaxe').sizes;
// Drill sizes are circle radii (MiningShape Circle, ApproxCellCount = pi r^2 + 1); owning tool.drill swaps the crew tool.
const DRILL = TOOLS.find((t) => t.id === 'drill').sizes;
const CAT = readJson(P('Assets/DeepMinePrototype/Art/MaterialCatalog.json')).materials;
const MAT = {};
const MAT_BY_ID = [];
for (const m of CAT) {
  MAT[m.key] = m;
  MAT_BY_ID[m.id] = m;
}
// Tier mapping proposed in PHASE1_SURVEY.md section 4.1 (material tier; strata use the same table for their rock).
const TIER = { Soil: 1, Sand: 1, Gravel: 1, Stone: 2, Coal: 3, CopperOre: 3, IronOre: 4, Basalt: 4, OilShale: 4, CrudeOil: 4, SilverOre: 5, GoldOre: 5,
  Obsidian: 6, RubyOre: 6, EmeraldOre: 6, DiamondOre: 6, DeepCrystal: 6, AncientOre: 6, AbyssOre: 6 };
const TIER_BY_ID = [];
for (const m of CAT) {
  TIER_BY_ID[m.id] = TIER[m.key] !== undefined ? TIER[m.key] : 99;
}

// ------------------------------------------------------------------ 2. measured inputs (baseline first run)
const BASE = P(typeof ARGS.baseline === 'string' ? ARGS.baseline : 'Logs/Economy/runs/i2_FR');
const BASE_LOG = path.join(BASE, 'first_run.txt');
const BASE_SAVE = path.join(BASE, 'save', 'slot0.json');
const ev = { sales: [], buys: [], hires: [] };
{
  const lines = fs.readFileSync(BASE_LOG, 'utf8').split(/\r?\n/);
  lines.forEach((ln, idx) => {
    const m = /^(\d+:\d\d)\s+(.*)$/.exec(ln);
    if (!m) {
      return;
    }
    const t = parseMmss(m[1]);
    const body = m[2];
    const line = idx + 1;
    let r;
    if (body === 'FIRST SALE' && ev.firstSale === undefined) {
      ev.firstSale = { t, line };
    } else if (body === 'FIRST CELL MINED' && ev.firstCell === undefined) {
      ev.firstCell = { t, line };
    } else if ((r = /^sale #(\d+) paid \$([\d.]+).*crew (\d+)$/.exec(body))) {
      ev.sales.push({ t, n: +r[1], usd: +r[2], crew: +r[3], line });
    } else if ((r = /^BOUGHT hire \(crew (\d+)\)/.exec(body))) {
      ev.hires.push({ t, crew: +r[1], line });
    } else if ((r = /^BOUGHT ([\w.]+) (\d+),/.exec(body))) {
      ev.buys.push({ t, id: r[1], level: +r[2], line });
    }
  });
}
const baseSave = fs.existsSync(BASE_SAVE) ? readJson(BASE_SAVE) : null;
const hq = baseSave ? baseSave.facilities.find((f) => f.kind === 0) : null;
const HQ_HALF = hq ? hq.halfWidth : 2.0;
const recruitBuy = ev.buys.find((b) => b.id === 'crew.recruit');
const INPUT = {
  firstSale: ARGS['first-sale'] ? parseMmss(ARGS['first-sale']) : ev.firstSale.t,
  recruit: ARGS.recruit ? parseMmss(ARGS.recruit) : recruitBuy.t,
  hire1: ARGS.hire1 ? parseMmss(ARGS.hire1) : ev.hires[0].t,
  hire2: ARGS.hire2 ? parseMmss(ARGS.hire2) : (ev.hires[1] ? ev.hires[1].t : NaN)
};
console.log('## 2. Measured inputs [meas] ' + rel(BASE_LOG));
console.log('');
{
  const src = (k, e) => (ARGS[k] ? 'CLI --' + k : 'first_run.txt:' + e.line);
  const rows = [
    ['first cell mined', ev.firstCell ? mmss(ev.firstCell.t) : '-', ev.firstCell ? 'first_run.txt:' + ev.firstCell.line : '-'],
    ['first sale', mmss(INPUT.firstSale), src('first-sale', ev.firstSale)],
    ['crew.recruit bought', mmss(INPUT.recruit), src('recruit', recruitBuy)],
    ['hire 1', mmss(INPUT.hire1), src('hire1', ev.hires[0])],
    ['hire 2', mmss(INPUT.hire2), ev.hires[1] ? src('hire2', ev.hires[1]) : '-']
  ];
  for (const b of ev.buys) {
    if (/^crew\.(backpack|range|mineRate|staminaRegen)$/.test(b.id)) {
      rows.push([b.id + ' L' + b.level, mmss(b.t), 'first_run.txt:' + b.line]);
    }
  }
  table(['event', 'game time', 'source'], rows);
  if (baseSave) {
    console.log('- save ' + rel(BASE_SAVE) + ': seed ' + baseSave.seed + ', HQ sale point half width ' + HQ_HALF + ' m (facility kind 0 at x=' + hq.x + ')');
    for (const w of baseSave.workers) {
      console.log('- worker ' + w.id + ': hiredAt ' + w.hiredAt.toFixed(1) + ' s, resume mineRate ' + w.resume.mineRate.toFixed(2) + '/s, ' + w.resume.moveKmh.toFixed(1) + ' km/h, stamina ' + w.resume.maxStamina + ', x at save ' + w.agent.x.toFixed(2) + ' m');
    }
    console.log('');
  }
}

// ------------------------------------------------------------------ trip model
const OPT = { load: !ARGS['no-load'], descent: ARGS.descent === 'fall' ? 'fall' : 'climb' };
function upVal(id, level) {
  const v = UPG[id].values;
  return v[Math.max(0, Math.min(level, v.length - 1))];
}
function kit(bp, range, mr, regen, tool) {
  return { bp, range, mr: mr || 0, regen: regen || 0, tool: tool || 'pickaxe', capG: upVal('crew.backpack', bp), mineMul: upVal('crew.mineRate', mr || 0) / 1000, regenPs: upVal('crew.staminaRegen', regen || 0) };
}
function cellsPerStrike(k) {
  if (k.tool === 'drill') {
    const r = DRILL[Math.min(k.range, DRILL.length - 1)];
    return Math.PI * r * r + 1;
  }
  const p = PICK[Math.min(k.range, PICK.length - 1)];
  return p * p;
}
function kitName(k) {
  return 'bp L' + k.bp + ' (' + fmtKg(k.capG / 1000) + '), range ' + k.range + (k.tool === 'drill' ? ' drill' : '') + (k.mr ? ', mineRate L' + k.mr : '') + (k.regen ? ', regen L' + k.regen : '');
}
function fmtKg(kg) {
  return kg >= 1000 ? (kg / 1000).toFixed(kg >= 10000 ? 0 : 2) + ' t' : kg + ' kg';
}
// Spec 7.3 load multiplier: 1 - 0.2 * clamp01((r - 0.5) / 0.5); not in the baseline build (calibration runs with it off).
function loadMul(r) {
  const c = Math.max(0, Math.min(1, r));
  return 1 - 0.2 * Math.max(0, Math.min(1, (c - 0.5) / 0.5));
}
function vertTime(h, climb, down) {
  if (down && OPT.descent === 'fall') {
    return Math.sqrt(2 * h / BAL.gravity);
  }
  return h / climb;
}
// One trip: out leg (empty), mining, back leg (full), unload. Stamina: 1 per swing, regen only while not swinging,
// resting from 0 back to 98% (CrewManager), so the long-run rest per trip is the deficit divided by the regen rate.
function trip(k, res, band, opt) {
  const o = Object.assign({}, OPT, opt || {});
  const cells = Math.floor(k.capG / band.g);
  const massKg = cells * band.g / 1000;
  const perSwing = cellsPerStrike(k) * (band.fill || 1);
  const swings = Math.ceil(cells / perSwing);
  const mineS = swings / (res.mineRate * k.mineMul);
  const walk = res.kmh / 3.6;
  const climb = walk * BAL.climbSpeedFactor;
  const mFull = o.load ? loadMul(massKg * 1000 / k.capG) : 1;
  let haulS;
  if (band.haul !== undefined) {
    haulS = band.haul;
  } else {
    const out = band.dh / walk + vertTime(band.dv, climb, true);
    const back = band.dh / (walk * mFull) + band.dv / (climb * mFull);
    haulS = out + back;
  }
  const idle = haulS + BAL.unloadSeconds;
  const deficit = swings * BAL.staminaPerStrike - k.regenPs * idle;
  const restS = o.noRest ? 0 : (deficit > 0 ? deficit / k.regenPs : 0);
  const tripS = mineS + haulS + BAL.unloadSeconds + restS;
  return { cells, massKg, swings, mineS, haulS, restS, tripS, kgph: 3600 * massKg / tripS, cpm: 60 * cells / tripS };
}
function toXp(k, res, band, xp, xpPerKg, opt) {
  const t = trip(k, res, band, opt);
  const n = Math.ceil(xp / (t.massKg * (xpPerKg || 1)) - 1e-9);
  return { n, s: n * t.tripS, t };
}
const RES_MEAN = { mineRate: (REC.mineRateMin + REC.mineRateMax) / 2, kmh: (REC.moveKmhMin + REC.moveKmhMax) / 2, stamina: (REC.staminaMin + REC.staminaMax) / 2 };
const RES_WORST = { mineRate: REC.mineRateMin, kmh: REC.moveKmhMin, stamina: REC.staminaMin };
const RES_BEST = { mineRate: REC.mineRateMax, kmh: REC.moveKmhMax, stamina: REC.staminaMax };
const G_SOIL = MAT.Soil.massGramsPerCell;
const G_GRAVEL = MAT.Gravel.massGramsPerCell;

// ------------------------------------------------------------------ 3. calibration against i2_FR worker 1 (near surface) and i2_C
console.log('## 3. Calibration [meas] vs [est] (load slowdown off: the baseline build has none)');
console.log('');
// Worker ids are serials (1000+), so the first hire is the smallest hiredAt.
const W1 = baseSave ? baseSave.workers.slice().sort((a, b) => a.hiredAt - b.hiredAt)[0] : null;
const RES_W1 = W1 ? { mineRate: W1.resume.mineRate, kmh: W1.resume.moveKmh, stamina: W1.resume.maxStamina } : RES_MEAN;
// Face geometry: worker 1 stood at x=6.1 m with soil in its bag at save time (one sample); the sale point edge is HQ_HALF.
const DH_W1 = W1 ? Math.max(0, W1.agent.x - HQ_HALF) : 4;
const E_BAND = { name: 'E start (soil, dh ' + DH_W1.toFixed(1) + ' m, dv 0.5 m)', g: G_SOIL, dh: DH_W1, dv: 0.5 };
{
  // Calibration always reads the measured log times; --hire1/--hire2 only move the projections.
  const logHire1 = ev.hires[0].t;
  const logHire2 = ev.hires[1] ? ev.hires[1].t : Infinity;
  // The player's 5 kg soil sales pay exactly $45.00 or $49.50 in this log; the first other amount after hire 1 is the worker.
  const firstWorker = ev.sales.find((s) => s.t > logHire1 && Math.abs(s.usd - 45) > 0.01 && Math.abs(s.usd - 49.5) > 0.01);
  const bp1 = ev.buys.find((b) => b.id === 'crew.backpack' && b.level === 1);
  const r1 = ev.buys.find((b) => b.id === 'crew.range' && b.level === 1);
  const tenKgFirst = ev.sales.find((s) => s.t > logHire1 && s.usd >= 100);
  // Worker sales while the player still carried 5 kg (sales >= $100 are 10 kg worker loads) until the second hire.
  const k1Sales = ev.sales.filter((s) => s.usd >= 100 && s.t >= tenKgFirst.t && s.t <= logHire2);
  const k1Mean = (k1Sales[k1Sales.length - 1].t - k1Sales[0].t) / (k1Sales.length - 1);
  const hiredAt = W1 ? W1.hiredAt : logHire1;
  const band = { g: G_SOIL, dh: DH_W1, dv: 0.2 };
  const pa = trip(kit(0, 0), RES_W1, band, { load: false, noRest: true });
  const pb = trip(kit(1, 0), RES_W1, band, { load: false, noRest: true });
  const pc = trip(kit(1, 1), RES_W1, band, { load: false, noRest: true });
  const obs = [
    ['K0 first trip (5 kg, range 0): hire -> first worker sale', firstWorker.t - hiredAt, pa.tripS, 'first_run.txt:' + firstWorker.line + ' ($' + firstWorker.usd + '), save hiredAt'],
    ['10 kg, range 0 (bp L1 at ' + mmss(bp1.t) + ')', tenKgFirst.t - firstWorker.t, pb.tripS, 'first_run.txt:' + firstWorker.line + '->' + tenKgFirst.line],
    ['K1 10 kg, range 1 (range L1 at ' + mmss(r1.t) + '): mean of ' + (k1Sales.length - 1) + ' trips', k1Mean, pc.tripS, 'first_run.txt:' + k1Sales[0].line + '-' + k1Sales[k1Sales.length - 1].line + ' (sales >= $100)']
  ];
  table(['observation', 'measured s', 'model s', 'model/measured', 'source'], obs.map((o) => [o[0], fx(o[1], 1), fx(o[2], 1), fx(o[2] / o[1], 2), o[3]]));
  console.log('- inputs: worker 1 resume ' + RES_W1.mineRate.toFixed(2) + '/s, ' + RES_W1.kmh.toFixed(1) + ' km/h; face dh = x_save - HQ half width = ' + DH_W1.toFixed(2) + ' m [meas, one sample], dv 0.2 m (econ.csv depth 0.15-0.31 m); no rests (stamina 146 is never exhausted on these trips).');
  console.log('- haul legs are geometry / speed (walk = km/h / 3.6, climb = walk x ' + BAL.climbSpeedFactor + '); no fitted constant. The haul distance that would make the K1 row exact is ' + fx(Math.max(0, (k1Mean - pc.mineS - BAL.unloadSeconds) * RES_W1.kmh / 3.6 / 2), 2) + ' m.');
  console.log('- not covered by these observations: stamina rests, depth > 0.3 m, gravel, ranges >= 2, the load slowdown.');
  console.log('');
}
// A calibration: i2_C minutes 0-7 (C kit, 12 workers), measured haul as input so only the mining side is modelled.
const ARUN = P(typeof ARGS.arun === 'string' ? ARGS.arun : 'Logs/Economy/runs/i2_C');
let A_FILL = NaN;
let A_RES = RES_MEAN;
let A_HAUL07 = NaN;
const A_KIT = kit(5, 4, 2, 0);
{
  const lr = csv(path.join(ARUN, 'long_run.csv'));
  const ar = csv(path.join(ARUN, 'auto_run.csv'));
  const r0 = lr.find((r) => +r.minute === 0);
  const r7 = lr.find((r) => +r.minute === 7);
  let crew = 0;
  let n = 0;
  for (const r of lr) {
    if (+r.minute >= 0 && +r.minute < 7) {
      crew += +r.crew;
      n++;
    }
  }
  const measCpm = (r7.cells_mined - r0.cells_mined) / (crew / n) / 7;
  const hauls = ar.filter((r) => +r.minute >= 1 && +r.minute <= 7).map((r) => +r.haul_s_per_trip);
  A_HAUL07 = hauls.reduce((a, b) => a + b, 0) / hauls.length;
  const aSave = readJson(path.join(ARUN, 'save', 'slot0.json'));
  const start = aSave.workers.filter((w) => w.hiredAt < 5);
  A_RES = { mineRate: start.reduce((a, w) => a + w.resume.mineRate, 0) / start.length, kmh: start.reduce((a, w) => a + w.resume.moveKmh, 0) / start.length, stamina: start.reduce((a, w) => a + w.resume.maxStamina, 0) / start.length };
  const band = { g: (G_SOIL + G_GRAVEL) / 2, haul: A_HAUL07 };
  const p = trip(A_KIT, A_RES, band, { load: false });
  A_FILL = measCpm / p.cpm;
  table(['A observation (i2_C, C kit, 0-7 min)', 'measured', 'model (fill 1)', 'model/measured', 'source'], [
    ['cells / worker-min', fx(measCpm, 0), fx(p.cpm, 0), fx(p.cpm / measCpm, 2), rel(path.join(ARUN, 'long_run.csv')) + ' cells_mined, crew']
  ]);
  console.log('- inputs: C kit ' + kitName(A_KIT) + '; start crew mean resume ' + A_RES.mineRate.toFixed(2) + '/s, ' + A_RES.kmh.toFixed(2) + ' km/h (' + start.length + ' workers, save); haul ' + A_HAUL07.toFixed(1) + ' s = mean auto_run.csv haul_s_per_trip min 1-7 [meas]; 165 g/cell.');
  console.log('- implied strike fill (measured / model) = ' + A_FILL.toFixed(2) + ' (also absorbs director overhead and sweep removals that cells_mined does not count). A-scenario estimates below are printed raw and x(1/' + A_FILL.toFixed(2) + ' fill) where noted.');
  console.log('');
}

// ------------------------------------------------------------------ 4. time to Lv10 per worker
console.log('## 4. Time to Lv10 per worker [est] (T1 only, 1 XP/kg, ' + XP_LV10.toLocaleString('en-US') + ' XP; load slowdown ' + (OPT.load ? 'ON (spec 7.3)' : 'off') + ', descent ' + OPT.descent + ')');
console.log('');
const BANDS = [
  { name: 'soil dh4 dv1.25', g: G_SOIL, dh: 4, dv: 1.25 },
  { name: 'gravel dh4 dv4.75', g: G_GRAVEL, dh: 4, dv: 4.75 },
  { name: 'soil dh8 dv1.25', g: G_SOIL, dh: 8, dv: 1.25 },
  { name: 'gravel dh20 dv4.75', g: G_GRAVEL, dh: 20, dv: 4.75 },
  { name: 'T1 dh60 dv3', g: (G_SOIL + G_GRAVEL) / 2, dh: 60, dv: 3 }
];
function perWorkerTable(title, kits, res) {
  console.log('### ' + title);
  console.log('');
  const rows = [];
  for (const k of kits) {
    const r = [kitName(k)];
    for (const b of BANDS) {
      const x = toXp(k, res, b, XP_LV10, 1);
      r.push(fx(x.s / 60, x.s < 600 ? 1 : 0) + ' (' + x.n + ')');
    }
    const t0 = trip(k, res, BANDS[0]);
    r.push(fx(t0.kgph, 0));
    r.push(fx(t0.tripS / t0.massKg, 2));
    rows.push(r);
  }
  table(['kit'].concat(BANDS.map((b) => b.name + ' min (trips)')).concat(['kg/h @' + BANDS[0].name, 's per kg @' + BANDS[0].name]), rows);
}
const BP_ONLY = [];
const LADDER = [];
for (let L = 0; L <= 8; L++) {
  BP_ONLY.push(kit(L, 0));
  LADDER.push(kit(L, L, Math.min(L, 3), Math.min(L, 2)));
}
perWorkerTable('4a. backpack level only (range 0), mean resume ' + RES_MEAN.mineRate + '/s ' + RES_MEAN.kmh + ' km/h stamina ' + RES_MEAN.stamina, BP_ONLY, RES_MEAN);
perWorkerTable('4b. zone-0 ladder (backpack L = range L, mineRate min(L,3), regen min(L,2)) and the C kit, mean resume, fill 1 (raw)', LADDER.concat([A_KIT]), RES_MEAN);
{
  // One full trip of T1 (from Lv1) or Stone (from Lv10): how many levels a single sale crosses at each backpack level.
  const levelAt = (xp) => {
    let L = 1;
    while (L < 60 && CUM[L + 1] !== undefined && CUM[L + 1] <= xp) {
      L++;
    }
    return L === 60 && xp >= CUM[60] ? '60+' : String(L);
  };
  const rows = [];
  for (const L of [0, 2, 4, 5, 6, 8, 9, 10, 12, 14, 16, 18, 20, 24]) {
    const capG = upVal('crew.backpack', L);
    const soilKg = Math.floor(capG / G_SOIL) * G_SOIL / 1000;
    const stoneKg = Math.floor(capG / MAT.Stone.massGramsPerCell) * MAT.Stone.massGramsPerCell / 1000;
    rows.push(['bp L' + L + ' (' + fmtKg(capG / 1000) + ', zone ' + (L === 0 ? 0 : UPG['crew.backpack'].zones[L - 1]) + ')', fx(soilKg, 1), 'Lv' + levelAt(soilKg), fx(Math.ceil(XP_LV10 / soilKg - 1e-9), 0), 'Lv' + levelAt(CUM[10] + 2 * stoneKg)]);
  }
  console.log('### 4c. One full sale [calc]: level reached after a single full T1 trip from Lv1 (0 XP), and a single full Stone trip from Lv10');
  console.log('');
  table(['backpack', 'soil kg per trip', 'Lv after 1 T1 sale', 'T1 trips to Lv10', 'Lv after 1 Stone sale from Lv10'], rows);
}
{
  console.log('### 4d. resume spread at ' + BANDS[0].name + ' (Lv1->2 = ' + XP_LV2 + ' XP and Lv1->10, minutes)');
  console.log('');
  const rows = [];
  for (const k of [LADDER[0], LADDER[1], LADDER[2], LADDER[5], LADDER[8]]) {
    const r = [kitName(k)];
    for (const res of [RES_WORST, RES_MEAN, RES_BEST]) {
      r.push(fx(toXp(k, res, BANDS[0], XP_LV2, 1).s / 60, 1) + ' / ' + fx(toXp(k, res, BANDS[0], XP_LV10, 1).s / 60, 1));
    }
    rows.push(r);
  }
  table(['kit', 'worst 0.5/s 3 km/h 50', 'mean 1.25/s 5 km/h 125', 'best 2/s 7 km/h 200'], rows);
  const cost = (id, L) => {
    let s = 0;
    for (let i = 0; i < L; i++) {
      s += UPG[id].costs[i];
    }
    return s;
  };
  const crows = [];
  for (const L of [1, 2, 3, 4, 5, 6, 7, 8]) {
    const c = cost('crew.backpack', L) + cost('crew.range', L) + cost('crew.mineRate', Math.min(L, 3)) + cost('crew.staminaRegen', Math.min(L, 2));
    crows.push(['ladder L' + L, '$' + (c / 100).toLocaleString('en-US', { maximumFractionDigits: 0 }), 'x (crew + 1)', UPG['crew.backpack'].zones[L - 1] === 0 && UPG['crew.range'].zones[L - 1] === 0 ? 'zone 0' : 'zone >0']);
  }
  console.log('Cumulative price of the ladder per earner [data] Upgrades.json costs (perEarner: price x (1 + crew), Economy.cs NextCost):');
  console.log('');
  table(['kit', 'per earner', 'multiplier', 'zone'], crows);
}

// ------------------------------------------------------------------ 5. WorldGenerator port (strata + deposits; caves ignored)
const f32 = Math.fround;
const M64 = (1n << 64n) - 1n;
function mix(x) {
  x = (x + 0x9E3779B97F4A7C15n) & M64;
  x = ((x ^ (x >> 30n)) * 0xBF58476D1CE4E5B9n) & M64;
  x = ((x ^ (x >> 27n)) * 0x94D049BB133111EBn) & M64;
  return x ^ (x >> 31n);
}
const u64 = (n) => BigInt.asUintN(64, BigInt(n));
function hash2(x, y, seed) {
  const h = mix(((u64(x) * 0xD6E8FEB86659FD93n) & M64) ^ seed);
  return mix(h ^ ((u64(y) * 0x632BE59BD9B4E019n) & M64));
}
function hash3(x, y, z, seed) {
  return mix(hash2(x, y, seed) ^ ((u64(z) * 0x9FB21C651E98DF25n) & M64));
}
function lattice(i, j, seed) {
  return f32(f32(Number(hash2(i, j, seed) >> 40n) * (1 / 16777216)) * 2 - 1);
}
// Math.Round(double) in C# rounds halves to even (cave centres).
function roundHalfEven(v) {
  const f = Math.floor(v);
  const d = v - f;
  if (d > 0.5) {
    return f + 1;
  }
  if (d < 0.5) {
    return f;
  }
  return f % 2 === 0 ? f : f + 1;
}
function floorDiv(a, b) {
  return Math.floor(a / b);
}
function smoothFrac(v, l, scale) {
  const t = f32(f32(v - l * scale) / scale);
  return f32(f32(t * t) * f32(3 - f32(2 * t)));
}
function lerp(a, b, t) {
  return f32(a + f32(f32(b - a) * t));
}
// WorldGenerator.ValueNoise: one cell, same operation order as the chunk fill.
function valueNoise(x, y, sx, sy, seed) {
  const i = floorDiv(x, sx);
  const j = floorDiv(y, sy);
  const tx = smoothFrac(x, i, sx);
  const ty = smoothFrac(y, j, sy);
  const a = lerp(lattice(i, j, seed), lattice(i + 1, j, seed), tx);
  const b = lerp(lattice(i, j + 1, seed), lattice(i + 1, j + 1, seed), tx);
  return lerp(a, b, ty);
}
class Grid {
  constructor(seed, sx, sy, x0, x1, y0, y1) {
    this.sx = sx;
    this.sy = sy;
    this.i0 = floorDiv(x0, sx);
    this.j0 = floorDiv(y0, sy);
    this.ni = floorDiv(x1, sx) + 2 - this.i0;
    this.nj = floorDiv(y1, sy) + 2 - this.j0;
    this.d = new Float32Array(this.ni * this.nj);
    for (let jj = 0; jj < this.nj; jj++) {
      for (let ii = 0; ii < this.ni; ii++) {
        this.d[jj * this.ni + ii] = lattice(this.i0 + ii, this.j0 + jj, seed);
      }
    }
  }
  at(x, y) {
    const i = floorDiv(x, this.sx);
    const j = floorDiv(y, this.sy);
    const tx = smoothFrac(x, i, this.sx);
    const ty = smoothFrac(y, j, this.sy);
    const b0 = (j - this.j0) * this.ni + (i - this.i0);
    const a = lerp(this.d[b0], this.d[b0 + 1], tx);
    const b = lerp(this.d[b0 + this.ni], this.d[b0 + this.ni + 1], tx);
    return lerp(a, b, ty);
  }
}
class Gen {
  constructor(seedNum) {
    const seed = u64(seedNum);
    this.strata = WG.strata.map((d, i) => ({
      mat: MAT[d.material].id,
      maxD: d.maxDepth >= 1e8 ? Infinity : Math.round(f32(f32(d.maxDepth) * 100)),
      jit: f32(f32(d.jitterMeters) * 100),
      js: Math.max(4, d.jitterScale),
      seed: mix(seed ^ u64(i * 7919 + 13)),
      cache: new Map()
    }));
    this.deposits = WG.deposits.map((d, i) => ({
      mat: MAT[d.material].id,
      min: Math.round(f32(f32(d.minDepth) * 100)),
      max: Math.round(f32(f32(d.maxDepth) * 100)),
      fade: Math.max(1, Math.round(f32(f32(d.fadeMeters) * 100))),
      thr: f32(d.threshold),
      sx: Math.max(4, d.scaleX),
      sy: Math.max(4, d.scaleY),
      ds: Math.max(2, d.detailScale),
      w: f32(Math.max(0, Math.min(1, d.detailWeight))),
      seed: mix(seed ^ u64(i * 104729 + 977))
    }));
    // Caves (WorldGenerator.Caves.cs InitCaves): needed to tell natural air from dug air in run snapshots.
    const c = WG.caves || {};
    const wob = f32(Math.max(0, Math.min(0.45, f32(c.wobble))));
    const rxMin = f32(f32(c.radiusXMin) * 100);
    const ryMin = f32(f32(c.radiusYMin) * 100);
    this.cv = {
      on: !!c.enabled && c.chance > 0,
      W: Math.max(400, Math.round(c.regionWidth * 100)),
      H: Math.max(400, Math.round(c.regionHeight * 100)),
      margin: Math.max(10, Math.round(c.marginMeters * 100)),
      minD: Math.max(1, Math.round(c.minDepth * 100)),
      campHalf: Math.round(c.campHalfWidth * 100),
      campDepth: Math.round(c.campDepth * 100),
      chance: f32(c.chance),
      rxMin,
      rxMax: Math.max(rxMin, f32(f32(c.radiusXMax) * 100)),
      ryMin,
      ryMax: Math.max(ryMin, f32(f32(c.radiusYMax) * 100)),
      wobble: wob,
      inner2: f32(f32(1 - wob) * f32(1 - wob)),
      outer2: f32(f32(1 + wob) * f32(1 + wob)),
      seed: mix(seed ^ 0x5EC0CA7En),
      wa: mix(seed ^ 0xC0B1E5n),
      wb: mix(seed ^ 0xB0B1E5n),
      cache: new Map()
    };
  }
  caveRand(rx, ry, i) {
    return f32(Number(hash3(rx, ry, i, this.cv.seed) >> 40n) * (1 / 16777216));
  }
  // WorldGenerator.BuildCave: the one cave of a region (or none), float32 where the C# uses float, double where it uses double.
  buildCave(rx, ry) {
    const C = this.cv;
    const cave = { exists: false };
    if (!C.on || this.caveRand(rx, ry, 0) >= C.chance) {
      return cave;
    }
    const ax0 = rx * C.W + C.margin;
    const ax1 = rx * C.W + C.W - 1 - C.margin;
    const ay0 = ry * C.H + C.margin;
    const ay1 = Math.min(ry * C.H + C.H - 1 - C.margin, -C.minD - 1);
    if (ax1 - ax0 < 100 || ay1 - ay0 < 100) {
      return cave;
    }
    const R = (i) => this.caveRand(rx, ry, i);
    const e0 = { Ox: 0, Oy: 0 };
    const e1 = { Ox: 0, Oy: 0, Rx: 0, Ru: 0, Rd: 0 };
    const e2 = { Ox: 0, Oy: 0, Rx: 0, Ru: 0, Rd: 0 };
    e0.Rx = lerp(C.rxMin, C.rxMax, R(1));
    e0.Ru = lerp(C.ryMin, Math.max(C.ryMin, Math.min(C.ryMax, f32(e0.Rx * f32(0.8)))), R(2));
    e0.Rd = f32(e0.Ru * f32(0.7));
    let count = 1;
    const kind = R(3);
    const side = R(4) < 0.5 ? -1 : 1;
    if (kind >= f32(0.4) && kind < f32(0.72)) {
      e1.Rx = f32(e0.Rx * lerp(f32(0.5), f32(0.8), R(5)));
      e1.Ru = f32(e0.Ru * lerp(f32(0.6), f32(0.95), R(6)));
      e1.Rd = f32(e1.Ru * f32(0.7));
      e1.Ox = f32(f32(side * e0.Rx) * lerp(f32(0.55), f32(0.95), R(7)));
      e1.Oy = f32(f32(f32(R(8) - f32(0.5)) * e0.Ru) * f32(0.8));
      count = 2;
    } else if (kind >= f32(0.72)) {
      e1.Rx = lerp(300, 600, R(5));
      e1.Ru = lerp(75, 100, R(6));
      e1.Rd = f32(e1.Ru * f32(0.75));
      e1.Ox = f32(side * f32(e0.Rx + f32(e1.Rx * f32(0.7))));
      e1.Oy = f32(-e0.Rd + f32(e1.Rd * lerp(f32(0.8), f32(1.4), R(7))));
      count = 2;
      if (R(8) < 0.5) {
        e2.Rx = lerp(100, 170, R(9));
        e2.Ru = lerp(80, 130, R(10));
        e2.Rd = f32(e2.Ru * f32(0.7));
        e2.Ox = f32(e1.Ox + f32(f32(side * e1.Rx) * f32(0.9)));
        e2.Oy = f32(f32(f32(e1.Oy - e1.Rd) + e2.Rd) + f32(f32(R(11) - f32(0.5)) * 40));
        count = 3;
      }
    }
    const wmax = f32(1 + C.wobble);
    const extent = (n) => {
      const es = [e0, e1, e2];
      const r = { minX: Infinity, maxX: -Infinity, minY: Infinity, maxY: -Infinity };
      for (let i = 0; i < n; i++) {
        const e = es[i];
        r.minX = Math.min(r.minX, f32(e.Ox - f32(e.Rx * wmax)));
        r.maxX = Math.max(r.maxX, f32(e.Ox + f32(e.Rx * wmax)));
        r.minY = Math.min(r.minY, f32(e.Oy - f32(e.Rd * wmax)));
        r.maxY = Math.max(r.maxY, f32(e.Oy + f32(e.Ru * wmax)));
      }
      return r;
    };
    const tooBig = (E) => f32(f32(E.maxX - E.minX) + 2) > ax1 - ax0 || f32(f32(E.maxY - E.minY) + 2) > ay1 - ay0;
    let E = extent(count);
    while (count > 1 && tooBig(E)) {
      count--;
      E = extent(count);
    }
    if (tooBig(E)) {
      return cave;
    }
    const cx = ax0 + 1.0 - E.minX + R(12) * (ax1 - ax0 - 2.0 - f32(E.maxX - E.minX));
    const cy = ay0 + 1.0 - E.minY + R(13) * (ay1 - ay0 - 2.0 - f32(E.maxY - E.minY));
    cave.count = count;
    cave.e = [e0, e1, e2].map((e, i) => ({ cx: roundHalfEven(cx + e.Ox), cy: roundHalfEven(cy + e.Oy), ix: i < count ? f32(1 / e.Rx) : 0, iu: i < count ? f32(1 / e.Ru) : 0, id: i < count ? f32(1 / e.Rd) : 0 }));
    cave.minX = Math.floor(cx + E.minX) - 1;
    cave.maxX = Math.ceil(cx + E.maxX) + 1;
    cave.minY = Math.floor(cy + E.minY) - 1;
    cave.maxY = Math.ceil(cy + E.maxY) + 1;
    if (cave.maxX >= -C.campHalf && cave.minX <= C.campHalf && cave.maxY >= -C.campDepth) {
      return cave;
    }
    cave.exists = true;
    return cave;
  }
  // WorldGenerator.IsCaveCell (x, y in cells, y < 0 underground).
  isCave(x, y) {
    const C = this.cv;
    if (!C.on || y > -C.minD) {
      return false;
    }
    const rx = floorDiv(x, C.W);
    const ry = floorDiv(y, C.H);
    const key = rx + ',' + ry;
    let c = C.cache.get(key);
    if (c === undefined) {
      c = this.buildCave(rx, ry);
      C.cache.set(key, c);
    }
    if (!c.exists || x < c.minX || x > c.maxX || y < c.minY || y > c.maxY) {
      return false;
    }
    let d = Infinity;
    for (let i = 0; i < c.count; i++) {
      const e = c.e[i];
      const dx = f32(f32(x - e.cx) * e.ix);
      const ly = y - e.cy;
      const dy = f32(f32(ly) * (ly >= 0 ? e.iu : e.id));
      d = Math.min(d, f32(f32(dx * dx) + f32(dy * dy)));
    }
    if (d <= C.inner2) {
      return true;
    }
    if (d >= C.outer2) {
      return false;
    }
    const t = f32(1 + f32(C.wobble * f32(f32(f32(0.72) * valueNoise(x, y, 110, 70, C.wa)) + f32(f32(0.28) * valueNoise(x, y, 23, 17, C.wb)))));
    return d <= f32(t * t);
  }
  boundary(k, x) {
    const st = this.strata[k];
    if (st.maxD === Infinity || st.jit <= 0) {
      return st.maxD;
    }
    const i = floorDiv(x, st.js);
    let a = st.cache.get(i);
    if (a === undefined) {
      a = lattice(i, 0, st.seed);
      st.cache.set(i, a);
    }
    let b = st.cache.get(i + 1);
    if (b === undefined) {
      b = lattice(i + 1, 0, st.seed);
      st.cache.set(i + 1, b);
    }
    return st.maxD + Math.trunc(f32(st.jit * lerp(a, b, smoothFrac(x, i, st.js))));
  }
  // Grids for every deposit that can occur between depth cells dTop..dBot over x0..x1 (y = -depth).
  prepare(x0, x1, dTop, dBot) {
    this.active = [];
    for (const dp of this.deposits) {
      if (dBot < dp.min - dp.fade || dTop > dp.max + dp.fade) {
        continue;
      }
      this.active.push({ dp, p: new Grid(dp.seed, dp.sx, dp.sy, x0, x1, -dBot, -dTop), q: new Grid(dp.seed ^ 0xABCDEFn, dp.ds, dp.ds, x0, x1, -dBot, -dTop) });
    }
  }
  thr(dp, depth) {
    let fade = 1;
    if (depth < dp.min) {
      fade = f32(1 - f32(f32(dp.min - depth) / dp.fade));
    } else if (depth > dp.max) {
      fade = f32(1 - f32(f32(depth - dp.max) / dp.fade));
    }
    fade = Math.max(0, Math.min(1, fade));
    return f32(dp.thr + f32(f32(1 - fade) * f32(f32(1.01) - dp.thr)));
  }
  // Base material (no caves) and the stratum rock of a cell; bounds = per-column stratum boundaries.
  cell(x, depth, bounds) {
    let sm = this.strata[this.strata.length - 1].mat;
    for (let k = 0; k < this.strata.length; k++) {
      if (depth < bounds[k]) {
        sm = this.strata[k].mat;
        break;
      }
    }
    let m = sm;
    const y = -depth;
    for (const a of this.active) {
      const dp = a.dp;
      if (depth < dp.min - dp.fade || depth > dp.max + dp.fade) {
        continue;
      }
      const v = f32(f32(a.p.at(x, y) * f32(1 - dp.w)) + f32(a.q.at(x, y) * dp.w));
      if (v > this.thr(dp, depth)) {
        m = dp.mat;
      }
    }
    return [m, sm];
  }
  bounds(x) {
    return this.strata.map((s, k) => this.boundary(k, x));
  }
}
function rleDecode(buf, n) {
  const out = new Uint8Array(n);
  let o = 0;
  let i = 0;
  while (i < buf.length && o < n) {
    let run = 0;
    let shift = 0;
    for (;;) {
      const b = buf[i++];
      run += (b & 0x7F) * Math.pow(2, shift);
      if ((b & 0x80) === 0) {
        break;
      }
      shift += 7;
    }
    const v = buf[i++];
    const end = Math.min(n, o + run);
    for (; o < end; o++) {
      out[o] = v;
    }
  }
  return out;
}
// Compares every non-air, non-bridge saved cell (chunk stride) with the port; dug cells are air and are skipped.
// Cave check: a cell the cave port calls cave must be air in the save (caves are air at generation; only a foundation refills).
function validate(saveFile, filter, stride) {
  const s = readJson(saveFile);
  const g = new Gen(s.seed);
  let n = 0;
  let bad = 0;
  let chunks = 0;
  let cave = 0;
  let caveSolid = 0;
  for (const c of s.chunks) {
    if (c.allAir || !c.rle || !filter(c)) {
      continue;
    }
    chunks++;
    const cells = rleDecode(Buffer.from(c.rle, 'base64'), 65536);
    const ox = c.x * 256;
    const oy = c.y * 256;
    g.prepare(ox, ox + 255, Math.max(0, -(oy + 255)), -oy);
    for (let lx = 0; lx < 256; lx += stride) {
      const x = ox + lx;
      const b = g.bounds(x);
      for (let ly = 0; ly < 256; ly += stride) {
        const y = oy + ly;
        if (y >= 0) {
          continue;
        }
        const v = cells[ly * 256 + lx];
        if (g.isCave(x, y)) {
          cave++;
          if (v !== 0) {
            caveSolid++;
          }
        }
        if (v === 0 || v === MAT.Bridge.id) {
          continue;
        }
        n++;
        if (g.cell(x, -y, b)[0] !== v) {
          bad++;
        }
      }
    }
  }
  return { n, bad, chunks, seed: s.seed, cave, caveSolid };
}
let PORT_OK = false;
if (!ARGS['no-validate']) {
  console.log('## 5. WorldGenerator port validation [meas] (saved chunk cells vs port; caves ignored, air and bridge cells skipped)');
  console.log('');
  const rows = [];
  const fr = validate(BASE_SAVE, () => true, 1);
  rows.push([rel(BASE_SAVE), fr.seed, fr.chunks, 'all, stride 1', fr.n, fr.bad, fx(100 * fr.bad / Math.max(1, fr.n), 4) + '%']);
  const aSave = path.join(ARUN, 'save', 'slot0.json');
  const ab = validate(aSave, (c) => c.y >= -3, 2);
  rows.push([rel(aSave), ab.seed, ab.chunks, 'y -1..-3 (0-7.68 m), stride 2', ab.n, ab.bad, fx(100 * ab.bad / Math.max(1, ab.n), 4) + '%']);
  const ad = validate(aSave, (c) => c.y < -3 && (c.y % 20 === 0) && c.x % 3 === 0, 4);
  rows.push([rel(aSave), ad.seed, ad.chunks, 'deep sample (y%20=0, x%3=0), stride 4', ad.n, ad.bad, fx(100 * ad.bad / Math.max(1, ad.n), 4) + '%']);
  table(['save', 'seed', 'chunks', 'cells', 'compared', 'mismatch', 'rate'], rows);
  const tot = fr.n + ab.n + ad.n;
  const totBad = fr.bad + ab.bad + ad.bad;
  const caveN = fr.cave + ab.cave + ad.cave;
  const caveBad = fr.caveSolid + ab.caveSolid + ad.caveSolid;
  PORT_OK = totBad <= tot * 0.001 && caveBad <= caveN * 0.001;
  console.log('- port ' + (PORT_OK ? 'VALIDATED' : 'NOT VALIDATED') + ': ' + totBad + ' / ' + tot + ' mismatches (gate 0.1%); cave port: ' + caveN + ' sampled cells called cave, ' + caveBad + ' of them solid in the save (gate 0.1%).');
  console.log('');
  if (!PORT_OK) {
    exitCode = exitCode || 3;
  }
}

// ------------------------------------------------------------------ 6. T1 supply in the 0-7 m band around the camp
const SUPPLY = {};
if (!ARGS['no-supply']) {
  const seeds = String(ARGS.seeds || '20261127,1,2,9173').split(',').map((s) => s.trim()).filter((s) => s.length);
  const stride = Math.max(1, +(ARGS.stride || 4));
  const half = Math.max(10, +(ARGS.half || 60));
  const dBot = 850;
  const rings = [[0, 5], [5, 10], [10, 20], [20, 40], [40, half]];
  console.log('## 6. T1 supply in the 0-8.5 m band, |x| <= ' + half + ' m from the HQ centre [calc] (port of WorldGenerator, stride ' + stride + ' cells, caves ignored)');
  console.log('');
  console.log('Eligible for Lv1-9 = tier(material) = 1 AND tier(stratum rock) = 1 (PHASE1_SURVEY 4.1). Obstacles = T3/T4 cells inside the T1 strata. "T1 in Stone" = T1 material below the Gravel floor (C1 bypass candidates, scan depth only).');
  console.log('');
  const quota = XP_LV10;
  for (const sd of seeds) {
    const g = new Gen(sd);
    const x0 = -half * 100;
    const x1 = half * 100;
    g.prepare(x0, x1, 1, dBot);
    const colElig = new Map();
    const ring = rings.map(() => ({ elig: 0, solidT1Strata: 0, obst: 0, obstT4: 0, t1Stone: 0, floorMin: Infinity, floorMax: -Infinity, floorSum: 0, cols: 0 }));
    const area = stride * stride;
    for (let x = x0; x < x1; x += stride) {
      const ax = Math.abs(x + stride / 2) / 100;
      const ri = rings.findIndex((r) => ax >= r[0] && ax < r[1]);
      if (ri < 0) {
        continue;
      }
      const R = ring[ri];
      const b = g.bounds(x);
      const floor = b[1];
      R.floorMin = Math.min(R.floorMin, floor);
      R.floorMax = Math.max(R.floorMax, floor);
      R.floorSum += floor;
      R.cols++;
      let colG = 0;
      for (let d = 1; d <= dBot; d += stride) {
        const c = g.cell(x, d, b);
        const mt = TIER_BY_ID[c[0]];
        const st = TIER_BY_ID[c[1]];
        const grams = MAT_BY_ID[c[0]].massGramsPerCell * area;
        if (st === 1) {
          R.solidT1Strata += area;
          if (mt === 1) {
            R.elig += grams;
            colG += grams;
          } else {
            R.obst += area;
            if (mt === 4) {
              R.obstT4 += area;
            }
          }
        } else if (mt === 1) {
          R.t1Stone += grams;
        }
      }
      colElig.set(x, colG);
    }
    const rows = [];
    let cum = 0;
    for (let i = 0; i < rings.length; i++) {
      const R = ring[i];
      cum += R.elig;
      rows.push([rings[i][0] + '-' + rings[i][1] + ' m', fx(R.elig / 1e6, 1), fx(cum / 1e6, 1), fx(cum / 1000 / quota, 0), fx(100 * R.obst / Math.max(1, R.solidT1Strata), 1) + '%', fx(R.t1Stone / 1e6, 2),
        fx(R.floorMin / 100, 2) + ' / ' + fx(R.floorSum / R.cols / 100, 2) + ' / ' + fx(R.floorMax / 100, 2)]);
    }
    console.log('### seed ' + sd);
    console.log('');
    table(['|x| ring', 'eligible T1 t', 'cumulative t', 'cumulative Lv1->10 quotas', 'obstacle share (T3/T4 in T1 strata)', 'T1 in Stone t', 'Gravel floor m min/mean/max'], rows);
    // Face distance after N quotas are dug out from the camp outward (both sides).
    const xs = Array.from(colElig.keys()).sort((a, b) => Math.abs(a) - Math.abs(b));
    const need = [5, 12, 50, 100, 500, 1000];
    const rN = {};
    let acc = 0;
    let ni = 0;
    for (const x of xs) {
      acc += colElig.get(x);
      while (ni < need.length && acc >= need[ni] * quota * 1000) {
        rN[need[ni]] = Math.abs(x) / 100;
        ni++;
      }
    }
    SUPPLY[sd] = { rN, ring, cum };
    console.log('- face distance |x| after N Lv1->10 quotas (' + quota.toLocaleString('en-US') + ' kg each) are dug from the camp outward: ' + need.map((n) => 'N=' + n + ': ' + (rN[n] !== undefined ? fx(rN[n], 1) + ' m' : '>' + half + ' m')).join(', '));
    const obstAll = ring.reduce((a, R) => a + R.obst, 0);
    const obstT4 = ring.reduce((a, R) => a + R.obstT4, 0);
    const solidAll = ring.reduce((a, R) => a + R.solidT1Strata, 0);
    console.log('- obstacles by tier (QA F4): T4 (iron) ' + fx(obstT4 / area, 0) + ' sampled cells = ' + fx(100 * obstT4 / Math.max(1, solidAll), 3) + '% of the T1-strata solid; the rest (' + fx(100 * (obstAll - obstT4) / Math.max(1, obstAll), 1) + '% of obstacles) is T3 (coal, copper).');
    console.log('');
  }
}

// ------------------------------------------------------------------ 7. measured A band consumption (i2_C end save)
let A_FACE = { left: NaN, right: NaN };
let A_UNLOCK2 = NaN;
let A_LV10 = NaN;
{
  const aSave = readJson(path.join(ARUN, 'save', 'slot0.json'));
  // Chunk rows y = -1..-3 cover 0-7.68 m. A chunk missing from the save was never modified, so its band is intact
  // (caves start at 6 m and never inside the +-20 m camp, WorldGen.json caves).
  const byX = new Map();
  for (const c of aSave.chunks) {
    if (c.y < -3 || c.y > -1) {
      continue;
    }
    let air = 65536;
    if (!c.allAir) {
      const cells = rleDecode(Buffer.from(c.rle, 'base64'), 65536);
      air = 0;
      for (let i = 0; i < 65536; i++) {
        if (cells[i] === 0) {
          air++;
        }
      }
    }
    byX.set(c.x, (byX.get(c.x) || 0) + air);
  }
  const shares = [];
  for (let x = -6; x <= 6; x++) {
    shares.push({ x, air: (byX.get(x) || 0) / (3 * 65536), saved: byX.has(x) });
  }
  console.log('## 7. Measured A band consumption [meas] ' + rel(path.join(ARUN, 'save', 'slot0.json')) + ' (end of run, game min ' + (aSave.simTime / 60).toFixed(1) + ', crew ' + aSave.workers.length + ')');
  console.log('');
  table(['chunk x', 'x range m', 'air share 0-7.68 m'], shares.map((s) => [String(s.x), fx(s.x * 2.56, 2) + '..' + fx(s.x * 2.56 + 2.56, 2), s.saved ? fx(100 * s.air, 0) + '%' : '0% (not in save: untouched)']));
  // Face = inner edge of the first column, walking outward from the HQ centre, whose band is less than half dug.
  const right = shares.filter((s) => s.x >= 0).find((s) => s.air < 0.5);
  const left = shares.filter((s) => s.x < 0).sort((a, b) => b.x - a.x).find((s) => s.air < 0.5);
  A_FACE = { right: right ? right.x * 2.56 : 6 * 2.56, left: left ? -(left.x + 1) * 2.56 : 6 * 2.56 };
  console.log('- nearest < 50% dug column edge from the HQ centre: right ' + fx(A_FACE.right, 2) + ' m, left ' + fx(A_FACE.left, 2) + ' m; the HQ footprint is +-' + HQ_HALF + ' m, so intact T1 starts at the sale point edge.');
  console.log('- i2_C dug a shaft column (chunk 2: x 5.1-7.7 m) through the band; the rest of the band within +-13 m is 55-100% intact after ' + (aSave.simTime / 60).toFixed(0) + ' min.');
  console.log('');
}

// ------------------------------------------------------------------ 8. recruitment timeline (C5)
{
  console.log('## 8. Resume arrivals after crew.recruit [calc from meas] (firstResumeImmediately, interval = ' + REC.baseIntervalSeconds + ' s x resumeRate value)');
  console.log('');
  const rows = [];
  for (const L of [0, 1, 2, 3]) {
    const I = REC.baseIntervalSeconds * Math.max(0.05, upVal('crew.resumeRate', L));
    const r = ['resumeRate L' + L + ' (I ' + fx(I, 0) + ' s)'];
    for (const k of [1, 2, 3, 4, 5, 6, 7, 8]) {
      r.push(mmss(INPUT.recruit + (k - 1) * I));
    }
    rows.push(r);
  }
  table(['interval', 'resume 1', '2', '3', '4', '5', '6', '7', '8'], rows);
  console.log('- with a 5-worker cap the 5th hire cannot be earlier than resume 5 (' + mmss(INPUT.recruit + 4 * REC.baseIntervalSeconds) + ' at L0); measured hires 1/2 at ' + mmss(INPUT.hire1) + ' / ' + mmss(INPUT.hire2) + '.');
  console.log('');
}

// ------------------------------------------------------------------ 9. E projections (measured timings as inputs)
function simulate(startS, res, band, schedule, targets, endS, opt) {
  const o = Object.assign({}, OPT, opt || {});
  let t = startS;
  let xpKg = 0;
  let st = res.stamina;
  const hit = {};
  let trips = 0;
  const kitAt = (tt) => {
    let k = schedule[0].kit;
    for (const s of schedule) {
      if (s.t <= tt) {
        k = s.kit;
      }
    }
    return k;
  };
  while (t < endS && targets.some((x) => hit[x] === undefined)) {
    const walk = res.kmh / 3.6;
    const climb = walk * BAL.climbSpeedFactor;
    const out = band.dh / walk + vertTime(band.dv, climb, true);
    // The kit in force when mining starts decides the bag size (i2_FR bought bp L1 one second after a sale).
    const k = kitAt(t + out);
    st = Math.min(res.stamina, st + k.regenPs * out);
    t += out;
    const cells = Math.floor(k.capG / band.g);
    const perSwing = cellsPerStrike(k) * (band.fill || 1);
    const swings = Math.ceil(cells / perSwing);
    const swingS = 1 / (res.mineRate * k.mineMul);
    for (let i = 0; i < swings; i++) {
      if (st < BAL.staminaPerStrike) {
        t += (0.98 * res.stamina - st) / k.regenPs;
        st = 0.98 * res.stamina;
      }
      st -= BAL.staminaPerStrike;
      t += swingS;
    }
    const massKg = cells * band.g / 1000;
    const m = o.load ? loadMul(massKg * 1000 / k.capG) : 1;
    const back = band.dh / (walk * m) + band.dv / (climb * m) + BAL.unloadSeconds;
    st = Math.min(res.stamina, st + k.regenPs * back);
    t += back;
    xpKg += massKg;
    trips++;
    for (const x of targets) {
      if (hit[x] === undefined && xpKg >= x) {
        hit[x] = { t, trips };
      }
    }
  }
  return hit;
}
let E_PROJ = {};
{
  console.log('## 9. E projections [est] (first worker from the measured hire time; kit changes at the measured purchase times, frozen after the log ends at 15:00)');
  console.log('');
  const sched = [{ t: 0, kit: kit(0, 0) }];
  let bp = 0;
  let rg = 0;
  let mr = 0;
  let sr = 0;
  for (const b of ev.buys) {
    if (b.id === 'crew.backpack') {
      bp = b.level;
    } else if (b.id === 'crew.range') {
      rg = b.level;
    } else if (b.id === 'crew.mineRate') {
      mr = b.level;
    } else if (b.id === 'crew.staminaRegen') {
      sr = b.level;
    } else {
      continue;
    }
    sched.push({ t: b.t, kit: kit(bp, rg, mr, sr) });
  }
  const end = 600 * 60;
  const rows = [];
  const resumes = [['i2_FR worker 1 (measured resume)', RES_W1], ['worst resume', RES_WORST], ['mean resume', RES_MEAN], ['best resume', RES_BEST]];
  // QA F5: the E-minimal gate is judged against the model value of the resume actually hired (--resume mineRate,kmh,stamina).
  if (typeof ARGS.resume === 'string') {
    const r = ARGS.resume.split(',').map(Number);
    if (r.length === 3 && r.every((v) => Number.isFinite(v) && v > 0)) {
      resumes.push(['--resume ' + ARGS.resume + ' [input]', { mineRate: r[0], kmh: r[1], stamina: r[2] }]);
    } else {
      console.log('- ignored --resume ' + ARGS.resume + ' (expected mineRate,kmh,stamina, all > 0)');
    }
  }
  for (const [name, res] of resumes) {
    const h = simulate(INPUT.hire1, res, E_BAND, sched, [XP_LV2, XP_LV10], end);
    const m = simulate(INPUT.hire1, res, E_BAND, [{ t: 0, kit: kit(0, 0) }], [XP_LV2, XP_LV10], end);
    rows.push([name, h[XP_LV2] ? mmss(h[XP_LV2].t) + ' (+' + fx((h[XP_LV2].t - INPUT.hire1) / 60, 1) + ')' : '-', h[XP_LV10] ? mmss(h[XP_LV10].t) + ' (+' + fx((h[XP_LV10].t - INPUT.hire1) / 60, 1) + ')' : '-',
      m[XP_LV2] ? fx((m[XP_LV2].t - INPUT.hire1) / 60, 1) : '-', m[XP_LV10] ? fx(m[XP_LV10].t / 60, 0) + ' (+' + fx((m[XP_LV10].t - INPUT.hire1) / 60, 0) + ')' : '>600']);
    E_PROJ[name] = { normal: h, minimal: m };
  }
  console.log('- band: ' + E_BAND.name + '; hire1 = ' + mmss(INPUT.hire1) + (ARGS.hire1 ? ' [input, --hire1]' : ' [meas]') + '; schedule: ' + sched.slice(1).map((s) => mmss(s.t) + ' ' + kitName(s.kit)).join('; '));
  console.log('');
  table(['resume', 'normal (frozen K1): Lv2 at (min after hire)', 'normal: Lv10 at (min after hire)', 'minimal (K0 forever): Lv1->2 min', 'minimal: Lv10 game min (after hire)'], rows);
}

// ------------------------------------------------------------------ A baseline first removal per tier (QA F1, F4); printed in section 13
// auto_run.csv deepest_sale_m is the depth of the deepest sale-point facility (AutomationRunner.Long.cs: max(-f.y) over
// Facilities with IsSalePoint, i.e. HQ or outpost), so it cannot date the sale of any material. The first removal of a tier is
// dated from the run's snapshots instead: a removed cell is air in a saved chunk that the cave port does not call cave, and its
// original material comes from the port. Strikes raise long_run.csv deepest_mined_m (GameWorld.OnStrikeCompleted), so the
// front had reached the shallowest removed cell of a tier before any cell of that tier was struck: that dates the first
// removal from below. The shaft lane gives an approximate upper date (its bottom moves on when 7 of 10 row samples are open,
// MineDirector.Shaft.cs ScanBottom, so a wall ledge may stay). Proxy = front minute + measured sale leg of that minute.
const A_TIERS = [2, 3, 4, 5, 6];
const TIER_START = {};
let A_ONSET = null;
{
  const g0 = new Gen(1);
  for (const t of A_TIERS) {
    let s = Infinity;
    for (const dp of g0.deposits) {
      if (TIER_BY_ID[dp.mat] === t) {
        s = Math.min(s, dp.min - dp.fade);
      }
    }
    for (let i = 1; i < g0.strata.length; i++) {
      if (TIER_BY_ID[g0.strata[i].mat] === t) {
        s = Math.min(s, g0.strata[i - 1].maxD - Math.ceil(g0.strata[i - 1].jit) - 1);
      }
    }
    TIER_START[t] = s;
  }
}
function firstRemoval(file, tiers) {
  const s = readJson(file);
  const g = new Gen(s.seed);
  const found = {};
  const left = new Set(tiers);
  const startOf = () => Math.min(...Array.from(left).map((t) => TIER_START[t]));
  const rowsByY = new Map();
  for (const c of s.chunks) {
    if (c.y > -1 || (!c.allAir && !c.rle)) {
      continue;
    }
    if (!rowsByY.has(c.y)) {
      rowsByY.set(c.y, []);
    }
    rowsByY.get(c.y).push(c);
  }
  let cave = 0;
  let caveSolid = 0;
  for (const cy of Array.from(rowsByY.keys()).sort((a, b) => b - a)) {
    if (left.size === 0) {
      break;
    }
    const start = startOf();
    if (-cy * 256 < start) {
      continue;
    }
    const hit = {};
    for (const c of rowsByY.get(cy)) {
      const cells = c.allAir ? null : rleDecode(Buffer.from(c.rle, 'base64'), 65536);
      const ox = c.x * 256;
      const oy = c.y * 256;
      g.prepare(ox, ox + 255, Math.max(0, -(oy + 255)), -oy);
      const bounds = new Array(256);
      const inChunk = new Set();
      for (let ly = 255; ly >= 0 && inChunk.size < left.size; ly--) {
        const depth = -(oy + ly);
        if (depth < start) {
          continue;
        }
        for (let lx = 0; lx < 256; lx++) {
          const x = ox + lx;
          const v = cells ? cells[ly * 256 + lx] : 0;
          const sampled = (lx & 3) === 0 && (ly & 3) === 0;
          if (v !== 0) {
            if (sampled && g.isCave(x, -depth)) {
              cave++;
              caveSolid++;
            }
            continue;
          }
          if (g.isCave(x, -depth)) {
            if (sampled) {
              cave++;
            }
            continue;
          }
          if (bounds[lx] === undefined) {
            bounds[lx] = g.bounds(x);
          }
          const m = g.cell(x, depth, bounds[lx])[0];
          const t = TIER_BY_ID[m];
          if (!left.has(t) || inChunk.has(t)) {
            continue;
          }
          inChunk.add(t);
          if (!hit[t] || depth < hit[t].d) {
            hit[t] = { d: depth, x, key: MAT_BY_ID[m].key };
          }
        }
      }
    }
    for (const t of Object.keys(hit)) {
      found[t] = hit[t];
      left.delete(+t);
    }
  }
  // Upper date: the first cell of each found tier inside a shaft lane of this snapshot (port only, caves excluded).
  const lanes = s.automation && s.automation.lanes ? s.automation.lanes : [];
  for (const t of Object.keys(found)) {
    let best = null;
    for (const l of lanes) {
      const d0 = Math.max(-l.topY, TIER_START[t]);
      const d1 = Math.min(-l.bottomY, s.maxMinedDepthCells);
      for (let a = d0; a <= d1 && !best; a += 500) {
        const b = Math.min(d1, a + 499);
        g.prepare(l.x0, l.x1, a, b);
        for (let d = a; d <= b && !best; d++) {
          for (let x = l.x0; x <= l.x1; x++) {
            const m = g.cell(x, d, g.bounds(x))[0];
            if (TIER_BY_ID[m] === +t && !g.isCave(x, -d)) {
              best = { d, x, key: MAT_BY_ID[m].key, lane: (l.x0 / 100).toFixed(2) + '..' + ((l.x1 + 1) / 100).toFixed(2) + ' m' };
              break;
            }
          }
        }
      }
      if (best) {
        break;
      }
    }
    found[t].lane = best;
  }
  const fac = s.facilities.filter((f) => f.kind === 0 || f.kind === 1);
  const deepestSalePoint = fac.reduce((a, f) => Math.max(a, -f.y), 0);
  return { found, cave, caveSolid, minute: Math.round(s.simTime / 60), deepestSalePoint, seed: s.seed };
}
{
  const lr = csv(path.join(ARUN, 'long_run.csv'));
  const ar = csv(path.join(ARUN, 'auto_run.csv'));
  const firstMin = (rows, key, cells) => {
    const r = rows.find((x) => Math.round(+x[key] * 100) >= cells);
    return r ? +r.minute : NaN;
  };
  const snaps = ['save_030.json', 'save_060.json', 'save_090.json', 'save_120.json', 'save_150.json', 'save_end.json'].map((f) => path.join(ARUN, f)).filter((f) => fs.existsSync(f));
  const left = new Set(A_TIERS);
  const rows = [];
  const checks = [];
  for (const f of snaps) {
    if (left.size === 0) {
      break;
    }
    const r = firstRemoval(f, Array.from(left));
    const csvSale = ar.find((x) => +x.minute === r.minute);
    checks.push({ file: rel(f), minute: r.minute, csvSale: csvSale ? +csvSale.deepest_sale_m : NaN, salePoint: r.deepestSalePoint, cave: r.cave, caveSolid: r.caveSolid });
    for (const t of Object.keys(r.found)) {
      const h = r.found[t];
      const mFront = firstMin(lr, 'deepest_mined_m', h.d);
      const mLane = h.lane ? firstMin(ar, 'shaft_bottom_m', h.lane.d) : NaN;
      const legRow = ar.find((x) => +x.minute === mFront);
      const leg = legRow ? +legRow.sale_leg_s : NaN;
      const proxy = mFront + leg / 60;
      const floor = Math.max(1.5 * proxy, proxy + 10);
      rows.push({ t: +t, snap: rel(f), key: h.key, d: h.d, x: h.x, mFront, lane: h.lane, mLane, leg, proxy, floor });
      left.delete(+t);
    }
  }
  rows.sort((a, b) => a.t - b.t);
  A_ONSET = { rows, checks, missing: Array.from(left) };
}
const A_FLOOR = {};
for (const r of A_ONSET.rows) {
  A_FLOOR[r.t] = r.floor;
}

// ------------------------------------------------------------------ 10. A projections
{
  console.log('## 10. A projections [est] (C kit at start; later kits = i2_C auto_run.csv up_* columns [meas])');
  console.log('');
  const ar = csv(path.join(ARUN, 'auto_run.csv'));
  const band0 = { g: (G_SOIL + G_GRAVEL) / 2, haul: A_HAUL07 };
  const x0 = toXp(A_KIT, A_RES, band0, XP_LV10, 1, { load: true });
  // Stone top inside the surface shaft lane (port Gravel floor of the lane columns), not the shallowest Gravel floor anywhere (QA F1).
  const aSaveL = readJson(path.join(ARUN, 'save', 'slot0.json'));
  const lane0 = aSaveL.automation && aSaveL.automation.lanes ? aSaveL.automation.lanes.slice().sort((a, b) => b.topY - a.topY)[0] : null;
  let laneStone = 600;
  if (lane0) {
    const gl = new Gen(aSaveL.seed);
    laneStone = Infinity;
    for (let x = lane0.x0; x <= lane0.x1; x++) {
      laneStone = Math.min(laneStone, gl.boundary(1, x));
    }
  }
  const shaftStone = ar.find((r) => Math.round(+r.shaft_bottom_m * 100) >= laneStone);
  const lv10A = x0.s / 60 / A_FILL;
  const stoneTrip = trip(A_KIT, A_RES, { g: MAT.Stone.massGramsPerCell, haul: +(ar.find((r) => +r.minute === 8) || ar[8]).haul_s_per_trip, fill: A_FILL }, { load: true });
  const unlock2A = Math.max(lv10A, shaftStone ? +shaftStone.minute : 0) + stoneTrip.tripS / 60;
  A_UNLOCK2 = unlock2A;
  A_LV10 = lv10A;
  const floor2 = A_FLOOR[2];
  const factor = (floor2 - stoneTrip.tripS / 60) / lv10A;
  const eMean = E_PROJ['mean resume'];
  const eAfter = eMean && eMean.normal[XP_LV10] ? (eMean.normal[XP_LV10].t - INPUT.hire1) / 60 : NaN;
  console.log('- stage 1 with the C kit, measured early haul ' + A_HAUL07.toFixed(1) + ' s: Lv1->10 in ' + x0.n + ' trips = ' + fx(x0.s / 60, 1) + ' min raw, ' + fx(lv10A, 1) + ' min with the measured fill ' + A_FILL.toFixed(2) + '.');
  console.log('- Stone top in the surface shaft lane x ' + (lane0 ? fx(lane0.x0 / 100, 2) + '..' + fx((lane0.x1 + 1) / 100, 2) : '-') + ' m = ' + fx(laneStone / 100, 2) + ' m [calc, port Gravel floor]; shaft bottom reaches it at minute ' + (shaftStone ? shaftStone.minute : '-') + ' in i2_C [meas]; one C-kit Stone trip ~' + fx(stoneTrip.tripS, 0) + ' s.');
  console.log('- unlock2 in A with today\'s curve ~ max(lv10, shaft at Stone) + one Stone trip = ' + fx(unlock2A, 1) + ' min (floor ' + fx(floor2, 1) + ' min, section 13 -> expected FAIL).');
  console.log('- curve-only lever: stage-1 XP x' + fx(factor, 1) + ' would lift A lv10 to the floor; the same factor moves E-normal lv10 (mean resume, frozen K1) from hire + ' + fx(eAfter, 0) + ' min to hire + ' + fx(eAfter * factor, 0) + ' min (E FAIL > 90 min from start).');
  console.log('');
  const rows = [];
  const faceSets = [['HQ edge (i2_C end-save band intact)', Math.max(HQ_HALF, Math.min(A_FACE.left, A_FACE.right))], ['20 m', 20], ['60 m', 60]];
  for (const m of [60, 120, 178]) {
    const r = ar.find((x) => +x.minute === m) || ar[ar.length - 1];
    const k = kit(+r.up_backpack, +r.up_range, +r.up_mine_rate, 0);
    const row = ['min ' + m + ': ' + kitName(k)];
    for (const [, d] of faceSets) {
      const b = { g: (G_SOIL + G_GRAVEL) / 2, dh: Math.max(0, d - HQ_HALF), dv: 3.5 };
      const x = toXp(k, RES_MEAN, b, XP_LV10, 1);
      row.push(fx(x.s / 60, 2) + ' (' + x.n + ')');
    }
    rows.push(row);
  }
  table(['late Lv1 hired at', ...faceSets.map((f) => 'face ' + f[0] + ': min to Lv10 (trips)')], rows);
  console.log('- band for late hires: dv 3.5 m (mid band), dh = face - HQ half width; mean resume; fill 1 (raw). These assume the worker is given T1 work at that face.');
  console.log('');
}

// ------------------------------------------------------------------ 11. fixture thresholds (M1, M4)
let M_ROWS = [];
{
  console.log('## 11. Fixture thresholds M1 / M4 [est] (mean resume, fill 1 raw and with the A fill ' + A_FILL.toFixed(2) + ' for range >= 4)');
  console.log('');
  // Real-save kit from the verifier's read of the save copy: crew.backpack 9, crew.range 10, tool.drill (crew tool = drill), crew.mineRate 0.
  const REAL = kit(9, 10, 0, 0, 'drill');
  const K1 = kit(1, 1, 0, 0);
  const rows = [];
  for (const [kn, k] of [['real-save kit', REAL], ['K1', K1]]) {
    for (const d of [8, 20, 60]) {
      const b = { g: (G_SOIL + G_GRAVEL) / 2, dh: Math.max(0, d - HQ_HALF), dv: 3.5, fill: k.range >= 4 ? A_FILL : 1 };
      const t = trip(k, RES_MEAN, b);
      const x = toXp(k, RES_MEAN, b, XP_LV10, 1);
      rows.push([kn + ': ' + kitName(k), d + ' m', fx(t.tripS / 60, 2), fx(x.s / 60, 1) + ' (' + x.n + ')', fx(Math.max(10, 1.5 * x.s / 60), 0)]);
      M_ROWS.push({ kit: kn, d, first: t.tripS / 60, lv10: x.s / 60 });
    }
  }
  table(['kit', 'T1 face from HQ centre', 'first sale min (1 trip)', 'Lv10 min (trips)', 'M1 lv10 FAIL above = max(10, 1.5 x model)'], rows);
  // M4: real kit, band dug out to about +-8 m, Stone floor exposed at the pit bottom (Gravel floor <= 8 m).
  const bT1 = { g: (G_SOIL + G_GRAVEL) / 2, dh: 6, dv: 3.5, fill: A_FILL };
  const bStone = { g: MAT.Stone.massGramsPerCell, dh: 3, dv: 7.7, fill: A_FILL };
  const x = toXp(REAL, RES_MEAN, bT1, XP_LV10, 1);
  const st = trip(REAL, RES_MEAN, bStone);
  console.log('- M4 (real-save structure): new Lv1 with the real kit, T1 face 8 m from the HQ centre: Lv10 after ' + x.n + ' trip(s) = ' + fx(x.s / 60, 1) + ' min; one Stone trip from the pit floor ' + fx(st.tripS / 60, 1) + ' min -> unlock2 ~ ' + fx((x.s + st.tripS) / 60, 1) + ' min after the first eligible work, if the worker gets T1 work at all.');
  console.log('');
}

// ------------------------------------------------------------------ 12. summary for targets.md
{
  console.log('## 12. Quick checks against targets.md gates [est]');
  console.log('');
  const w1 = E_PROJ['i2_FR worker 1 (measured resume)'];
  const worst = E_PROJ['worst resume'];
  // QA F5: E-minimal FAIL bound = max(480, hire1 + 1.3 x model Lv10 work time of the hired resume); WARN past hire1 + 1.3 x work.
  // The run is a fixed 600 min so every resume corner (bound <= 551 min in the option runs) is covered.
  const minWarn = (p) => (p && p.minimal[XP_LV10] ? INPUT.hire1 / 60 + 1.3 * (p.minimal[XP_LV10].t - INPUT.hire1) / 60 : NaN);
  const minBound = (p) => Math.max(480, minWarn(p));
  const rows = [
    ['E-normal lvup1 - hire1 (soft <= 10, FAIL > 20 min)', w1 && w1.normal[XP_LV2] ? fx((w1.normal[XP_LV2].t - INPUT.hire1) / 60, 1) + ' min' : '-'],
    ['E-normal lv10 with the kit frozen at the 15:00 baseline kit (soft 25-60, FAIL > 90)', w1 && w1.normal[XP_LV10] ? fx(w1.normal[XP_LV10].t / 60, 1) + ' min' : '-'],
    ['E-minimal lv10, worst resume (FAIL bound max(480, hire1 + 1.3 x model work) = ' + fx(minBound(worst), 0) + ' min, run 600 min)', worst && worst.minimal[XP_LV10] ? fx(worst.minimal[XP_LV10].t / 60, 0) + ' min' : '> 600 min'],
    ['E-minimal lvup1 - hire1, worst resume (FAIL > 45)', worst && worst.minimal[XP_LV2] ? fx((worst.minimal[XP_LV2].t - INPUT.hire1) / 60, 1) + ' min' : '-'],
    ['A lv10, C kit, measured fill (soft 10-25, FAIL > 30)', fx(A_LV10, 1) + ' min'],
    ['A unlock2 (soft 20-30, FAIL < ' + fx(A_FLOOR[2], 1) + ' or > 35)', fx(A_UNLOCK2, 1) + ' min']
  ];
  for (const name of Object.keys(E_PROJ)) {
    const p = E_PROJ[name];
    rows.push(['E-minimal lv10, ' + name + ' (WARN > ' + fx(minWarn(p), 0) + ', FAIL > ' + fx(minBound(p), 0) + ' min)', p.minimal[XP_LV10] ? fx(p.minimal[XP_LV10].t / 60, 0) + ' min' : '> 600 min']);
  }
  table(['check', 'model'], rows);
}

// ------------------------------------------------------------------ 13. A baseline first removal per tier and the A floors (QA F1, F4)
{
  console.log('## 13. A baseline: first removal of each tier and the A unlock floors [meas + calc] (' + rel(ARUN) + ')');
  console.log('');
  console.log('- auto_run.csv deepest_sale_m is the deepest sale-point facility (HQ/outpost), not a sold depth. Check against the snapshots:');
  for (const c of A_ONSET.checks) {
    console.log('  - ' + c.file + ' (min ' + c.minute + '): deepest_sale_m ' + fx(c.csvSale, 1) + ' m, deepest HQ/outpost facility in the save ' + fx(c.salePoint, 1) + ' m -> ' + (Math.abs(c.csvSale - c.salePoint) < 0.06 ? 'same (facility depth)' : 'DIFFERENT') + '; cave port: ' + c.cave + ' sampled cave cells, ' + c.caveSolid + ' solid in the save');
  }
  console.log('');
  const rows = A_ONSET.rows.map((r) => ['T' + r.t, r.key, fx(r.d / 100, 2) + ' m (x ' + fx(r.x / 100, 2) + ')', String(r.mFront), r.lane ? fx(r.lane.d / 100, 2) + ' m in lane ' + r.lane.lane + ' -> min ' + r.mLane : '-',
    '(' + (r.mFront - 1) + ', ' + (Number.isFinite(r.mLane) ? Math.max(r.mFront, r.mLane) : '?') + ']', fx(r.leg, 1), fx(r.proxy, 2), fx(r.floor, 1)]);
  table(['tier', 'first material', 'shallowest removed cell (snapshot)', 'front reaches it (min, deepest_mined_m)', 'first cell of the tier in a shaft lane -> shaft_bottom_m reaches it', 'first removal in (min]', 'sale_leg_s at front min', 'proxy x = front min + leg', 'floor = max(1.5x, x+10)'], rows);
  console.log('- snapshots used: ' + Array.from(new Set(A_ONSET.rows.map((r) => r.snap))).join(', ') + (A_ONSET.missing.length ? '; tiers not removed in any snapshot: ' + A_ONSET.missing.join(',') : '') + '.');
  console.log('- the lane date is approximate: the lane bottom moves on when 7 of 10 row samples are open (ScanBottom), so a wall ledge can stay.');
  console.log('');
  if (!ARGS['no-onset']) {
    // Possible onset = minDepth - fade (threshold 1.01 there, so probability exactly 0); first hit = shallowest cell where the
    // deposit's own noise passes its threshold; effective onset = shallowest step with >= 0.1% of cells (QA F4 definition).
    const seeds = String(ARGS.seeds || '20261127,1,2,9173').split(',').map((v) => v.trim()).filter((v) => v.length);
    const steps = { Coal: 1, CopperOre: 1, IronOre: 2, SilverOre: 5, GoldOre: 10, Obsidian: 20 };
    const t0 = Date.now();
    const orows = [];
    for (const key of Object.keys(steps)) {
      const step = steps[key];
      const stat = new Map();
      const perSeed = [];
      let dTop = 0;
      let dBot = 0;
      for (const sd of seeds) {
        const g = new Gen(sd);
        const dp = g.deposits.find((d) => MAT_BY_ID[d.mat].key === key);
        dTop = dp.min - dp.fade;
        dBot = dp.min;
        const p = new Grid(dp.seed, dp.sx, dp.sy, -6000, 6000, -dBot, -dTop);
        const q = new Grid(dp.seed ^ 0xABCDEFn, dp.ds, dp.ds, -6000, 6000, -dBot, -dTop);
        let first = Infinity;
        for (let d = dTop; d <= dBot; d += step) {
          const thr = g.thr(dp, d);
          let hit = 0;
          let n = 0;
          for (let x = -6000; x < 6000; x += 2) {
            const v = f32(f32(p.at(x, -d) * f32(1 - dp.w)) + f32(q.at(x, -d) * dp.w));
            n++;
            if (v > thr) {
              hit++;
            }
          }
          const e = stat.get(d) || { hit: 0, n: 0 };
          e.hit += hit;
          e.n += n;
          stat.set(d, e);
          if (hit > 0 && d < first) {
            first = d;
          }
        }
        perSeed.push(first);
      }
      let firstAny = Infinity;
      let eff = Infinity;
      for (const [d, e] of stat) {
        if (e.hit > 0) {
          firstAny = Math.min(firstAny, d);
        }
        if (e.hit / e.n >= 0.001) {
          eff = Math.min(eff, d);
        }
      }
      const atMin = stat.get(dBot);
      orows.push([key + ' (T' + TIER_BY_ID[MAT[key].id] + ')', fx(dTop / 100, 2), fx(firstAny / 100, 2) + ' (' + perSeed.map((v) => fx(v / 100, 2)).join(' / ') + ')', fx(eff / 100, 2), fx(dBot / 100, 2), atMin ? fx(100 * atMin.hit / atMin.n, 2) + '%' : '-']);
    }
    console.log('### Ore onset depths [calc] (port, |x| <= 60 m, x stride 2 cells, seeds ' + seeds.join(',') + '; ' + ((Date.now() - t0) / 1000).toFixed(1) + ' s)');
    console.log('');
    table(['deposit', 'possible onset = minDepth - fade (P = 0)', 'first cell, pooled (per seed)', 'effective onset (>= 0.1% of cells)', 'minDepth (full threshold)', 'share at minDepth'], orows);
    console.log('- depth steps: Coal/Copper 1 cm, Iron 2 cm, Silver 5 cm, Gold 10 cm, Obsidian 20 cm. Counts the deposit\'s own noise; a later deposit in WorldGen.json order may overwrite a cell.');
    console.log('');
  }
}
console.log('Exit code ' + exitCode + ' (0 = XP table reproduced' + (ARGS['no-validate'] ? '' : ' and generator port validated') + ').');
process.exitCode = exitCode;
