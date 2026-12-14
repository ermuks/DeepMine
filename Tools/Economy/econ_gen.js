// Writes the economy data from econ_model.js / econ_params.js into the game's data files:
//   Data/Upgrades.json  (zones, per-track values, tier zones, costs, perEarner, gear)
//   Data/Balance.json   ("economy" block: upkeep)
//   Data/Recruitment.json (hire fee growth, hire gear share)
//   Art/MaterialCatalog.json (basalt price)
// usage: node Tools/Economy/econ_gen.js [--dry]
'use strict';
const fs = require('fs');
const path = require('path');
const M = require('./econ_model.js');
const P = require('./econ_params.js');

const root = path.resolve(__dirname, '../../Assets/DeepMinePrototype');
const dry = process.argv.includes('--dry');
const b = M.build();

// ---- Upgrades.json
const upPath = path.join(root, 'Data/Upgrades.json');
const up = JSON.parse(fs.readFileSync(upPath, 'utf8'));
const old = JSON.parse(fs.readFileSync(path.join(root, 'Tests/EditMode/Fixtures/Upgrades_v0.json'), 'utf8'));
const num = (v) => (Number.isInteger(v) ? String(v) : String(+v.toFixed(7)));
const lines = [];
lines.push('{');
lines.push('  "zones": [');
M.ZONES.forEach((z, i) => lines.push('    { "depth": ' + z.depth + ', "key": "' + z.key + '", "marketPermille": ' + z.market + ' }' + (i + 1 < M.ZONES.length ? ',' : '')));
lines.push('  ],');
lines.push('  "upgrades": [');
up.upgrades.forEach((u, i) => {
  const t = M.T[u.id];
  if (!t) throw new Error('no model track for ' + u.id);
  // Old value tables (the shipped v0 data, Tests fixture) must stay the start of the new ones (saves keep their level numbers).
  const o = old.upgrades.find((x) => x.id === u.id);
  for (let k = 0; o && k < o.values.length; k++) {
    if (Math.abs(o.values[k] - t.values[k]) > 1e-4) throw new Error(u.id + ' value ' + k + ' changed: ' + o.values[k] + ' -> ' + t.values[k]);
  }
  const costs = b.costs[u.id].slice();
  // The tutorial's first purchase (dig range) stays payable from the starting $20.
  if (u.id === 'player.range') costs[0] = 1000;
  if (costs.length !== t.values.length - 1) throw new Error(u.id + ' costs ' + costs.length);
  let s = '    { "id": "' + u.id + '", "category": "' + u.category + '", "nameKey": "' + u.nameKey + '", "descKey": "' + u.descKey + '", "icon": "' + u.icon + '", "unit": "' + u.unit + '",';
  s += '\n      "values": [' + t.values.map(num).join(', ') + '],';
  s += '\n      "zones": [' + t.zones.join(', ') + '],';
  s += '\n      "costs": [' + costs.map((c) => String(Math.max(1, Math.round(c)))).join(', ') + ']';
  if (t.perEarner) s += ', "perEarner": true';
  if (t.gear) s += ', "gear": true';
  if (u.requires) s += ', "requires": "' + u.requires + '", "requiresLevel": ' + u.requiresLevel;
  s += ' }' + (i + 1 < up.upgrades.length ? ',' : '');
  lines.push(s);
});
lines.push('  ]');
lines.push('}');
const upText = lines.join('\n') + '\n';

// ---- Balance.json: the "economy" block replaces an existing one or goes before "oilFieldDepthMeters".
const balPath = path.join(root, 'Data/Balance.json');
let bal = fs.readFileSync(balPath, 'utf8');
const econ = '  "economy": { "upkeepEverySeconds": 10, "wageBaseCents": ' + P.wageBase + ', "wageGearPermille": ' + P.wageGearPermille +
  ', "liftWagesPer100m": ' + P.liftWagesPer100m + ', "outpostWages": ' + P.outpostWages + ', "arrearsCapMinutes": 1, "upkeepReserveMinutes": 1 },\n';
bal = bal.replace(/  "economy": \{[^\n]*\},\n/, '');
bal = bal.replace('  "oilFieldDepthMeters"', econ + '  "oilFieldDepthMeters"');
JSON.parse(bal);

// ---- Recruitment.json
const recPath = path.join(root, 'Data/Recruitment.json');
const rec = JSON.parse(fs.readFileSync(recPath, 'utf8'));
rec.hireBaseCostCents = P.hireBase;
rec.hireCostGrowthPermille = Math.round(P.hireGrowth * 1000);
rec.hireGearPermille = Math.round(P.hireGearShare * 1000);
const recText = JSON.stringify(rec, null, 2) + '\n';

// ---- MaterialCatalog.json: basalt (the host rock from 350 m to 100 km) 8,500 -> M.BASALT_CENTS.
const matPath = path.join(root, 'Art/MaterialCatalog.json');
let mat = fs.readFileSync(matPath, 'utf8');
mat = mat.replace(/("key": "Basalt",[\s\S]*?"sellCentsPerCell": )\d+/, '$1' + M.BASALT_CENTS);
JSON.parse(mat);

if (dry) {
  console.log(upText.slice(0, 3000));
  console.log(econ);
  console.log(recText);
} else {
  fs.writeFileSync(upPath, upText);
  fs.writeFileSync(balPath, bal);
  fs.writeFileSync(recPath, recText);
  fs.writeFileSync(matPath, mat);
  console.log('written: Upgrades.json, Balance.json (economy), Recruitment.json, MaterialCatalog.json (basalt ' + M.BASALT_CENTS + ')');
}
