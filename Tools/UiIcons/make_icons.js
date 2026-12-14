#!/usr/bin/env node
'use strict';
// Deep Mine HUD icon set: one family of solid white glyphs with negative-space details.
//
//   node Tools/UiIcons/make_icons.js            regenerate every PNG, the AssetCatalog entries, icons.json and the review sheets
//   node Tools/UiIcons/make_icons.js --stats    also print bounding box / fill / centroid of every glyph
//
// Writes:
//   Assets/DeepMinePrototype/Art/UI/Icons/<name>.png   96x96 master, white, anti-aliased alpha (UiKit.Ic(name), scaled)
//   Assets/DeepMinePrototype/Art/UI/Icons/<px>/<name>.png   the same glyph drawn natively at 16, 20 and 24 px (and 12 / 32
//                                                      for the few in EXTRA), shown 1:1 by UiKit.Ic(name, px)
//   Assets/DeepMinePrototype/Art/AssetCatalog.json     one "UI/Icons/<name>.png" entry per icon (replaced or appended)
//   Logs/UiRedesign/icons/icons.json                   [{index, name, meaning}] in the order of this file
//   Logs/UiRedesign/icons/sheet_all.png                every icon: the 24 px render magnified 3x, then 24 / 20 / 16 px 1:1
//   Logs/UiRedesign/icons/blind_N.png                  the same layout, 40 icons per sheet, for blind reading tests
//   Logs/UiRedesign/icons/on_sky.png                   the first 30 icons at their native sizes on the sky and on chips
//   Logs/UiRedesign/icons/detail_N.png                 192 px renders over the live-area guide, for close inspection
//   Logs/UiRedesign/icons/small_N.png                  the native 24, 20 and 16 px renders magnified 5x (design for these)
//
// Design rules (binding for every glyph in this file):
//   * 24x24 unit grid, live area 20x20 (2-unit margin), optical centring, filled area about 35-55 % of the live area.
//   * Object glyphs are solid silhouettes with cut-outs, ONE weight class. Line work inside a glyph (crosshair, dashed
//     frames, rays, ticks, rain) is STROKE, 2 px at every display size. The pure UI marks (close, check, plus, minus,
//     chevrons, speed, swap, fit, reject) are line glyphs of the one weight LINE (2 px, round caps) (round 2, I3).
//   * Negative-space gaps are GAP (2 px at 24, 1 px at 20 and 16), outer corners rounded by about 1 unit.
//   * Every glyph is rasterised natively per display size with that size's whole-pixel strokes and gaps (setTier, P())
//     and moved by the sub-pixel offset that leaves the fewest half-covered pixels (rasteriseTier).
//   * Nothing thinner than 2 units that carries meaning, and at most ONE modifier per glyph: a second small detail is
//     noise at 20 px. Look at small_N.png before anything else.
//   * One glyph = one meaning. No gradients, shadows or perspective. No letters except ?, !, i, x.
//   * Output is 96x96 px (4 px per unit), pure white with anti-aliased alpha.
//
// The list has two batches: the HUD set (coin .. info) and, after it, tools / structures / upgrades / worker states /
// mouse hints / shop signs (pickaxe .. sign_upgrade). Indices are positions in the list, so only ever append.
//
// Families. A variant either changes the main silhouette or carries ONE badge in the fixed lower-right slot (BADGE_AT,
// about 10 units = 40 % of the icon, in a knocked-out halo). Never a corner detail of a few pixels.
//   * worker:  hard-hat bust + badge                recruit (+), dismiss (-), talent (star)
//              silhouette changes                   crew = two busts, all_workers = three busts,
//                                                   clock = recruit with speed lines (applicants arrive faster)
//   * dig:     the pickaxe, always leaning right    pickaxe; dig_range, dig_power, dig_speed: one small pick upper left
//                                                   and a badge (area frame, cracked rock, speed lines; round 4, H1)
//   * lift:    the solid cage on its cable          lift (up / down arrows), capacity (wide cage full of riders),
//                                                   length (long cable, one double arrow)
//   * stamina: heart with the bolt knocked out      heart (the meter), stamina_regen (+ badge)
//   * mouse:   complete outline, pressed button     mouse_right / mouse_left (click rays), mouse_drag (arrows either side)
//              filled solid
//   * shop signs: one bracket + links + board       sign_sell (ore nugget and coin), sign_upgrade (anvil)
// Money: the bare coin is `coin` only. Everything else that involves money has its own carrier: sell = crate,
// auto_sell = the "$" coin in a ring arrow, sign_sell = the sign frame.
// Marks with ONE meaning each: upright 4-point sparkle = upgrade; rays() = spark / click / light; a spark turned 45
// degrees = impact; coin slot = money; dashed rectangle = work area; plain down arrow = depth; map pin = where
// somebody else is; crosshair = centre on me; octagon = stop; circular arrow = restart (empty) or auto_sell (round the coin).
// Axes: pickaxe family leans right, hammer leans left, drill points down, laser is level.
// Some file names are historical and do not name the drawing (code refers to them, so they stay; the meaning in
// icons.json is what counts): eye = map pin (show where it is), clock = recruit with speed lines (applicants arrive
// faster), dynamite = round bomb, goal = trophy, talent = worker + star. heart is a heart again (with the bolt).
//
// To edit one icon: find its `icon('name', 'meaning', g => { ... })` entry below. `g.add(shape)` paints, `g.erase(shape)`
// cuts a hole, `g.clip(shape)` keeps only what is inside, `g.badge(shape)` adds a shape with a GAP-wide moat around it.
// Shapes are signed-distance functions in grid units (x right, y down, angles in degrees: 0 = up, clockwise).

const fs = require('fs');
const path = require('path');
const { writePNG, newImg } = require('../CharacterArt/png.js');

const ROOT = path.resolve(__dirname, '..', '..');
const ICON_DIR = path.join(ROOT, 'Assets', 'DeepMinePrototype', 'Art', 'UI', 'Icons');
const CATALOG = path.join(ROOT, 'Assets', 'DeepMinePrototype', 'Art', 'AssetCatalog.json');
const LOG_DIR = path.join(ROOT, 'Logs', 'UiRedesign', 'icons');

const GRID = 24;      // design units per side
const SIZE = 96;      // master output pixels per side (4 px per unit): only the fallback of UiKit.Ic(name)
// Display tiers (critique round 2, I1): every glyph is also rasterised natively at these sizes, so the game draws it 1:1
// with no runtime scaling. 32 and 12 exist for the few glyphs that need them (tutorial mouse, small badges).
const TIERS = [16, 20, 24];
const EXTRA = { mouse_body: [32], mouse_fill_left: [32], mouse_fill_right: [32], mouse_wheel: [32], check: [32], locate: [12] };
// Geometry that has to land on whole pixels is given in pixels of the size being drawn and converted with K (grid units
// per output pixel). setTier() changes them before every rasterisation; the 96 px master is the 24 px design drawn 4x.
let K = 1;
let STROKE = 2;       // line details inside a glyph (dashes, rays, ticks, arcs, the crosshair): 2 px at every size
let LINE = 2;         // the glyphs that are nothing but a line (close, check, plus, minus, chevrons, speed): 2 px, round caps
let BAR = 3;          // solid bars of filled glyphs (badges of plus / minus): 3 px
let GAP = 2;          // negative-space gap: 2 px at 24, 1 px below
function setTier(size) {
  K = size === SIZE ? 1 : GRID / size;
  STROKE = 2 * K;
  LINE = 2 * K;
  BAR = 3 * K;
  GAP = (size >= 24 ? 2 : 1) * K;
}
/** n pixels of the size being drawn, in grid units. */
const P = n => n * K;

// ------------------------------------------------------------------------------------------------------------------
// Signed-distance primitives (negative inside). All of them are exact distances, so they can be grown / outlined.
// ------------------------------------------------------------------------------------------------------------------
const clamp = (v, a, b) => (v < a ? a : v > b ? b : v);
const rad = d => d * Math.PI / 180;
/** Point on a circle. 0 deg = up, clockwise positive. */
const polar = (cx, cy, r, deg) => [cx + r * Math.sin(rad(deg)), cy - r * Math.cos(rad(deg))];

/** Filled circle. */
const circle = (cx, cy, r) => (x, y) => Math.hypot(x - cx, y - cy) - r;
/** Ring: circle line of radius r (centre line) and stroke width w. */
const ring = (cx, cy, r, w) => (x, y) => Math.abs(Math.hypot(x - cx, y - cy) - r) - w / 2;

/** Rounded rectangle. r is one radius or [topLeft, topRight, bottomRight, bottomLeft]. */
function rrect(x0, y0, w, h, r = 0) {
  const cx = x0 + w / 2, cy = y0 + h / 2, hw = w / 2, hh = h / 2;
  const R = Array.isArray(r) ? r : [r, r, r, r];
  return (x, y) => {
    const px = x - cx, py = y - cy;
    const rr = px < 0 ? (py < 0 ? R[0] : R[3]) : (py < 0 ? R[1] : R[2]);
    const qx = Math.abs(px) - hw + rr, qy = Math.abs(py) - hh + rr;
    return Math.min(Math.max(qx, qy), 0) + Math.hypot(Math.max(qx, 0), Math.max(qy, 0)) - rr;
  };
}

function polyRaw(pts) {
  const n = pts.length;
  return (x, y) => {
    let best = Infinity, sign = 1;
    for (let i = 0, j = n - 1; i < n; j = i++) {
      const ax = pts[i][0], ay = pts[i][1], bx = pts[j][0], by = pts[j][1];
      const ex = bx - ax, ey = by - ay, wx = x - ax, wy = y - ay;
      const t = clamp((wx * ex + wy * ey) / (ex * ex + ey * ey), 0, 1);
      const dx = wx - ex * t, dy = wy - ey * t, dd = dx * dx + dy * dy;
      if (dd < best) { best = dd; }
      const c1 = y >= ay, c2 = y < by, c3 = ex * wy > ey * wx;
      if ((c1 && c2 && c3) || (!c1 && !c2 && !c3)) { sign = -sign; }
    }
    return sign * Math.sqrt(best);
  };
}

/** Moves every edge of a simple polygon inwards by r (mitre joins). */
function insetPoly(pts, r) {
  const n = pts.length;
  let area = 0;
  for (let i = 0; i < n; i++) { const a = pts[i], b = pts[(i + 1) % n]; area += a[0] * b[1] - b[0] * a[1]; }
  const s = area > 0 ? 1 : -1;
  const out = [];
  for (let i = 0; i < n; i++) {
    const p0 = pts[(i + n - 1) % n], p1 = pts[i], p2 = pts[(i + 1) % n];
    let e1x = p1[0] - p0[0], e1y = p1[1] - p0[1], e2x = p2[0] - p1[0], e2y = p2[1] - p1[1];
    const l1 = Math.hypot(e1x, e1y), l2 = Math.hypot(e2x, e2y);
    e1x /= l1; e1y /= l1; e2x /= l2; e2y /= l2;
    const n1x = -e1y * s, n1y = e1x * s, n2x = -e2y * s, n2y = e2x * s;
    const ax = p0[0] + n1x * r, ay = p0[1] + n1y * r, bx = p1[0] + n2x * r, by = p1[1] + n2y * r;
    const cross = e1x * e2y - e1y * e2x;
    if (Math.abs(cross) < 1e-6) { out.push([p1[0] + n1x * r, p1[1] + n1y * r]); continue; }
    const t = ((bx - ax) * e2y - (by - ay) * e2x) / cross;
    out.push([ax + e1x * t, ay + e1y * t]);
  }
  return out;
}

/** Filled polygon (convex or concave, either winding). r rounds the outer corners without moving the edges. */
const poly = (pts, r = 0) => (r > 0 ? grow(polyRaw(insetPoly(pts, r)), r) : polyRaw(pts));

/** Stroked polyline with round caps and joins. */
function line(pts, w = STROKE, closed = false) {
  const segs = [];
  for (let i = 0; i + 1 < pts.length; i++) { segs.push([pts[i], pts[i + 1]]); }
  if (closed) { segs.push([pts[pts.length - 1], pts[0]]); }
  if (segs.length === 0) { segs.push([pts[0], pts[0]]); }
  return (x, y) => {
    let best = Infinity;
    for (const [a, b] of segs) {
      const ex = b[0] - a[0], ey = b[1] - a[1], wx = x - a[0], wy = y - a[1];
      const len = ex * ex + ey * ey;
      const t = len > 0 ? clamp((wx * ex + wy * ey) / len, 0, 1) : 0;
      const d = Math.hypot(wx - ex * t, wy - ey * t);
      if (d < best) { best = d; }
    }
    return best - w / 2;
  };
}

