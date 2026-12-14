// Offline economy simulation: time to the next affordable purchase over a run, for the designed tables.
// usage: node econ_sim.js [natural|bi|c] [minutes]
'use strict';
const M = require('./econ_model.js');
const P = require('./econ_params.js');

const mode = process.argv[2] || 'c';
const minutes = +(process.argv[3] || 300);
const b = M.build();
const costs = b.costs;
const T = M.T;

const st = {
  t: 0, money: 2000, depth: 0, crew: 0, lvl: {}, spentUp: 0, spentHire: 0, spentUpkeep: 0, purchases: 0, arrears: 0,
  kit: Object.assign({}, M.CREW_BASE), pkit: Object.assign({}, M.PLAYER_BASE), player: true, budget: 1.0, account: 0
};
for (const id of Object.keys(T)) st.lvl[id] = 0;
function setLevel(id, L) {
  st.lvl[id] = L;
  const t = T[id];
  if (t.apply) t.apply(t.kind === 'player' ? st.pkit : st.kit, t.values[L]);
}
if (mode !== 'natural') {
  // The auto runs' start: 12 workers, crew.range=4, crew.backpack=5, crew.mineRate=2, crew.power=2, lift.length=2, $20K.
  st.crew = 12; st.money = 2000000; st.player = false; st.budget = 0.4;
  setLevel('crew.range', 4); setLevel('crew.backpack', 5); setLevel('crew.mineRate', 2); setLevel('crew.power', 2); setLevel('lift.length', 2);
  ['crew.recruit', 'lift.unlock', 'build.outpost'].forEach((id) => setLevel(id, 1));
}
const zoneAt = M.zoneAt;
function refIncome(d) { return P.refIncome(b.crew, d); }
function earners() { return 1 + st.crew; }
function unitCost(id) { const L = st.lvl[id]; const c = costs[id]; return L < c.length ? c[L] : -1; }
function nextCost(id) {
  const u = unitCost(id);
  if (u < 0) return -1;
  return T[id].perEarner ? u * earners() : u;
}
function locked(id) { const L = st.lvl[id]; return L < T[id].zones.length && M.ZONES[T[id].zones[L]].depth > st.depth + 1e-6; }
function gearPerEarner() {
  let s = 0;
  for (const id of Object.keys(T)) { if (!T[id].gear) continue; for (let L = 0; L < st.lvl[id]; L++) s += costs[id][L]; }
  return s;
}
function hireCost() { return P.hireFee(st.crew) + P.hireGearShare * gearPerEarner(); }
function crewIncome() { return M.incomePerMin(st.kit, Math.max(0, st.depth * 0.92)); }
function income() { return st.crew * crewIncome() * P.crewEfficiency + (st.player ? M.incomePerMin(Object.assign({}, st.pkit, { sell: st.kit.sell }), st.depth) : 0); }
function upkeepPerMin() { return P.upkeepPerMin(st.crew, st.depth, gearPerEarner(), st.depth); }

const USEFUL = mode === 'natural'
  ? ['player.range', 'player.backpack', 'player.mineRate', 'player.moveSpeed', 'crew.recruit', 'crew.backpack', 'crew.range', 'crew.mineRate', 'economy.sell', 'crew.power', 'lift.unlock']
  : ['crew.backpack', 'crew.range', 'crew.mineRate', 'economy.sell', 'crew.power', 'crew.staminaRegen', 'lift.speed', 'lift.capacity', 'lift.length'];
