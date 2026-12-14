// Skill web tiers: every multi-level skill is shown as a chain of tiles of TIER levels each (1-5, 6-10, 11-15, ...).
// The first tile is the skill's own `web` spot; the later ones go further out along its branch, each hanging from
// the one before. This script places them (`webMore`: x,y pairs) and pushes them apart from every other tile.
// Usage: node Tools/SkillWeb/tiers.js           prints the layout and writes Tools/SkillWeb/layout.png's data
//        node Tools/SkillWeb/tiers.js --write   also writes `webMore` into Data/Upgrades.json
'use strict';
const fs = require('fs');
const path = require('path');
const ROOT = path.resolve(__dirname, '..', '..');
const UPG = path.join(ROOT, 'Assets', 'DeepMinePrototype', 'Data', 'Upgrades.json');
const upg = JSON.parse(fs.readFileSync(UPG, 'utf8'));
const TIER = 5;          // levels on one tile (FrontEnd.Stage.SkillTierLevels)
const STEP = 1.15;       // grid steps from one tile of a chain to the next
const MIN_GAP = 1.0;     // no two tiles closer than this (grid steps)
const ROOT_DIR = [0, 1]; // the root skill's chain runs straight down

const web = upg.upgrades.filter((d) => d.web && d.web.length >= 2);
const byId = {};
for (const d of web) {
  byId[d.id] = d;
}
const fixed = web.map((d) => ({ x: d.web[0], y: d.web[1] }));
const extra = [];
for (const d of web) {
  const tiles = Math.ceil(d.costs.length / TIER);
  let dir = ROOT_DIR;
  const p = d.from && d.from.length > 0 ? byId[d.from[0]] : null;
  if (p) {
    const dx = d.web[0] - p.web[0];
    const dy = d.web[1] - p.web[1];
    const l = Math.hypot(dx, dy) || 1;
    dir = [dx / l, dy / l];
  }
  for (let s = 1; s < tiles; s++) {
    extra.push({ id: d.id, s, x: d.web[0] + dir[0] * STEP * s, y: d.web[1] + dir[1] * STEP * s });
  }
}
// Push the new tiles apart (the old ones stay where they are).
for (let it = 0; it < 400; it++) {
  const all = fixed.concat(extra);
  for (const e of extra) {
    let fx = 0;
    let fy = 0;
    for (const o of all) {
      if (o === e) {
        continue;
      }
      const dx = e.x - o.x;
      const dy = e.y - o.y;
      const d = Math.hypot(dx, dy) || 1e-3;
      if (d < MIN_GAP) {
        fx += (dx / d) * (MIN_GAP - d) * 0.5;
        fy += (dy / d) * (MIN_GAP - d) * 0.5;
      }
    }
    e.x += fx;
    e.y += fy;
  }
}
let worst = Infinity;
const all = fixed.concat(extra);
for (let i = 0; i < all.length; i++) {
  for (let j = i + 1; j < all.length; j++) {
    worst = Math.min(worst, Math.hypot(all[i].x - all[j].x, all[i].y - all[j].y));
  }
}
for (const d of web) {
  const mine = extra.filter((e) => e.id === d.id);
  d.webMore = [];
  for (const e of mine) {
    d.webMore.push(Math.round(e.x * 100) / 100, Math.round(e.y * 100) / 100);
  }
  if (d.webMore.length === 0) {
    delete d.webMore;
  }
  console.log(d.id.padEnd(18) + String(d.costs.length).padStart(3) + ' levels, tiles: ' + [d.web].concat(mine.map((e) => [e.x.toFixed(2), e.y.toFixed(2)])).map((p) => '(' + p.join(', ') + ')').join(' '));
}
console.log(all.length + ' tiles, closest pair ' + worst.toFixed(2) + ' grid steps');
fs.writeFileSync(path.join(__dirname, 'layout.json'), JSON.stringify(web.map((d) => ({ id: d.id, web: d.web, more: d.webMore || [], from: d.from || [] }))));
if (process.argv.includes('--write')) {
  fs.writeFileSync(UPG, JSON.stringify(upg, null, 1));
  console.log('Wrote webMore into ' + path.relative(ROOT, UPG));
}
