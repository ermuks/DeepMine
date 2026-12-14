// Deep Mine economy model: zones, the per-earner income model, canonical progression pricing.
// Used by econ_gen.js (writes Data/Upgrades.json etc.) and econ_sim.js (time-to-next-purchase simulation).
'use strict';

// Depth zones (m). Tier levels unlock when the deepest mined ground (or the miner) reaches the zone's top.
const BASALT_CENTS = 4500;
const PAYBACK = 12;
const W_MIN = 1.0;
// From zone 1 down every level costs at least this many minutes of (calibrated) income per earner: the 2-5 min goal.
const W_MIN_DEEP = 2.5;
const W_MAX = 4.0;
const ZONE_WMAX = [1.5, 4, 4, 4, 4, 4, 4, 4, 4, 4];
const ZONE_W = [0.5, 1, 1, 1, 1, 1, 1, 1, 1, 1];
const ZONES = [
  { depth: 0, key: 'zone.0', market: 1000 },
  { depth: 50, key: 'zone.1', market: 1150 },
  { depth: 150, key: 'zone.2', market: 1300 },
  { depth: 350, key: 'zone.3', market: 1450 },
  { depth: 700, key: 'zone.4', market: 1600 },
  { depth: 1016, key: 'zone.5', market: 1800 },
  { depth: 2500, key: 'zone.6', market: 2100 },
  { depth: 5000, key: 'zone.7', market: 2500 },
  { depth: 20000, key: 'zone.8', market: 3000 },
  { depth: 50000, key: 'zone.9', market: 3600 }
];

function zoneAt(d) {
  let z = 0;
  for (let i = 0; i < ZONES.length; i++) { if (d + 1e-6 >= ZONES[i].depth) z = i; }
  return z;
}
function zoneSpan(z) {
  return z + 1 < ZONES.length ? ZONES[z + 1].depth - ZONES[z].depth : ZONES[z].depth;
}

// Average base value (cents per 1 cm cell) of what the crew mines at a depth, calibrated on the zero-input run c4_final
// (earned / cells mined per 20-min window, divided by its sell multiplier), basalt repriced 8,500 -> 4,500 c/cell.
const VALUE_POINTS = [[0, 140], [7, 250], [25, 420], [80, 850], [130, 1200], [200, 2000], [280, 2700], [350, 3200], [450, 5200], [550, 6800], [700, 7800], [900, 8600], [1016, 10000], [2500, 10500], [5000, 14000], [20000, 30000], [50000, 60000], [100000, 90000]];
function interp(points, d) {
  if (d <= points[0][0]) return points[0][1];
  for (let i = 1; i < points.length; i++) {
    if (d <= points[i][0]) {
      const [x0, y0] = points[i - 1];
      const [x1, y1] = points[i];
      return y0 + (y1 - y0) * (d - x0) / (x1 - x0);
    }
  }
  return points[points.length - 1][1];
}
const valueAt = (d) => interp(VALUE_POINTS, d);
const massAt = (d) => (d < 7 ? 160 : 270);
// Haul time per trip (s) for the crew, measured: 13 s at 23 m, ~45 s at 130 m, 70-95 s below 400 m (automation with face sale points).
const HAUL_POINTS = [[0, 6], [25, 14], [130, 45], [400, 70], [1016, 80], [100000, 90]];
const haulAt = (d) => interp(HAUL_POINTS, d);

// Pickaxe square sizes per range level (Tools.json).
const PICK = [1, 3, 5, 7, 9, 13, 17, 25, 33, 49, 65, 97, 129, 193, 257];

// Kit -> income per earner per minute (cents). kit: { backpack g, range lvl, mineRate x, sell permille, haulFactor }
function incomePerMin(kit, d) {
  const cells = kit.backpack / massAt(d);
  const tool = PICK[Math.min(kit.range, PICK.length - 1)];
  const swings = Math.ceil(cells / (tool * tool));
  const tMine = swings / (kit.mineRate * 1.15);
  const t = tMine + haulAt(d) * (kit.haulFactor || 1) + 2;
  const market = ZONES[zoneAt(d)].market / 1000;
  return 60 * cells * valueAt(d) * market * (kit.sell / 1000) / t;
}