/** Solid bar from a to b: a rectangle of thickness w whose corners are rounded by r (a bold line with squared ends). */
function bar(a, b, w = BAR, r = 1) {
  const len = Math.hypot(b[0] - a[0], b[1] - a[1]) + w, cx = (a[0] + b[0]) / 2, cy = (a[1] + b[1]) / 2;
  const f = rrect(cx - len / 2, cy - w / 2, len, w, r), deg = Math.atan2(b[1] - a[1], b[0] - a[0]) * 180 / Math.PI;
  const c = Math.cos(rad(deg)), s = Math.sin(rad(deg));
  return (x, y) => { const dx = x - cx, dy = y - cy; return f(cx + c * dx + s * dy, cy - s * dx + c * dy); };
}

/** Solid bent bar along a polyline: mitred joints, squared ends pushed out by w / 2, every outer corner rounded by r. */
function barPath(pts, w = BAR, r = 1) {
  const h = w / 2, n = pts.length, L = [], R = [];
  const dir = (a, b) => { const dx = b[0] - a[0], dy = b[1] - a[1], l = Math.hypot(dx, dy); return [dx / l, dy / l]; };
  for (let i = 0; i < n; i++) {
    const d0 = i > 0 ? dir(pts[i - 1], pts[i]) : null, d1 = i < n - 1 ? dir(pts[i], pts[i + 1]) : null;
    if (!d0 || !d1) {
      const d = d0 || d1, s = d0 ? 1 : -1, px = pts[i][0] + d[0] * h * s, py = pts[i][1] + d[1] * h * s;
      L.push([px - d[1] * h, py + d[0] * h]); R.push([px + d[1] * h, py - d[0] * h]);
    } else {
      const tx = d0[0] + d1[0], ty = d0[1] + d1[1], tl = Math.hypot(tx, ty), mx = -ty / tl, my = tx / tl;
      const k = h / (mx * -d0[1] + my * d0[0]);
      L.push([pts[i][0] + mx * k, pts[i][1] + my * k]); R.push([pts[i][0] - mx * k, pts[i][1] - my * k]);
    }
  }
  return poly(L.concat(R.reverse()), r);
}

/** Stroked circular arc with round caps, running clockwise from a0 to a1 (degrees, 0 = up). */
function arc(cx, cy, r, a0, a1, w = STROKE) {
  if (a1 < a0) { const t = a0; a0 = a1; a1 = t; }
  if (a1 - a0 >= 360) { return ring(cx, cy, r, w); }
  const A0 = rad(a0), sweep = rad(a1 - a0), p0 = polar(cx, cy, r, a0), p1 = polar(cx, cy, r, a1), TAU = Math.PI * 2;
  return (x, y) => {
    const ang = Math.atan2(x - cx, -(y - cy));
    const rel = (((ang - A0) % TAU) + TAU) % TAU;
    const d = rel <= sweep
      ? Math.abs(Math.hypot(x - cx, y - cy) - r)
      : Math.min(Math.hypot(x - p0[0], y - p0[1]), Math.hypot(x - p1[0], y - p1[1]));
    return d - w / 2;
  };
}

// Combinators -------------------------------------------------------------------------------------------------------
const grow = (f, r) => (x, y) => f(x, y) - r;
const union = (...fs_) => (x, y) => { let d = Infinity; for (const f of fs_) { const v = f(x, y); if (v < d) { d = v; } } return d; };
const inter = (...fs_) => (x, y) => { let d = -Infinity; for (const f of fs_) { const v = f(x, y); if (v > d) { d = v; } } return d; };
const sub = (a, ...bs) => (x, y) => { let d = a(x, y); for (const b of bs) { const v = -b(x, y); if (v > d) { d = v; } } return d; };
/** Band of width w just inside the edge of a shape (for "drawn" outlines of pockets, panels...). */
const outline = (f, w) => (x, y) => Math.abs(f(x, y) + w / 2) - w / 2;
const move = (f, dx, dy) => (x, y) => f(x - dx, y - dy);
/** Rotates a shape clockwise by deg around (cx, cy). */
const rot = (f, deg, cx = 12, cy = 12) => {
  const c = Math.cos(rad(deg)), s = Math.sin(rad(deg));
  return (x, y) => { const dx = x - cx, dy = y - cy; return f(cx + c * dx + s * dy, cy - s * dx + c * dy); };
};
/** Uniform scale around (cx, cy). */
const scale = (f, k, cx = 12, cy = 12) => (x, y) => f(cx + (x - cx) / k, cy + (y - cy) / k) * k;
const flipX = (f, cx = 12) => (x, y) => f(2 * cx - x, y);
// Half planes
const above = y0 => (x, y) => y - y0;   // keeps y < y0
const below = y0 => (x, y) => y0 - y;   // keeps y > y0
const leftOf = x0 => (x, y) => x - x0;  // keeps x < x0
const rightOf = x0 => (x, y) => x0 - x; // keeps x > x0

/** A glyph is an ordered list of add / erase / clip operations. */
class Glyph {
  constructor() { this.ops = []; }
  add(...shapes) { for (const s of shapes) { this.ops.push([0, s]); } return this; }
  erase(...shapes) { for (const s of shapes) { this.ops.push([1, s]); } return this; }
  clip(...shapes) { for (const s of shapes) { this.ops.push([2, s]); } return this; }
  /** Adds a shape on top of what is there, separated from it by a gap of negative space. */
  badge(shape, gap = GAP) { return this.erase(grow(shape, gap)).add(shape); }
  sdf() {
    const ops = this.ops;
    return (x, y) => {
      let d = 1e9;
      for (let i = 0; i < ops.length; i++) {
        const v = ops[i][1](x, y), t = ops[i][0];
        d = t === 0 ? Math.min(d, v) : t === 1 ? Math.max(d, -v) : Math.max(d, v);
      }
      return d;
    };
  }
}

/** Supersampled rasteriser: coverage (0..1) of a signed-distance shape on a size x size canvas. */
function rasterise(sdf, size = SIZE) {
  const k = size / GRID, SS = 4, lim = 0.75 / k, out = new Float32Array(size * size);
  for (let py = 0; py < size; py++) {
    for (let px = 0; px < size; px++) {
      const d = sdf((px + 0.5) / k, (py + 0.5) / k);
      let a;
      if (d > lim) { a = 0; }
      else if (d < -lim) { a = 1; }
      else {
        a = 0;
        for (let sy = 0; sy < SS; sy++) {
          for (let sx = 0; sx < SS; sx++) {
            const dd = sdf((px + (sx + 0.5) / SS) / k, (py + (sy + 0.5) / SS) / k);
            a += clamp(0.5 - dd * k * SS, 0, 1);
          }
        }
        a /= SS * SS;
      }
      out[py * size + px] = a;
    }
  }
  return out;
}

// ------------------------------------------------------------------------------------------------------------------
// Shared parts
// ------------------------------------------------------------------------------------------------------------------

/** Coin: disc with a vertical slot (the money mark of the set). */
function coinMark(cx, cy, r) {
  const w = clamp(r * 0.38, 1.5, 2.4);
  return sub(circle(cx, cy, r), rrect(cx - w / 2, cy - r * 0.55, w, r * 1.1, w / 2));
}

/** Arc with an arrow head at a1. Runs clockwise when a1 > a0, counter-clockwise when a1 < a0. */
function arcArrow(cx, cy, r, a0, a1, w, headHalf, headLen) {
  const dir = a1 >= a0 ? 1 : -1;
  const ab = a1 - dir * (headLen / r) * 180 / Math.PI;
  const head = poly([polar(cx, cy, r + headHalf, ab), polar(cx, cy, r, a1), polar(cx, cy, r - headHalf, ab)], 0.4);
  return union(arc(cx, cy, r, a0, ab, w), head);
}

/** Four-point sparkle. It means "upgrade" (anvil sparks) and nothing else: sparks, impacts and clicks use rays(). */
function sparkle(cx, cy, R, inner = 0.36) {
  const pts = [];
  for (let i = 0; i < 8; i++) { pts.push(polar(cx, cy, i % 2 === 0 ? R : R * inner, i * 45)); }
  return poly(pts, 0.3);
}

/** Short straight strokes radiating from (cx, cy) between r0 and r1: the spark / impact / click / glow mark of the set. */
function rays(cx, cy, r0, r1, angles, w = 2.25) {
  return union(...angles.map(a => line([polar(cx, cy, r0, a), polar(cx, cy, r1, a)], w)));
}

/** Five-point star. R is the tip radius before rounding, inner the valley radius as a share of R. */
function star5(cx, cy, R, inner = 0.46, round = 0.5) {
  const pts = [];
  for (let i = 0; i < 10; i++) { pts.push(polar(cx, cy, i % 2 === 0 ? R : R * inner, i * 36)); }
  return poly(pts, round);
}

/** Lightning bolt (energy). In this set it only ever appears cut out of the heart: see staminaCore. k scales it around (cx, cy). */
function bolt(k = 1, cx = 12, cy = 12) {
  const p = [[8.6, 1.9], [17.9, 1.9], [14.5, 9.1], [20.3, 9.1], [7.1, 23.9], [10.6, 13.9], [3.9, 13.9]];
  return poly(p.map(([x, y]) => [cx + (x - 12) * k, cy + (y - 12) * k]), 0.6 * k);
}

/** Heart: two lobes and a rounded point. (cx, top) is the top of the lobes, w x h the outer size. */
function heart(cx, top, w, h, round = 0.7) {
  const Ro = w * 0.28, R = Ro - round, ox = w / 2 - Ro, cy = top + Ro, T = [cx, top + h - round * 1.35];
  const d = Math.hypot(ox, T[1] - cy), al = Math.atan2(T[1] - cy, ox) + Math.acos(R / d);     // tangent from the point to the left lobe
  const PL = [cx - ox + R * Math.cos(al), cy + R * Math.sin(al)], PR = [2 * cx - PL[0], PL[1]];
  return grow(union(circle(cx - ox, cy, R), circle(cx + ox, cy, R), polyRaw([PL, T, PR, [cx + ox, cy], [cx - ox, cy]])), round);
}

/**
 * Stamina core: a heart with the bolt knocked out of it. A bare bolt next to the weather glyphs reads as a thunderstorm
 * and a bare heart reads as health, so stamina is always this pair. k scales it around the centre of the grid, (dx, dy) moves it.
 */
function staminaCore(g, k = 1, dx = 0, dy = 0) {
  g.add(move(scale(heart(12, 3.25, 19.5, 18.25), k), dx, dy));
  g.erase(move(scale(bolt(0.52, 12.1, 11.2), k), dx, dy));
}

/** Solid chevron pointing right, tip at (x + 10.75, 12). */
const chevron = x => poly([[x, 3.25], [x + 4.5, 3.25], [x + 10.75, 12], [x + 4.5, 20.75], [x, 20.75], [x + 6.25, 12]], 0.8);
/**
 * Line chevron pointing right with its tip at (tx, 12), arms reaching `half` up and down and `depth` back: the UI marks
 * (chevron_right / chevron_down, speed) are line glyphs of one weight (I3), not filled silhouettes.
 */
const lineChevron = (tx, half, depth) => line([[tx - depth, 12 - half], [tx, 12], [tx - depth, 12 + half]], LINE);

/** Bold plus / minus / cross with their centre at (x, y), reaching `half` to each side: built from bars. */
const plusMark = (x, y, half, w = BAR) => union(bar([x - half + w / 2, y], [x + half - w / 2, y], w), bar([x, y - half + w / 2], [x, y + half - w / 2], w));
const minusMark = (x, y, half, w = BAR) => bar([x - half + w / 2, y], [x + half - w / 2, y], w);
const crossMark = (x, y, half, w = BAR) => rot(plusMark(x, y, half * Math.SQRT2 - w / 2, w), 45, x, y);

/** Map pin: round head at (cx, cy), straight sides running down to a rounded point at (cx, tipY). */
function pin(cx, cy, r, tipY, rho = 0.9) {
  const d = tipY - cy, half = Math.asin(r / d), tx = r * Math.cos(half), ty = r * Math.sin(half);
  const body = union(circle(cx, cy, r), poly([[cx - tx, cy + ty], [cx, tipY], [cx + tx, cy + ty], [cx, cy]]));
  const cut = tipY - rho * Math.cos(half) * Math.cos(half) / Math.sin(half);
  return union(inter(body, above(cut)), circle(cx, tipY - rho / Math.sin(half), rho));
}

/** Classic pointer arrow with its tip at (tx, ty); k = 1 is 12 x 19.5 units. */
function pointer(tx, ty, k = 1) {
  const p = [[0, 0], [0, 16.8], [3.9, 13.1], [6.7, 19.5], [9.6, 18.2], [6.9, 12], [12, 12]];
  return poly(p.map(([x, y]) => [tx + x * k, ty + y * k]), 0.6 * k);
}

/**
 * Worker bust: hard hat (dome + brim), face, shoulders. `top` is the top of the hat, s scales the widths and heights,
 * gaps stay `gap` units so they survive at small sizes, the shoulders run down to `floor`.
 * opt: gap, floor, bodyHalf (half width of the shoulders), headOnly (no shoulders), flatRight (square right shoulder,
 * for a badge).
 */
