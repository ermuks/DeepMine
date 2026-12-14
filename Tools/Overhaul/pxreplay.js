// Render-camera lock replay (DESIGN.md 3.3 LOCK4, critique X3). The step function is a line-for-line port of
// Assets/DeepMinePrototype/Scripts/Presentation/FollowLock.cs; keep the two in step.
//   node pxreplay.js csv <captureDir> <scene> [x|y]   replay a recorded CSV (image i shows player[i-1], focus[i])
//   node pxreplay.js synth [--json]                    synthetic matrix: 30/60/120/144/240 Hz x 10 zooms x 5 motions
//   node pxreplay.js drawn <captureDir> <scene> [x|y]  what the build drew: rig pixel minus render pixel per frame
//   node pxreplay.js arrays <captureDir> <scene>       C# arrays (focus, target) for FollowLockTests
const fs = require('fs');
const path = require('path');
const q = v => Math.ceil(v - 0.5);
const LOCK3 = process.env.LOCK3 === '1';
// PX1=1 replays the px1 rule (no pre-lock hold) for comparison with the fix round 1 hold (QA NEW-campexit).
const PX1 = process.env.PX1 === '1' || LOCK3;
const PX2 = process.env.PX2 === '1';

function makeLock() {
  const s = { primed: false, locked: false, bad: 0, good: 0, S: 0, fPrev: 0, tPrev: 0, rPrev: 0, pops: 0, corrections: 0, acquires: 0, holds: 0 };
  // FollowLock.Free: before the lock the body keeps its screen place while that stays within 0.5 + 0.25 px of where an
  // unrounded camera would show it, else takes the nearest; R stays within 1.25 px of f and never steps against it.
  const free = (f, t, df, target, tracking) => {
    const r = q(f);
    // Fix round 2 (QA C6-C7): a body still on this axis gets no hold (PX2=1 replays the fix round 1 rule).
    if (PX1 || !tracking || (!PX2 && Math.abs(target - s.tPrev) < 1e-6)) { return r; }
    const was = q(s.tPrev) - s.rPrev, ideal = target - f;
    const want = Math.abs(ideal - was) <= 0.75 ? was : q(ideal);
    const hold = t - want;
    if (hold === r || Math.abs(hold - f) > 1.25 || (hold - s.rPrev) * Math.sign(df) < 0) { return r; }
    s.holds++;
    return hold;
  };
  s.step = (f, target, tracking, reset) => {
    const t = q(target);
    let r;
    if (!s.primed || reset) { r = q(f); s.primed = true; s.locked = false; s.bad = 0; s.good = 0; }
    else if (Math.abs(f - s.fPrev) < 1e-9) { r = s.rPrev; }
    else {
      const df = f - s.fPrev, dT = target - s.tPrev;
      // LOCK3=1 replays the superseded rule (integer target step, 1 px tolerance, no entry hysteresis) for comparison.
      const match = LOCK3 ? (tracking && (t - q(s.tPrev)) !== 0 && Math.abs(df - (t - q(s.tPrev))) <= 1)
        : (tracking && Math.abs(dT) > 1e-9 && Math.sign(dT) === Math.sign(df) && Math.abs(df - dT) <= 0.2 * Math.max(Math.abs(dT), 0.25));
      if (match) { s.bad = 0; s.good = Math.min(s.good + 1, 3); } else { s.bad = Math.min(s.bad + 1, 2); s.good = 0; }
      if (s.locked && s.bad >= 2) { s.locked = false; }
      const fr = s.locked ? 0 : free(f, t, df, target, tracking);
      if (!s.locked && s.good >= (LOCK3 ? 1 : 3)) { s.locked = true; s.S = t - fr; s.acquires++; }
      if (s.locked) {
        let cand = t - s.S; const e = cand - f;
        if (Math.abs(e) > 2) { s.locked = false; s.pops++; r = q(f); }
        else { if (Math.abs(e) > 1) { cand -= Math.sign(e); s.S = t - cand; s.corrections++; } r = cand; }
      } else { r = fr; }
      if ((r - s.rPrev) * Math.sign(df) < 0) { r = s.rPrev; if (s.locked) { s.S = t - r; } }
    }
    s.fPrev = f; s.tPrev = target; s.rPrev = r;
    return r;
  };
  return s;
}

