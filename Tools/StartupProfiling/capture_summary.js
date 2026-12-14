// Summarises exported development-build profiler captures (ProfileCaptureExport output) for the startup report.
// Usage: node capture_summary.js <exportDir> [frames=0,1,2] [subtree=DeepMine.SimCrew]
// Prints, per requested frame: frame time, render busy/wait, outermost Mono.JIT time grouped by the scope it ran under,
// GC.Collect samples, and the heaviest self-time paths; then GC.Collect statistics over the whole capture; and the
// heaviest self-time children under the given marker name (deep-profiling captures) in the requested frames.
"use strict";
const fs = require("fs");
const path = require("path");

function rows(dir) {
  const lines = fs.readFileSync(path.join(dir, "markers.csv"), "utf8").trim().split(/\r?\n/).slice(1);
  const out = [];
  for (const l of lines) {
    const m = l.match(/^(\d+),(\d+),"(.*)",([\d.]+),([\d.]+),(\d+),(-?\d+)$/);
    if (m) { out.push({ f: +m[1], d: +m[2], p: m[3], parts: m[3].split(" > "), t: +m[4], s: +m[5], calls: +m[6], gc: +m[7] }); }
  }
  return out;
}

function frames(dir) {
  const lines = fs.readFileSync(path.join(dir, "frames.csv"), "utf8").trim().split(/\r?\n/);
  const h = lines[0].split(",");
  return lines.slice(1).map(l => { const c = l.split(","); const o = {}; h.forEach((k, i) => { o[k] = +c[i]; }); return o; });
}

const SKIP = /^(PlayerLoop|Update\.|BehaviourUpdate|PreLateUpdate|LateBehaviourUpdate|PostLateUpdate|PreUpdate|EarlyUpdate|FixedUpdate|Initialization|TimeUpdate)/;

function main() {
  const dir = process.argv[2];
  const want = (process.argv[3] || "0,1,2").split(",").map(Number);
  const subtree = process.argv[4] || "DeepMine.SimCrew";
  const r = rows(dir);
  const fr = frames(dir);
  for (const f of want) {
    const info = fr.find(x => x.frame === f);
    const inFrame = r.filter(x => x.f === f);
    let jit = 0;
    const jitBy = {};
    for (const x of inFrame) {
      const last = x.parts[x.parts.length - 1];
      if (last !== "Mono.JIT" || x.parts.slice(0, -1).includes("Mono.JIT")) { continue; }
      jit += x.t;
      const ctx = x.parts.slice(0, -1).filter(p => !SKIP.test(p)).slice(-1)[0] || "(top)";
      jitBy[ctx] = (jitBy[ctx] || 0) + x.t;
    }
    const gcs = inFrame.filter(x => x.parts[x.parts.length - 1] === "GC.Collect");
    console.log(`== frame ${f}: main ${info ? info.main_ms.toFixed(1) : "?"} ms, render busy ${info && info.render_busy_ms !== undefined ? info.render_busy_ms.toFixed(1) : "-"} / wait ${info && info.render_wait_ms !== undefined ? info.render_wait_ms.toFixed(1) : "-"} ms`);
    console.log(`   Mono.JIT (outermost, samples >= export threshold): ${jit.toFixed(1)} ms`);
    Object.entries(jitBy).sort((a, b) => b[1] - a[1]).slice(0, 12).forEach(([k, v]) => console.log(`     ${v.toFixed(1).padStart(7)}  ${k.slice(0, 110)}`));
    if (gcs.length) { console.log(`   GC.Collect: ${gcs.map(g => g.t.toFixed(2)).join(", ")} ms`); }
    console.log("   heaviest self time:");
    inFrame.slice().sort((a, b) => b.s - a.s).slice(0, 12).forEach(x => console.log(`     ${x.s.toFixed(1).padStart(7)} self ${x.t.toFixed(1).padStart(7)} total  ${x.parts.slice(-3).join(" > ").slice(0, 120)}`));
  }
  const allGc = r.filter(x => x.parts[x.parts.length - 1] === "GC.Collect").map(x => x.t).sort((a, b) => a - b);
  if (allGc.length) {
    const sum = allGc.reduce((a, b) => a + b, 0);
    console.log(`== GC.Collect over the capture: ${allGc.length} samples, total ${sum.toFixed(1)} ms, median ${allGc[Math.floor(allGc.length / 2)].toFixed(2)} ms, max ${allGc[allGc.length - 1].toFixed(2)} ms`);
  } else {
    console.log("== GC.Collect: none recorded at or above the export threshold");
  }
  const sub = r.filter(x => want.includes(x.f) && x.parts.includes(subtree) && x.parts[x.parts.length - 1] !== subtree);
  if (sub.length) {
    const agg = {};
    for (const x of sub) {
      const name = x.parts[x.parts.length - 1];
      agg[name] = agg[name] || { s: 0, t: 0, calls: 0 };
      agg[name].s += x.s;
      agg[name].calls += x.calls;
    }
    console.log(`== under ${subtree} in frames ${want.join(",")}: heaviest self time by marker`);
    Object.entries(agg).sort((a, b) => b[1].s - a[1].s).slice(0, 25).forEach(([k, v]) => console.log(`   ${v.s.toFixed(1).padStart(8)} ms self  ${String(v.calls).padStart(7)} calls  ${k.slice(0, 120)}`));
  }
}

main();