function worker(cx, top, s = 1, opt = {}) {
  const gap = opt.gap === undefined ? GAP : opt.gap, floor = opt.floor === undefined ? 21.5 : opt.floor;
  const domeR = 5.25 * s, brimTop = top + 4.4 * s, brimH = Math.max(2.25 * s, 1.75), brimBot = brimTop + brimH;
  const faceTop = brimBot + gap, faceR = 4.5 * s, faceCy = faceTop - 0.9 * s, faceBot = faceCy + faceR;
  const bodyTop = faceBot + gap, bodyHalf = opt.bodyHalf === undefined ? 7.5 * s : opt.bodyHalf, bodyR = Math.min(5.5 * s, bodyHalf);
  const parts = [
    inter(circle(cx, top + domeR, domeR), above(top + domeR)),
    rrect(cx - 6.75 * s, brimTop, 13.5 * s, brimH, brimH / 2),
    inter(circle(cx, faceCy, faceR), below(faceTop)),
  ];
  if (!opt.headOnly) {
    parts.push(inter(rrect(cx - bodyHalf, bodyTop, bodyHalf * 2, 20, opt.flatRight ? [bodyR, 0.6, 0, 0] : bodyR), above(floor)));
  }
  return union(...parts);
}

/** Plain bust (round head + shoulders): a rider / passenger. top = top of the head, the shoulders run down to floor. */
function person(cx, top, headR, bodyHalf, floor = 21.5) {
  const bodyTop = top + headR * 2 + GAP;
  return union(circle(cx, top + headR, headR), inter(rrect(cx - bodyHalf, bodyTop, bodyHalf * 2, 20, Math.min(4.4, bodyHalf)), above(floor)));
}

/**
 * Worker family: ONE hard-hat bust plus ONE modifier in the lower-right badge slot (recruit +, dismiss -, better
 * applicants = star). The bust never changes, so the badge alone tells them apart: every badge is about 10 units across
 * (40 % of the icon) and sits in a knocked-out halo. clearCorner removes the sliver of shoulder a thin badge would leave.
 * The same slot and size carry the plus of stamina_regen. "Applicants arrive faster" changes the silhouette instead
 * (speed lines behind the recruit), because a fourth badge on the same bust was the hardest pair to tell apart.
 */
const BADGE_AT = [16.9, 16.9];
const BADGE_W = 3;       // bar thickness of the plus / minus badges
function workerBadge(g, badge, clearCorner = false) {
  g.add(worker(8.75, 2, 0.9, { flatRight: true }));
  if (clearCorner) { g.erase(rrect(BADGE_AT[0] - 5, BADGE_AT[1], 12, 8, 0)); }
  g.badge(badge);
}

/**
 * Lift family: the solid cage hanging from its cable, slots cut out of it. lift = the cage (12 wide from x = 2, bars as
 * gaps) and up / down arrows, length = the same cage low on a long cable and one double arrow, capacity = a cage as
 * wide as the icon whose slots are riders (see the icon): three silhouettes, never one shared cage plus a corner badge.
 */
function liftCage(g, top, h) {
  g.add(rrect(7, 2, 2, top - 1, 0));                                             // cable
  g.add(rrect(2, top, 12, h, 1.5));                                              // cage
  for (const x of [4.05, 7.2, 10.35]) { g.erase(rrect(x, top + 2.6, 1.6, h - 5.2, 0.8)); }   // gaps between the bars
}

/**
 * Computer mouse for the input hints: a complete outline, a bar under the two buttons, and the pressed button
 * (side -1 = left, +1 = right) filled solid. The outline is never broken: a gap in it turned the glyph into a letter.
 */
function mouse(x0, y0, w, h, side, lw = 2.25) {
  const M = rrect(x0, y0, w, h, w / 2), cx = x0 + w / 2, yb = y0 + h * 0.4;
  const parts = [outline(M, lw), inter(M, rrect(x0, yb, w, lw, 0))];
  if (side !== 0) { parts.push(inter(M, side < 0 ? leftOf(cx) : rightOf(cx), above(yb + lw / 2))); }
  return union(...parts);
}

/**
 * Hanging shop sign, shared by every shop: a wall bracket (plate on the left edge, arm across the top), two links with
 * clear air between arm and board, and a board that is narrower than the arm. The shop's mark is cut out of the board
 * (it has x 8.5..20.5, y 10..20.5 to itself), one bold mark per shop.
 */
const signFrame = () => union(
  rrect(2, 2, 20, 2.4, 1.1),                                 // arm
  rrect(2, 2, 2.4, 9.5, 1.1),                                // wall plate
  rrect(9.6, 4, 1.9, 5, 0), rrect(18, 4, 1.9, 5, 0),         // links
  rrect(7, 8.5, 15, 13.5, 1.5));                             // board

/** Anvil: the object of the upgrade shop (x 2..21.5, y 11.5..21.5). */
const anvil = () => poly([[2, 12.5], [4.5, 11.5], [21.5, 11.5], [21.5, 14.5], [17, 15.5], [16, 17.75], [20, 19.25], [20, 21.5],
  [6, 21.5], [6, 19.25], [10, 17.75], [9.5, 15.75]], 0.6);

/** Small cloud used by the weather glyphs that hang something under it (x 2.5..21.5, y 2.5..13.5). */
const smallCloud = () => union(rrect(2.5, 7.25, 19, 6.25, 3.125), circle(9.5, 7.5, 5), circle(15.5, 8.25, 3.4));

/**
 * Dashed rectangle: four corner brackets plus one dash in the middle of every side. (x0,y0)-(x1,y1) is the OUTER edge,
 * arm = visible length of a corner arm, dash = visible length of the middle dash.
 */
function dashedRect(x0, y0, x1, y1, w, arm, dash, corners = [1, 1, 1, 1]) {
  const h = w / 2, a = x0 + h, b = y0 + h, c = x1 - h, d = y1 - h, L = arm - w, D = dash - w, mx = (x0 + x1) / 2, my = (y0 + y1) / 2;
  const s = [];
  if (corners[0]) { s.push(line([[a, b + L], [a, b], [a + L, b]], w)); }
  if (corners[1]) { s.push(line([[c - L, b], [c, b], [c, b + L]], w)); }
  if (corners[2]) { s.push(line([[c, d - L], [c, d], [c - L, d]], w)); }
  if (corners[3]) { s.push(line([[a + L, d], [a, d], [a, d - L]], w)); }
  s.push(line([[mx - D / 2, b], [mx + D / 2, b]], w), line([[mx - D / 2, d], [mx + D / 2, d]], w));
  s.push(line([[a, my - D / 2], [a, my + D / 2]], w), line([[c, my - D / 2], [c, my + D / 2]], w));
  return union(...s);
}

/** Striped stall awning with a scalloped edge (x 2..22, y 2.5..10.5): the sale point, in sell, outpost and the world marker. */
function stallAwning() {
  const roof = union(poly([[3.5, 2.5], [20.5, 2.5], [22, 8], [2, 8]], 0.8), ...[4.5, 9.5, 14.5, 19.5].map(x => inter(circle(x, 8, 2.5), below(7.5))));
  return sub(roof, rrect(9.25 - GAP / 2, 2, GAP, 6.5, 0), rrect(14.75 - GAP / 2, 2, GAP, 6.5, 0));
}

/** The two rails of a lift shaft, 2 px wide at every size, on whole pixels at the edges of the live area. */
const liftRails = () => {
  const x0 = Math.round(2 / K) * K;                                    // on a whole pixel, so both rails are sharp
  return union(rrect(x0, 2, P(2), 20, 0), rrect(24 - x0 - P(2), 2, P(2), 20, 0));
};

// ------------------------------------------------------------------------------------------------------------------
// The icons. Order is the public order (icons.json index, review sheets). One entry = one meaning.
// ------------------------------------------------------------------------------------------------------------------
const ICONS = [];
const icon = (name, meaning, draw) => ICONS.push({ name, meaning, draw });

icon('coin', 'money', g => {
  g.add(circle(12, 12, 9.75));
  g.erase(ring(12, 12, 6.9, 1.5));               // rim groove
  g.erase(rrect(10.8, 8.4, 2.4, 7.2, 1.2));      // mark
});

icon('depth', 'how deep (current depth)', g => {
  // A cross-section of the ground: three strata with slanted seams (layers of rock, not shelves of a tray), and a down
  // arrow driven through all of them to the bottom layer. The arrow is the only vertical thing, so it cannot read as a
  // barcode (round 2, I2).
  const seam = (yl, yr) => poly([[0, yl - GAP / 2], [24, yr - GAP / 2], [24, yr + GAP / 2], [0, yl + GAP / 2]]);
  g.add(sub(rrect(2, 6.5, 20, 15.5, [1.5, 1.5, 2.5, 2.5]), seam(10.5, 12.5), seam(15.75, 17.25)));
  const arrow = union(rrect(10.5, 2, 3, 13, 0.6), poly([[6.75, 13.75], [17.25, 13.75], [12, 21]], 0.8));
  g.badge(arrow, P(1.5));
});

icon('sun', 'weather: clear day', g => {
  g.add(circle(12, 12, 4.5));                                            // solid centre and loose rays: never the gear
  for (let a = 0; a < 360; a += 45) { g.add(line([polar(12, 12, 7.75, a), polar(12, 12, 8.75, a)], STROKE)); }
});

icon('moon', 'weather: clear night', g => {
  g.add(circle(11.75, 12.25, 9));
  g.erase(circle(16.5, 8, 7.75));
  g.add(star5(18, 7, 4.4, 0.5, 0.35));                                    // a star, not the upgrade sparkle
});

icon('cloud', 'weather: cloudy', g => {
  g.add(scale(union(rrect(2, 11, 20, 8, 4), circle(9.25, 10.25, 5.5), circle(15.75, 11.25, 3.75)), 0.92, 12, 12.5));
});

icon('rain', 'weather: rain', g => {
  g.add(smallCloud());
  for (const x of [7.5, 12.25, 17]) { g.add(line([[x, 16.9], [x - 1.1, 20.25]], STROKE)); }
});

icon('snow', 'weather: snow', g => {
  for (let a = 0; a < 180; a += 60) { g.add(line([polar(12, 12, 8.9, a), polar(12, 12, 8.9, a + 180)], 2.2)); }
  for (let a = 0; a < 360; a += 60) {
    const base = polar(12, 12, 5.6, a);
    g.add(line([polar(base[0], base[1], 2.9, a - 55), base, polar(base[0], base[1], 2.9, a + 55)], 1.9));
  }
});

icon('fog', 'weather: fog', g => {
  g.add(inter(smallCloud(), above(10)));                                 // only the cap of a cloud ...
  g.add(rrect(2.5, 11.75, 15.5, 2.25, 1.125), rrect(6, 15.75, 15.5, 2.25, 1.125), rrect(2.5, 19.75, 12.5, 2.25, 1.125));   // ... over three bands
});

icon('heart', 'stamina', g => {
  // A plain heart (round 1, B19: the heart with a bolt in it read as "energy").
  g.add(heart(12, 3.25, 19.5, 18.25));
});

icon('backpack', 'cargo (backpack load)', g => {
  // A backpack, not a sack: carry loop, the two shoulder straps over the top, a flap and a front pocket. The tied sack
  // read as a money bag next to "$" values (round 2, H8).
  g.add(arc(12, 6, 2.25, -90, 90, STROKE));                                            // carry loop
  g.add(rrect(3.5, 5.25, 17, 16.75, [6, 6, 2.5, 2.5]));                                // body
  g.erase(rrect(2, 11 - GAP / 2, 20, GAP, 0));                                         // flap
  g.erase(outline(rrect(7, 14.5, 10, 6.5, 1.5), GAP));                                 // front pocket
  g.erase(rrect(7.5 - GAP / 2, 5, GAP, 9.5, 0), rrect(16.5 - GAP / 2, 5, GAP, 9.5, 0)); // the two straps
});

/**
 * The money of a sale (critique round 3, E5): a solid coin with a "$" knocked out of it, standing on a small counter.
 * The stall's scallops were a cupcake and its slot coin a "0" at 16 / 20 px. Laid out in whole pixels of each size, so
 * every stroke of the "$" is a clean pixel (1 px strokes at 16 and 20, 2 px at 24); the master is the 24 px drawing.
 */
