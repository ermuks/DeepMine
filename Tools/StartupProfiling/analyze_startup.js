// Startup profiling analysis for DeepMine.
// Usage: node analyze_startup.js <runsRoot> <outDir> [label]
// <runsRoot> contains one folder per run (frames.csv, timeline.csv, meta.txt written by StartupProfiler).
// Writes summary.json, summary.md (tables per configuration: median [min..max] over runs) and timeline_<config>.svg.
"use strict";
const fs = require("fs");
const path = require("path");

function readCsv(file) {
  const text = fs.readFileSync(file, "utf8").trim().split(/\r?\n/);
  const header = splitCsv(text[0]);
  return text.slice(1).map(l => {
    const cells = splitCsv(l);
    const row = {};
    header.forEach((h, i) => { row[h] = cells[i]; });
    return row;
  });
}

function splitCsv(line) {
  const out = [];
  let cur = "";
  let q = false;
  for (let i = 0; i < line.length; i++) {
    const c = line[i];
    if (c === '"') { q = !q; continue; }
    if (c === "," && !q) { out.push(cur); cur = ""; continue; }
    cur += c;
  }
  out.push(cur);
  return out;
}

function readMeta(file) {
  const meta = {};
  for (const l of fs.readFileSync(file, "utf8").split(/\r?\n/)) {
    const i = l.indexOf("=");
    if (i > 0) { meta[l.slice(0, i)] = l.slice(i + 1); }
  }
  return meta;
}

function pct(sorted, p) {
  if (sorted.length === 0) { return 0; }
  const idx = Math.min(sorted.length - 1, Math.max(0, Math.ceil(p * sorted.length) - 1));
  return sorted[idx];
}

const SCOPES = ["Awake", "SaveRead", "InitAll", "Definitions", "Materials", "WorldCreate", "WorldNewGame", "SaveApply", "CameraInit",
  "BackdropInit", "TerrainViewInit", "FacilityViewInit", "CharacterViewInit", "SkyInit", "FxInit", "CursorInit", "HudInit", "SpawnWorkers",
  "WorldTick", "Present", "CameraTick", "BackdropTick", "TerrainViewTick", "FacilityViewTick", "CharacterViewTick", "SkyTick", "FxTick", "HudTick",
  "InputCreate", "DialogueCompile", "Palette", "HudFont", "HudBuild", "SimTerrainIntegrate", "SimAgents", "SimCrew", "SimPaths", "SimDialogue",
  "TerrainTexture", "RigRent", "NavOpen", "NavDerived", "UiRebuild", "PathField", "PathEval", "PathFlat", "PathHier", "PathSubmit", "JobEvaluate", "SaveFileRead", "SaveParse", "SaveWait"];
// Detail scopes nested inside the buckets above (shown separately, never added to leaf sums).
const DETAIL = ["InputCreate", "DialogueCompile", "Palette", "HudFont", "HudBuild", "SimTerrainIntegrate", "SimAgents", "SimCrew", "SimPaths", "SimDialogue",
  "TerrainTexture", "RigRent", "NavOpen", "NavDerived", "UiRebuild", "PathField", "PathEval", "PathFlat", "PathHier", "PathSubmit", "JobEvaluate", "SaveFileRead", "SaveParse", "SaveWait"];
// Leaf scopes (no double counting): the Present children and WorldTick; InitAll children; Awake = SaveRead + InitAll + SpawnWorkers + rest.
const FRAME_LEAVES = ["WorldTick", "CameraTick", "BackdropTick", "TerrainViewTick", "FacilityViewTick", "CharacterViewTick", "SkyTick", "FxTick", "HudTick"];
const INIT_LEAVES = ["SaveRead", "Definitions", "Materials", "WorldCreate", "WorldNewGame", "SaveApply", "CameraInit", "BackdropInit", "TerrainViewInit",
  "FacilityViewInit", "CharacterViewInit", "SkyInit", "FxInit", "CursorInit", "HudInit", "SpawnWorkers"];