// Screen-position statistics of the followed body: scr = q(T) - R, ideal = T - f.
function stats(scr, ideal, rs, fs2, tailN) {
  const n = scr.length;
  let rev = 0, last = 0, maxErr = 0, back = 0, maxStepDev = 0;
  for (let i = 1; i < n; i++) {
    const d = scr[i] - scr[i - 1];
    if (d !== 0) { const sg = Math.sign(d); if (last && sg !== last) { rev++; } last = sg; }
    const dr = rs[i] - rs[i - 1], df = fs2[i] - fs2[i - 1];
    if (dr * Math.sign(df) < 0) { back++; }
    maxStepDev = Math.max(maxStepDev, Math.abs(d - (ideal[i] - ideal[i - 1])));
  }
  for (let i = 0; i < n; i++) { maxErr = Math.max(maxErr, Math.abs(scr[i] - ideal[i])); }
  let flicks = 0;
  for (let i = 2; i < n; i++) { if (scr[i - 1] !== scr[i - 2] && scr[i] === scr[i - 2]) { flicks++; } }
  const from = Math.max(0, n - tailN);
  let mn = 1e9, mx = -1e9, revTail = 0; last = 0;
  for (let i = from; i < n; i++) { mn = Math.min(mn, scr[i]); mx = Math.max(mx, scr[i]); }
  for (let i = from + 1; i < n; i++) { const d = scr[i] - scr[i - 1]; if (d !== 0) { const sg = Math.sign(d); if (last && sg !== last) { revTail++; } last = sg; } }
  return { tailRange: mx - mn, rev, revTail, flicks, backSteps: back, maxErr: +maxErr.toFixed(3), maxStepDev: +maxStepDev.toFixed(3) };
}

function readCsv(dir) {
  const lines = fs.readFileSync(path.join(dir, 'frames.csv'), 'utf8').trim().split(/\r?\n/);
  const hdr = lines[0].split(',');
  return { ix: n => hdr.indexOf(n), rows: lines.slice(1).map(l => l.split(',')) };
}

function cmdCsv(dir, scene, axis) {
  const { ix, rows: all } = readCsv(dir);
  const rows = all.filter(r => r[ix('scene')] === scene);
  if (rows.length < 3) { console.log(JSON.stringify({ scene, error: 'no rows' })); return; }
  const ppm = parseFloat(rows[0][ix('pxPerCell')]) * 100;
  const F = rows.map(r => parseFloat(r[ix(axis === 'x' ? 'focusX' : 'focusY')]) * ppm);
  const P = rows.map(r => parseFloat(r[ix(axis === 'x' ? 'playerX' : 'playerY')]) * ppm);
  const L = makeLock(); const scr = [], ideal = [], rs = [], fs2 = [];
  for (let i = 1; i < rows.length; i++) {
    const R = L.step(F[i], P[i - 1], true, false);
    scr.push(q(P[i - 1]) - R); ideal.push(P[i - 1] - F[i]); rs.push(R); fs2.push(F[i]);
  }
  console.log(JSON.stringify({ dir: path.basename(dir), scene, axis, ppm, ...stats(scr, ideal, rs, fs2, 20), pops: L.pops, corrections: L.corrections, acquires: L.acquires, holds: L.holds }));
}

function cmdDrawn(dir, scene, axis) {
  const { ix, rows: all } = readCsv(dir);
  const rows = all.filter(r => r[ix('scene')] === scene);
  const a = axis === 'x' ? 'X' : 'Y';
  const rig = rows.map(r => parseFloat(r[ix('rigPx' + a)]));
  const rv = rows.map(r => parseFloat(r[ix('rv' + a)]));
  const ppm = parseFloat(rows[0][ix('pxPerCell')]) * 100;
  const F = rows.map(r => parseFloat(r[ix(axis === 'x' ? 'focusX' : 'focusY')]) * ppm);
  const scr = rig.map((v, i) => Math.round(v - rv[i]));
  const frac = rig.map(v => Math.abs(v - Math.round(v)));
  const ideal = scr.map(() => 0);
  let pops = 0; for (const r of rows) { pops = Math.max(pops, parseInt(r[ix('popN')] || '0', 10)); }
  let late = 0; for (const r of rows) { late = Math.max(late, parseInt(r[ix('lateResolve')] || '0', 10)); }
  const s = stats(scr, ideal, rv, F, 20);
  console.log(JSON.stringify({ dir: path.basename(dir), scene, axis, frames: rows.length, rigFracMax: +Math.max(...frac).toFixed(4), tailRange: s.tailRange, rev: s.rev, revTail: s.revTail, flicks: s.flicks, backSteps: s.backSteps, popCounter: pops, lateResolve: late }));
}

function cmdArrays(dir, scene) {
  const { ix, rows: all } = readCsv(dir);
  const rows = all.filter(r => r[ix('scene')] === scene);
  const ppm = parseFloat(rows[0][ix('pxPerCell')]) * 100;
  const f = [], t = [];
  for (let i = 1; i < rows.length; i++) { f.push(parseFloat(rows[i][ix('focusX')])); t.push(parseFloat(rows[i - 1][ix('playerX')])); }
  console.log('// ' + path.basename(dir) + ' ' + scene + ' ppm ' + ppm);
  console.log('private static readonly double[] Focus = { ' + f.map(v => v.toString()).join(', ') + ' };');
  console.log('private static readonly double[] Target = { ' + t.map(v => v.toString()).join(', ') + ' };');
}

// Follow model = CameraController.Tick (k = 1 - exp(-8 dt)) and FollowTarget's camp blend (smoothstep over 3 m).
function followTarget(px, fmin, fmax, viewW) {
  const fw = fmax - fmin;
  if (fw <= 0 || viewW < fw) { return px; }
  let outside = 0;
  if (px < fmin) { outside = (fmin - px) / 3; } else if (px > fmax) { outside = (px - fmax) / 3; }
  const t = outside >= 1 ? 1 : outside * outside * (3 - 2 * outside);
  const cx = (fmin + fmax) * 0.5;
  return cx + (px - cx) * t;
}

