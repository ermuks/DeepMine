// Zoom-step holes read back from the picture (QA C12, fix round 1): share of pure black pixels (all channels <= 1;
// the camera background an undrawn chunk shows) per frame of each zoomstep scene, against the scene's last frame
// (black that stays is darkness, not a hole), plus the CSV hole counters and the terrain tick time of that frame.
//   node pxholes.js <dir> [scenePrefix]
const fs = require('fs');
const path = require('path');
const { decode } = require('./pxstat.js');
const [dir, prefix0] = process.argv.slice(2);
const prefix = prefix0 || 'zoomstep_';
const csv = fs.readFileSync(path.join(dir, 'frames.csv'), 'utf8').trim().split(/\r?\n/);
const head = csv[0].split(',');
const ix = n => head.indexOf(n);
const rowOf = {};
for (const l of csv.slice(1)) { const r = l.split(','); rowOf[r[ix('file')]] = r; }
const files = fs.readdirSync(dir).filter(f => f.startsWith(prefix) && /_\d{3}\.png$/.test(f)).sort();
const scenes = {};
for (const f of files) { const s = f.slice(0, -8); (scenes[s] = scenes[s] || []).push(f); }
for (const s of Object.keys(scenes)) {
  const list = scenes[s];
  const black = list.map(f => {
    const img = decode(path.join(dir, f));
    let n = 0;
    for (let i = 0; i < img.w * img.h; i++) { if (img.d[i * 3] <= 1 && img.d[i * 3 + 1] <= 1 && img.d[i * 3 + 2] <= 1) { n++; } }
    return n / (img.w * img.h) * 100;
  });
  const last = black[black.length - 1];
  let worst = 0, worstAt = -1, settled = -1;
  for (let i = 0; i < black.length; i++) {
    const e = black[i] - last;
    if (e > worst) { worst = e; worstAt = i; }
  }
  for (let i = black.length - 1; i >= 0; i--) { if (black[i] - last > 0.01) { settled = i + 1; break; } }
  const holes = list.map(f => { const r = rowOf[f]; return r ? (+r[ix('holesNotLoaded')]) + (+r[ix('holesBase')]) + (+r[ix('holesBudget')]) : -1; });
  const ms = list.map(f => { const r = rowOf[f]; return r && ix('terrMs') >= 0 ? +r[ix('terrMs')] : NaN; });
  const holeFrames = holes.filter(h => h > 0).length;
  console.log(JSON.stringify({
    scene: s, frames: list.length, extraBlackMaxPct: +worst.toFixed(3), at: worstAt, blackSettledByFrame: settled < 0 ? 0 : settled,
    csvHoleFrames: holeFrames, csvHolesMax: Math.max(...holes), terrMsMax: isNaN(ms[0]) ? null : +Math.max(...ms.filter(v => !isNaN(v))).toFixed(2)
  }));
}
