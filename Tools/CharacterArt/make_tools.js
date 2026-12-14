// Draws the held tools for the two-head rig (drill, laser cutter, mining charge) in the same language as the
// character parts: a 2x2 pixel grid, one dark outline, three tones per surface. Writes the PNGs into the project
// art folder and prints what AssetCatalog.json needs (size, grip pivot, transparent pixel count) plus the grip-to-tip
// vector the animation code aims with.
//   node make_tools.js            -> writes Art/Tools/*.png and Tools/CharacterArt/preview/new_tools.png
const P = require('./png.js');
const path = require('path');
const ART = path.join(__dirname, '../../Assets/DeepMinePrototype/Art/Tools');
const OUT = '#141C26';
const hex = h => [parseInt(h.substr(1, 2), 16), parseInt(h.substr(3, 2), 16), parseInt(h.substr(5, 2), 16)];

function canvas(w, h) {
  const g = { w, h, c: new Array(w * h).fill(null) };
  g.px = (x, y, col) => { if (x >= 0 && y >= 0 && x < w && y < h) { g.c[y * w + x] = col; } };
  g.rect = (x0, y0, x1, y1, col) => { for (let y = y0; y <= y1; y++) { for (let x = x0; x <= x1; x++) { g.px(x, y, col); } } };
  // Rounded block with a highlight row on top and a shade row at the bottom.
  g.block = (x0, y0, x1, y1, mid, hi, lo) => {
    g.rect(x0, y0, x1, y1, mid);
    g.rect(x0 + 1, y0, x1 - 1, y0, hi);
    g.rect(x0 + 1, y1, x1 - 1, y1, lo);
    g.px(x0, y0, null); g.px(x1, y0, null); g.px(x0, y1, null); g.px(x1, y1, null);
  };
  return g;
}

function finish(g, name, grip, tip) {
  // One-pixel outline around everything drawn, then doubled to the 2x2 grid of the character art.
  const o = g.c.slice();
  for (let y = 0; y < g.h; y++) {
    for (let x = 0; x < g.w; x++) {
      if (g.c[y * g.w + x]) { continue; }
      const n = (dx, dy) => { const X = x + dx, Y = y + dy; return X >= 0 && Y >= 0 && X < g.w && Y < g.h && g.c[Y * g.w + X] && g.c[Y * g.w + X] !== OUT; };
      if (n(1, 0) || n(-1, 0) || n(0, 1) || n(0, -1)) { o[y * g.w + x] = OUT; }
    }
  }
  const img = P.newImg(g.w * 2, g.h * 2);
  let zero = 0;
  for (let y = 0; y < img.h; y++) {
    for (let x = 0; x < img.w; x++) {
      const col = o[(y >> 1) * g.w + (x >> 1)];
      const i = (y * img.w + x) * 4;
      if (!col) { zero++; continue; }
      const [r, gg, b] = hex(col);
      img.d[i] = r; img.d[i + 1] = gg; img.d[i + 2] = b; img.d[i + 3] = 255;
    }
  }
  P.writePNG(path.join(ART, name + '.png'), img);
  const pivot = [grip[0] * 2 + 1, grip[1] * 2 + 1];
  const tipPx = [tip[0] * 2 + 1, tip[1] * 2 + 1];
  const info = {
    path: 'Tools/' + name + '.png', size: [img.w, img.h], pivotPixelsTopLeft: pivot,
    pivotNormalizedUnity: [+(pivot[0] / img.w).toFixed(8), +(1 - pivot[1] / img.h).toFixed(8)], alphaZeroPixels: zero,
    toolTipMeters: [+((tipPx[0] - pivot[0]) / 100).toFixed(3), +((pivot[1] - tipPx[1]) / 100).toFixed(3)],
  };
  console.log(JSON.stringify(info));
  return { img, info };
}

