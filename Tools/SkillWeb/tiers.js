// node Tools/SkillWeb/tiers.js [--write]
// A skill takes the first N cells of a hand-routed branch. Keep adjacent rails short
// and fold the two longest pairs back around the edges of the overview.
'use strict';
const fs = require('fs');
const path = require('path');
const assert = require('assert');
const file = path.resolve(__dirname, '../../Assets/DeepMinePrototype/Data/Upgrades.json');
const layout = path.join(__dirname, 'layout.json');
const data = JSON.parse(fs.readFileSync(file, 'utf8'));
const line = (x, y, dx, dy, n) => Array.from({length:n}, (_,i) => [x + i*dx, y + i*dy]);
const routes = {
  'player.range': [...line(0,0,0,-1,6), ...line(1,-5,1,0,5)],
  'player.backpack': line(-1,0,0,-1,6),
  'player.carry': [[-2,-1],[-3,-2]],
  'player.moveSpeed': [[-2,-2],[-2,-3]],
  'player.maxStamina': [[0,1],[1,1]],
  'player.mineRate': [[1,0],[1,-1]],
  'economy.speed': line(2,0,1,0,3),
  'economy.sell': [...line(-2,0,-1,0,6), ...line(-7,1,0,1,5)],
  'player.haggle': line(-3,-1,-1,0,6),
  'player.dynamite': [[-1,1]],
  'player.dynamiteRadius': line(-2,1,-1,0,3),
  'player.dynamiteInterval': line(-1,2,-1,0,3),
  'crew.recruit': [[0,2]],
  'crew.slots': line(0,3,0,1,3),
  'crew.range': [...line(1,3,1,0,6), ...line(6,2,0,-1,5)],
  'crew.backpack': [...line(1,4,1,0,7), ...line(7,3,0,-1,4)],
  'crew.moveSpeed': line(1,5,1,0,6),
  'crew.carry': [[1,6],[2,6]],
  'crew.power': line(2,2,1,0,3),
  'crew.talent': [[1,2],[2,1]]
};
const web = data.upgrades.filter(d => !d.retired);
const occupied = new Set();
const write = process.argv.includes('--write');
for (const d of web) {
  let remaining = d.costs.length;
  const path = [];
  while (remaining > 0) {
    const tier = path.length;
    const spot = routes[d.id]?.[tier];
    assert(spot && !occupied.has(spot.join(',')), 'Missing or occupied tile: ' + d.id + ' ' + tier);
    occupied.add(spot.join(','));
    path.push(spot);
    remaining -= tier < 3 ? 3 : tier < 6 ? 2 : 1;
  }
  if (write) {
    d.web = path[0];
    if (path.length > 1) d.webMore = path.slice(1).flat();
    else delete d.webMore;
  }
  assert.deepStrictEqual([...(d.web || []), ...(d.webMore || [])], path.flat(), d.id);
}
const map = web.map(d => ({ id:d.id, web:d.web, more:d.webMore || [], from:d.from || [] }));
if (write) {
  fs.writeFileSync(file, JSON.stringify(data, null, 1) + '\n');
  fs.writeFileSync(layout, JSON.stringify(map) + '\n');
}
assert.deepStrictEqual(JSON.parse(fs.readFileSync(layout, 'utf8')), map);
console.log(web.length + ' skills, ' + occupied.size + ' distinct tiles');