function analyzeRun(dir) {
  const meta = readMeta(path.join(dir, "meta.txt"));
  const frames = readCsv(path.join(dir, "frames.csv")).map(r => {
    const sys = r.sys_used_bytes !== undefined ? +r.sys_used_bytes : +r.private_bytes;
    const o = { frame: +r.frame, start: +r.start_ms, ms: +r.frame_ms, gc0: +r.gc0, gc2: +r.gc2, heap: +r.heap_bytes, priv: sys > 0 ? sys : NaN,
      gcRes: r.gc_reserved_bytes !== undefined && +r.gc_reserved_bytes > 0 ? +r.gc_reserved_bytes : NaN, s: {} };
    for (const s of SCOPES) { o.s[s] = r[s] === "" || r[s] === undefined ? 0 : +r[s]; }
    return o;
  });
  const marks = readCsv(path.join(dir, "timeline.csv")).map(r => ({ name: r.name, ms: +r.ms, frame: +r.frame }));
  const mark = n => { const m = marks.find(x => x.name.startsWith(n)); return m ? m.ms : null; };
  const firstFrame = mark("FirstFrameRendered");
  const controllable = mark("Controllable");
  // Interactive: end of the first presented frame whose Update read input. Builds before this mark: the first frame is the
  // first presented frame and input is read from its Update on, so the same moment.
  const interactive = mark("Interactive") !== null ? mark("Interactive") : (firstFrame !== null && controllable !== null ? Math.max(firstFrame, controllable) : null);
  // Frame rows: row f (f >= 1) = work between frame f-1 start and frame f start; frame_ms of row f = duration of frame f.
  // The window starts at the first rendered frame; the last row has no duration.
  const win = frames.filter(f => f.frame >= 1 && f.ms > 0);
  const times = win.map(f => f.ms);
  const sorted = times.slice().sort((a, b) => a - b);
  const over = t => times.filter(x => x > t).length;
  // Settled: first frame start after which every frame for 2 s stays under 33.33 ms.
  let settled = null;
  for (let i = 0; i < win.length; i++) {
    let ok = true;
    let j = i;
    while (j < win.length && win[j].start - win[i].start < 2000) {
      if (win[j].ms > 33.33) { ok = false; break; }
      j++;
    }
    if (ok && j < win.length) { settled = win[i].start; break; }
  }
  // Pre-first-frame work: row 0 = Awake/InitAll (before the first Update); row 1 = the first frame's Update/LateUpdate,
  // which also runs before the first frame is presented. Row 0's frame_ms is the first frame's duration.
  const pre = {};
  const first = {};
  for (const s of SCOPES) {
    pre[s] = frames[0] ? frames[0].s[s] : 0;
    first[s] = frames[1] ? frames[1].s[s] : 0;
  }
  const firstFrameMs = frames[0] ? frames[0].ms : null;
  // Hitch attribution: frames over 33.33 ms, sum of leaf scope time and the unscripted remainder (engine: render, UI, GC...).
  const hitch = { frames: 0, total: 0, engine: 0 };
  for (const s of FRAME_LEAVES.concat(DETAIL)) { hitch[s] = 0; }
  for (let i = 0; i < win.length; i++) {
    const f = win[i];
    if (f.ms <= 33.33) { continue; }
    // Scopes of frame f's work are recorded in row f+1.
    const next = frames[f.frame + 1];
    hitch.frames++;
    hitch.total += f.ms;
    let scripted = 0;
    for (const s of FRAME_LEAVES) {
      const v = next ? next.s[s] : 0;
      hitch[s] += v;
      scripted += v;
    }
    for (const s of DETAIL) { hitch[s] += next ? next.s[s] : 0; }
    hitch.engine += Math.max(0, f.ms - scripted);
  }
  const gc0 = win.length ? win[win.length - 1].gc0 - frames[0].gc0 : 0;
  const gc2 = win.length ? win[win.length - 1].gc2 - frames[0].gc2 : 0;
  const peakHeap = Math.max(...frames.map(f => f.heap));
  const privs = frames.map(f => f.priv).filter(v => !isNaN(v));
  const peakPriv = privs.length ? Math.max(...privs) : NaN;
  const gcRes = frames.map(f => f.gcRes).filter(v => !isNaN(v));
  const peakGcRes = gcRes.length ? Math.max(...gcRes) : NaN;
  return {
    dir, meta, marks, firstFrame, controllable, interactive, settled, firstFrameMs, first,
    frames: win.length,
    max: sorted[sorted.length - 1] || 0, p50: pct(sorted, 0.5), p95: pct(sorted, 0.95), p99: pct(sorted, 0.99), p999: pct(sorted, 0.999),
    over16: over(16.67), over33: over(33.33), over50: over(50), over100: over(100),
    gc0, gc2, peakHeapMB: peakHeap / 1048576, peakPrivMB: peakPriv / 1048576, peakGcReservedMB: peakGcRes / 1048576,
    pre, hitch, series: win.map(f => [f.start, f.ms]),
  };
}