// ---- drill: a stubby yellow body, grey chuck, steel bit. Held by the grip under the body, bit forward.
function drill() {
  const g = canvas(34, 23);
  g.block(3, 4, 19, 13, '#E3AC45', '#F6D27A', '#B07F2C');           // body
  g.rect(3, 6, 3, 11, '#B07F2C');                                   // rear cap
  g.rect(7, 7, 14, 9, '#2B3742'); g.rect(8, 8, 13, 8, '#6E8492');   // vent slot
  g.rect(16, 6, 17, 6, '#FBE6A8');                                  // glint
  g.rect(20, 5, 23, 12, '#8A96A0'); g.rect(20, 5, 23, 5, '#B8C3CA'); g.rect(20, 12, 23, 12, '#5C6871'); // chuck
  g.rect(24, 6, 26, 11, '#C6D0D6'); g.rect(27, 7, 29, 10, '#C6D0D6'); g.rect(30, 8, 31, 9, '#E4EBEE'); // bit
  g.px(25, 6, '#8A96A0'); g.px(24, 8, '#8A96A0'); g.px(26, 10, '#8A96A0'); g.px(28, 7, '#8A96A0'); g.px(27, 9, '#8A96A0'); g.px(29, 10, '#8A96A0'); // spiral
  g.rect(7, 14, 11, 20, '#34424E'); g.rect(8, 14, 8, 20, '#4C5E6C'); g.rect(7, 17, 11, 17, '#25303A'); // grip
  g.rect(12, 14, 14, 15, '#34424E');                                // trigger guard
  return finish(g, 'Drill', [9, 16], [31, 8]);
}

// ---- laser cutter: a long slate barrel with a cyan cell and a forked emitter. Two grips, held by the rear one.
function laser() {
  const g = canvas(38, 21);
  g.block(2, 5, 25, 12, '#6C7B87', '#98A7B2', '#47545E');           // barrel
  g.rect(2, 7, 3, 10, '#47545E');                                   // stock plate
  g.rect(7, 7, 16, 10, '#1E2A33'); g.rect(8, 8, 15, 9, '#4FC8DA'); g.rect(9, 8, 12, 8, '#B9F3F8'); // energy cell
  g.rect(19, 7, 23, 7, '#98A7B2'); g.rect(19, 10, 23, 10, '#47545E'); // ribs
  g.rect(26, 6, 28, 11, '#34424E'); g.rect(26, 6, 28, 6, '#566674'); // emitter ring
  g.rect(29, 8, 30, 9, '#B9F3F8');                                  // lens
  g.rect(29, 5, 33, 5, '#98A7B2'); g.rect(29, 12, 33, 12, '#47545E'); g.px(33, 6, '#98A7B2'); g.px(33, 11, '#47545E'); // fork
  g.rect(8, 13, 11, 19, '#34424E'); g.rect(9, 13, 9, 19, '#4C5E6C'); g.rect(8, 16, 11, 16, '#25303A'); // rear grip
  g.rect(18, 13, 20, 16, '#34424E'); g.px(19, 13, '#4C5E6C');       // fore grip
  return finish(g, 'LaserCutter', [9, 15], [33, 9]);
}

// ---- mining charge: three red sticks, two straps, a cream timer and a short fuse. Carried by the middle.
function charge() {
  const g = canvas(24, 26);
  for (let s = 0; s < 3; s++) {
    const x = 3 + s * 6;
    g.block(x, 7, x + 5, 22, '#C2463C', '#E46D5C', '#8B2C28');
    g.rect(x + 1, 8, x + 1, 21, '#E46D5C');
  }
  g.rect(2, 10, 21, 11, '#25303A'); g.rect(2, 18, 21, 19, '#25303A'); // straps
  g.rect(8, 12, 15, 17, '#E9DFC6'); g.rect(8, 17, 15, 17, '#BFB393'); g.rect(10, 13, 13, 15, '#2B3742'); g.px(12, 14, '#F0BC65'); // timer
  g.rect(11, 4, 12, 6, '#B8905A'); g.px(13, 3, '#B8905A'); g.px(14, 2, '#B8905A'); g.px(15, 2, '#F6D27A'); g.px(16, 1, '#FBE6A8'); // fuse and spark
  return finish(g, 'CartoonMiningCharge', [12, 15], [12, 22]);
}

