// Deep Mine - turns the JPG frames written by "DeepMine.exe -dmRecord <dir>" into a Motion-JPEG AVI.
//
//   node Tools/InputCheck/frames_to_avi.js <framesDir> <out.avi> [fps]
//
// No encoder is needed: an MJPEG AVI is the JPG files themselves inside a RIFF container (Windows Media Player,
// VLC and most phone players open it). fps defaults to the value in <framesDir>/record.txt, else 12.
'use strict';
const fs = require('fs');
const path = require('path');

const dir = process.argv[2];
const out = process.argv[3];
if (!dir || !out) { console.error('usage: node frames_to_avi.js <framesDir> <out.avi> [fps]'); process.exit(1); }
let fps = Number(process.argv[4] || 0);
if (!fps) {
  try { fps = Number((fs.readFileSync(path.join(dir, 'record.txt'), 'utf8').match(/fps ([0-9.]+)/) || [])[1]) || 12; } catch (e) { fps = 12; }
}
const files = fs.readdirSync(dir).filter(f => /^f\d+\.jpg$/.test(f)).sort();
if (files.length === 0) { console.error('no frames (f0000.jpg ...) in ' + dir); process.exit(1); }

function jpegSize(buf) {
  let p = 2;
  while (p < buf.length) {
    if (buf[p] !== 0xff) { p++; continue; }
    const m = buf[p + 1];
    if (m >= 0xc0 && m <= 0xc3) { return [buf.readUInt16BE(p + 7), buf.readUInt16BE(p + 5)]; }
    p += 2 + buf.readUInt16BE(p + 2);
  }
  throw new Error('not a JPEG');
}

const frames = files.map(f => fs.readFileSync(path.join(dir, f)));
const [width, height] = jpegSize(frames[0]);
const u32 = v => { const b = Buffer.alloc(4); b.writeUInt32LE(v >>> 0, 0); return b; };
const u16 = v => { const b = Buffer.alloc(2); b.writeUInt16LE(v, 0); return b; };
const tag = s => Buffer.from(s, 'latin1');
const chunk = (id, body) => Buffer.concat([tag(id), u32(body.length), body, Buffer.alloc(body.length & 1)]);
const list = (type, parts) => { const body = Buffer.concat([tag(type), ...parts]); return Buffer.concat([tag('LIST'), u32(body.length), body]); };

const maxBytes = frames.reduce((m, f) => Math.max(m, f.length), 0);
const usPerFrame = Math.round(1e6 / fps);
const avih = chunk('avih', Buffer.concat([
  u32(usPerFrame), u32(Math.round(maxBytes * fps)), u32(0), u32(0x10), // microseconds per frame, max bytes/s, padding, flags (has index)
  u32(frames.length), u32(0), u32(1), u32(maxBytes), u32(width), u32(height), u32(0), u32(0), u32(0), u32(0),
]));
const strh = chunk('strh', Buffer.concat([
  tag('vids'), tag('MJPG'), u32(0), u16(0), u16(0), u32(0), u32(1000), u32(Math.round(fps * 1000)), // scale, rate
  u32(0), u32(frames.length), u32(maxBytes), u32(0xffffffff), u32(0), u16(0), u16(0), u16(width), u16(height),
]));
const strf = chunk('strf', Buffer.concat([
  u32(40), u32(width), u32(height), u16(1), u16(24), tag('MJPG'), u32(width * height * 3), u32(0), u32(0), u32(0), u32(0),
]));
const hdrl = list('hdrl', [avih, list('strl', [strh, strf])]);
const movieParts = [];
const index = [];
let offset = 4; // from the start of the 'movi' list type
for (const f of frames) {
  index.push(Buffer.concat([tag('00dc'), u32(0x10), u32(offset), u32(f.length)]));
  const c = chunk('00dc', f);
  movieParts.push(c);
  offset += c.length;
}
const movi = list('movi', movieParts);
const idx1 = chunk('idx1', Buffer.concat(index));
const body = Buffer.concat([tag('AVI '), hdrl, movi, idx1]);
fs.mkdirSync(path.dirname(path.resolve(out)), { recursive: true });
fs.writeFileSync(out, Buffer.concat([tag('RIFF'), u32(body.length), body]));
console.log(out + ': ' + frames.length + ' frames, ' + width + 'x' + height + ', ' + fps + ' fps, ' + (frames.length / fps).toFixed(1) + ' s, ' + (body.length / 1048576).toFixed(1) + ' MB');