function median(a) { const s = a.slice().sort((x, y) => x - y); return s.length ? (s.length % 2 ? s[(s.length - 1) / 2] : (s[s.length / 2 - 1] + s[s.length / 2]) / 2) : 0; }
function fmt(v, d) { return v === null || v === undefined || isNaN(v) ? "-" : v.toFixed(d === undefined ? 1 : d); }
function agg(runs, f, d) {
  const v = runs.map(f).filter(x => x !== null && x !== undefined && !isNaN(x));
  if (!v.length) { return "-"; }
  return fmt(median(v), d) + " [" + fmt(Math.min(...v), d) + "–" + fmt(Math.max(...v), d) + "]";
}

function svg(run, title, file) {
  const W = 1100, H = 360, L = 60, R = 20, T = 30, B = 40;
  const s = run.series;
  if (!s.length) { return; }
  const t0 = 0;
  const t1 = s[s.length - 1][0];
  const yMax = Math.max(100, ...s.map(p => p[1]));
  const ly = v => T + (H - T - B) * (1 - Math.log10(1 + v) / Math.log10(1 + yMax));
  const lx = t => L + (W - L - R) * (t - t0) / (t1 - t0 || 1);
  let out = `<svg xmlns="http://www.w3.org/2000/svg" width="${W}" height="${H}" font-family="Segoe UI, sans-serif" font-size="11">`;
  out += `<rect width="${W}" height="${H}" fill="#fff"/><text x="${L}" y="18" font-size="13" font-weight="600">${title}</text>`;
  for (const g of [16.67, 33.33, 50, 100]) {
    out += `<line x1="${L}" x2="${W - R}" y1="${ly(g)}" y2="${ly(g)}" stroke="#bbb" stroke-dasharray="4 3"/><text x="${L - 6}" y="${ly(g) + 4}" text-anchor="end" fill="#666">${g} ms</text>`;
  }
  for (const p of s) {
    const color = p[1] > 100 ? "#c62828" : p[1] > 50 ? "#ef6c00" : p[1] > 33.33 ? "#f9a825" : p[1] > 16.67 ? "#7cb342" : "#90a4ae";
    out += `<line x1="${lx(p[0]).toFixed(1)}" x2="${lx(p[0]).toFixed(1)}" y1="${ly(0)}" y2="${ly(p[1]).toFixed(1)}" stroke="${color}" stroke-width="1"/>`;
  }
  const shown = ["ScriptsStart", "GameBootstrap.Awake", "InitAll done", "FirstFrameRendered", "Controllable"];
  let k = 0;
  for (const m of run.marks) {
    if (!shown.some(n => m.name.startsWith(n))) { continue; }
    const x = m.ms < s[0][0] ? lx(s[0][0]) : lx(m.ms);
    out += `<line x1="${x}" x2="${x}" y1="${T}" y2="${H - B}" stroke="#1e88e5" stroke-width="1"/><text x="${x + 3}" y="${T + 12 + (k % 4) * 12}" fill="#1e88e5">${m.name.split(" ")[0]} ${m.ms.toFixed(0)} ms</text>`;
    k++;
  }
  out += `<text x="${(W + L) / 2}" y="${H - 8}" text-anchor="middle" fill="#444">ms since process start (frame time, log scale)</text></svg>`;
  fs.writeFileSync(file, out);
}