function dollarCoin(g, outpost = false) {
  const S = Math.round(GRID / K);
  // Coin centre and radius, the counter's top, left and width, the "$" stroke: in pixels of this size. The outpost's
  // layout (critique round 3, g3) is the same coin moved up and left, with a shorter counter, so its down badge has the
  // lower right corner to itself and its moat never reaches the "$".
  const L = outpost
    ? (S <= 16 ? { cx: 6.5, cy: 6.5, r: 5.5, top: 13, x: 1, w: 9, t: 1 }
      : S <= 20 ? { cx: 8.5, cy: 8.5, r: 6.5, top: 16, x: 2, w: 10, t: 1 }
        : { cx: 10, cy: 9, r: 7.25, top: 19, x: 2, w: 13, t: 2 })
    : (S <= 16 ? { cx: 7.5, cy: 6.5, r: 5.5, top: 13, x: 1, w: 13, t: 1 }
      : S <= 20 ? { cx: 9.5, cy: 8.5, r: 6.5, top: 16, x: 2, w: 15, t: 1 }
        : { cx: 12, cy: 10, r: 8, top: 20, x: 2, w: 20, t: 2 });
  g.add(circle(P(L.cx), P(L.cy), P(L.r)));
  g.add(rrect(P(L.x), P(L.top), P(L.w), P(2), P(0.5)));
  // The "$": three bars, the S's two sides between them, one stroke through all, a pixel past the top and bottom bars.
  const t = L.t, W = 3 * t + 2, H = 2 + 5 * t, x0 = L.cx - W / 2, y0 = L.cy - H / 2;
  const box = (x, y, w, h) => rrect(P(x0 + x), P(y0 + y), P(w), P(h), 0);
  g.erase(box(t + 1, 0, t, H), box(0, 1, W, t), box(0, 1 + t, t, t), box(0, 1 + 2 * t, W, t), box(W - t, 1 + 3 * t, t, t), box(0, 1 + 4 * t, W, t));
}

icon('sell', 'carry the cargo to the sale point and sell it', g => {
  dollarCoin(g);
});

icon('recall', 'instant return home', g => {
  // Home and "back": a house with a curved arrow coming in at its door (critique round 3, E5: the bolt in the house
  // read as a power station). The arrow comes down on the left and turns into the doorway.
  g.add(poly([[14.5, 2.5], [22.25, 10.25], [6.75, 10.25]], 0.4));                  // roof with eaves
  g.add(rrect(8.5, 9.5, 12, 12.25, 0));                                            // walls
  g.erase(rrect(12.25, 14.5, 4.5, 8, [1.25, 1.25, 0, 0]));                          // the door
  g.badge(arcArrow(13, 7.5, 10, 270, 180, STROKE, 3.5, 4.25), GAP);
});

icon('auto_sell', 'automatic sell trips on / off', g => {
  // The money coin ("$", as in sell) in one 2 px ring of 270 degrees with one arrowhead (critique round 4, H1: the slot
  // coin in the ring read as a portal, an eye or a snail). Coin, "$" and ring on whole pixels of each size.
  const S = Math.round(GRID / K);
  // At 16 px there is no room for the "$" inside the ring: the coin is plain there (the game shows it at 20 and 24).
  const L = S <= 16 ? { c: 7.5, r: 3.25, R: 5.25, h: 2, l: 2.5 } : S <= 20 ? { c: 9.5, r: 5, R: 7, h: 2.5, l: 3 } : { c: 11.5, r: 5.25, R: 7.25, h: 2.75, l: 3.5 };
  g.add(circle(P(L.c), P(L.c), P(L.r)));
  if (S > 16) {
    const W = 5, H = 7, x0 = L.c - W / 2, y0 = L.c - H / 2;
    const box = (x, y, w, h) => rrect(P(x0 + x), P(y0 + y), P(w), P(h), 0);
    g.erase(box(2, 0, 1, H), box(0, 1, W, 1), box(0, 2, 1, 1), box(0, 3, W, 1), box(W - 1, 4, 1, 1), box(0, 5, W, 1));
  }
  g.add(arcArrow(P(L.c), P(L.c), P(L.R), 45, 315, STROKE, P(L.h), P(L.l)));
});

icon('locate', 'centre the camera on my miner', g => {
  // The "my position" crosshair: four ticks round a dot, no ring (critique round 3, E5: ring and ticks read as a gear
  // on the 12 px portrait badge). Where somebody else is, is the map pin (eye). Whole pixels at 12 to 24.
  const tiny = K >= 2, w = tiny ? P(1) : STROKE, inner = tiny ? 4 : 5.5, outer = 10;
  g.add(circle(12, 12, tiny ? 2 : P(1.5)));
  for (let a = 0; a < 360; a += 90) { g.add(rot(rrect(12 - w / 2, 12 - outer, w, outer - inner, 0), a)); }
});

icon('pause', 'pause the game', g => {
  g.add(rrect(5.5, 3.5, 4.75, 17, 1.1), rrect(13.75, 3.5, 4.75, 17, 1.1));
});

icon('play', 'resume the game', g => {
  g.add(poly([[6.25, 2.75], [21.25, 12], [6.25, 21.25]], 1.25));
});

icon('speed', 'game speed', g => {
  g.add(lineChevron(12, 6.5, 6.5), lineChevron(20, 6.5, 6.5));                   // >> as two line chevrons (a UI mark)
});

icon('upgrade', 'upgrade shop', g => {
  g.add(anvil());
  g.add(sparkle(15.25, 6, 3.75), sparkle(7.75, 6.75, 2.3));                       // forge sparks
});

icon('build', 'construction', g => {
  // A tower crane (mast, jib with its counterweight, the hook on its line, a base): the hammer sat beside the anvil of
  // upgrade as one blacksmith pair (round 1, C9).
  g.add(rrect(6.5, 4, 3.25, 16, 0));                                                    // mast
  g.add(poly([[6.5, 4.25], [8.125, 1.75], [9.75, 4.25]], 0.3));                         // its top
  g.add(rrect(2, 4.5, 20, 2.75, 0.6));                                                  // jib
  g.add(rrect(2, 7, 3.25, 3.5, 0.6));                                                   // counterweight
  g.add(rrect(17.25, 7, P(2), 5.5, 0));                                                 // hook line
  g.add(rrect(15.5, 12, 5, 4, 1));                                                      // hook block
  g.add(rrect(3.25, 19.5, 9.75, 2.5, 0.6));                                             // base
});

icon('recruit', 'hire a worker', g => {
  workerBadge(g, plusMark(BADGE_AT[0], BADGE_AT[1], 4.85, BADGE_W), true);
});

icon('crew', 'workers (crew list)', g => {
  g.add(worker(16.4, 2.25, 0.74));
  g.badge(worker(8.3, 3.5, 0.83));
});

icon('map', 'map', g => {
  // Three panels of a zig-zag fold; the folds are the gaps between them.
  const top = x => (x < 8.8 ? 6.5 - (x - 2.5) / 3.15 : x < 15.2 ? 4.5 + (x - 8.8) / 3.2 : 6.5 - (x - 15.2) / 3.15), h = 13;
  for (const [x0, x1] of [[2.5, 8.05], [9.55, 14.45], [15.95, 21.5]]) {
    g.add(poly([[x0, top(x0)], [x1, top(x1)], [x1, top(x1) + h], [x0, top(x0) + h]], 0.8));
  }
});

icon('menu', 'menu', g => {
  for (const y of [4.75, 10.625, 16.5]) { g.add(rrect(3, y, 18, 2.75, 1.375)); }
});

icon('tool_select', 'select and pan tool', g => {
  g.add(pointer(6.25, 1.9, 1.02));
});

icon('tool_area', 'work-area tool (drag out a work area)', g => {
  // A dashed area with a 2 x 2 grid of cells in it: "this patch of ground" (critique round 3, E5: the small pickaxe in
  // it read as an arrow at 16 / 20 px; with a pointer in the corner it read as RTS box selection, round 2, H6).
  // The frame in whole pixels of each size (round caps smeared it at 16 / 20): corner arms, one dash per side.
  const S = Math.round(GRID / K);
  const F = S <= 16 ? { e: 1, arm: 4, dash: 2 } : S <= 20 ? { e: 1, arm: 5, dash: 4 } : { e: 2, arm: 6, dash: 4 };
  const lo = P(F.e), hi = 24 - P(F.e), len = hi - lo, t = STROKE, arm = P(F.arm), dash = P(F.dash), mid = (lo + hi) / 2;
  for (const [x, y] of [[lo, lo], [hi - arm, lo], [lo, hi - t], [hi - arm, hi - t]]) { g.add(rrect(x, y, arm, t, 0)); }
  for (const [x, y] of [[lo, lo], [hi - t, lo], [lo, hi - arm], [hi - t, hi - arm]]) { g.add(rrect(x, y, t, arm, 0)); }
  g.add(rrect(mid - dash / 2, lo, dash, t, 0), rrect(mid - dash / 2, hi - t, dash, t, 0), rrect(lo, mid - dash / 2, t, dash, 0), rrect(hi - t, mid - dash / 2, t, dash, 0));
  // Cells of 2 / 3 / 4 px with 2 px between them, on whole pixels about the middle at 16 / 20 / 24.
  const d = P(S <= 16 ? 2 : (S <= 20 ? 3 : 4)), gap = P(2);
  for (const x of [12 - gap / 2 - d, 12 + gap / 2]) {
    for (const y of [12 - gap / 2 - d, 12 + gap / 2]) { g.add(rrect(x, y, d, d, 0)); }
  }
});

icon('all_workers', 'apply to every worker', g => {
  // One group silhouette that fills the frame: the crew bust in front and one more behind each shoulder. Three =
  // everybody. Crew is two busts side by side, so the symmetric pyramid is the difference; no tick, no row of tiny heads.
  g.add(worker(6.6, 2.25, 0.64, { bodyHalf: 4.5, floor: 21.75 }), worker(17.4, 2.25, 0.64, { bodyHalf: 4.5, floor: 21.75 }));
  g.badge(worker(12, 9, 0.72, { bodyHalf: 5, floor: 21.75 }), 1.75);
});

icon('zone_clear', 'remove the work area', g => {
  g.add(dashedRect(2, 2, 22, 22, STROKE, 4.75, 6));
  g.add(crossMark(12, 12, 4.6, 3));
});

// close, check, plus, minus, the chevrons and speed are pure UI marks: line glyphs of ONE weight (LINE, 2 px at every
// size, round caps), while every object glyph is a filled silhouette with cut-outs (round 2, I3). The line keeps them
// light next to the objects; as solid 3.4-unit bars they were the heaviest things on a chip.
icon('close', 'close', g => {
  g.add(line([[6.5, 6.5], [17.5, 17.5]], LINE), line([[17.5, 6.5], [6.5, 17.5]], LINE));
});

icon('lock', 'locked', g => {
  g.add(line([[7.75, 11.5], [7.75, 7.75]], 2.75), arc(12, 7.75, 4.25, -90, 90, 2.75), line([[16.25, 7.75], [16.25, 11.5]], 2.75));   // shackle
  g.add(rrect(4.75, 10.75, 14.5, 10.75, 2));                                                                  // body
  g.erase(circle(12, 15, 2.1), rrect(11.05, 15, 1.9, 4, 0.95));                                                // keyhole
});

icon('check', 'done / owned', g => {
  g.add(line([[5, 12.5], [9.75, 17.25], [19, 7.5]], LINE));
});

icon('plus', 'add / zoom in', g => {
  g.add(line([[12, 4.5], [12, 19.5]], LINE), line([[4.5, 12], [19.5, 12]], LINE));
});

icon('minus', 'remove / zoom out', g => {
  g.add(line([[4.5, 12], [19.5, 12]], LINE));
});

icon('chevron_right', 'next / open', g => {
  g.add(move(lineChevron(12, 6, 6), 3, 0));                                      // one chevron of speed
});

icon('chevron_down', 'expand', g => {
  g.add(rot(move(lineChevron(12, 6, 6), 3, 0), 90));
});

icon('search', 'search', g => {
  // A UI mark: the one line weight, like close beside it in the search field.
  g.add(ring(10.5, 10.5, 6.5, LINE));
  g.add(line([[15.5, 15.5], [20, 20]], LINE + P(0.5)));
});

icon('call', 'call the worker to me', g => {
  // A worker, an arrow and the flag he is called to (critique round 3, E5: the megaphone read as "announce"; g3: the
  // worker was a blob at 16 px). The worker is as big as the glyph allows on the left, the flag's pole stands at the
  // right edge with its pennant flying over the arrow, and the arrow runs from his shoulder to the pole.
  g.add(worker(6.75, 4, 0.74, { bodyHalf: 4.75, floor: 21.75 }));
  // Pole, pennant and arrow in whole pixels of each size: a short 2 px pole at the upper right with its pennant flying
  // left, and under it an arrow from the worker's chest whose tip stands at the pole's foot (side by side there was no
  // room for a shaft at 16 px: the arrow read as a plus).
  const S = Math.round(GRID / K);
  const L = S <= 16 ? { px: 13, pt: 1.5, pb: 8.5, pen: 3.5, ph: 4, ay: 12, ax: 8.75, hx: 11.5, tip: 15, hh: 2.5 }
    : S <= 20 ? { px: 16, pt: 2, pb: 10.5, pen: 4.5, ph: 5, ay: 14.5, ax: 10.75, hx: 14, tip: 18.5, hh: 3 }
      : { px: 20, pt: 2.5, pb: 12.5, pen: 5.5, ph: 6, ay: 16, ax: 13.5, hx: 16.5, tip: 22, hh: 3.5 };
  g.add(rrect(P(L.px), P(L.pt), P(2), P(L.pb - L.pt), 0));                                                   // pole
  // The pennant flies towards the worker (a square or swallowtail flag read as a corner arrow in a blind test).
  g.add(poly([[P(L.px), P(L.pt)], [P(L.px - L.pen), P(L.pt + L.ph / 2)], [P(L.px), P(L.pt + L.ph)]], P(0.25)));   // pennant
  g.add(rrect(P(L.ax), P(L.ay - 1), P(L.hx - L.ax + 0.5), P(2), 0));                                         // shaft
  g.add(poly([[P(L.hx), P(L.ay - L.hh)], [P(L.tip), P(L.ay)], [P(L.hx), P(L.ay + L.hh)]], P(0.25)));         // head
});

