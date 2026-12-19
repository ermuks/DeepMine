// node Tools/Economy/skill_pacing.js [--write] [--curve path/to/shifts.csv]
// Bake the tested fixed prices. The game never scales prices to a particular save.
'use strict';
const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');
const dir = path.resolve(__dirname, '../../Assets/DeepMinePrototype/Data');
const read = key => JSON.parse(fs.readFileSync(path.join(dir, key + '.json'), 'utf8'));
const {stage, startingMoneyCents, oilFieldDepthMeters} = read('Balance');
const data = read('Upgrades');
const write = process.argv.includes('--write');
const byId = new Map(data.upgrades.map(d => [d.id, d]));
const levels = [3, 10, 25, 50, 100, 200, 300, 400, 500, 600, 700, 800, 900, 1000];
assert.deepEqual(stage.depths, levels);
assert.equal(oilFieldDepthMeters, levels.at(-1));
assert.equal(stage.unlockCents.length, levels.length - 1);
assert.equal(read('Recruitment').stageHireCostGrowthPermille, 2250);

// Dollars per step after fitting to full team playthroughs. Ore value rises
// quickly to 300 m. Extra speed then saves a smaller share of a shift.
const dollars = {
  'player.range': [43, 110, 260, 1300, 4500, 16000, 90000, 450000, 3500000, 30000000, 200000000, 850000000, 4200000000, 12000000000, 35000000000, 90000000000, 205000000000, 500000000000, 1100000000000, 2700000000000],
  'player.backpack': [720, 2300, 5000, 11000, 24000, 190000, 390000, 870000, 1900000, 4200000, 72000000, 170000000, 390000000, 830000000, 1800000000],
  'player.maxStamina': [25, 90, 350, 90000, 14000000],
  'player.moveSpeed': [600, 11000, 190000, 3400000, 60000000],
  'player.carry': [110, 1500, 22000, 320000, 4600000],
  'player.mineRate': [55, 160, 950, 120000, 24000000],
  'player.dynamite': [10500],
  'player.dynamiteRadius': [12000, 230000, 4700000, 89000000, 1700000000, 32000000000, 600000000000],
  'player.dynamiteInterval': [67000, 1200000, 22000000, 420000000, 7200000000, 97000000000, 680000000000],
  'economy.speed': [1450, 285000, 34000000, 4700000000, 26400000000, 54500000000, 80000000000, 110000000000, 149000000000],
  'crew.recruit': [85],
  'crew.slots': [620, 17000, 500000, 15000000, 470000000, 19000000000, 580000000000],
  'crew.range': [12000, 65000, 280000, 1100000, 5600000, 35000000, 250000000, 780000000, 2300000000, 8000000000, 19000000000, 40000000000, 87000000000, 160000000000, 300000000000, 600000000000, 1200000000000, 2400000000000, 4500000000000, 8500000000000]
};
const increasing = a => a.every((x, i) => Number.isSafeInteger(x) && x > (a[i-1] || 0));
assert.deepEqual(stage.unlockCents, Array(levels.length - 1).fill(0));
assert.equal(byId.get('crew.recruit').requiresLevel, 1);
for (const [id, prices] of Object.entries(dollars)) {
  const def = byId.get(id);
  const costs = prices.map(v => v * 100);
  assert.equal(def.costs.length, costs.length, id);
  assert(increasing(costs), id);
  if (write) def.costs = costs;
  else assert.deepEqual(def.costs, costs, 'Stale costs for ' + id);
}
if (write) fs.writeFileSync(path.join(dir, 'Upgrades.json'), JSON.stringify(data, null, 1) + '\n');
console.log('Checked %d upgrade branches and %d stage fees', Object.keys(dollars).length, stage.unlockCents.length);

