// Stage-mode upgrade tempo: an offline model of what one dig (one stamina bar) earns, a recommended buying order,
// and price tables made from both, so that early on one level costs 3-5 digs of income and late in the run one dig
// pays for 3-4 levels.
// Usage: node Tools/Economy/stage_tempo.js            prints the plan and the tempo check, writes nothing
//        node Tools/Economy/stage_tempo.js --write    also writes the costs of the web skills into Data/Upgrades.json
// Labels: [data] read from the game's JSON, [est] a modelling assumption (not measured; tune the constants in EST).
'use strict';
const fs = require('fs');
const path = require('path');
const ROOT = path.resolve(__dirname, '..', '..');
const DATA = path.join(ROOT, 'Assets', 'DeepMinePrototype', 'Data');
const UPG = path.join(DATA, 'Upgrades.json');
const upg = JSON.parse(fs.readFileSync(UPG, 'utf8'));
const bal = JSON.parse(fs.readFileSync(path.join(DATA, 'Balance.json'), 'utf8'));
const mats = JSON.parse(fs.readFileSync(path.join(ROOT, 'Assets', 'DeepMinePrototype', 'Art', 'MaterialCatalog.json'), 'utf8')).materials;
const write = process.argv.includes('--write');

// ------------------------------------------------------------------ assumptions [est]
const EST = {
  // Share of a strike's circle that is new ground (strikes overlap the hole already there). From the stage run of
  // 12-09: 50 strikes of 30 cm held at the face left a pit 0.81 m deep, ~0.4 m wide, and a full 5 kg bag
  // (~3,300 soil cells): ~65 cells a strike of the 707 in the circle.
  strikeFill: 0.1,
  // Share of all removed ground that deepens the pit (the rest widens it). The pit is as wide as a strike and a third,
  // never under pitMinCm (the body has to fit: fitWidthMeters 0.2). Calibrated on the 12-09 run: 30 cm strikes,
  // a pit 40 cm wide and 81 cm deep after 50 strikes (all of it straight down at the face).
  deepenShare: 0.7,
  pitWidthPerDig: 1.33,
  pitMinCm: 25,
  // Walk back to the sale point: half the stage's depth span plus this much level ground, climbing at climbSpeedFactor.
  flatWalkMeters: 3,
  // Stamina lost to a part-filled last trip and to steps that are not strikes.
  waste: 0.85,
  // Cells one stick frees (radius dynamiteRadiusCells), the same overlap as a strike.
  blastFill: 0.5,
  // A worker: base stamina, and how much of a miner's play its AI makes good.
  workerStamina: 100,
  workerEfficiency: 0.75,
  talentPerLevel: 0.1,
  // Target price as digs of income: first level, last level of the plan (geometric in between).
  ratioStart: 4.0,
  ratioEnd: 0.22,
  // A level never costs less than this times the level before it.
  minStep: 1.08,
};

const byKey = {};
for (const m of mats) {
  byKey[m.key] = m;
}
const centsPerGram = (k) => byKey[k].sellCentsPerCell / byKey[k].massGramsPerCell;
const gramsPerCell = (k) => byKey[k].massGramsPerCell;
const hardness = (k) => byKey[k].hardnessTier;

// [est] Ground by depth: the bulk rock, and veins that only pay when the pickaxe tier reaches them.
function ground(depth, powerTier) {
  if (depth < 1.5) {
    return { cpg: centsPerGram('Soil') * 0.7 + centsPerGram('Gravel') * 0.3, gpc: gramsPerCell('Soil'), hard: 1 };
  }
  // Stone with basalt and granite blobs (~10 % and ~12 % from 3 m), coal from 15 m, copper/iron from 45 m,
  // silver/gold from 90 m: shares are guesses from the WorldGen thresholds.
  const parts = [['Stone', 0.78], ['Basalt', depth >= 3 ? 0.10 : 0], ['Granite', depth >= 3 ? 0.12 : 0]];
  const veins = [['Coal', 15, 0.08], ['CopperOre', 45, 0.05], ['IronOre', 45, 0.04], ['SilverOre', 90, 0.03], ['GoldOre', 90, 0.02], ['RubyOre', 160, 0.015]];
  for (const v of veins) {
    if (depth >= v[1] && hardness(v[0]) <= powerTier) {
      parts.push([v[0], v[2]]);
    }
  }
  let cents = 0;
  let grams = 0;
  let share = 0;
  for (const p of parts) {
    cents += byKey[p[0]].sellCentsPerCell * p[1];
    grams += byKey[p[0]].massGramsPerCell * p[1];
    share += p[1];
  }
  return { cpg: cents / grams, gpc: grams / share, hard: 3 };
}