icon('stop', 'stop work', g => {
  // The stop sign: an octagon with the raised palm knocked out. A bare hand is also every editor's pan / grab tool,
  // and select-and-pan already has its own glyph (tool_select).
  const oct = [];
  for (let i = 0; i < 8; i++) { oct.push(polar(12, 12, 9.6 / Math.cos(Math.PI / 8), 22.5 + i * 45)); }
  g.add(poly(oct, 1));
  const finger = (x, top) => rrect(x, top, 1.7, 13.5 - top, [0.85, 0.85, 0, 0]);     // 1.7 wide, 1.5 apart
  g.erase(finger(7.9, 7.4), finger(11.1, 5.6), finger(14.3, 6.2), finger(17.5, 8.2));
  g.erase(rrect(7.9, 12.4, 11.3, 6.6, [0.4, 0.4, 4.6, 4.6]));                       // palm
  g.erase(line([[5.9, 12.3], [8.8, 15.7]], 2));                                     // thumb
});

icon('dismiss', 'fire the worker', g => {
  workerBadge(g, minusMark(BADGE_AT[0], BADGE_AT[1], 4.85, BADGE_W), true);
});

const eyeShape = g => {
  g.add(inter(circle(12, 17.33, 11.33), circle(12, 6.67, 11.33)));               // lens
  g.erase(ring(12, 12, 3.9, 1.8));                                                // iris
};

icon('eye', 'show the location', g => {
  // The file name is historical (the art is a map pin, not an eye): "show where this worker is" is the standard pin
  // with a plain round hole. An eye would pair with eye_off as a visibility switch, which this is not, and anything
  // finer than a round hole (it used to carry a hard hat) reads as a rendering fault at 24 px.
  g.add(pin(12, 9.4, 7.4, 22.6));
  g.erase(circle(12, 9.4, 3.1));
});

icon('eye_off', 'hide the HUD', g => {
  eyeShape(g);
  g.erase(line([[6.35, 2.65], [21.35, 17.65]], 2.25));                            // gap on the upper side of the slash
  g.add(line([[4.6, 4.6], [19.4, 19.4]], 2.9));
});

icon('log', 'conversation log', g => {
  g.add(rrect(2.5, 3, 19, 14.5, 3.5));
  g.add(poly([[6, 16], [6, 21.75], [12.5, 16]], 0.75));
  g.erase(line([[7, 6.9], [17, 6.9]], 1.9), line([[7, 10.25], [17, 10.25]], 1.9), line([[7, 13.6], [12.75, 13.6]], 1.9));
});

icon('goal', 'goals and records', g => {
  // Trophy cup (records, achievements). A flag reads as a waypoint / rally point in a game with worker orders.
  g.add(arc(6.75, 6.6, 3.1, 180, 360, 2), arc(17.25, 6.6, 3.1, 0, 180, 2));       // handles
  g.add(rrect(6.25, 2.25, 11.5, 11, [1, 1, 5.75, 5.75]));                          // bowl
  g.add(rrect(10.75, 12.5, 2.5, 5, 0));                                            // stem
  g.add(poly([[9, 16.25], [15, 16.25], [16.25, 19], [7.75, 19]], 0.5));            // foot
  g.add(rrect(6, 18.75, 12, 3.25, 1));                                             // plinth
});

icon('settings', 'settings', g => {
  g.add(circle(12, 12, 7));
  for (let a = 0; a < 360; a += 45) { g.add(rot(poly([[10.4, 2], [13.6, 2], [14.2, 6], [9.8, 6]], 0.6), a)); }
  g.erase(circle(12, 12, 3.4));                                                   // the hole keeps it apart from the sun
});

icon('save', 'save the game', g => {
  g.add(poly([[3.75, 3.75], [16.5, 3.75], [20.25, 7.5], [20.25, 20.25], [3.75, 20.25]], 1.5));
  g.erase(rrect(6.5, 6, 8.5, 4.25, 0.75));                                        // shutter
  g.erase(circle(12, 15, 3.4));                                                   // hub
});

icon('restart', 'restart', g => {
  g.add(arcArrow(12, 12.4, 7.4, 290, -28, 3, 3.5, 4.8));                          // one open arrow, nothing inside it
});

icon('exit', 'leave to the main menu', g => {
  g.add(rrect(3, 2.5, 11, 19, 1.5));
  g.badge(union(line([[9.5, 12], [19, 12]]), poly([[16.75, 7.25], [22, 12], [16.75, 16.75]], 0.75)));
});

icon('help', 'help', g => {
  g.add(circle(12, 12, 9));
  const hookEnd = polar(12, 8.9, 3.1, 120);
  g.erase(arc(12, 8.9, 3.1, -90, 120, 2.8), line([hookEnd, [12, 12.7], [12, 13.9]], 2.8), circle(12, 17.9, 1.7));
});

icon('warning', 'warning', g => {
  g.add(poly([[12, 2], [22.25, 20.25], [1.75, 20.25]], 1.75));
  g.erase(rrect(10.75, 7.5, 2.5, 6.5, 1.25), circle(12, 17.05, 1.55));
});

icon('info', 'information', g => {
  g.add(circle(12, 12, 9));
  g.erase(circle(12, 7.3, 2), rrect(10.35, 10.6, 3.3, 7.4, 1.65));
});

// ------------------------------------------------------------------------------------------------------------------
// Second batch: tools and tool upgrades, structures, hiring and lift upgrades, worker states, mouse hints, shop signs.
// Appended after the HUD set so the indices above never move. New icons go at the END of this list.
// ------------------------------------------------------------------------------------------------------------------

/**
 * Pickaxe: head up-right, handle down-left (drawn upright, then turned). The motif of the dig family.
 * Critique round 3 (E5): at 16 / 20 px the old head was 9 / 11 px across and the glyph read as an arrow; the crescent
 * now spans 21 units tip to tip (14 px at 16, 17.5 at 20) and the handle is a 2 px line at every size.
 * Critique round 4 (H1): turned 45 degrees the crown sat in the corner and the two halves of the head were the wings
 * of a "↗" at 16 px; turned 35 the head is an arc over the handle and both tips hang down. k: the scale the caller
 * draws it at, so the handle and the tips stay 2 px whatever the scale.
 */
function pickaxe(k = 1) {
  // Crescent between two circles that meet at the tips (x 1.5 and 22.5, 7 below the crown); 4.5 thick in the middle.
  // The tips are kept 2 px thick (a line along the outer edge): pointed, they faded out at 16 px and the head looked half as wide.
  const head = union(sub(circle(12, 13.875, 11.375), circle(12, 30.3, 23.3)), arc(12, 13.875, 11.375 - P(1) / k, -64, 64, P(2) / k));
  const handle = rrect(12 - P(1) / k, 5, P(2) / k, 18.5, 0);
  return move(rot(union(head, handle), 35), -0.5, 0.25);
}

/**
 * The upgrades of the dig family (critique round 4, H1: three picks of three sizes in three places looked alike): the
 * same small pick in the upper left, and the one thing that changes as a badge in the lower right (an area, a cracked
 * rock, speed lines).
 */
const DIG_PICK = 0.56;
const digPick = () => move(scale(pickaxe(DIG_PICK), DIG_PICK), -4.25, -4.25);
const DIG_BADGE = 11.5;     // the badge's square: 11.5 .. 22 on both axes
const DIG_BADGE_W = 10.5;

icon('pickaxe', 'mining / basic tool', g => {
  g.add(pickaxe());
});

icon('dig_range', 'wider dig area', g => {
  g.add(digPick());
  const b = DIG_BADGE, w = DIG_BADGE_W;
  g.badge(sub(rrect(b, b, w, w, 0.5), rrect(b + P(2), b + P(2), w - P(4), w - P(4), 0)));                      // the area: a square frame
});

icon('dig_power', 'break harder rock', g => {
  const b = DIG_BADGE;
  const rock = poly([[b, 22], [b, 14.5], [b + 2.25, 11.5], [19.75, 11.5], [22, 14.5], [22, 22]], 0.8);
  g.add(digPick());
  g.badge(sub(rock, line([[17.5, 10.5], [15.75, 15], [18.5, 17.75], [16.5, 23.5]], GAP)));                    // a rock split by a crack
});

icon('dig_speed', 'faster swings', g => {
  g.add(digPick());
  const b = DIG_BADGE, w = DIG_BADGE_W;
  g.badge(union(rrect(b, 12, w, P(2), 0), rrect(b + 3, 16, w - 3, P(2), 0), rrect(b + 6, 22 - P(2), w - 6, P(2), 0)));   // speed lines
});

icon('boot', 'walk speed', g => {
  // One piece on purpose: with the sole cut off as its own bar it turned into an ice skate.
  const boot = sub(poly([[6, 2.25], [13.75, 2.25], [13.75, 9.75], [17.5, 11.25], [20.5, 12.75], [22, 15.5], [22, 21.75], [4.75, 21.75],
    [4.75, 15], [6, 11.5]], 1.2),
    line([[4.5, 6.1], [15, 6.1]], 1.75),                                         // cuff
    rrect(10.75, 19.5, 3.75, 3.5, 0.9));                                         // arch between heel and tread
  g.add(scale(boot, 0.95, 13.4, 12));
});

icon('stamina_regen', 'stamina regeneration', g => {
  // The stamina heart plus the "more of it comes back" plus in the family badge slot.
  g.add(heart(10, 3, 16.5, 15.5));
  g.badge(plusMark(BADGE_AT[0], BADGE_AT[1], 4.85, BADGE_W));
});

icon('drill', 'drill tool', g => {
  // Points straight down (the hammer and the pickaxe own the diagonal): chuck, neck, and the cone bit cut by two flutes.
  const bit = sub(poly([[5, 10.5], [19, 10.5], [12, 22.75]], 0.9), line([[3, 17.1], [21, 11.7]], 1.6), line([[3, 21.3], [21, 15.9]], 1.6));
  g.add(rrect(7, 2, 10, 4.5, 1.5), rrect(9.5, 6, 5, 5, 0), bit);
});

icon('laser', 'laser cutter', g => {
  // An emitter, a 1 px beam and the spark where it cuts (critique round 3, E5: the ray gun read as a hair dryer; round
  // 4, H1: the emitter narrowing to its muzzle read as a horn, a box with slots as a key or a plug): a hand-held emitter
  // with its grip, level on purpose (the drill points down, hammer and pickaxe own the diagonals). At 16 px the spark is
  // a plus: eight rays were a blob.
  const S = Math.round(GRID / K), y = 10 - P(0.5), cx = 18.75, cy = y + P(0.5);
  g.add(rrect(2, 6.5, 9, 7, 1.2));                                                     // emitter
  g.add(poly([[3, 12], [7.5, 12], [7, 19.5], [3.5, 19.5]], 0.8));                      // grip
  g.add(rrect(11, y - P(1), 2, P(3), 0));                                              // nozzle
  g.add(rrect(13, y, 4.5, P(1), 0));                                                   // beam
  if (S <= 16) { g.add(rrect(cx - P(0.5), cy - P(2), P(1), P(4), 0), rrect(cx - P(2), cy - P(0.5), P(4), P(1), 0)); }
  else { g.add(rays(cx, cy, 1.25, 3, [0, 45, 90, 135, 180, 225, 270, 315], P(1)), circle(cx, cy, 1.25)); }
});

icon('dynamite', 'explosive charge', g => {
  // The file name is historical (the art is a round bomb). A bomb with a lit fuse is the universal "explosive" and was
  // read correctly by every tester; a banded bundle of sticks was tried again and is a fence / abacus at 24 px.
  // The spark is a burst of rays, never the upgrade sparkle.
  g.add(circle(9, 15.25, 6.75));                                                 // shell
  g.erase(arc(9, 15.25, 3.9, 285, 345, 1.6));                                    // highlight
  g.add(rot(rrect(6.75, 6.9, 4.5, 3, 0.75), 45, 9, 15.25));                       // neck
  g.add(line([[14.9, 9.35], [16, 8.35], [16.25, 7.7]], 2));                       // fuse
  g.add(rays(16.25, 7.7, 3.2, 4.6, [348, 45, 102]));                              // spark
});

