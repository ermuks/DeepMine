// Pixel-art rendering measurements on captured PNG frames (no external packages).
// Usage:
//   node pxstat.js runs  <png> x y w h            run-length histograms (same colour) horizontal / vertical
//   node pxstat.js blend <png> x y w h            unique colours and share of "in-between" pixels (filtering or blending)
//   node pxstat.js seq   <dir> <prefix> <n> x y w h [maxShift]
//        consecutive frames prefix_000.png..: best whole-pixel shift between frames and what is left over after it.
//        A stable pixel-art pan only ever moves the picture by whole pixels: residual 0 except the exposed edge.
//   node pxstat.js pair  <a.png> <b.png> x y w h [maxShift]
// Regions are in image pixels, y from the top. Set PXTOL=2 to ignore per-channel differences of 2 or less in seq/pair/where.
'use strict';
const fs = require('fs');
const path = require('path');
const zlib = require('zlib');

function decode(file) {
    const buf = fs.readFileSync(file);
    let pos = 8, w = 0, h = 0, ctype = 0, depth = 0;
    const idat = [];
    while (pos < buf.length) {
        const len = buf.readUInt32BE(pos);
        const type = buf.toString('ascii', pos + 4, pos + 8);
        const data = buf.subarray(pos + 8, pos + 8 + len);
        if (type === 'IHDR') { w = data.readUInt32BE(0); h = data.readUInt32BE(4); depth = data[8]; ctype = data[9]; }
        else if (type === 'IDAT') { idat.push(data); }
        else if (type === 'IEND') { break; }
        pos += 12 + len;
    }
    if (depth !== 8 || (ctype !== 2 && ctype !== 6)) { throw new Error('only 8-bit RGB/RGBA: ' + file); }
    const bpp = ctype === 2 ? 3 : 4;
    const raw = zlib.inflateSync(Buffer.concat(idat));
    const stride = w * bpp;
    const out = Buffer.alloc(w * h * 3);
    let prev = Buffer.alloc(stride);
    let p = 0;
    for (let y = 0; y < h; y++) {
        const ft = raw[p++];
        const line = Buffer.from(raw.subarray(p, p + stride));
        p += stride;
        for (let i = 0; i < stride; i++) {
            const a = i >= bpp ? line[i - bpp] : 0;
            const b = prev[i];
            const c = i >= bpp ? prev[i - bpp] : 0;
            let v = line[i];
            if (ft === 1) { v += a; }
            else if (ft === 2) { v += b; }
            else if (ft === 3) { v += (a + b) >> 1; }
            else if (ft === 4) {
                const pa = Math.abs(b - c), pb = Math.abs(a - c), pc = Math.abs(a + b - 2 * c);
                v += (pa <= pb && pa <= pc) ? a : (pb <= pc ? b : c);
            }
            line[i] = v & 255;
        }
        for (let x = 0; x < w; x++) {
            out[(y * w + x) * 3] = line[x * bpp];
            out[(y * w + x) * 3 + 1] = line[x * bpp + 1];
            out[(y * w + x) * 3 + 2] = line[x * bpp + 2];
        }
        prev = line;
    }
    return { w, h, d: out };
}

function px(img, x, y) {
    const i = (y * img.w + x) * 3;
    return (img.d[i] << 16) | (img.d[i + 1] << 8) | img.d[i + 2];
}

// PXTOL=n: frame comparisons treat colours within n per channel as equal (lighting drift of 1-2 LSB is not shimmer).
const TOL = +(process.env.PXTOL || 0);
function same(a, b) {
    if (a === b) { return true; }
    if (TOL <= 0) { return false; }
    for (let s = 0; s < 24; s += 8) {
        if (Math.abs(((a >> s) & 255) - ((b >> s) & 255)) > TOL) { return false; }
    }
    return true;
}

function runs(img, x0, y0, w, h) {
    const hh = {}, hv = {};
    for (let y = y0; y < y0 + h; y++) {
        let r = 1;
        for (let x = x0 + 1; x < x0 + w; x++) {
            if (px(img, x, y) === px(img, x - 1, y)) { r++; } else { hh[r] = (hh[r] || 0) + 1; r = 1; }
        }
    }
    for (let x = x0; x < x0 + w; x++) {
        let r = 1;
        for (let y = y0 + 1; y < y0 + h; y++) {
            if (px(img, x, y) === px(img, x, y - 1)) { r++; } else { hv[r] = (hv[r] || 0) + 1; r = 1; }
        }
    }
    return { hh, hv };
}

function between(a, b, c) {
    // c strictly between a and b on every channel that differs: a sign of filtering or alpha blending of two neighbours.
    let any = false;
    for (let s = 0; s < 24; s += 8) {
        const va = (a >> s) & 255, vb = (b >> s) & 255, vc = (c >> s) & 255;
        if (va === vb) { if (Math.abs(vc - va) > 2) { return false; } continue; }
        const lo = Math.min(va, vb), hi = Math.max(va, vb);
        if (vc <= lo + 2 || vc >= hi - 2) { return false; }
        any = true;
    }
    return any;
}