// ---- shovel (dig level 1, soil): drawn on the rig pickaxe's own lines (same grip and tip), so the pickaxe swing fits it.
function shovel() {
  const g = canvas(46, 48);
  const grip = [9, 34], tip = [43, 17];
  const len = Math.hypot(tip[0] - grip[0], tip[1] - grip[1]);
  const dx = (tip[0] - grip[0]) / len, dy = (tip[1] - grip[1]) / len;
  for (let y = 0; y < g.h; y++) {
    for (let x = 0; x < g.w; x++) {
      const t = (x - grip[0]) * dx + (y - grip[1]) * dy;      // along the shaft, 0 at the grip
      const u = -(x - grip[0]) * dy + (y - grip[1]) * dx;     // across it, positive on the lower side
      if (t >= -9 && t < -6 && Math.abs(u) <= 2.6) { g.px(x, y, u > 1.2 ? '#6B4F2C' : '#8A6A3E'); continue; }   // D handle
      if (t >= -6 && t < 25 && Math.abs(u) <= 1.0) { g.px(x, y, u > 0.2 ? '#8A6A3E' : '#B8905A'); continue; }   // shaft
      if (t >= 24 && t < 27 && Math.abs(u) <= 2.0) { g.px(x, y, u > 0.6 ? '#5C6871' : '#8A96A0'); continue; }   // socket
      const half = t < 33 ? 5.6 : 5.6 - (t - 33) * 1.0;       // spade: square shoulders, pointed end
      if (t >= 27 && t <= len + 0.5 && Math.abs(u) <= half) {
        g.px(x, y, u < -2.4 ? '#E4EBEE' : (u > 3.0 ? '#8A96A0' : (Math.abs(u) < 0.6 && t < 34 ? '#AEBAC2' : '#C6D0D6')));
      }
    }
  }
  return finish(g, 'Shovel', grip, tip);
}

// ---- power drill (dig level 6): a heavy red body with a top handle and a crystal bit. Same grip-to-tip line as the
// drill, so the drill's motion fits it.
function powerDrill() {
  const g = canvas(40, 27);
  g.rect(8, 2, 16, 3, '#34424E'); g.rect(8, 4, 9, 4, '#34424E'); g.rect(15, 4, 16, 4, '#34424E'); g.rect(9, 2, 15, 2, '#4C5E6C'); // top handle
  g.block(3, 5, 22, 16, '#C2463C', '#E46D5C', '#8B2C28');           // body
  g.rect(3, 7, 3, 14, '#8B2C28');                                   // rear cap
  g.rect(7, 8, 14, 12, '#1E2A33'); g.rect(8, 9, 13, 11, '#4FC8DA'); g.rect(9, 9, 11, 9, '#B9F3F8'); // power cell
  g.rect(17, 7, 20, 7, '#F2A08F');                                  // glint
  g.rect(23, 6, 26, 15, '#8A96A0'); g.rect(23, 6, 26, 6, '#B8C3CA'); g.rect(23, 15, 26, 15, '#5C6871'); // chuck
  g.rect(27, 7, 29, 14, '#4FC8DA'); g.rect(30, 8, 31, 13, '#7FE0EC'); g.rect(32, 10, 33, 12, '#B9F3F8'); g.px(34, 11, '#E6FBFD'); // crystal bit
  g.px(28, 7, '#2E9FB3'); g.px(27, 10, '#2E9FB3'); g.px(29, 13, '#2E9FB3'); g.px(31, 9, '#2E9FB3'); g.px(30, 12, '#2E9FB3'); // facets
  g.rect(9, 17, 13, 24, '#34424E'); g.rect(10, 17, 10, 24, '#4C5E6C'); g.rect(9, 20, 13, 20, '#25303A'); // grip
  g.rect(14, 17, 16, 18, '#34424E');                                // trigger guard
  return finish(g, 'PowerDrill', [11, 19], [33, 11]);
}

const made = [drill(), laser(), charge(), shovel(), powerDrill()];
const sheet = P.fill(P.newImg(900, 220), 104, 150, 205);
let x = 10;
for (const m of made) {
  const big = P.scale(m.img, 2);
  P.blit(sheet, big, x, 12);
  x += big.w + 16;
}
P.writePNG(path.join(__dirname, 'preview/new_tools.png'), sheet);