icon('lift', 'mine lift', g => {
  // A cab between its two rails with up and down knocked out of it: the lift as the player sees it in the shaft, and
  // the arrows every lift button has (round 2, I2: the cage on a cable read as a bar chart).
  g.add(liftRails());
  g.add(rrect(6, 2.5, 12, 19, 1.75));
  g.erase(poly([[12, 5.25], [15.25, 9.75], [8.75, 9.75]], 0.4), poly([[8.75, 14.25], [15.25, 14.25], [12, 18.75]], 0.4));
});

icon('outpost', 'underground outpost', g => {
  // The sale point's own glyph (the coin with "$" on its counter) with a down arrow in the lower right corner: the
  // sale point, below ground (critique round 3, g3: the old stall read as "0V" and no longer matched sell; a bare
  // triangle there read as a drop-down). A 2 px shaft and a head, in whole pixels of each size, like sell.
  dollarCoin(g, true);
  const S = Math.round(GRID / K);
  const A = S <= 16 ? { x: 11, top: 7.5, hy: 10.5, l: 9.5, r: 14.5, tip: 14.5 }
    : S <= 20 ? { x: 15, top: 10, hy: 13.5, l: 12.5, r: 19.5, tip: 18 }
      : { x: 18, top: 11.5, hy: 15.5, l: 15.5, r: 22.5, tip: 21.5 };
  g.badge(union(rrect(P(A.x), P(A.top), P(2), P(A.hy - A.top + 0.5), 0),
    poly([[P(A.l), P(A.hy)], [P(A.r), P(A.hy)], [P((A.l + A.r) / 2), P(A.tip)]], P(0.4))), GAP);
});

icon('lamp', 'work lamp', g => {
  // A floodlight on a stand throwing three bold rays. No post with an arm (reads as a gallows), no dome shade (reads
  // as the hard hat), no rays on both sides of a round body (reads as a bug).
  g.add(rrect(2.25, 19.5, 9.5, 2.5, 1.1));                                       // foot
  g.add(rrect(5.9, 9, 2.2, 11, 0));                                              // stand
  g.add(rot(rrect(3.5, 3.5, 8, 6.5, 1.25), 20, 7.5, 6.75));                       // lamp head, tilted towards the work
  g.erase(rot(rrect(8.75, 4.9, 1.5, 3.7, 0.75), 20, 7.5, 6.75));                  // front glass
  g.add(rays(7.5, 6.75, 7.4, 13, [80, 112, 144], 2.75));                          // light: three long rays as bold as the stand
});

icon('demolish', 'remove a structure', g => {
  g.add(rrect(2, 2.5, 17.5, 16, 1.25));                                          // brick wall
  g.erase(rrect(1, 6.6, 20, 1.9, 0), rrect(1, 12.5, 20, 1.9, 0));                // courses
  g.erase(rrect(9.8, 2, 1.9, 5.5, 0), rrect(5.55, 8, 1.9, 5, 0), rrect(14.05, 8, 1.9, 5, 0));   // joints
  g.erase(rrect(10, 13.5, 11, 6, 0));                                            // the knocked-out brick
  g.add(crossMark(18.1, 18.1, 3.65, 2.9));
});

icon('clock', 'applicants arrive faster', g => {
  // The file name is historical (there is no clock any more: a clock on the bust read as a shift schedule). Faster
  // hiring is said with the set's own words: the recruit (bust + plus) arriving with the speed lines of dig_speed.
  g.add(worker(13.25, 2, 0.8, { flatRight: true, bodyHalf: 5.25 }));
  g.add(line([[3.4, 5.4], [5.2, 5.4]], 2.25), line([[3.4, 10.25], [6.9, 10.25]], 2.25), line([[3.4, 16.6], [5.3, 16.6]], 2.25));
  g.erase(rrect(13, 17.6, 12, 8, 0));
  g.badge(plusMark(17.75, 17.6, 4.25, BADGE_W));
});

icon('talent', 'better applicants', g => {
  // The applicant carries the star: a bare star reads as a rating / favourite.
  workerBadge(g, star5(BADGE_AT[0] - 0.45, BADGE_AT[1], 6.5));
});

icon('capacity', 'lift capacity', g => {
  // How many fit: two riders standing on the deck between the lift's rails (round 2, I2: the wide cage of riders read
  // as a bar chart, a closed cab with two round heads as a robot face).
  g.add(liftRails());
  g.add(person(8.4, 5, 2.6, 3.3, 20 - GAP));
  g.badge(person(15.6, 5, 2.6, 3.3, 20 - GAP), GAP);
  g.add(rrect(2, 20, 20, 2, 0.5));                                                     // deck
});

icon('length', 'lift length', g => {
  // How far the lift reaches: the cab at the end of its rope, and a dimension arrow with its two end marks.
  g.add(rrect(5.5, 2, P(2), 11, 0));                                                    // rope
  g.add(rrect(2, 12.5, 9, 9.5, 1.5));                                                   // cab
  g.add(rrect(14, 2, 8, P(2), 0.5), rrect(14, 22 - P(2), 8, P(2), 0.5));                // end marks
  g.add(rrect(17, 6, 2, 12, 0), poly([[18, 3.75], [21.5, 8], [14.5, 8]], 0.4), poly([[14.5, 16], [21.5, 16], [18, 20.25]], 0.4));
});

icon('walking', 'worker is moving', g => {
  g.add(circle(13.5, 4.6, 2.6));                                                 // head
  g.add(line([[12.6, 10.7], [11.5, 14.9]], 4.2));                                // torso
  g.add(line([[12.2, 15.1], [15.1, 17.5], [15.9, 20.6]], 2.75));                 // front leg
  g.add(line([[11.2, 15.1], [9.4, 18.25], [6.4, 20.6]], 2.75));                  // back leg
  g.add(line([[13.6, 10.3], [16.5, 12.9], [19.4, 12.4]], 2.3));                  // front arm
  g.add(line([[11.6, 10.4], [8.3, 12.3], [7.2, 15.2]], 2.3));                    // back arm
});

icon('idle', 'worker is idle', g => {
  g.add(line([[3.75, 11.75], [11.25, 11.75], [3.75, 20.25], [11.25, 20.25]], STROKE));
  g.add(line([[14.75, 3.5], [20.5, 3.5], [14.75, 9.25], [20.5, 9.25]], STROKE));
});

/** Click hint: the mouse with one button filled and three click rays outside that corner. Drawn for the right button. */
const mouseClick = () => union(mouse(3.7, 6, 11.5, 16, 1), rays(9.45, 11.75, 8.2, 9.9, [31, 56, 81], 2.4));

icon('mouse_right', 'right mouse button', g => {
  g.add(mouseClick());
});

icon('mouse_left', 'left mouse button', g => {
  g.add(flipX(mouseClick()));
});

icon('mouse_drag', 'drag with the mouse', g => {
  g.add(mouse(7, 3.5, 10, 16.5, -1));                                            // left button held ...
  // ... and moved: the arrows sit BELOW the button bar, level with nothing, so no line seems to strike the mouse out.
  g.add(poly([[1.75, 14.5], [5.5, 10.5], [5.5, 18.5]], 0.6), poly([[22.25, 14.5], [18.5, 10.5], [18.5, 18.5]], 0.6));
});

icon('sign_sell', 'shop sign: ore buyer', g => {
  g.add(signFrame());
  g.erase(poly([[9, 15.4], [9.9, 12.1], [13.2, 10.8], [16.4, 11.6], [17.1, 13.6], [14.2, 14.6], [13.4, 17.8], [10.6, 17.8]], 0.3));   // ore nugget ...
  g.erase(circle(17.5, 17.6, 2.85));                                             // ... and the coin it is worth
  g.add(rrect(16.8, 15.85, 1.4, 3.5, 0.7));
});

icon('sign_upgrade', 'shop sign: upgrade terminal', g => {
  g.add(signFrame());
  // The anvil of the upgrade shop as one bold silhouette (no sparks), four fifths of the board wide.
  g.erase(poly([[8.6, 12.4], [11, 11.2], [20.4, 11.2], [20.4, 13.8], [17.6, 14.5], [17, 16.3], [19.4, 17.6], [19.4, 19.6],
    [10.4, 19.6], [10.4, 17.6], [12.9, 16.3], [12.5, 14.4], [9.8, 13.9]], 0.4));
});

// ------------------------------------------------------------------------------------------------------------------
// Third batch (critique round 2): the glyphs that were drawn outside this set (Tools/UiIcons/make_shapes.js) and so
// had no native small sizes, and the lift-speed glyph (">>" meant game speed and lift speed).
// ------------------------------------------------------------------------------------------------------------------

icon('lift_speed', 'lift speed', g => {
  // The lift's cab between its rails with its up arrow, high in the shaft, and speed lines trailing below it. A cab
  // without the arrow read as a jellyfish or a bucket (blind test, round 2).
  g.add(liftRails());
  g.add(rrect(6, 2.5, 12, 11, 1.75));
  g.erase(poly([[12, 4.75], [15.25, 9.75], [8.75, 9.75]], 0.4));
  g.add(line([[9, 16], [9, 21]], STROKE), line([[12, 16], [12, 18.5]], STROKE), line([[15, 16], [15, 21]], STROKE));
});

icon('facility', 'facilities (lifts and outposts)', g => {
  // A factory: saw-tooth roof, chimney, three windows (round 2, I2: the old one read as a bar chart).
  g.add(poly([[2, 22], [2, 9], [7.5, 12.5], [7.5, 9], [13, 12.5], [13, 9.5], [15.5, 9.5], [15.5, 2.5], [20, 2.5], [20, 9.5], [22, 9.5], [22, 22]], 0.6));
  g.erase(rrect(5, 15.5, 3, 3, 0.4), rrect(10.5, 15.5, 3, 3, 0.4), rrect(16, 15.5, 3, 3, 0.4));
});

icon('team', 'team', g => {
  // A pennant on a pole.
  g.add(rrect(4, 2, P(2.5), 20, 0.5));
  g.add(poly([[6, 2.75], [20.5, 7.75], [6, 12.75]], 0.8));
});

icon('miner', 'my miner', g => {
  // One hard-hat bust: the crew glyph's worker on his own.
  g.add(worker(12, 2, 1));
});

icon('hold', 'keep this applicant', g => {
  // A bookmark.
  g.add(poly([[6, 2.5], [18, 2.5], [18, 21.5], [12, 16.25], [6, 21.5]], 1));
});

icon('reject', 'turn the applicant away', g => {
  // The "no" sign: a UI mark, so a line glyph of the one weight.
  g.add(ring(12, 12, 8.5, LINE), line([[6, 6], [18, 18]], LINE));
});

icon('swap', 'swap with a worker', g => {
  // Two opposite arrows: a UI mark, line glyph.
  g.add(line([[3.5, 8], [19.5, 8]], LINE), line([[15.5, 4], [19.5, 8], [15.5, 12]], LINE));
  g.add(line([[20.5, 16], [4.5, 16]], LINE), line([[8.5, 12], [4.5, 16], [8.5, 20]], LINE));
});

icon('fit', 'fit the whole map', g => {
  // Four corner brackets: a UI mark, line glyph.
  const h = LINE / 2, a = 3 + h, c = 21 - h, L = 5.5;
  g.add(line([[a, a + L], [a, a], [a + L, a]], LINE), line([[c - L, a], [c, a], [c, a + L]], LINE));
  g.add(line([[c, c - L], [c, c], [c - L, c]], LINE), line([[a + L, c], [a, c], [a, c - L]], LINE));
});

icon('diamond', 'me on the map', g => {
  g.add(poly([[12, 2.5], [21.5, 12], [12, 21.5], [2.5, 12]], 1));
});

/**
 * The tutorial's two-tone mouse in parts (drawn 32 px in the card, 20 px in the controls list): the body is an outline
 * with the button seam (tinted Mid), and each button is its own fill (tinted Bone) laid over it.
 */
const MOUSE = { x: 5.5, y: 2, w: 13, h: 20 };
const mouseShape = () => rrect(MOUSE.x, MOUSE.y, MOUSE.w, MOUSE.h, MOUSE.w / 2);
const mouseSeam = () => MOUSE.y + MOUSE.h * 0.45;
function mouseButton(left) {
  const M = mouseShape(), yb = mouseSeam();
  // The whole button, its stretch of the outline included: laid over the Mid outline it is one solid Bone shape.
  return inter(M, left ? leftOf(12 - LINE / 2) : rightOf(12 + LINE / 2), above(yb - LINE / 2));
}

icon('mouse_body', 'mouse (outline of the tutorial glyph)', g => {
  const M = mouseShape(), yb = mouseSeam();
  g.add(outline(M, LINE), inter(M, rrect(0, yb - LINE / 2, 24, LINE, 0)), inter(M, rrect(12 - LINE / 2, 0, LINE, yb, 0)));
});

icon('mouse_fill_left', 'left mouse button (fill of the tutorial glyph)', g => {
  g.add(mouseButton(true));
});

icon('mouse_fill_right', 'right mouse button (fill of the tutorial glyph)', g => {
  g.add(mouseButton(false));
});

