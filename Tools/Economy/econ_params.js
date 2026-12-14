// Running costs and hiring: the numbers written to Balance.json "economy" and Recruitment.json by econ_gen.js.
'use strict';
const M = require('./econ_model.js');
const P = {
  wageBase: 500,              // wage per worker per minute (cents) before any gear
  wageGearPermille: 8,        // + this permille of the crew's gear price per earner, per minute (well-equipped miners cost more)
  liftWagesPer100m: 0.25,     // lift operation per 100 m of lift per minute, in worker wages
  outpostWages: 0.25,         // each sale point per minute, in worker wages
  hireBase: 25000,            // first hire fee (cents)
  hireGrowth: 1.04,           // fee growth per worker already hired
  hireGearShare: 0.25,       // a new worker brings the crew's gear: this share of the gear's per-earner price
  paybackMinutes: 20,
  maxCrew: 160,
  crewEfficiency: 0.85
};
P.hireFee = (n) => P.hireBase * Math.pow(P.hireGrowth, n);
P.wagePerMin = (gear) => P.wageBase + P.wageGearPermille * gear / 1000;
// Reference income per earner at a depth: geometric between the zones' tops (canonical crew kit).
P.refIncome = (canon, d) => {
  const z = M.zoneAt(d);
  const a = canon.zoneEntry[z];
  if (z + 1 >= M.ZONES.length) return a;
  const b = canon.zoneEntry[z + 1];
  const f = (d - M.ZONES[z].depth) / (M.ZONES[z + 1].depth - M.ZONES[z].depth);
  return a * Math.pow(b / a, Math.max(0, Math.min(1, f)));
};
P.upkeepPerMin = (crew, liftMeters, gear, depth) => { const wage = P.wagePerMin(gear); return crew * wage + liftMeters / 100 * P.liftWagesPer100m * wage + Math.max(1, Math.floor(depth / 60)) * P.outpostWages * wage; };
module.exports = P;