// Tracks. values: full value list (level 0 = base). zones: zone of each purchase (level L-1 -> L), length = values-1.
// w: minutes of the earner's income at the canonical moment of purchase. kind: crew|player|unlock. perEarner: price x (1 + crew).
// apply(kit, v): what the level changes in the income model (null = no income effect).
const T = {};
function track(id, o) {
  T[id] = Object.assign({ id }, o);
  if (o.zones.length !== o.values.length - 1) throw new Error(id + ': zones ' + o.zones.length + ' vs values ' + o.values.length);
}
const crewKit = (k) => k;
track('crew.backpack', { kind: 'crew', perEarner: true, gear: true, w: 3.0,
  values: [5000, 10000, 20000, 40000, 80000, 160000, 320000, 640000, 1280000, 2560000, 3330000, 4330000, 5620000, 7310000, 9510000, 12360000, 16060000, 20880000, 27150000, 35290000, 45880000, 59640000, 77540000, 100800000, 131040000],
  zones: [0, 0, 0, 0, 0, 0, 0, 0, 1, 2, 2, 3, 3, 3, 3, 4, 4, 4, 4, 5, 6, 7, 8, 9], apply: (k, v) => { k.backpack = v; } });
track('crew.range', { kind: 'crew', perEarner: true, gear: true, w: 2.5,
  values: [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14],
  zones: [0, 0, 0, 0, 0, 0, 0, 0, 1, 2, 3, 4, 5, 6], apply: (k, v) => { k.range = v; } });
track('crew.mineRate', { kind: 'crew', perEarner: true, gear: true, w: 2.0,
  values: [1000, 1250, 1500, 1800, 2200, 2600, 3100, 3700, 4500, 5500, 6500, 7700, 9000, 10500, 12000],
  zones: [0, 0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 6, 7], apply: (k, v) => { k.mineRate = v / 1000; } });
track('crew.power', { kind: 'crew', perEarner: true, gear: true, w: 1.5,
  values: [3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13],
  zones: [0, 1, 2, 3, 4, 5, 6, 7, 8, 9], apply: null });
track('crew.staminaRegen', { kind: 'crew', perEarner: true, gear: true, w: 1.5,
  values: [2, 3, 4.5, 6.5, 9, 13, 18, 25],
  zones: [0, 0, 1, 1, 2, 3, 4], apply: null });
track('crew.resumeRate', { kind: 'crew', perEarner: true, w: 2.0,
  values: [1.0, 0.75, 0.55, 0.4, 0.3, 0.22], zones: [0, 0, 0, 1, 1], apply: null });
track('crew.talent', { kind: 'crew', perEarner: true, w: 3.0,
  values: [0, 1, 2, 3, 4, 5], zones: [1, 2, 3, 4, 5], apply: null });
track('economy.sell', { kind: 'crew', perEarner: true, w: 3.0, wMin: 1.2,
  values: [1000, 1100, 1220, 1350, 1500, 1700, 1950, 2250, 2600, 3000, 3300, 3650, 4000, 4400, 4850, 5350, 5900],
  zones: [0, 0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 6, 7, 8, 9], apply: (k, v) => { k.sell = v; } });
track('lift.speed', { kind: 'crew', perEarner: true, w: 1.5,
  values: [2.2222222, 3, 4, 5.5, 7.5, 10, 14, 20, 26, 34], zones: [0, 0, 1, 1, 2, 2, 3, 4, 5], apply: null });
track('lift.length', { kind: 'crew', perEarner: true, w: 1.0,
  values: [10, 20, 40, 80, 160, 320, 640, 1280, 2560, 5120, 10240, 20480, 40960, 81920, 163840],
  zones: [0, 0, 0, 1, 2, 2, 3, 5, 6, 7, 7, 8, 8, 9], apply: null });
track('lift.capacity', { kind: 'crew', perEarner: true, w: 1.5,
  values: [4, 6, 8, 12, 16, 24, 32, 40, 48], zones: [0, 0, 1, 2, 3, 4, 5, 6], apply: null });
// Player's own kit (priced on the miner's own income; not per earner).
track('player.range', { kind: 'player', w: 2.0, values: [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14],
  zones: [0, 0, 0, 1, 1, 2, 2, 3, 3, 4, 5, 6, 7, 8], apply: (k, v) => { k.range = v; } });