icon('mouse_wheel', 'mouse wheel', g => {
  const M = mouseShape();
  g.add(outline(M, LINE), rrect(12 - LINE / 2 - P(0.5), 5.5, LINE + P(1), 6, (LINE + P(1)) / 2));
});

// Critique round 2 (f3): the radio dots of a group of choices in a menu (S9) are UI marks (one line weight), and
// "put it here" on a build tile under the pointer (S7) is an object glyph like the rest.
icon('radio_off', 'one choice of a group, not chosen', g => {
  g.add(ring(12, 12, 6.5, LINE));
});

icon('radio_on', 'the chosen one of a group', g => {
  g.add(ring(12, 12, 6.5, LINE));
  g.add(circle(12, 12, 3.75));
});

icon('place', 'put it here: start placing this structure', g => {
  // An arrow coming down into a tray: the thing is set down where the pointer is.
  g.add(rrect(10.5, 2.5, 3, 9, 0.6));                                        // shaft
  g.add(poly([[6.5, 10], [17.5, 10], [12, 16]], 0.8));                       // head
  g.add(barPath([[5, 14.5], [5, 20], [19, 20], [19, 14.5]], BAR, 1));           // tray
});

// Critique round 3 (B2): the chevron at the screen edge that points at a chosen worker out of view (tinted in the tool's
// colour, a dark outline added by the HUD). Solid, so it holds its own beside the HUD's line marks.
icon('edge_arrow', 'a chosen worker is off screen that way', g => {
  g.add(chevron(6.6));
});

// Critique round 4 (W3): the chevron turned at run time was soft at 45 degrees and read as "ㄴ" or "⌜". Eight filled
// arrowheads drawn at their own angle (edge_arrow_<degrees>, 0 = right, counter-clockwise as on screen), shown 1:1 at
// 24 px; the HUD tints them and gives them a 1 px Ink900 edge. The diagonal ones are 90 % (their corners would leave
// the live area).
const edgeDart = () => poly([[4, 4.5], [21.5, 12], [4, 19.5], [8.5, 12]], 0.7);
for (let a = 0; a < 360; a += 45) {
  icon('edge_arrow_' + a, 'a chosen worker is off screen that way (' + a + ' degrees)', g => {
    g.add(a % 90 === 0 ? rot(edgeDart(), -a) : scale(rot(edgeDart(), -a), 0.9));
  });
}

// The bridge build tool (Build sheet tile, structure rows, the tool dock's chip): a deck carried on an arch across a gap,
// with a hand rail on four posts above it. The arch is what tells it from a shelf or a table; the rail is its one modifier.
icon('bridge', 'bridge: a walkway across a gap', g => {
  g.add(sub(rrect(2, 11.5, 20, 9.5, [0.5, 0.5, 1, 1]), circle(12, 24.5, 9.5)));                                     // deck on an arch
  g.add(rrect(2, 6, 20, P(2), 0.5));                                                                               // hand rail
  g.add(rrect(2, 6, P(2), 6, 0), rrect(7.5, 6, P(2), 6, 0), rrect(16.5 - P(2), 6, P(2), 6, 0), rrect(22 - P(2), 6, P(2), 6, 0));   // posts
});

// A climbing frame on the back wall: a lattice of bars to hold and stand on.
icon('ledge', 'climbing frame: a lattice of bars', g => {
  g.add(rrect(3, 5.6, 18, 2.2, 0.6));                               // three bars across
  g.add(rrect(3, 10.9, 18, 2.2, 0.6));
  g.add(rrect(3, 16.2, 18, 2.2, 0.6));
  g.add(rrect(5.6, 3, 2.2, 18, 0.6));                               // three bars up
  g.add(rrect(10.9, 3, 2.2, 18, 0.6));
  g.add(rrect(16.2, 3, 2.2, 18, 0.6));
});

icon('auto', 'crew automation: the crew plans and builds by itself (worker + gear badge)', g => {
  // The worker family's badge slot carries a small gear: a worker who builds by himself.
  const cx = BADGE_AT[0] - 0.9, cy = BADGE_AT[1] - 0.9;
  let gear = circle(cx, cy, 3.4);
  for (let a = 0; a < 360; a += 60) { gear = union(gear, rot(rrect(cx - 1.15, cy - 5.1, 2.3, 2.6, 0.4), a, cx, cy)); }
  workerBadge(g, sub(gear, circle(cx, cy, 1.5)), true);
});

icon('helmet', 'the crew: a hard hat (badge of a crew skill)', g => {
  // The worker family's hat on its own: dome, brim, and the ridge cut into the dome.
  g.add(inter(circle(12, 14.5, 8), above(14.5)));
  g.add(rrect(2, 14, 20, 4, 2));
  g.erase(rrect(11, 6, 2, 6.5, 1));
});

icon('carry_light', 'carrying a load costs less stamina (backpack + heart badge)', g => {
  // The cargo family's backpack, shrunk toward the upper left, with the stamina heart in the badge slot: "the load
  // tires you less". stamina_regen (heart + plus) means stamina coming back, which is another skill.
  const pack = sub(union(arc(12, 6, 2.25, -90, 90, STROKE), rrect(3.5, 5.25, 17, 16.75, [6, 6, 2.5, 2.5])),
    rrect(2, 11 - GAP / 2, 20, GAP, 0), outline(rrect(7, 14.5, 10, 6.5, 1.5), GAP),
    rrect(7.5 - GAP / 2, 5, GAP, 9.5, 0), rrect(16.5 - GAP / 2, 5, GAP, 9.5, 0));
  g.add(scale(pack, 0.8, 2.5, 3));
  g.badge(heart(BADGE_AT[0], BADGE_AT[1] - 4.4, 10, 9.25));
});

// ------------------------------------------------------------------------------------------------------------------
// Rendering, checks, files
// ------------------------------------------------------------------------------------------------------------------
const hex = h => [parseInt(h.substr(1, 2), 16), parseInt(h.substr(3, 2), 16), parseInt(h.substr(5, 2), 16)];

/** The glyph's shape with the geometry of one output size (whole-pixel strokes and gaps for that size). */
function glyphSdf(def, size) {
  setTier(size);
  const g = new Glyph();
  def.draw(g);
  return g.sdf();
}

/** Share of half-covered pixels: what makes a small glyph look soft. */
function blurOf(cov) {
  let s = 0;
  for (let i = 0; i < cov.length; i++) { s += cov[i] * (1 - cov[i]); }
  return s;
}

/**
 * Coverage at a display size, the glyph moved by the sub-pixel offset that leaves the fewest half-covered pixels
 * (searched in eighths of a pixel, x then y then x again). Edges that fall between two pixels at the design position
 * land on the pixel grid instead: the icon is drawn 1:1 in the game, so this is what the player sees.
 */
function rasteriseTier(sdf, size) {
  const u = GRID / size, steps = [0, 0.125, -0.125, 0.25, -0.25, 0.375, -0.375, 0.5];
  const at = (dx, dy) => rasterise(dx === 0 && dy === 0 ? sdf : move(sdf, dx * u, dy * u), size);
  // A shift may not push the glyph into the outermost pixel ring (the live-area margin is only 1.3 px at 16).
  const touches = cov => {
    for (let i = 0; i < size; i++) {
      if (cov[i] > 0.004 || cov[(size - 1) * size + i] > 0.004 || cov[i * size] > 0.004 || cov[i * size + size - 1] > 0.004) { return true; }
    }
    return false;
  };
  let bx = 0, by = 0, best = at(0, 0), bestScore = blurOf(best) + (touches(best) ? 1000 : 0);
  const tryAxis = horizontal => {
    for (const s of steps) {
      const dx = horizontal ? s : bx, dy = horizontal ? by : s;
      if (dx === bx && dy === by) { continue; }
      const cov = at(dx, dy), score = blurOf(cov) + 0.01 * (Math.abs(dx) + Math.abs(dy)) + (touches(cov) ? 1000 : 0);
      if (score < bestScore - 1e-9) { best = cov; bestScore = score; bx = dx; by = dy; }
    }
  };
  tryAxis(true);
  tryAxis(false);
  tryAxis(true);
  return { cov: best, dx: bx, dy: by };
}

/** White image with the coverage as alpha, plus the numbers the catalog and the checks need. */
function toImage(cov, size) {
  const img = newImg(size, size);
  let zero = 0, max = 0, edge = 0, area = 0, sx = 0, sy = 0, x0 = size, y0 = size, x1 = -1, y1 = -1;
  for (let i = 0; i < size * size; i++) {
    const a = Math.round(cov[i] * 255), x = i % size, y = (i / size) | 0;
    img.d[i * 4] = 255; img.d[i * 4 + 1] = 255; img.d[i * 4 + 2] = 255; img.d[i * 4 + 3] = a;
    if (a === 0) { zero++; continue; }
    if (a > max) { max = a; }
    area += a / 255; sx += (x + 0.5) * a / 255; sy += (y + 0.5) * a / 255;
    if (a > 16) { if (x < x0) { x0 = x; } if (x > x1) { x1 = x; } if (y < y0) { y0 = y; } if (y > y1) { y1 = y; } }
    if (x === 0 || y === 0 || x === size - 1 || y === size - 1) { edge++; }
  }
  return { img, zero, max, edge, area, sx, sy, x0, y0, x1, y1 };
}

function renderIcon(def) {
  const sdf = glyphSdf(def, SIZE);
  const m = toImage(rasterise(sdf, SIZE), SIZE);
  const u = SIZE / GRID;
  const stats = {
    bbox: [m.x0 / u, m.y0 / u, (m.x1 + 1) / u, (m.y1 + 1) / u],
    fill: m.area / (u * u) / 400,                    // share of the 20x20 live area
    centroid: [m.sx / m.area / u, m.sy / m.area / u],
  };
  const problems = [];
  if (m.edge > 0) { problems.push('touches the canvas edge'); }
  if (m.zero === 0) { problems.push('no transparent pixel'); }
  if (m.max !== 255) { problems.push('alphaMax ' + m.max); }
  if (stats.bbox[0] < 1.74 || stats.bbox[1] < 1.74 || stats.bbox[2] > 22.26 || stats.bbox[3] > 22.26) { problems.push('outside the live area'); }
  // The display sizes, each drawn natively with its own whole-pixel geometry.
  const tiers = {};
  for (const size of TIERS.concat(EXTRA[def.name] || [])) {
    const t = rasteriseTier(glyphSdf(def, size), size), o = toImage(t.cov, size);
    if (o.edge > 0) { problems.push(size + ' px touches the canvas edge'); }
    if (o.zero === 0) { problems.push(size + ' px has no transparent pixel'); }
    if (o.max < 160) { problems.push(size + ' px alphaMax ' + o.max); }
    tiers[size] = { size, cov: t.cov, img: o.img, zero: o.zero, max: o.max, dx: t.dx, dy: t.dy };
  }
  setTier(SIZE);
  return { def, sdf, img: m.img, alpha: m.img.d.filter((v, i) => i % 4 === 3), zero: m.zero, max: m.max, stats, problems, tiers };
}

/** Box-filter downscale of a 96 px alpha plane to 48 / 32 / 24 px (what Unity's mip chain roughly does). */
function downscale(alpha, to) {
  const f = SIZE / to, out = new Float32Array(to * to);
  for (let y = 0; y < to; y++) {
    for (let x = 0; x < to; x++) {
      let s = 0;
      for (let j = 0; j < f; j++) { for (let i = 0; i < f; i++) { s += alpha[(y * f + j) * SIZE + x * f + i]; } }
      out[y * to + x] = s / (f * f * 255);
    }
  }
  return out;
}

