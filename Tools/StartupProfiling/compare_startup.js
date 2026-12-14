// Before/after comparison of startup matrices measured with run_matrix.sh under the same conditions.
// Usage: node compare_startup.js <outDir> <label>=<runsDir> <label>=<runsDir> [...]
// Writes compare.md (median over runs per scenario / workers / start, every label side by side) and
// compare_<scenario>_<workers>_<start>.svg (frame-time timelines of each label's median run, overlaid, log scale).
"use strict";
const fs = require("fs");
const path = require("path");
const { analyzeRun, median, fmt } = require("./analyze_startup.js");

const COLORS = ["#c62828", "#1565c0", "#2e7d32", "#6a1b9a"];

function load(dir) {
  const runs = [];
  for (const d of fs.readdirSync(dir)) {
    if (d.startsWith("_")) { continue; }
    const run = path.join(dir, d);
    if (fs.existsSync(path.join(run, "frames.csv")) && fs.existsSync(path.join(run, "meta.txt"))) {
      try { runs.push(analyzeRun(run)); } catch (e) { console.error("skip " + run + ": " + e.message); }
    }
  }
  const groups = {};
  for (const r of runs) {
    if (!r.meta.start || path.basename(r.dir).startsWith("_")) { continue; }
    const key = `${r.meta.scenario}|${r.meta.workers}|${r.meta.start}`;
    (groups[key] = groups[key] || []).push(r);
  }
  return groups;
}

function med(g, f) {
  if (!g) { return null; }
  const v = g.map(f).filter(x => x !== null && x !== undefined && !isNaN(x));
  return v.length ? median(v) : null;
}

function metaNum(r, k) {
  return r.meta[k] === undefined || r.meta[k] === "" ? null : +r.meta[k];
}

function overlay(title, reps, labels, file) {
  const W = 1100, H = 380, L = 60, R = 20, T = 46, B = 40;
  const all = reps.filter(Boolean);
  if (!all.length) { return; }
  const t1 = Math.max(...all.map(r => r.series.length ? r.series[r.series.length - 1][0] : 0));
  const yMax = Math.max(100, ...all.map(r => Math.max(0, ...r.series.map(p => p[1]))));
  const ly = v => T + (H - T - B) * (1 - Math.log10(1 + v) / Math.log10(1 + yMax));
  const lx = t => L + (W - L - R) * t / (t1 || 1);
  let out = `<svg xmlns="http://www.w3.org/2000/svg" width="${W}" height="${H}" font-family="Segoe UI, sans-serif" font-size="11">`;
  out += `<rect width="${W}" height="${H}" fill="#fff"/><text x="${L}" y="18" font-size="13" font-weight="600">${title}</text>`;
  for (const g of [16.67, 33.33, 50, 100]) {
    out += `<line x1="${L}" x2="${W - R}" y1="${ly(g)}" y2="${ly(g)}" stroke="#bbb" stroke-dasharray="4 3"/><text x="${L - 6}" y="${ly(g) + 4}" text-anchor="end" fill="#666">${g} ms</text>`;
  }
  for (let s = 0; s <= t1; s += 5000) {
    out += `<text x="${lx(s)}" y="${H - B + 14}" text-anchor="middle" fill="#666">${s / 1000} s</text>`;
  }
  reps.forEach((r, i) => {
    if (!r) { return; }
    const c = COLORS[i % COLORS.length];
    const pts = r.series.map(p => `${lx(p[0]).toFixed(1)},${ly(p[1]).toFixed(1)}`).join(" ");
    out += `<polyline points="${pts}" fill="none" stroke="${c}" stroke-width="1" opacity="0.85"/>`;
    if (r.firstFrame) {
      out += `<line x1="${lx(r.firstFrame)}" x2="${lx(r.firstFrame)}" y1="${T}" y2="${H - B}" stroke="${c}" stroke-dasharray="2 2"/>`;
    }
    out += `<rect x="${L + i * 300}" y="26" width="12" height="3" fill="${c}"/><text x="${L + i * 300 + 16}" y="31" fill="${c}">${labels[i]}: first frame ${fmt(r.firstFrame, 0)} ms, max ${fmt(r.max, 0)} ms, P99 ${fmt(r.p99, 1)} ms (${path.basename(r.dir)})</text>`;
  });
  out += `<text x="${(W + L) / 2}" y="${H - 8}" text-anchor="middle" fill="#444">time since process start; frame time (log scale); dashed vertical = first rendered frame</text></svg>`;
  fs.writeFileSync(file, out);
}