track('player.backpack', { kind: 'player', w: 2.5,
  values: [5000, 10000, 20000, 40000, 80000, 160000, 320000, 640000, 1280000, 2560000, 5120000, 10240000, 20480000, 40960000, 81920000],
  zones: [0, 0, 0, 1, 1, 2, 2, 3, 3, 4, 5, 6, 7, 8], apply: (k, v) => { k.backpack = v; } });
track('player.power', { kind: 'player', w: 1.5, values: [3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13], zones: [0, 1, 2, 3, 4, 5, 6, 7, 8, 9], apply: null });
track('player.mineRate', { kind: 'player', w: 2.0, values: [1.0, 1.25, 1.5, 1.8, 2.2, 2.6, 3.1, 3.7, 4.5, 5.5, 6.5, 7.7, 9.0, 10.5, 12.0],
  zones: [0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 6, 7, 8], apply: (k, v) => { k.mineRate = v; } });
track('player.moveSpeed', { kind: 'player', w: 1.5, values: [1.1111111, 1.3, 1.5, 1.75, 2.0, 2.3, 2.7, 3.1, 3.6, 4.2],
  zones: [0, 0, 1, 1, 2, 3, 4, 5, 6], apply: (k, v) => { k.haulFactor = 1.1111111 / v; } });
track('player.maxStamina', { kind: 'player', w: 1.0, values: [100, 140, 200, 280, 400, 560, 800, 1100], zones: [0, 0, 1, 2, 3, 4, 5], apply: null });
track('player.staminaRegen', { kind: 'player', w: 1.0, values: [2, 3, 4.5, 6.5, 9, 13, 18, 25], zones: [0, 0, 1, 2, 3, 4, 5], apply: null });
// One-off unlocks: priced on the income at the zone's top (player income for player ones, per earner for the mine's).
track('player.autoReturn', { kind: 'unlockPlayer', w: 3.0, values: [0, 1], zones: [0] });
track('player.recall', { kind: 'unlockPlayer', w: 5.0, values: [0, 1], zones: [0] });
track('tool.drill', { kind: 'unlockPlayer', w: 6.0, values: [0, 1], zones: [1] });
track('tool.laser', { kind: 'unlockPlayer', w: 6.0, values: [0, 1], zones: [2] });
track('tool.charge', { kind: 'unlockPlayer', w: 6.0, values: [0, 1], zones: [3] });
track('crew.recruit', { kind: 'fixed', cost: 25000, values: [0, 1], zones: [0] });
track('lift.unlock', { kind: 'unlock', perEarner: true, w: 2.0, values: [0, 1], zones: [0] });
track('build.outpost', { kind: 'unlock', perEarner: true, w: 3.0, values: [0, 1], zones: [0] });
track('auto.director', { kind: 'unlock', perEarner: true, w: 8.0, values: [0, 1, 2, 3], zones: [0, 1, 2] });
track('auto.lift', { kind: 'unlock', perEarner: true, w: 6.0, values: [0, 1], zones: [0] });
track('auto.outpost', { kind: 'unlock', perEarner: true, w: 6.0, values: [0, 1], zones: [0] });
track('auto.bridge', { kind: 'unlock', perEarner: true, w: 4.0, values: [0, 1], zones: [0] });
track('auto.invest', { kind: 'unlock', perEarner: true, w: 10.0, values: [0, 1], zones: [1] });

const CREW_BASE = { backpack: 5000, range: 0, mineRate: 1.0, sell: 1000, haulFactor: 1 };
const PLAYER_BASE = { backpack: 5000, range: 0, mineRate: 1.0, sell: 1000, haulFactor: 0.6 };