// Compare deliveries and both types of instant payment against the actual wallet.
function audit(file) {
  const [header, ...rows] = fs.readFileSync(file,'utf8').trim().split(/\r?\n/);
  const columns = header.split(',');
  const autoPickup = columns.includes('preHeartCents');
  assert.equal(columns.includes('fieldSales'), autoPickup, 'Incomplete field settlement ledger');
  let wallet = startingMoneyCents, speed = 1, crew = 0, shifts = 0, n = 0;
  let gross = 0, automatic = 0, workers = 0, expenses = 0, seconds = 0, active = 0;
  let player = 0, veins = 0, stageVeins = 0;
  let fees = 0, buys = 0, wages = 0, hires = 0, blasts = 0, installed = false;
  let hatches = 0, lastHatchStage = 0, owned = 0, finalSeconds = 0, hadHeart = false, picks = 0;
  let previous = null;
  const totals = ['leftVeins','rightVeins','veinCells'];
  const counts = ['leftAims','rightAims','leftPicks','rightPicks','rallies','veinPayouts','paidVeinCells'];
  const all = Object.fromEntries(counts.map(k => [k, 0]));
  const perStage = {...all};
  let priorEnd;
  const windows = {};
  const stages = [];
  for (const line of rows) {
    assert(!installed);
    const values = line.split(',');
    const r = Object.fromEntries(columns.map((k,i) => [k, k === 'reason' ? values[i] : +values[i]]));
    assert.equal(r.stage, n+1);
    assert.equal(r.shift, ++shifts);
    assert.equal(r.goal, levels[n]);
    assert.equal(r.speed, speed);
    const born = r.hatches - hatches;
    assert(born === 0 || (born === 1 && r.stage !== lastHatchStage && crew > 0), 'One twin-seal recruit per stage');
    if (born) lastHatchStage = r.stage;
    hatches = r.hatches;
    assert.equal(r.crew, crew + born);
    assert.equal(r.nextCrew, r.crew + r.hires + (r.crew === 0 && r.nextCrew > 0 ? 1 : 0), 'Starter and hires');
    assert(r.nextSpeed >= speed && r.nextSpeed <= 10);
    assert(Math.abs(r.simSec / speed - r.playSec) < 1e-6);
    assert(Math.abs(r.simSec * 60 - Math.round(r.simSec * 60)) < 1e-5);
    const delta = r.playerCents + r.veinCents + r.autoCents + r.crewCents;
    assert(Number.isSafeInteger(delta));
    assert.equal(r.hauls, (previous?.hauls ?? 0) + r.sales + r.crewSales, 'Only backpack sales count as hauls');
    assert(r.veinPayouts <= r.picks && r.paidVeinCells >= r.veinPayouts, 'Each instant payment requires a strike and cells');
    if (!r.veinPayouts) assert(r.veinCents === 0 && r.paidVeinCells === 0, 'Missing vein receipt');
    for (const k of columns.filter(k => k.endsWith('Cents'))) assert(Number.isSafeInteger(r[k]) && r[k] >= 0, k);
    const bonus = r.heartCents || 0;
    // Legacy office claims covered the entire shift. Current receipts stop
    // accruing at the discovery tick and all later payments are already boosted.
    const eligible = autoPickup ? r.preHeartCents : delta;
    if (autoPickup) {
      assert(Number.isSafeInteger(r.fieldSales) && r.fieldSales >= 0 && r.fieldSales <= r.sales);
      assert(eligible <= delta && [0,1].includes(r.heartOwned));
      if (hadHeart) assert.equal(eligible, 0);
      if (!r.heartOwned) assert.equal(eligible, delta);
    }
    assert(!hadHeart || r.heartOwned, 'Heart ownership cannot be lost');
    assert.equal(bonus, r.heartOwned && !hadHeart ? eligible : 0, 'First heart receipt');
    hadHeart = !!r.heartOwned;
    assert(r.startDepth < r.goal, 'No extra departures to pay a fee');
    picks += r.picks;
    wallet += delta + bonus - r.upkeepCents - r.shopCents - r.feeCents;
    assert.equal(wallet, r.balanceCents, 'wallet after stage ' + r.stage + ', shift ' + r.shift);
    assert([0,1].includes(r.orders));
    if (previous) assert.equal(r.orders, previous.orders);
    for (const k of totals) assert(Number.isSafeInteger(r[k]) && r[k] >= (previous?.[k] ?? 0), k);
    for (const k of counts) {
      assert(Number.isSafeInteger(r[k]) && r[k] >= 0, k);
      all[k] += r[k];
      perStage[k] += r[k];
    }
    assert(r.leftPicks <= r.leftAims && r.rightPicks <= r.rightAims);
    assert(r.leftPicks + r.rightPicks <= r.picks);
    if (!r.orders) assert.equal(r.rallies,0);
    if (r.leftAims + r.rightAims > 0) windows.firstAimSeconds ??= [active, active+r.playSec];
    if (r.leftPicks + r.rightPicks > 0) windows.firstPickSeconds ??= [active, active+r.playSec];
    if (r.leftVeins + r.rightVeins > 0) windows.firstVeinSeconds ??= [active, active+r.playSec];
    if (r.veinPayouts > 0) windows.firstPayoutSeconds ??= [active, active+r.playSec];
    if (r.reason === 'installed') {
      assert.equal(r.litres, r.well ? r.well1 : r.well0);
      assert.equal(r.litres, Math.max(r.well0, r.well1));
    }
    previous = r;
    seconds += r.playSec;
    active += r.playSec;
    automatic += r.autoCents;
    player += r.playerCents;
    stageVeins += r.veinCents;
    veins += r.veinCents;
    workers += r.crewCents;
    gross += delta + bonus;
    expenses += r.upkeepCents + r.shopCents;
    buys += r.shopCents;
    wages += r.upkeepCents;
    fees += r.feeCents;
    hires += r.hires;
    blasts += r.blasts;
    speed = r.nextSpeed;
    crew = r.nextCrew;
    installed = r.reason === 'installed';
    assert(r.relics >= owned && r.relics <= 20);
    owned = r.relics;
    if (levels[n-1] >= 700) finalSeconds += r.playSec;
    if (!r.entered && !installed) {
      assert.equal(r.feeCents, 0);
      continue;
    }
    assert.equal(r.entered, installed ? 0 : n+2);
    assert.equal(installed, n === levels.length - 1);
    assert.equal(r.feeCents, stage.unlockCents[n] || 0);
    assert.equal(r.depth, r.goal);
    const net = gross - expenses;
    const diff = Object.fromEntries(totals.map(k => [k, r[k] - (priorEnd?.[k] ?? 0)]));
    priorEnd = r;
    stages.push({stage:n+1, depth:r.goal, shifts, seconds:Math.round(seconds), speed, crew,
      netPerSec:Math.round(net / (100*seconds)), stations:r.stations, roads:r.roads,
      finds:r.finds, chains:r.chains, samples:r.samples, relays:r.relays, veinCents:String(stageVeins), ...diff, ...perStage});
    for (const k of counts) perStage[k]=0;
    ++n;
    gross = expenses = seconds = shifts = stageVeins = 0;
  }
  assert(installed && n === levels.length && automatic && workers && hires && blasts && speed > 1);
  console.table(stages);
  const resultFile = path.join(path.dirname(file),'result.json');
  if (fs.existsSync(resultFile)) {
    const d=JSON.parse(fs.readFileSync(resultFile,'utf8'));
    assert(d.installed && d.status === 'passed' && Math.abs(d.activeSeconds-active)<.001);
    assert.equal(d.orders, !!previous.orders);
    assert.equal(d.playerCents, String(player));
    assert.equal(d.veinCents, String(veins));
    assert.equal(d.manualCents, String(player + veins));
    assert.equal(d.teamCents, String(workers));
    assert.equal(d.autoCents, String(automatic));
    for (const k of ['well','well0','well1','litres',...totals]) assert.equal(d[k], previous[k], k);
    for (const k of counts) assert.equal(d[k], all[k], k);
    if (!d.explore) assert.equal(d.leftAims + d.rightAims, 0);
    assert.equal(d.stages.length, stages.length);
    for (const [i, summary] of d.stages.entries()) {
      for (const key of ['stage','depth',...totals,'leftAims','rightAims','leftPicks','rightPicks','veinCents','veinPayouts','paidVeinCells'])
        assert.equal(summary[key], stages[i][key], key);
      assert.equal(Math.round(summary.seconds), stages[i].seconds);
    }
    for (const key of ['firstAimSeconds','firstPickSeconds','firstVeinSeconds','firstPayoutSeconds']) {
      if (!windows[key]) assert.equal(d[key], -1);
      else assert(d[key] >= windows[key][0]-1e-6 && d[key] <= windows[key][1]+1e-6, key);
    }
    if (d.firstPickSeconds >= 0) assert(d.firstAimSeconds >= 0 && d.firstPickSeconds >= d.firstAimSeconds);
  }
  const {leftVeins,rightVeins,veinCells} = previous;
  console.log({active, ...all, leftVeins, rightVeins, veinCells, finalSeconds, owned, hires, blasts, player, veins, automatic, workers, buys, wages, fees, wallet, speed});
  assert(finalSeconds > 0 && finalSeconds < 240, 'The last 300 m must take less than four minutes');
  assert.equal(fees, 0);
  assert(picks > 0 && stages.at(-1).roads > 0 && stages.at(-1).relays > 0);
  assert(stages.at(-1).finds > 0 && stages.at(-1).chains > 0);
  console.log('All checks passed');
}
const at = process.argv.indexOf('--curve');
if (at !== -1) audit(process.argv[at+1]);