function runSynth(o) {
  const ppm = 100 * o.p, n = Math.round(o.seconds * o.hz);
  const L = makeLock();
  let T = o.x0, F = o.camp ? followTarget(T, o.fmin, o.fmax, o.viewW) : T, v = o.speed;
  const scr = [], ideal = [], rs = [], fs2 = [];
  for (let i = 0; i < n; i++) {
    let dt = 1 / o.hz;
    if (o.hitchAt === i) { dt = 0.05; }
    if (o.turnAt === i) { v = -v; }
    if (i >= o.startFrame) { T += v * Math.min(dt, 0.1); }
    const tx = o.camp ? followTarget(T, o.fmin, o.fmax, o.viewW) : T;
    F += (tx - F) * (1 - Math.exp(-dt * 8));
    const R = L.step(F * ppm, T * ppm, true, false);
    scr.push(q(T * ppm) - R); ideal.push(T * ppm - F * ppm); rs.push(R); fs2.push(F * ppm);
  }
  const s = stats(scr, ideal, rs, fs2, Math.round(o.hz / 3));
  return { motion: o.name, hz: o.hz, p: o.p, pxPerFrame: +(Math.abs(o.speed) * ppm / o.hz).toFixed(3), ...s, pops: L.pops, acquires: L.acquires, corrections: L.corrections, holds: L.holds };
}

function cmdSynth(asJson) {
  const walk = 1.1111111, climb = walk * 0.6;
  const zooms = [6, 4, 3, 2, 1.5, 1, 0.75, 0.5, 0.375, 0.25];
  const out = [];
  for (const hz of [30, 60, 120, 144, 240]) {
    for (const p of zooms) {
      out.push(runSynth({ name: 'walk', hz, p, speed: walk, seconds: 4, x0: 20, startFrame: 5 }));
      out.push(runSynth({ name: 'climb', hz, p, speed: climb, seconds: 4, x0: 20, startFrame: 5 }));
      out.push(runSynth({ name: 'campExit', hz, p, speed: walk, seconds: 8, x0: 3, startFrame: 5, camp: true, fmin: -5.8, fmax: 5.8, viewW: 1920 / (100 * p) }));
      out.push(runSynth({ name: 'hitch', hz, p, speed: walk, seconds: 4, x0: 20, startFrame: 5, hitchAt: Math.round(hz * 2.5) }));
      out.push(runSynth({ name: 'turn', hz, p, speed: walk, seconds: 6, x0: 20, startFrame: 5, turnAt: Math.round(hz * 3) }));
    }
  }
  if (asJson) { for (const r of out) { console.log(JSON.stringify(r)); } }
  // Gate on the steady motions (walk, climb, camp exit): tail still to 1 px with no reversal, no back steps, error within
  // 1.5 px, at most one pop a run. Hitch and turn are stress cases: reported, gated only on back steps and tail reversals.
  const core = r => r.motion === 'walk' || r.motion === 'climb' || r.motion === 'campExit';
  const fail = out.filter(r => r.backSteps > 0 || r.revTail > 0 || (core(r) && (r.tailRange > 1 || r.maxErr > 1.5 || r.pops > 1 || r.flicks > 0)));
  const by = {};
  for (const r of out) {
    const k = r.motion;
    by[k] = by[k] || { runs: 0, tailRangeMax: 0, revTailMax: 0, maxErr: 0, popsMax: 0, popsSum: 0, acquiresMax: 0, backSteps: 0, flicks: 0, holds: 0 };
    const b = by[k];
    b.runs++; b.tailRangeMax = Math.max(b.tailRangeMax, r.tailRange); b.revTailMax = Math.max(b.revTailMax, r.revTail); b.maxErr = Math.max(b.maxErr, r.maxErr);
    b.popsMax = Math.max(b.popsMax, r.pops); b.popsSum += r.pops; b.flicks += r.flicks; b.holds += r.holds; b.acquiresMax = Math.max(b.acquiresMax, r.acquires); b.backSteps += r.backSteps;
  }
  console.log(JSON.stringify({ runs: out.length, failing: fail.length, byMotion: by }));
  for (const r of fail) { console.log('FAIL ' + JSON.stringify(r)); }
}

const cmd = process.argv[2];
if (cmd === 'csv') { cmdCsv(process.argv[3], process.argv[4], process.argv[5] || 'x'); }
else if (cmd === 'drawn') { cmdDrawn(process.argv[3], process.argv[4], process.argv[5] || 'x'); }
else if (cmd === 'arrays') { cmdArrays(process.argv[3], process.argv[4]); }
else if (cmd === 'synth') { cmdSynth(process.argv.includes('--json')); }
else { console.log('usage: node pxreplay.js csv|drawn|arrays|synth ...'); }
