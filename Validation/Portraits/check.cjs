// Read-only. From the repository root:
// node Validation/Portraits/check.cjs --reference old-crop.png path/to/c06_hire_all_on.png ...
// Each screenshot argument may instead be a directory containing c06_hire_all_on.png.
// The reference crop is measured, not gated. Every screenshot is gated independently.
const fs = require('node:fs');
const path = require('node:path');
const { readPNG } = require('../../Tools/CharacterArt/png.js');

const INK = 0x23212b, STONE = 0x181824, PAPER = 0xf7e2b8, CARD = 0x413844, AIR = -1;
const at = (im, x, y) => im.d.readUInt32BE(4 * (y * im.w + x)) >>> 8;
// The game's conversion to screen RGB can round a channel by one code value.
const same = (a, b) => a === b || (a !== AIR && b !== AIR &&
    Math.abs((a >>> 16) - (b >>> 16)) <= 1 &&
    Math.abs(((a >> 8) & 255) - ((b >> 8) & 255)) <= 1 &&
    Math.abs((a & 255) - (b & 255)) <= 1);

// Locate the visible ink, independent of sprite padding and exact applicant position.
function bounds(im, area) {
    const [l, t, r, b] = area.map((v, i) => Math.round(v * (i % 2 ? im.h : im.w)));
    let x0 = r, y0 = b, x1 = l, y1 = t;
    for (let y = t; y < b; ++y) for (let x = l; x < r; ++x) {
        if (!same(at(im, x, y), INK)) continue;
        x0 = Math.min(x0, x); y0 = Math.min(y0, y);
        x1 = Math.max(x1, x + 1); y1 = Math.max(y1, y + 1);
    }
    if (x1 - x0 < 20 || y1 - y0 < 30) throw Error('Portrait ink not found in ' + area);
    return { x: x0, y: y0, w: x1 - x0, h: y1 - y0 };
}

// Find the uninterrupted bottom of the plinth, then trace its two side columns upwards.
function plinth(im, box) {
    const mid = box.x + Math.floor(box.w / 2);
    for (let y = box.y + box.h; y < Math.min(im.h, box.y + box.h + box.w); ++y) {
        if (!same(at(im, mid, y), STONE)) continue;
        let left = mid, right = mid;
        while (left > 0 && same(at(im, left - 1, y), STONE)) --left;
        while (right < im.w && same(at(im, right, y), STONE)) ++right;
        if (right - left < box.w) continue;
        let top = y;
        while (top > 0 && same(at(im, left, top - 1), STONE) &&
            same(at(im, right - 1, top - 1), STONE)) --top;
        return { x: (left + right) / 2, y: top };
    }
    throw Error('Plinth not found under ' + JSON.stringify(box));
}

// The measured foreground includes all fills and the stroke. Normalize the card, paper
// and plinth to transparent, so comparison also checks the gaps between feet and gloves.
function extract(im, role) {
    const box = bounds(im, role === 'reference' ? [0, 0, 1, 1] :
        role === 'list' ? [.015, .11, .12, .285] : [.62, .122, .755, .37]);
    const base = role === 'reference' ? null : plinth(im, box);
    const bg = role === 'list' ? CARD : PAPER;
    const rows = Array.from({length: box.h}, (_, dy) => {
        const y = box.y + dy;
        // The user's crop ends in the first few rows of the plinth. Both outside
        // corners of that crop are in the lip, with no side bars or bottom visible.
        const lip = base ? (y >= base.y ? at(im, box.x, y) : AIR) : at(im, 0, y);
        return Array.from({length: box.w}, (_, dx) => {
            const c = at(im, box.x + dx, y);
            if (same(c, bg) || same(c, STONE) || same(c, lip)) return AIR;
            return same(c, INK) ? INK : c;
        });
    });
    return { box, base, rows };
}