// Tiny drawing kit for the review sheets ----------------------------------------------------------------------------
function sheet(w, h, rgb) {
  const img = newImg(w, h);
  for (let i = 0; i < w * h; i++) { img.d[i * 4] = rgb[0]; img.d[i * 4 + 1] = rgb[1]; img.d[i * 4 + 2] = rgb[2]; img.d[i * 4 + 3] = 255; }
  return img;
}
function blend(img, x, y, rgb, a) {
  if (a <= 0 || x < 0 || y < 0 || x >= img.w || y >= img.h) { return; }
  const o = (y * img.w + x) * 4;
  for (let c = 0; c < 3; c++) { img.d[o + c] = Math.round(img.d[o + c] + (rgb[c] - img.d[o + c]) * a); }
}
function drawMask(img, mask, size, x0, y0, rgb, opacity = 1) {
  for (let y = 0; y < size; y++) { for (let x = 0; x < size; x++) { blend(img, x0 + x, y0 + y, rgb, mask[y * size + x] * opacity); } }
}
/** A native render magnified k times, every pixel a k x k block (what the player's pixels look like up close). */
function drawZoom(img, mask, size, x0, y0, k, rgb) {
  for (let y = 0; y < size; y++) { for (let x = 0; x < size; x++) { drawRect(img, x0 + x * k, y0 + y * k, k, k, rgb, mask[y * size + x]); } }
}
function drawRect(img, x0, y0, w, h, rgb, a = 1) {
  for (let y = y0; y < y0 + h; y++) { for (let x = x0; x < x0 + w; x++) { blend(img, x, y, rgb, a); } }
}
function drawRoundRect(img, x0, y0, w, h, r, rgb) {
  const f = rrect(x0, y0, w, h, r);
  for (let y = y0 - 1; y <= y0 + h; y++) { for (let x = x0 - 1; x <= x0 + w; x++) { blend(img, x, y, rgb, clamp(0.5 - f(x + 0.5, y + 0.5), 0, 1)); } }
}
// 3x5 pixel digits, drawn by hand (rows top to bottom, 3 bits each).
const DIGITS = {
  0: [7, 5, 5, 5, 7], 1: [2, 6, 2, 2, 7], 2: [7, 1, 7, 4, 7], 3: [7, 1, 7, 1, 7], 4: [5, 5, 7, 1, 1],
  5: [7, 4, 7, 1, 7], 6: [7, 4, 7, 5, 7], 7: [7, 1, 1, 1, 1], 8: [7, 5, 7, 5, 7], 9: [7, 5, 7, 1, 7],
};
const numberWidth = (n, k) => String(n).length * 4 * k - k;
function drawNumber(img, n, x, y, k, rgb) {
  for (const ch of String(n)) {
    const rows = DIGITS[ch];
    for (let r = 0; r < 5; r++) { for (let c = 0; c < 3; c++) { if (rows[r] & (4 >> c)) { drawRect(img, x + c * k, y + r * k, k, k, rgb); } } }
    x += 4 * k;
  }
}

const BG = hex('#161C25'), NUM = hex('#8FA0B5'), WHITE = [255, 255, 255], BONE = hex('#F1EEE6');

/**
 * Numbered grid without names, what the game shows: index, the 24 px render magnified 3x (to read it), then the native
 * 24, 20 and 16 px renders 1:1 in Bone on the chip colour.
 */
function numberedSheet(file, items, cols) {
  const cellW = 96, cellH = 136, pad = 16, rows = Math.ceil(items.length / cols), CHIP = hex('#1F2733');
  const img = sheet(pad * 2 + cols * cellW, pad * 2 + rows * cellH, BG);
  items.forEach((it, i) => {
    const cx = pad + (i % cols) * cellW + cellW / 2, y = pad + Math.floor(i / cols) * cellH;
    drawNumber(img, it.index, Math.round(cx - numberWidth(it.index, 2) / 2), y + 2, 2, NUM);
    drawZoom(img, it.tiers[24].cov, 24, cx - 36, y + 16, 3, WHITE);
    drawRoundRect(img, cx - 44, y + 94, 88, 32, 6, CHIP);
    drawMask(img, it.tiers[24].cov, 24, cx - 38, y + 98, BONE);
    drawMask(img, it.tiers[20].cov, 20, cx - 10, y + 100, BONE);
    drawMask(img, it.tiers[16].cov, 16, cx + 18, y + 102, BONE);
  });
  writePNG(file, img);
  return [img.w, img.h];
}

/** Icons in context at their native sizes: white on the sky, and bone on dark chips, at 24 and 20 px. */
function contextSheet(file, items) {
  const SKY = hex('#6FA3D8'), CHIP = hex('#1F2733'), INK = hex('#1F2733');
  const cols = 15, cellW = 56, pad = 16, blockH = 170, rows = Math.ceil(items.length / cols);
  const img = sheet(pad * 2 + cols * cellW, pad * 2 + rows * blockH - 14, SKY);
  items.forEach((it, i) => {
    const cx = pad + (i % cols) * cellW + cellW / 2, y = pad + Math.floor(i / cols) * blockH;
    drawNumber(img, it.index, Math.round(cx - numberWidth(it.index, 2) / 2), y, 2, INK);
    drawMask(img, it.tiers[24].cov, 24, cx - 12, y + 18, WHITE);
    drawMask(img, it.tiers[20].cov, 20, cx - 10, y + 50, WHITE);
    drawRoundRect(img, cx - 20, y + 80, 40, 40, 8, CHIP);
    drawMask(img, it.tiers[24].cov, 24, cx - 12, y + 88, BONE);
    drawRoundRect(img, cx - 18, y + 124, 36, 36, 8, CHIP);
    drawMask(img, it.tiers[16].cov, 16, cx - 8, y + 134, BONE);
  });
  writePNG(file, img);
  return [img.w, img.h];
}

/** 192 px renders of the master over the grid guide (margin box and centre lines) for close inspection. */
function detailSheets(rendered) {
  const per = 18, cols = 6, big = 192, cellW = 208, cellH = 226, pad = 12, GUIDE = hex('#2E3A4A');
  const files = [];
  for (let s = 0; s * per < rendered.length; s++) {
    const part = rendered.slice(s * per, (s + 1) * per), rows = Math.ceil(part.length / cols);
    const img = sheet(pad * 2 + cols * cellW, pad * 2 + rows * cellH, BG);
    part.forEach((r, i) => {
      const x = pad + (i % cols) * cellW + 8, y = pad + Math.floor(i / cols) * cellH + 24, u = big / GRID;
      drawNumber(img, r.index, x, y - 18, 2, NUM);
      drawRect(img, x, y, big, big, hex('#1B222D'));
      for (const m of [2, 22]) { drawRect(img, x + m * u, y + 2 * u, 1, 20 * u, GUIDE); drawRect(img, x + 2 * u, y + m * u, 20 * u + 1, 1, GUIDE); }
      drawRect(img, x + 12 * u, y, 1, big, GUIDE, 0.6); drawRect(img, x, y + 12 * u, big, 1, GUIDE, 0.6);
      drawMask(img, rasterise(r.sdf, big), big, x, y, WHITE, 0.92);
    });
    const file = path.join(LOG_DIR, 'detail_' + (s + 1) + '.png');
    writePNG(file, img);
    files.push(file);
  }
  return files;
}

/**
 * The display sizes magnified: every icon's native 24, 20 and 16 px renders, each pixel drawn 5x, on the chip colour.
 * Design for this sheet first: a detail that is not there at 16 px does not exist in a tab or a menu row.
 */
function smallSheets(rendered) {
  const per = 24, cols = 4, k = 5, cellW = 24 * k + 20 * k + 16 * k + 40, cellH = 24 * k + 28, pad = 12, CHIP = hex('#1F2733');
  const files = [];
  for (let s = 0; s * per < rendered.length; s++) {
    const part = rendered.slice(s * per, (s + 1) * per), rows = Math.ceil(part.length / cols);
    const img = sheet(pad * 2 + cols * cellW, pad * 2 + rows * cellH, BG);
    part.forEach((r, i) => {
      const x = pad + (i % cols) * cellW, y = pad + Math.floor(i / cols) * cellH;
      drawNumber(img, r.index, x, y, 2, NUM);
      let xx = x;
      for (const size of [24, 20, 16]) {
        drawRect(img, xx, y + 16, size * k, size * k, CHIP);
        drawZoom(img, r.tiers[size].cov, size, xx, y + 16, k, BONE);
        xx += size * k + 8;
      }
    });
    const file = path.join(LOG_DIR, 'small_' + (s + 1) + '.png');
    writePNG(file, img);
    files.push(file);
  }
  return files;
}

const catalogEntry = (pathName, size, zero, max, smooth) => ({
  path: pathName, kind: 'Sprite', size: [size, size], pixelsPerUnit: 100, filterMode: smooth ? 'Bilinear' : 'Point',
  compression: 'None', mipmaps: smooth, pivotPixelsTopLeft: [size / 2, size / 2], pivotNormalizedUnity: [0.5, 0.5],
  group: 'UIIcon', alphaZeroPixels: zero, alphaMax: max,
});

function updateCatalog(rendered) {
  const catalog = JSON.parse(fs.readFileSync(CATALOG, 'utf8'));
  const known = new Set();
  const put = entry => {
    known.add(entry.path);
    const at = catalog.assets.findIndex(a => a.path === entry.path);
    if (at >= 0) { catalog.assets[at] = entry; } else { catalog.assets.push(entry); }
  };
  for (const r of rendered) {
    // The master is drawn smaller than its pixels (the fallback of UiKit.Ic(name)): smooth and mip-mapped. The tier
    // renders are drawn 1:1: point filtered, no mip chain.
    put(catalogEntry('UI/Icons/' + r.def.name + '.png', SIZE, r.zero, r.max, true));
    for (const size of Object.keys(r.tiers)) {
      const t = r.tiers[size];
      put(catalogEntry('UI/Icons/' + size + '/' + r.def.name + '.png', t.size, t.zero, t.max, false));
    }
  }
  const stale = catalog.assets.filter(a => a.path.startsWith('UI/Icons/') && !known.has(a.path)).map(a => a.path);
  fs.writeFileSync(CATALOG, JSON.stringify(catalog, null, 2) + '\n');
  return stale;
}

function main() {
  const args = new Set(process.argv.slice(2));
  const names = new Set();
  for (const d of ICONS) { if (names.has(d.name)) { throw new Error('duplicate icon name ' + d.name); } names.add(d.name); }
  fs.mkdirSync(ICON_DIR, { recursive: true });
  fs.mkdirSync(LOG_DIR, { recursive: true });

  const rendered = ICONS.map((def, i) => {
    const r = renderIcon(def);
    r.index = i + 1;
    writePNG(path.join(ICON_DIR, def.name + '.png'), r.img);
    for (const size of Object.keys(r.tiers)) { writePNG(path.join(ICON_DIR, String(size), def.name + '.png'), r.tiers[size].img); }
    return r;
  });

  const stale = updateCatalog(rendered);
  fs.writeFileSync(path.join(LOG_DIR, 'icons.json'),
    JSON.stringify(rendered.map(r => ({ index: r.index, name: r.def.name, meaning: r.def.meaning })), null, 2) + '\n');

  numberedSheet(path.join(LOG_DIR, 'sheet_all.png'), rendered, 10);
  const blind = [];
  for (let s = 0; s * 40 < rendered.length; s++) {
    const file = path.join(LOG_DIR, 'blind_' + (s + 1) + '.png');
    numberedSheet(file, rendered.slice(s * 40, (s + 1) * 40), 10);
    blind.push(file);
  }
  contextSheet(path.join(LOG_DIR, 'on_sky.png'), rendered.slice(0, 30));
  const count = { blind: blind.length, detail: detailSheets(rendered).length, small: smallSheets(rendered).length };
  for (const f of fs.readdirSync(LOG_DIR)) {       // drop numbered sheets left over from a longer list
    const m = /^(blind|detail|small)_(\d+)\.png$/.exec(f);
    if (m && Number(m[2]) > count[m[1]]) { fs.unlinkSync(path.join(LOG_DIR, f)); }
  }

  if (args.has('--stats')) {
    console.log('idx name            bbox (units)                 fill  centroid      offsets 24/20/16 (px)');
    for (const r of rendered) {
      const b = r.stats.bbox.map(v => v.toFixed(2).padStart(5)).join(' ');
      const o = [24, 20, 16].map(s => r.tiers[s].dx + ',' + r.tiers[s].dy).join('  ');
      console.log(String(r.index).padStart(3) + ' ' + r.def.name.padEnd(15) + ' ' + b + '   ' + (r.stats.fill * 100).toFixed(0).padStart(3) + '%  ' +
        r.stats.centroid.map(v => v.toFixed(2)).join(', ') + '   ' + o);
    }
  }
  let bad = 0;
  for (const r of rendered) { for (const p of r.problems) { bad++; console.log('PROBLEM ' + r.def.name + ': ' + p); } }
  for (const p of stale) { console.log('NOTE catalog has an icon entry this script does not make: ' + p); }
  console.log(rendered.length + ' icons x (96 + ' + TIERS.join(' / ') + ' px) -> ' + path.relative(ROOT, ICON_DIR) + ', ' + blind.length + ' blind sheet(s), ' + bad + ' problem(s)');
  if (bad > 0) { process.exitCode = 1; }
}

if (require.main === module) { main(); }
else {
  // For experiments: require() this file to get the shape kit without writing anything.
  module.exports = {
    GRID, SIZE, TIERS, ICONS, Glyph, P, T: () => ({ K, STROKE, LINE, BAR, GAP }), rasterise, rasteriseTier, glyphSdf, renderIcon, setTier, downscale, polar, circle, ring, rrect,
    poly, polyRaw, line, bar, arc, grow, barPath, union, inter, sub, outline, move, rot, scale, flipX, above, below, leftOf, rightOf,
    coinMark, arcArrow, sparkle, rays, star5, bolt, heart, staminaCore, chevron, lineChevron, plusMark, minusMark, crossMark, pin,
    pointer, worker, person, workerBadge, liftCage, mouse, signFrame, pickaxe, anvil, smallCloud, dashedRect, sheet, drawMask,
    drawZoom, drawRect, drawNumber, hex,
  };
}