// ------------------------------------------------------------------ the skills [data]
const defs = {};
for (const d of upg.upgrades) {
  defs[d.id] = d;
}
const st = bal.stage;
const val = (id, lv) => {
  const v = defs[id].values;
  return v[Math.min(lv, v.length - 1)];
};
const maxLv = (id) => defs[id].costs.length;

function stageGoal(k) {
  const t = st.depths;
  return k < t.length ? t[k] : t[t.length - 1] + (k - t.length + 1) * st.depthStepAfter;
}

/** One earner's dig: stamina, bag, strike, walk. Returns cents earned and centimetres of pit dug. */
function earner(o) {
  const g = ground(o.depth, o.power);
  if (g.hard > o.power) {
    return { cents: 0, cm: 0 };
  }
  const cellsPerStrike = Math.PI * Math.pow(o.dig / 2, 2) * EST.strikeFill;
  const bagCells = (o.bagGrams * st.valueDivisor) / g.gpc;
  const strikesPerBag = bagCells / cellsPerStrike;
  const walk = (o.span * 0.5) / (o.speed * bal.climbSpeedFactor) + EST.flatWalkMeters / o.speed;
  const drain = st.carryDrainPerSecond * o.carry * walk;
  const blastCells = o.sticks * Math.PI * st.dynamiteRadiusCells * st.dynamiteRadiusCells * EST.blastFill;
  const stamina = o.stamina * EST.waste + blastCells / cellsPerStrike;
  const trips = stamina / (strikesPerBag + drain);
  const bagCents = o.bagGrams * st.valueDivisor * g.cpg * (o.sell / 1000) / st.valueDivisor;
  const removed = stamina * cellsPerStrike;
  const pitCm = Math.max(EST.pitMinCm, o.dig * EST.pitWidthPerDig);
  return { cents: trips * bagCents, cm: (removed * EST.deepenShare) / pitCm };
}

const PLAYER = ['player.range', 'player.backpack', 'player.maxStamina', 'player.moveSpeed', 'player.carry', 'player.mineRate', 'player.power', 'player.dynamite', 'economy.sell', 'economy.speed'];
const CREW = ['crew.recruit', 'crew.slots', 'crew.range', 'crew.backpack', 'crew.moveSpeed', 'crew.carry', 'crew.power', 'crew.talent', 'crew.dynamite'];
const ALL = PLAYER.concat(CREW);

/** What one dig earns with these levels at this depth (the miner and every hired worker). */
function dig(L, depth, span) {
  const me = earner({
    depth, span,
    power: val('player.power', L['player.power']),
    dig: st.digSizes[Math.min(L['player.range'], st.digSizes.length - 1)],
    bagGrams: val('player.backpack', L['player.backpack']),
    stamina: val('player.maxStamina', L['player.maxStamina']),
    speed: val('player.moveSpeed', L['player.moveSpeed']),
    carry: val('player.carry', L['player.carry']),
    sticks: val('player.dynamite', L['player.dynamite']),
    sell: val('economy.sell', L['economy.sell']),
  });
  let cents = me.cents;
  let cm = me.cm;
  const workers = L['crew.recruit'] > 0 ? val('crew.slots', L['crew.slots']) : 0;
  if (workers > 0) {
    const one = earner({
      depth, span,
      power: val('crew.power', L['crew.power']),
      dig: st.digSizes[Math.min(L['crew.range'], st.digSizes.length - 1)],
      bagGrams: val('crew.backpack', L['crew.backpack']),
      // Only the free starter (the lowest stats a resume has) until crew.slots makes room for hires.
      stamina: L['crew.slots'] > 0 ? EST.workerStamina * (1 + EST.talentPerLevel * L['crew.talent']) : rec.staminaMin,
      speed: bal.playerMoveSpeed * val('crew.moveSpeed', L['crew.moveSpeed']) / 1000,
      carry: val('crew.carry', L['crew.carry']),
      sticks: L['crew.dynamite'] > 0 ? val('player.dynamite', L['player.dynamite']) : 0,
      sell: val('economy.sell', L['economy.sell']),
    });
    cents += workers * one.cents * EST.workerEfficiency;
    cm += workers * one.cm * EST.workerEfficiency;
  }
  return { cents, cm };
}