// Find the largest exact integer replication. A single inconsistent screen pixel
// prevents a 2x/3x reading. Also compare list vs detail to detect a 1x downsample.
function grid({box, rows}) {
    for (let n = Math.floor(box.h / 28); n >= 1; --n) {
        if (box.w % n || box.h % n) continue;
        const uniform = rows.every((row, y) => row.every((c, x) => same(c, rows[y-y%n][x-x%n])));
        if (uniform) return { n, pixels: rows.filter((_, i) => i % n === 0)
            .map(row => row.filter((_, i) => i % n === 0)) };
    }
}

// The stroke must equal the one-cell four-neighbour dilation of the fills minus
// the fills. Check one cell outside the bounds too. Diagonal stair steps do not
// count as a double stroke just because a horizontal scan crosses two ink cells.
function stroke(pixels) {
    const h = pixels.length, w = pixels[0].length;
    const get = (x, y) => pixels[y]?.[x] ?? AIR;
    const fill = c => c !== AIR && c !== INK;
    let ink = 0, exposedFill = 0, missing = 0, excess = 0, doubled = 0;
    const steps = [[-1,0],[1,0],[0,-1],[0,1]];
    for (let y = -1; y <= h; ++y) for (let x = -1; x <= w; ++x) {
        const c = get(x,y);
        const near = [get(x-1,y), get(x+1,y), get(x,y-1), get(x,y+1)];
        if (c === INK) ++ink;
        if (fill(c) && near.includes(AIR)) ++exposedFill;
        if (c === AIR && near.some(fill)) ++missing;
        if (c === INK && !near.some(fill)) {
            ++excess;
            // Subset of excess: an exterior pixel in AIR -> INK -> INK -> FILL.
            if (steps.some(([i,j]) => get(x-i,y-j) === AIR &&
                get(x+i,y+j) === INK && fill(get(x+2*i,y+2*j)))) ++doubled;
        }
    }
    return { ink, exposedFill, missing, excess, doubled };
}

function measure(im, role) {
    const data = extract(im, role);
    const { box, base } = data;
    const { n, pixels } = grid(data);
    const outline = stroke(pixels);
    const centerOffset = base && box.x + box.w / 2 - base.x;
    const footGap = base && base.y - box.y - box.h;
    const metrics = { box, multiple: n, logical: [pixels[0].length, pixels.length],
        centerOffset, footGap, ...outline };
    const ok = outline.missing === 0 && outline.excess === 0 &&
        (role !== 'detail' || n >= 2) && Math.abs(centerOffset) <= 2*n && footGap <= 0 && footGap >= -n;
    return { metrics, pixels, ok };
}

function check(file, reference) {
    if (fs.statSync(file).isDirectory()) file = path.join(file, 'c06_hire_all_on.png');
    const im = readPNG(file);
    const screen = im.w + 'x' + im.h;
    if (reference) {
        console.log(JSON.stringify({ screen, reference: measure(im, 'reference').metrics }));
        return;
    }
    const list = measure(im, 'list'), detail = measure(im, 'detail');
    let differences = 0;
    if (list.pixels.length !== detail.pixels.length || list.pixels[0].length !== detail.pixels[0].length)
        differences = 'different logical dimensions';
    else
        list.pixels.forEach((row,y) => row.forEach((c,x) => {
            if (!same(c, detail.pixels[y][x])) ++differences;
        }));
    const pass = list.ok && detail.ok && differences === 0;
    console.log(JSON.stringify({ screen, list: list.metrics, detail: detail.metrics, differences, pass }));
    if (!pass) process.exitCode = 1;
}

const args = process.argv.slice(2);
if (!args.length) {
    console.error('Usage: node Validation/Portraits/check.cjs [--reference old-crop.png] screenshot.png ...');
    process.exitCode = 2;
}
for (let i = 0; i < args.length; ++i) {
    const reference = args[i] === '--reference';
    const file = reference ? args[++i] : args[i];
    try { check(file, reference); }
    catch (e) { console.error(file, e.message); process.exitCode = 2; }
}