function benefit(id) {
  const t = T[id];
  if (!t.apply) return id === 'crew.power' || id === 'lift.length' || id === 'crew.recruit' || id === 'lift.unlock' ? 1e30 : income() * 0.03;
  const kit = Object.assign({}, t.kind === 'player' ? st.pkit : st.kit);
  const before = income();
  const save = t.kind === 'player' ? st.pkit : st.kit;
  if (t.kind === 'player') st.pkit = kit; else st.kit = kit;
  t.apply(kit, t.values[st.lvl[id] + 1]);
  const after = income();
  if (t.kind === 'player') st.pkit = save; else st.kit = save;
  return after - before;
}
const rows = [];
let nextBuy = 0;
const dt = 5;
let lastIncome = income();
let ttnSamples = [];
let hireSamples = [];
for (st.t = 0; st.t < minutes * 60; st.t += dt) {
  const inc = income();
  lastIncome = inc;
  const earned = inc * dt / 60;
  st.money += earned;
  st.account += earned * st.budget;
  // Upkeep with the floor: never below zero, arrears capped at one minute and paid from the next income.
  const bill = upkeepPerMin() * dt / 60 + st.arrears;
  const pay = Math.min(bill, st.money);
  st.money -= pay; st.spentUpkeep += pay;
  st.arrears = Math.min(bill - pay, upkeepPerMin());
  // Depth: the face crew (up to 16) digs a 3 m lane.
  const face = Math.min(16, st.crew);
  const kit = st.kit;
  const cells = kit.backpack / (st.depth < 7 ? 160 : 270);
  const tool = M.PICK[kit.range];
  const tTrip = Math.ceil(cells / (tool * tool)) / (kit.mineRate * 1.15) + Math.min(45, M.haulAt(st.depth)) + 2;
  const eff = mode === 'natural' ? 0.35 : 0.8;
  st.depth += eff * face * cells / tTrip * dt / 30000;
  if (st.player && st.crew === 0) st.depth = Math.min(st.depth + 0.002 * dt, 60);
  // Time to next: the cheapest unlocked, useful upgrade.
  let cheapest = -1;
  for (const id of USEFUL) {
    if (st.lvl[id] >= T[id].zones.length || locked(id)) continue;
    if (T[id].kind === 'crew' && st.lvl['crew.recruit'] === 0 && mode === 'natural') continue;
    const c = nextCost(id);
    if (c > 0 && (cheapest < 0 || c < cheapest)) cheapest = c;
  }
  const hc = st.lvl['crew.recruit'] > 0 ? hireCost() : -1;
  const ttnUp = cheapest > 0 ? cheapest / inc : Infinity;
  const ttnHire = hc > 0 ? hc / inc : Infinity;
  ttnSamples.push(ttnUp); hireSamples.push(ttnHire);
  // Buyer: every 10 s the best payback item it can pay for (player: whole wallet; investor: its 40 % account).
  if (st.t >= nextBuy) {
    nextBuy = st.t + 10;
    let best = null;
    let bestScore = 0;
    for (const id of USEFUL) {
      if (st.lvl[id] >= T[id].zones.length || locked(id)) continue;
      if (id !== 'crew.recruit' && id !== 'lift.unlock' && T[id].kind === 'crew' && st.lvl['crew.recruit'] === 0) continue;
      if (id === 'lift.unlock' && st.crew < 3) continue;
      if (id === 'lift.length' && T[id].values[st.lvl[id]] > st.depth + 40) continue;
      if (id === 'crew.power' && st.lvl[id] >= Math.min(T[id].zones.length, 1 + zoneAt(st.depth))) continue;
      const c = nextCost(id);
      const ben = benefit(id);
      const payback = c / Math.max(1, ben);
      if (payback > P.paybackMinutes) continue;
      const score = ben / c;
      if (!best || score > bestScore) { best = id; bestScore = score; }
    }
    if (hc > 0 && st.crew < P.maxCrew) {
      const ben = crewIncome() * P.crewEfficiency - P.wagePerMin(gearPerEarner());
      const payback = hc / Math.max(1, ben);
      if (payback <= P.paybackMinutes && (!best || ben / hc > bestScore)) best = 'hire';
    }
    if (best) {
      const c = best === 'hire' ? hc : nextCost(best);
      const pool = mode === 'natural' ? st.money : Math.min(st.money, st.account);
      if (c <= pool) {
        st.money -= c; st.account -= mode === 'natural' ? 0 : c; st.purchases++;
        if (best === 'hire') { st.crew++; st.spentHire += c; } else { setLevel(best, st.lvl[best] + 1); st.spentUp += c; }
      }
    }
  }
  if (st.t % 600 === 600 - dt) {
    ttnSamples.sort((x, y) => x - y);
    const med = ttnSamples[Math.floor(ttnSamples.length / 2)];
    const max = ttnSamples[ttnSamples.length - 1];
    const hmed = hireSamples.sort((x, y) => x - y)[Math.floor(hireSamples.length / 2)]; hireSamples = [];
    rows.push({ hmed, min: (st.t + dt) / 60, depth: st.depth, crew: st.crew, income: inc, money: st.money, med, max, purchases: st.purchases, upkeep: upkeepPerMin(), lv: ['crew.backpack', 'crew.range', 'crew.mineRate', 'economy.sell'].map((id) => st.lvl[id]).join('/') });
    ttnSamples = [];
  }
  if (mode === 'c' && st.depth >= 1016) { console.log('oil field at ' + (st.t / 60).toFixed(0) + ' min'); break; }
}
const f = (c) => '$' + M.fmt(c / 100);
console.log('min | depth | crew | income/min | money | upkeep/min | ttn median | ttn max | hire ttn | purchases | bp/range/rate/sell');
for (const r of rows) console.log([r.min, r.depth.toFixed(0), r.crew, f(r.income), f(r.money), f(r.upkeep), r.med.toFixed(2), r.max === Infinity ? 'inf' : r.max.toFixed(2), r.hmed.toFixed(3), r.purchases, r.lv].join(' | '));