// ------------------------------------------------------------------ the recommended order
// Each skill: the plan step its first level comes at, and how many plan steps pass between its levels.
// A skill whose next level changes nothing yet (power before its veins, crew gear before a hire) waits.
const PACE = {
  'player.range': [0, 6], 'player.power': [1, 18], 'player.backpack': [2, 6], 'player.maxStamina': [4, 8],
  'player.carry': [8, 10], 'economy.sell': [10, 9], 'player.moveSpeed': [12, 11], 'player.mineRate': [16, 12],
  // Hiring comes right after the first pickaxe level: the first worker is hired after 5-7 digs (see HIRE_AT).
  'player.dynamite': [22, 12], 'crew.recruit': [0.5, 1], 'crew.slots': [28, 9], 'crew.range': [30, 7],
  'crew.backpack': [31, 7], 'crew.moveSpeed': [40, 12], 'crew.carry': [42, 10], 'crew.power': [50, 16],
  'crew.talent': [60, 18], 'crew.dynamite': [150, 1],
  // Game speed (x2 .. x10) earns nothing in a dig, it only makes digs shorter: one level every ~14 steps from step 14.
  'economy.speed': [14, 14],
};
const order = [];
for (const id of ALL) {
  const p = PACE[id];
  for (let lv = 0; lv < maxLv(id); lv++) {
    order.push({ id, lv, at: p[0] + lv * p[1] + ALL.indexOf(id) * 0.01 });
  }
}
order.sort((a, b) => a.at - b.at);
// crew.dynamite asks for crew.slots level 5 [data]: it goes after that level.
{
  const i = order.findIndex((o) => o.id === 'crew.dynamite');
  const need = order.findIndex((o) => o.id === 'crew.slots' && o.lv === 4);
  if (i >= 0 && need > i) {
    const [o] = order.splice(i, 1);
    order.splice(need + 1, 0, o);
  }
}

// ------------------------------------------------------------------ prices and the tempo they make
// Levels priced off the curve ('id:level'), as digs of the income at their step. The hiring skill brings its first
// worker at once, free (GameWorld.GrantStarterWorker): priced so that he joins after dig 5-7 [design target, 12-09].
const PRICE_RATIO = { 'player.range:1': 1.5, 'crew.recruit:1': 7 };
const HIRE_AT = [5, 7];
const rec = JSON.parse(fs.readFileSync(path.join(DATA, 'Recruitment.json'), 'utf8'));
const N = order.length;
const L = {};
for (const id of ALL) {
  L[id] = 0;
}
let stage = 0;
let depth = 0;
let stageTop = 0;
const costs = {};
for (const id of ALL) {
  costs[id] = [];
}
const rows = [];
for (let n = 0; n < N; n++) {
  const o = order[n];
  const span = Math.max(1, stageGoal(stage) - stageTop);
  const inc = dig(L, Math.max(depth, 0.5), span).cents;
  const ratio = EST.ratioStart * Math.pow(EST.ratioEnd / EST.ratioStart, n / (N - 1));
  let c = ratio * inc;
  const prev = costs[o.id][o.lv - 1];
  if (prev !== undefined) {
    c = Math.max(c, prev * EST.minStep);
  }
  const fixed = PRICE_RATIO[o.id + ':' + (o.lv + 1)];
  if (fixed !== undefined) {
    c = fixed * inc;
  }
  c = round(c);
  costs[o.id][o.lv] = c;
  rows.push({ n, id: o.id, lv: o.lv + 1, cost: c, inc, ratio });
  L[o.id]++;
  // Between purchases the digs move the pit down: as many digs as this price is worth.
  const r = dig(L, Math.max(depth, 0.5), span);
  depth += (r.cm / 100) * (c / Math.max(1, r.cents));
  while (depth >= stageGoal(stage)) {
    stageTop = stageGoal(stage);
    stage++;
  }
  if (val('player.power', L['player.power']) < 3) {
    depth = Math.min(depth, 1.49);
  }
}