function blend(img, x0, y0, w, h) {
    const set = new Set();
    let mid = 0, edges = 0;
    for (let y = y0; y < y0 + h; y++) {
        for (let x = x0; x < x0 + w; x++) {
            set.add(px(img, x, y));
            if (x > x0 && x < x0 + w - 1) {
                const a = px(img, x - 1, y), c = px(img, x, y), b = px(img, x + 1, y);
                if (a !== b) { edges++; if (between(a, b, c)) { mid++; } }
            }
        }
    }
    return { unique: set.size, edges, inBetween: mid, share: edges ? mid / edges : 0 };
}

function compare(a, b, x0, y0, w, h, m) {
    // Best shift (dx, dy) so that b(x, y) == a(x - dx, y - dy) over the region.
    let best = null;
    for (let dy = -m; dy <= m; dy++) {
        for (let dx = -m; dx <= m; dx++) {
            let bad = 0;
            for (let y = y0; y < y0 + h; y++) {
                for (let x = x0; x < x0 + w; x++) {
                    if (!same(px(b, x, y), px(a, x - dx, y - dy))) { bad++; }
                }
            }
            if (!best || bad < best.bad) { best = { dx, dy, bad }; }
        }
    }
    let still = 0;
    for (let y = y0; y < y0 + h; y++) {
        for (let x = x0; x < x0 + w; x++) {
            if (!same(px(b, x, y), px(a, x, y))) { still++; }
        }
    }
    best.n = w * h;
    best.still = still;
    return best;
}

function hist(o) {
    return Object.keys(o).map(Number).sort((p, q) => p - q).slice(0, 26).map(k => k + ':' + o[k]).join(' ');
}

module.exports = { decode, px, same, compare, blend, runs };
const [cmd, ...a] = require.main === module ? process.argv.slice(2) : [];
if (cmd === 'runs') {
    const img = decode(a[0]);
    const r = runs(img, +a[1], +a[2], +a[3], +a[4]);
    console.log('h ' + hist(r.hh));
    console.log('v ' + hist(r.hv));
} else if (cmd === 'blend') {
    const img = decode(a[0]);
    console.log(JSON.stringify(blend(img, +a[1], +a[2], +a[3], +a[4])));
} else if (cmd === 'pair') {
    const r = compare(decode(a[0]), decode(a[1]), +a[2], +a[3], +a[4], +a[5], +(a[6] || 3));
    console.log(JSON.stringify(r));
} else if (cmd === 'seq') {
    const dir = a[0], prefix = a[1], n = +a[2];
    const x = +a[3], y = +a[4], w = +a[5], h = +a[6], m = +(a[7] || 3);
    let prev = decode(path.join(dir, prefix + '_000.png'));
    let worst = 0, sum = 0, moves = 0;
    const line = [];
    for (let i = 1; i < n; i++) {
        const cur = decode(path.join(dir, prefix + '_' + String(i).padStart(3, '0') + '.png'));
        const r = compare(prev, cur, x, y, w, h, m);
        const frac = r.bad / r.n;
        worst = Math.max(worst, frac);
        sum += frac;
        if (r.dx !== 0 || r.dy !== 0) { moves++; }
        line.push(r.dx + ',' + r.dy + ':' + (frac * 100).toFixed(2));
        prev = cur;
    }
    console.log('frames ' + n + ' shifts(dx,dy:residual%) ' + line.join(' '));
    console.log('moved ' + moves + '/' + (n - 1) + ' meanResidual% ' + (sum / (n - 1) * 100).toFixed(3) + ' worstResidual% ' + (worst * 100).toFixed(3));
}
if (cmd === 'where') {
    // Where two frames differ (b vs a shifted by dx): column and row bands of changed pixels.
    const A = decode(a[0]), B = decode(a[1]);
    const x0 = +a[2], y0 = +a[3], w = +a[4], h = +a[5], dx = +(a[6] || 0), dy = +(a[7] || 0);
    const cols = new Array(w).fill(0), rows = new Array(h).fill(0);
    for (let y = y0; y < y0 + h; y++) {
        for (let x = x0; x < x0 + w; x++) {
            if (!same(px(B, x, y), px(A, x - dx, y - dy))) { cols[x - x0]++; rows[y - y0]++; }
        }
    }
    const band = (arr, base) => {
        const out = [];
        let s = -1;
        for (let i = 0; i <= arr.length; i++) {
            const on = i < arr.length && arr[i] > 0;
            if (on && s < 0) { s = i; }
            if (!on && s >= 0) { out.push((base + s) + '-' + (base + i - 1)); s = -1; }
        }
        return out.join(' ');
    };
    console.log('cols ' + band(cols, x0));
    console.log('rows ' + band(rows, y0));
}