function main() {
  const outDir = process.argv[2];
  const sets = process.argv.slice(3).map(a => { const i = a.indexOf("="); return { label: a.slice(0, i), dir: a.slice(i + 1) }; });
  fs.mkdirSync(outDir, { recursive: true });
  const data = sets.map(s => load(s.dir));
  const labels = sets.map(s => s.label);
  const keys = Array.from(new Set(data.flatMap(d => Object.keys(d)))).filter(k => !k.startsWith("new|0|")).sort((a, b) => {
    const [sa, wa, ca] = a.split("|"); const [sb, wb, cb] = b.split("|");
    return sa.localeCompare(sb) || (+wa - +wb) || cb.localeCompare(ca);
  });
  const metrics = [
    ["First frame presented (ms since process start)", r => r.firstFrame, 0],
    ["Interactive (ms since process start)", r => r.interactive, 0],
    ["First frame duration ms", r => r.firstFrameMs, 0],
    ["Settled ms (<33 ms for 2 s)", r => r.settled, 0],
    ["Max frame ms", r => r.max, 1],
    ["P95 ms", r => r.p95, 1],
    ["P99 ms", r => r.p99, 1],
    ["P99.9 ms", r => r.p999, 1],
    [">16.67 ms frames", r => r.over16, 0],
    [">33.33 ms frames", r => r.over33, 0],
    [">50 ms frames", r => r.over50, 0],
    [">100 ms frames", r => r.over100, 0],
    ["GC count", r => r.gc0, 0],
    ["Peak managed heap MB", r => r.peakHeapMB, 0],
    ["Peak GC reserved MB", r => r.peakGcReservedMB, 0],
    ["Peak system used MB", r => r.peakPrivMB, 0],
    ["Sim seconds in the recorded window", r => metaNum(r, "window_sim_seconds"), 1],
    ["Path queries completed per sim second (window)", r => { const a = metaNum(r, "window_path_completed"); const b = metaNum(r, "window_sim_seconds"); return a === null || !b ? null : a / b; }, 1],
    ["Avg path latency, sim s (window)", r => metaNum(r, "window_path_latency_avg_s"), 3],
    ["Path queries pending at the end", r => metaNum(r, "path_active_end"), 0],
    ["Cells mined per sim second (window)", r => { const a = metaNum(r, "window_cells_mined"); const b = metaNum(r, "window_sim_seconds"); return a === null || !b ? null : a / b; }, 1],
  ];
  let md = `# Startup comparison: ${labels.join(" vs ")}\n\nMedian over runs of each configuration (same machine, same saves, same arguments). Runs per label: `
    + labels.map((l, i) => `${l} = ${Object.values(data[i]).reduce((n, g) => n + g.length, 0)}`).join(", ") + ". \"-\" = not recorded by that build.\n\n";
  for (const [name, f, d] of metrics) {
    md += `## ${name}\n\n| Scenario | Workers | Start | ` + labels.join(" | ") + (labels.length === 2 ? " | Change |" : " |") + "\n|" + "---|".repeat(3 + labels.length + (labels.length === 2 ? 1 : 0)) + "\n";
    for (const k of keys) {
      const [sc, w, st] = k.split("|");
      const vals = data.map(g => med(g[k], f));
      let row = `| ${sc} | ${w} | ${st} | ` + vals.map(v => fmt(v, d)).join(" | ");
      if (labels.length === 2) {
        const a = vals[0];
        const b = vals[1];
        row += " | " + (a === null || b === null ? "-" : (a === 0 ? (b === 0 ? "0" : "+" + fmt(b, d)) : ((b - a) / a * 100 >= 0 ? "+" : "") + ((b - a) / a * 100).toFixed(0) + "%"));
      }
      md += row + " |\n";
    }
    md += "\n";
  }
  fs.writeFileSync(path.join(outDir, "compare.md"), md);
  for (const k of keys) {
    const reps = data.map(g => {
      const runs = g[k];
      if (!runs || !runs.length) { return null; }
      const s = runs.slice().sort((a, b) => (a.max || 0) - (b.max || 0));
      return s[Math.floor((s.length - 1) / 2)];
    });
    overlay(`${k.replace(/\|/g, " / ")}: median run by max frame`, reps, labels, path.join(outDir, "compare_" + k.replace(/\|/g, "_") + ".svg"));
  }
  console.log(md);
}

main();
