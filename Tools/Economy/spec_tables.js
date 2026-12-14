// Prints the tables of Logs/Economy/ECONOMY_SPEC.md from the model and the generated Data/Upgrades.json.
// usage: node Tools/Economy/spec_tables.js > tables.md
'use strict';
const fs = require('fs');
const path = require('path');
const M = require('./econ_model.js');
const P = require('./econ_params.js');

const b = M.build();
const U = JSON.parse(fs.readFileSync(path.resolve(__dirname, '../../Assets/DeepMinePrototype/Data/Upgrades.json'), 'utf8'));
const f = (c) => '$' + M.fmt(c / 100);
const out = [];
out.push('### 구역별 모델 수입 (인부 1명 기준, 보정 후)');
out.push('');
out.push('| 구역 | 시작 깊이 | 깊이 시세 | 구역 시작 수입/분 | 구역 끝 수입/분 | 신규 해금 단계 수 |');
out.push('|---|---|---|---|---|---|');
M.ZONES.forEach((z, i) => {
  let n = 0;
  for (const u of U.upgrades) {
    for (const q of u.zones || []) {
      if (q === i) n++;
    }
  }
  out.push('| ' + i + ' | ' + z.depth + ' m | ×' + (z.market / 1000).toFixed(2) + ' | ' + f(b.crew.zoneEntry[i]) + ' | ' + f(b.crew.zoneExit[i]) + ' | ' + n + ' |');
});
out.push('');
out.push('### 트랙별 단계 (가격은 Upgrades.json의 costs; 인부 비례 트랙은 × (1 + 인부 수))');
out.push('');
out.push('| 트랙 | 단계 수 (구 단계 수) | 인부 비례 | 단계별 필요 구역 | 단계별 가격 |');
out.push('|---|---|---|---|---|');
const old = JSON.parse(fs.readFileSync(path.resolve(__dirname, '../../Assets/DeepMinePrototype/Tests/EditMode/Fixtures/Upgrades_v0.json'), 'utf8'));
const oldLen = {};
old.upgrades.forEach((u) => { oldLen[u.id] = u.costs.length; });
for (const u of U.upgrades) {
  out.push('| ' + u.id + ' | ' + u.costs.length + ' (' + (oldLen[u.id] || 0) + ') | ' + (u.perEarner ? '예' : '-') + ' | ' + (u.zones || []).join(' ') + ' | ' + u.costs.map(f).join(' ') + ' |');
}
out.push('');
out.push('### 유지비·채용 상수');
out.push('');
out.push('- 임금: 인부 1명 분당 ' + f(P.wageBase) + ' + 장비가(인부 1명분 업그레이드 가격 합) × ' + P.wageGearPermille + '‰');
out.push('- 승강기 운행: 100 m마다 분당 임금 ' + P.liftWagesPer100m + '명분, 판매소: 1곳당 분당 임금 ' + P.outpostWages + '명분');
out.push('- 채용비: ' + f(P.hireBase) + ' × ' + P.hireGrowth + '^(고용 인원) + 장비가 × ' + Math.round(P.hireGearShare * 1000) + '‰');
console.log(out.join('\n'));