// Canonical progression: inside each zone the zone's levels are bought round-robin (j-th level of every track before
// the (j+1)-th), the depth moving linearly through the zone; every level is priced at w minutes of the income per earner
// right before it in that order. Returns { costs: {id: [..]}, zoneEntry: [income per earner at each zone's top] , path }.
function canonical(kind, base, cal) {
  const k1 = (z, d) => (cal && z >= 1 ? cal(d) : 1);
  const kit = Object.assign({}, base);
  const ids = Object.keys(T).filter((id) => T[id].kind === kind);
  const costs = {};
  const level = {};
  ids.forEach((id) => { costs[id] = new Array(T[id].zones.length).fill(0); level[id] = 0; });
  const zoneEntry = [];
  const zoneExit = [];
  const path = [];
  for (let z = 0; z < ZONES.length; z++) {
    // This zone's purchases in round-robin order.
    const seq = [];
    let j = 0;
    let added = true;
    while (added) {
      added = false;
      for (const id of ids) {
        let count = 0;
        for (let L = 0; L < T[id].zones.length; L++) {
          if (T[id].zones[L] !== z) continue;
          if (count === j) { seq.push([id, L]); added = true; }
          count++;
        }
      }
      j++;
    }
    const d0 = ZONES[z].depth;
    const span = zoneSpan(z);
    zoneEntry.push(incomePerMin(kit, d0) * k1(z, d0));
    for (let k = 0; k < seq.length; k++) {
      const [id, L] = seq[k];
      const d = d0 + span * (k + 0.5) / Math.max(1, seq.length) * 0.9;
      const inc = incomePerMin(kit, d);
      let w = z >= 1 ? Math.max(W_MIN_DEEP, T[id].w) : T[id].w;
      let gain = 0;
      if (T[id].apply) {
        T[id].apply(kit, T[id].values[L + 1]);
        gain = incomePerMin(kit, d) / inc - 1;
        // Income levels are priced so that they pay back in about PAYBACK minutes of the gain they bring.
        const wMin = z >= 1 ? (T[id].wMin || W_MIN_DEEP) : W_MIN;
        w = Math.max(wMin, Math.min(ZONE_WMAX[z], PAYBACK * gain));
      }
      costs[id][L] = Math.round(w * ZONE_W[z] * inc * k1(z, d));
      path.push({ z, id, L: L + 1, d, inc, cost: costs[id][L], gain, w, cal: k1(z, d) });
    }
    zoneExit.push(incomePerMin(kit, d0 + span * 0.999) * k1(z, d0 + span * 0.999));
  }
  return { costs, zoneEntry, zoneExit, path };
}

// Measured / model income per earner by depth (calibrate.js); constant past its last point. Crew prices only.
function loadCalibration() {
  const file = require('path').join(__dirname, 'calibration.json');
  if (!require('fs').existsSync(file)) return null;
  const pts = JSON.parse(require('fs').readFileSync(file, 'utf8')).points;
  if (!pts || !pts.length) return null;
  return (d) => interp(pts, d);
}

function build(opts) {
  const cal = opts && opts.uncalibrated ? null : loadCalibration();
  const crew = canonical('crew', CREW_BASE, cal);
  const player = canonical('player', PLAYER_BASE);
  const costs = Object.assign({}, crew.costs, player.costs);
  // Reference income per earner (per worker) at each zone's top: the crew's canonical kit there.
  for (const id of Object.keys(T)) {
    const t = T[id];
    if (t.kind === 'fixed') costs[id] = [t.cost];
    if (t.kind === 'unlock') costs[id] = t.zones.map((z) => Math.round(t.w * crew.zoneEntry[z]));
    if (t.kind === 'unlockPlayer') costs[id] = t.zones.map((z) => Math.round(t.w * player.zoneEntry[z]));
  }
  return { costs, crew, player };
}

function fmt(v) { const u = ["", "K", "M", "B", "T"]; let i = 0; while (Math.abs(v) >= 1000 && i < u.length - 1) { v /= 1000; i++; } return v.toFixed(v >= 100 ? 0 : v >= 10 ? 1 : 2) + u[i]; }
module.exports = { BASALT_CENTS, ZONE_W, fmt, ZONES, zoneAt, zoneSpan, valueAt, haulAt, incomePerMin, T, CREW_BASE, PLAYER_BASE, canonical, build, PICK };

if (require.main === module) {
  const b = build();
  const f = (c) => '$' + (c / 100).toLocaleString('en-US', { maximumFractionDigits: 0 });
  console.log('zone | top m | market | crew income/earner/min at top | at bottom | player income/min at top');
  b.crew.zoneEntry.forEach((v, z) => console.log(z, ZONES[z].depth, ZONES[z].market, f(v), f(b.crew.zoneExit[z]), f(b.player.zoneEntry[z])));
  if (process.argv[2] === 'path') b.crew.path.forEach((p) => console.log(p.z, p.id, p.L, p.d.toFixed(0), f(p.inc), f(p.cost), (p.gain*100).toFixed(0)+'%', p.w.toFixed(2)));
  if (process.argv[2] === 'costs') for (const id of Object.keys(b.costs)) console.log(id, b.costs[id].map(f).join(' '));
}