function main() {
  const root = process.argv[2];
  const outDir = process.argv[3];
  const label = process.argv[4] || "";
  fs.mkdirSync(outDir, { recursive: true });
  const runs = [];
  for (const d of fs.readdirSync(root)) {
    const dir = path.join(root, d);
    // "_warmup" and other "_" folders are the first launch of a fresh build, not a measured configuration.
    if (d.startsWith("_")) { continue; }
    if (fs.existsSync(path.join(dir, "frames.csv")) && fs.existsSync(path.join(dir, "meta.txt"))) {
      try { runs.push(analyzeRun(dir)); } catch (e) { console.error("skip " + dir + ": " + e.message); }
    }
  }
  const groups = {};
  for (const r of runs) {
    if (!r.meta.start) { console.error("skip " + r.dir + ": no -dmStart (not a matrix run)"); continue; }
    const key = `${r.meta.scenario}|${r.meta.workers}|${r.meta.start}`;
    (groups[key] = groups[key] || []).push(r);
  }
  const keys = Object.keys(groups).sort((a, b) => {
    const [sa, wa, ca] = a.split("|"); const [sb, wb, cb] = b.split("|");
    return sa.localeCompare(sb) || (+wa - +wb) || ca.localeCompare(cb);
  });
  let md = `# Startup profile ${label}\n\nRuns: ${runs.length}. Values: median [min–max] over runs. Times in ms since process start; frame stats over the recorded window after the first rendered frame.\n\n`;
  md += "First frame = the first frame is presented (ms since process start); Interactive = end of the first presented frame whose Update read input; First frame ms = that frame's own duration (not part of the frame stats, which start after it). Memory: managed heap in use, Mono heap reserved, process System Used Memory.\n\n";
  md += "| Scenario | Workers | Start | Runs | First frame | Interactive | First frame ms | Settled (<33 ms for 2 s) | Max frame | P95 | P99 | P99.9 | >16.67 | >33.33 | >50 | >100 | GC0 | Peak heap MB | Peak GC reserved MB | Peak system used MB |\n|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|\n";
  for (const k of keys) {
    const g = groups[k];
    const [sc, w, st] = k.split("|");
    md += `| ${sc} | ${w} | ${st} | ${g.length} | ${agg(g, r => r.firstFrame, 0)} | ${agg(g, r => r.interactive, 0)} | ${agg(g, r => r.firstFrameMs, 0)} | ${agg(g, r => r.settled, 0)} | ${agg(g, r => r.max)} | ${agg(g, r => r.p95)} | ${agg(g, r => r.p99)} | ${agg(g, r => r.p999)} | ${agg(g, r => r.over16, 0)} | ${agg(g, r => r.over33, 0)} | ${agg(g, r => r.over50, 0)} | ${agg(g, r => r.over100, 0)} | ${agg(g, r => r.gc0, 0)} | ${agg(g, r => r.peakHeapMB, 0)} | ${agg(g, r => r.peakGcReservedMB, 0)} | ${agg(g, r => r.peakPrivMB, 0)} |\n`;
  }
  md += "\n## Work before the first frame (row 0: Awake/InitAll), median ms\n\n| Scenario | Workers | Start | " + ["Awake"].concat(INIT_LEAVES).join(" | ") + " |\n|" + "---|".repeat(4 + INIT_LEAVES.length) + "\n";
  for (const k of keys) {
    const g = groups[k];
    const [sc, w, st] = k.split("|");
    md += `| ${sc} | ${w} | ${st} | ` + ["Awake"].concat(INIT_LEAVES).map(s => fmt(median(g.map(r => r.pre[s])), 1)).join(" | ") + " |\n";
  }
  md += "\n## Work in the first frame (row 1: its Update/LateUpdate, before it is presented), median ms\n\n| Scenario | Workers | Start | First frame ms | " + FRAME_LEAVES.concat(["UiRebuild", "SimCrew", "SimPaths", "JobEvaluate", "TerrainTexture", "RigRent"]).join(" | ") + " |\n|" + "---|".repeat(10 + FRAME_LEAVES.length) + "\n";
  for (const k of keys) {
    const g = groups[k];
    const [sc, w, st] = k.split("|");
    md += `| ${sc} | ${w} | ${st} | ${fmt(median(g.map(r => r.firstFrameMs || 0)), 1)} | ` + FRAME_LEAVES.concat(["UiRebuild", "SimCrew", "SimPaths", "JobEvaluate", "TerrainTexture", "RigRent"]).map(s => fmt(median(g.map(r => r.first[s] || 0)), 1)).join(" | ") + " |\n";
  }
  md += "\n## Hitch frames (>33.33 ms) after the first frame: where the time went (sum over hitch frames, median of runs, ms)\n\n| Scenario | Workers | Start | Hitch frames | Hitch total | Engine (unscripted) | " + FRAME_LEAVES.join(" | ") + " |\n|" + "---|".repeat(6 + FRAME_LEAVES.length) + "\n";
  for (const k of keys) {
    const g = groups[k];
    const [sc, w, st] = k.split("|");
    md += `| ${sc} | ${w} | ${st} | ${fmt(median(g.map(r => r.hitch.frames)), 0)} | ${fmt(median(g.map(r => r.hitch.total)), 0)} | ${fmt(median(g.map(r => r.hitch.engine)), 0)} | ` + FRAME_LEAVES.map(s => fmt(median(g.map(r => r.hitch[s])), 0)).join(" | ") + " |\n";
  }
  md += "\n## Detail scopes (nested; before first frame = row 0, hitch frames = sum over frames >33.33 ms), median ms\n\n| Scenario | Workers | Start | " + DETAIL.map(d => d + " pre / hitch").join(" | ") + " |\n|" + "---|".repeat(3 + DETAIL.length) + "\n";
  for (const k of keys) {
    const g = groups[k];
    const [sc, w, st] = k.split("|");
    md += `| ${sc} | ${w} | ${st} | ` + DETAIL.map(d => fmt(median(g.map(r => r.pre[d] || 0)), 1) + " / " + fmt(median(g.map(r => r.hitch[d] || 0)), 0)).join(" | ") + " |\n";
  }
  fs.writeFileSync(path.join(outDir, "summary.md"), md);
  const json = {};
  for (const k of keys) {
    json[k] = groups[k].map(r => ({ dir: r.dir, firstFrame: r.firstFrame, controllable: r.controllable, interactive: r.interactive, firstFrameMs: r.firstFrameMs, first: r.first, settled: r.settled, max: r.max, p95: r.p95, p99: r.p99, p999: r.p999,
      over16: r.over16, over33: r.over33, over50: r.over50, over100: r.over100, gc0: r.gc0, gc2: r.gc2, peakHeapMB: r.peakHeapMB, peakPrivMB: r.peakPrivMB, peakGcReservedMB: r.peakGcReservedMB, pre: r.pre, hitch: r.hitch, marks: r.marks }));
    // Timeline of the median run by first-frame time.
    const g = groups[k].slice().sort((a, b) => (a.firstFrame || 0) - (b.firstFrame || 0));
    const rep = g[Math.floor((g.length - 1) / 2)];
    svg(rep, `${label} ${k.replace(/\|/g, " / ")} (run ${path.basename(rep.dir)})`, path.join(outDir, "timeline_" + k.replace(/\|/g, "_") + ".svg"));
  }
  fs.writeFileSync(path.join(outDir, "summary.json"), JSON.stringify(json, null, 1));
  console.log(md);
}

if (require.main === module) {
  main();
}
module.exports = { analyzeRun, median, fmt, pct };