/** Prices read as two significant figures and a bit: 100, 150, 1,200, 34,000 (cents). */
function round(c) {
  const cents = Math.max(100, c);
  const mag = Math.pow(10, Math.floor(Math.log10(cents)) - 1);
  return Math.round(cents / mag) * mag;
}

// Play it: one dig after another, buying in the recommended order whatever the wallet covers.
let hiredAt = 0;
const clearedAt = [];
function play() {
  const lv = {};
  for (const id of ALL) {
    lv[id] = 0;
  }
  let money = bal.startingMoneyCents;
  let next = 0;
  let d = 0;
  let sg = 0;
  let top = 0;
  const games = [];
  for (let g = 0; g < 2000 && next < N; g++) {
    const span = Math.max(1, stageGoal(sg) - top);
    const r = dig(lv, Math.max(d, 0.5), span);
    money += r.cents;
    d += r.cm / 100;
    if (val('player.power', lv['player.power']) < 3) {
      d = Math.min(d, 1.49);
    }
    while (d >= stageGoal(sg)) {
      top = stageGoal(sg);
      sg++;
      clearedAt.push(g + 1);
    }
    let bought = 0;
    while (next < N && money >= costs[order[next].id][order[next].lv]) {
      money -= costs[order[next].id][order[next].lv];
      if (order[next].id === 'crew.recruit') {
        hiredAt = g + 1;
      }
      lv[order[next].id]++;
      next++;
      bought++;
    }
    games.push({ g: g + 1, earned: r.cents, bought, stage: sg + 1, depth: d, done: next });
  }
  return games;
}
const games = play();

const money = (c) => '$' + (c / 100).toLocaleString('en-US', { maximumFractionDigits: 2 });
console.log('Plan: ' + N + ' levels, ' + games.length + ' digs to buy them all [est].');
console.log('step  skill               lv  price        income/dig   digs');
for (const r of rows) {
  if (r.n < 12 || r.n % 10 === 0 || r.n >= N - 6) {
    console.log(String(r.n + 1).padStart(4) + '  ' + r.id.padEnd(18) + String(r.lv).padStart(4) + '  ' + money(r.cost).padStart(11) + '  ' + money(r.inc).padStart(11) + '  ' + (r.cost / r.inc).toFixed(2));
  }
}
console.log('\nFirst worker hired after dig ' + hiredAt + ' (target ' + HIRE_AT[0] + '-' + HIRE_AT[1] + ')' + (hiredAt >= HIRE_AT[0] && hiredAt <= HIRE_AT[1] ? '' : '  <-- OFF TARGET'));
console.log('Stages cleared after dig: ' + clearedAt.slice(0, 10).map((g, i) => (i + 1) + ':' + g + ' (' + stageGoal(i) + ' m)').join('  '));
console.log('\nPlayed out (buy in order whenever the wallet allows):');
console.log('digs     levels bought   digs per level   most in one dig   stage');
for (let a = 0; a < games.length; a += Math.max(1, Math.round(games.length / 10))) {
  const b = Math.min(games.length, a + Math.max(1, Math.round(games.length / 10)));
  let bought = 0;
  let most = 0;
  for (let i = a; i < b; i++) {
    bought += games[i].bought;
    most = Math.max(most, games[i].bought);
  }
  console.log(String(a + 1).padStart(4) + '-' + String(b).padEnd(4) + String(bought).padStart(10) + '   ' + (bought > 0 ? ((b - a) / bought).toFixed(2) : '-').padStart(14) + '   ' + String(most).padStart(15) + '   ' + games[b - 1].stage);
}

if (write) {
  for (const id of ALL) {
    defs[id].costs = costs[id];
  }
  fs.writeFileSync(UPG, JSON.stringify(upg, null, 1));
  console.log('\nWrote the costs of ' + ALL.length + ' skills into ' + path.relative(ROOT, UPG));
}
