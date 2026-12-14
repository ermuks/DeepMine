// Character art generator for DeepMinePrototype.
//   node make_characters.js            -> regenerate Art/Characters/*/ (Head, Neck, forearms, women's Torso and near arm, IdleReference) and Art/Portraits/*
//   node make_characters.js --dry      -> only write previews (Tools/CharacterArt/preview), do not touch Assets
// Reads untouched originals from Tools/CharacterArt/original/. No npm packages needed (png.js uses built-in zlib).
// All art is drawn on a 2x2-pixel "art grid" (Head = 32x27 art px, Portrait = 40x48 art px), like the original sprites.
const fs = require('fs'), path = require('path');
const { readPNG, writePNG, newImg, blit, scale, fill } = require('./png');
const HERE = __dirname, ORIG = path.join(HERE, 'original'), PREV = path.join(HERE, 'preview');
const ART = path.join(HERE, '..', '..', 'Assets', 'DeepMinePrototype', 'Art');
const DRY = process.argv.includes('--dry');
const OUTLINE = [0x26, 0x2b, 0x2e];

// ---------- colour helpers ----------
const hex = s => [parseInt(s.slice(0, 2), 16), parseInt(s.slice(2, 4), 16), parseInt(s.slice(4, 6), 16)];
const mul = (c, k) => c.map(v => Math.max(0, Math.min(255, Math.round(v * k))));
const mix = (a, b, t) => a.map((v, i) => Math.round(v * (1 - t) + b[i] * t));

// ---------- characters ----------
// skin/hair are base colours; the shading ramps are derived with the same ratios the original art used.
const CHARS = {
  Player:    { skin: 'd8aa80', hair: '6b4a32', lips: null,     eye: '292a29', tie: 'c8453b' },
  Worker_01: { skin: 'b9835a', hair: '33241f', lips: '9c4f47', eye: '292a29', tie: 'd8483e' },
  Worker_02: { skin: 'efc3a2', hair: 'c8642a', lips: null,     eye: '292a29', tie: 'c8453b' },
  Worker_03: { skin: '8a5a40', hair: '2a2426', lips: '74352f', eye: '292a29', tie: 'c8453b' },
  Worker_04: { skin: 'f0cba4', hair: '2b2a33', lips: 'c96a62', eye: '292a29', tie: 'c8453b' },
  Worker_05: { skin: 'c99368', hair: 'b9bcc0', lips: null,     eye: '292a29', tie: 'c8453b' },
  Worker_06: { skin: '6f4632', hair: '3a3336', lips: null,     eye: '292a29', tie: 'c8453b' },
};
function palette(c) {
  const s = hex(c.skin), h = hex(c.hair);
  return {
    '#': OUTLINE,
    n: c.neck, s: s, l: mul(s, 1.14), d: mul(s, 0.9), D: mul(s, 0.8), m: mul(s, 0.62),
    e: mul(s, 0.92), L: mul(s, 1.12),
    c: mix(s, [0xd8, 0x5a, 0x50], 0.28),          // cheek blush
    f: mix(s, [0xa0, 0x50, 0x30], 0.45),          // freckles
    r: c.lips ? hex(c.lips) : mul(s, 0.65),       // lips
    h: h, H: mix(h, [255, 255, 255], 0.22), k: mul(h, 0.78), b: c.brow ? hex(c.brow) : mul(h, 0.85),
    P: hex(c.eye), w: [0xf2, 0xec, 0xe0], W: [0xff, 0xff, 0xff],
    t: hex(c.tie), o: [0xff, 0xd0, 0x52],
  };
}

// ---------- head templates (art grid 32 x 27; rows 0-7 are hidden under the helmet) ----------
const TOP = [
  '................................',
  '..####################..........',
  '..#hhhhhhhhhhhhhhhhhhh#.........',
  '..#hhhhhhhhhhhhhhhhhhhh##.......',
  '..#hhhhhhhhhhhhhhhsssssss#......',
  '..#hhhhhhhhhhhhhsssssssssl#.....',
  '..#hhhhhhhhhhhhsssssssssll#.....',
  '..#hhhhhhhhhhhsssssssssssl#.....'];
const HEADS = {};
//  column ruler:   0         1         2         3
//                  01234567890123456789012345678901
HEADS.Player = [
  /* 8*/ '.##hhhhhhhhh##ssssssssssss#.....',
  /* 9*/ '.##hHhhhhh##ssssssbbbbbbss#.....',
  /*10*/ '.##hHhhhhh#sssssssssssssss#.....',
  /*11*/ '.##hh######ssssssssswPWssss#....',
  /*12*/ '.##hh#eLLL#ssssssssswPPssss##...',
  /*13*/ '.##hh#eLLL#sssssssssssssssssl#..',
  /*14*/ '.##hh#eLLL#ssssssssssssssslll#..',
  /*15*/ '..##h#eeee#ssssssssssssssssss#..',
  /*16*/ '..##h######sssssssssssssss###...',
  /*17*/ '..#s#hhh#sssssssssssssssss#.....',
  /*18*/ '...##h##ssssssssssssmsssss#.....',
  /*19*/ '...#s#sssssssssssssssmmmmm#.....',
  /*20*/ '....#sssssssssssssssssssss#.....',
  /*21*/ '....#ssssssssssssssssssss#......',
  /*22*/ '.....##sssssssssssssssss#.......',
  /*23*/ '.......#dddddddddddsssss#.......',
  /*24*/ '........##dddddddddddd##........',
  /*25*/ '..........############..........',
  /*26*/ '................................'];
HEADS.Worker_01 = [
  /* 8*/ '.##hhhhhhhhhhh#sssssssssss#.....',
  /* 9*/ '.#hHhhhhhhhh##ssssssbbbbss#.....',
  /*10*/ '.#hHhhhhhhh#sssssssPssssss#.....',
  /*11*/ '.#hHhhh####ssssssssswPWsss#.....',
  /*12*/ '.#hhhhh#eLL#sssssssswPPssss#....',
  /*13*/ '.#hhhhh#eLL#sssssssssssssssl#...',
  /*14*/ '.##hhhh#eee#ssssssccssssslll#...',
  /*15*/ '..#hhhh#####ssssssccssssssss#...',
  /*16*/ '..#hhhhh#ssssssssssssssss###....',
  /*17*/ '..#hkhh##ssssssssssssssss#......',
  /*18*/ '..#hhkh#.#sssssssssssmrrr#......',
  /*19*/ '..#khhh#.#ssssssssssssrrs#......',
  /*20*/ '..#hkhh#.#ssssssssssssss#.......',
  /*21*/ '..#hhkh#.#n#sssssssssss#........',
  /*22*/ '..#khhh#.#nn#sssssssss#.........',
  /*23*/ '..#hkhh#.#nnn##dddddd#..........',
  /*24*/ '..#tttt#.#nnnnn#######..........',
  /*25*/ '...#hh#..#nnnnnnnnnnn#..........',
  /*26*/ '....##...#nnnnnnnnnnn#..........'];
HEADS.Worker_02 = [
  /* 8*/ '.##hhhhhhhhh##ssssssssssss#.....',
  /* 9*/ '.##hHhhhhh##ssssssbbbbbbss#.....',
  /*10*/ '.##hHhhhhh#sssssssssssssss#.....',
  /*11*/ '.##hh######ssssssssswPWssss#....',
  /*12*/ '.##hh#eLLL#ssssssssswPPssss##...',
  /*13*/ '.##hh#eLLL#sssssfsssssssssssl#..',
  /*14*/ '.##hh#eLLL#ssssssfsfssssssllll#.'.slice(0, 26) + 'lll#..',
  /*15*/ '..##h#eeee#hsssssssssssssssss#..',
  /*16*/ '..##h######hhsssssssssssss###...',
  /*17*/ '..#s#hhh#hhhhhssssssshhhhh#.....',
  /*18*/ '...##h##hhhhhhhhssshhhhhhh#.....',
  /*19*/ '...#s#hhhhhhhhhhhhhhhmmmhh#.....',
  /*20*/ '....#hhhhhhhhhhhhhhhhhhhhh#.....',
  /*21*/ '....#hHhhhhhhhhhhhhhhhhhh#......',
  /*22*/ '.....##hhhhhhhhhhhhhhhhh#.......',
  /*23*/ '.......#hhhkhhhhkhhhhhhh#.......',
  /*24*/ '........##kkkkkkkkkkkk##........',
  /*25*/ '..........############..........',
  /*26*/ '................................'];
HEADS.Worker_03 = [
  /* 8*/ '##hhhhhhhhhhhh#sssssssssss#.....',
  /* 9*/ '#hhHhhhhHhhh##ssssssbbbbss#.....',
  /*10*/ '#hHhhhHhhhh#sssssssPssssss#.....',
  /*11*/ '#hhhhhhhhH#ssssssssswPWsss#.....',
  /*12*/ '.#hHhhhHhh#ssssssssswPPssss#....',
  /*13*/ '#hhhhhhhhh#ssssssssssssssssl#...',
  /*14*/ '#hHhhHhh###sssssccssssssslll#...',
  /*15*/ '#hhhhhh#eL#sssssccssssssssss#...',
  /*16*/ '.#hhHhh#oe#ssssssssssssss###....',
  /*17*/ '.##hhhh###sssssssssssssss#......',
  /*18*/ '..#hhHh#.#sssssssssssmrrr#......',
  /*19*/ '...####..#ssssssssssssrrs#......',
  /*20*/ '.........#ssssssssssssss#.......',
  /*21*/ '.........#n#sssssssssss#........',
  /*22*/ '.........#nn#sssssssss#.........',
  /*23*/ '.........#nnn##dddddd#..........',
  /*24*/ '.........#nnnnn#######..........',
  /*25*/ '.........#nnnnnnnnnnn#..........',
  /*26*/ '.........#nnnnnnnnnnn#..........'];
HEADS.Worker_04 = [
  /* 8*/ '.##hhhhhhhhhhhhhhhhhhhhhhh#.....',
  /* 9*/ '.#hhHHhhhhhhhhhhhhhhhhhshs#.....',
  /*10*/ '.#hhHHhhhhhhh#sssssPssssss#.....',
  /*11*/ '.#hhhhhhhhhhh#sssssswPWsss#.....',
  /*12*/ '.#hhhhhhhhhhh#sssssswPPssss#....',
  /*13*/ '.#hhhhhhhhhhh#sssssssssssssl#...',
  /*14*/ '.#hhhhhhhhhhh#ssssccsssssll#....',
  /*15*/ '.#hhhhhhhhhhhh#sssccsssssss#....',
  /*16*/ '.#hhhhhhhhhhhh#ssssssssss###....',
  /*17*/ '.#hhhhhhhhhhhhh#sssssssss#......',
  /*18*/ '..#hhhhhhhhhhhhh#ssssmrrr#......',
  /*19*/ '..#hhhhhhhhhhhh#ssssssrrs#......',
  /*20*/ '...###hhhhhhh##sssssssss#.......',
  /*21*/ '......########sssssssss#........',
  /*22*/ '.........#nnn#ssssssss#.........',
  /*23*/ '.........#nnnn##ddddd#..........',
  /*24*/ '.........#nnnnnn######..........',
  /*25*/ '.........#nnnnnnnnnnn#..........',
  /*26*/ '.........#nnnnnnnnnnn#..........'];
HEADS.Worker_05 = [
  /* 8*/ '.##hhhhhhhhh##ssssssssssss#.....',
  /* 9*/ '.##hHhhhhh##sssssbbbbbbbss#.....',
  /*10*/ '.##hHhhhhh#sssssssssssssss#.....',
  /*11*/ '.##hh######ssssssssswPWssss#....',
  /*12*/ '.##hh#eLLL#ssssssssswPPssss##...',
  /*13*/ '.##hh#eLLL#sssssssssdddsssssss#.',
  /*14*/ '.##hh#eLLL#sssssssssssssssllls#.',
  /*15*/ '..##h#eeee#sssssssssssssssslll##',
  /*16*/ '..##h######ssssssssssssssss###..',
  /*17*/ '..#s#hhh#sssssssssssbbbbbb#.....',
  /*18*/ '...##h##sssssssssssbbbbbbb#.....',
  /*19*/ '...#s#sssssssssssssbbmmmmb#.....',
  /*20*/ '....#sssssssssssssssssssss#.....',
  /*21*/ '....#ssssssssssssssssssss#......',
  /*22*/ '.....##sssssssssssssssss#.......',
  /*23*/ '.......#dddddddddddsssss#.......',
  /*24*/ '........##dddddddddddd##........',
  /*25*/ '..........############..........',
  /*26*/ '................................'];
HEADS.Worker_06 = [
  /* 8*/ '.##hhhhhhhhh##ssssssssssss#.....',
  /* 9*/ '.##hhhhhhh##ssssssbbbbbbss#.....',
  /*10*/ '.##hhhhhhh#sssssssssssssss#.....',
  /*11*/ '.##hh######ssssssssswPWssss#....',
  /*12*/ '.##hh#eLLL#ssssssssswPPssss##...',
  /*13*/ '.##hh#eLLL#sssssssssssssssssl#..',
  /*14*/ '.##hh#eLLL#ssssssssssssssslll#..',
  /*15*/ '..##h#eeee#ssssssssssssssssss#..',
  /*16*/ '..##h######sssssssssssssss###...',
  /*17*/ '..#s#hhh#ssssssssssssshhhh#.....',
  /*18*/ '...##h##hssssssssssssshsss#.....',
  /*19*/ '...#s#shhhsssssssssssshmmm#.....',
  /*20*/ '....#sshhhhhsssssssshhhhhh#.....',
  /*21*/ '....#ssshhhhhhhhhhhhhhhhh#......',
  /*22*/ '.....##sshhhhhhhhhhhhhhh#.......',
  /*23*/ '.......#sshhhhhhhhhhhhhh#.......',
  /*24*/ '........##hhhhhhhhhhhh##........',
  /*25*/ '..........############..........',
  /*26*/ '................................'];

// ---------- portrait templates (art grid 40 x 48) ----------
// Entries are [row, startCol, string]. Rows 17-31 (the face) are cleared first and fully redrawn;
// helmet (rows 0-16) and clothes (rows 32+) come from the original portrait unless an entry draws over them.
const PORTRAITS = {};
const MAN = [
  [17, 10, '#hh#sssssssssssss#hh#'],
  [18, 10, '#hh#sssssssssssss#hh#'],
  [19, 10, '###sbbbbsssssbbbbs###'],
  [20, 8, '####sssssssssssssssss####'],
  [21, 8, '#dd#ssPPWsssssssPPWss#dd#'],
  [22, 8, '#dd#ssPPPssddsssPPPss#dd#'],
  [23, 8, '#dd#ssPPPssddsssPPPss#dd#'],
  [24, 8, '#dd#sssssssddssssssss#dd#'],
  [25, 8, '####sssssssddssssssss####'],
  [26, 11, '#sssssssssssssssss#'],
  [27, 11, '#ssssmsssssssmssss#'],
  [28, 12, '#ssssmmmmmmmssss#'],
  [29, 12, '#sssssssssssssss#'],
  [30, 13, '##ssssssssssss#'],
  [31, 15, '#sssssssss##'],
];
const WOMAN_LOW = [
  [26, 11, '#sccsssssssssssccs#'],
  [27, 11, '#sssssmsssssmsssss#'],
  [28, 12, '#sssssrrrrrsssss#'],
  [29, 13, '#sssssssssssss#'],
  [30, 14, '#sssssssssss#'],
  [31, 15, '#sssssssss#'],
];
const WOMAN_EYES = [
  [21, 12, 'sPPPWsssssssPPWPs'],
  [22, 12, 'ssPPPsssssssPPPss'],
  [23, 12, 'ssPPPssddsssPPPss'],
  [24, 12, 'sssssssddssssssss'],
  [25, 12, 'sssssssssssssssss'],
];
PORTRAITS.Player = [...MAN];
PORTRAITS.Worker_01 = [
  [17, 10, '#hhhhhhhsssshhhhhhhh#'],
  [18, 10, '#hhhhhsssssssshhhhhh#'],
  [19, 10, '#hhsbbbsssssssbbbshh#'],
  [20, 8, '####sssssssssssssssss####'],
  [21, 8, '#dd#'], [21, 29, '#dd#'], [22, 8, '#dd#'], [22, 29, '#dd#'], [23, 8, '#dd#'], [23, 29, '#dd#'], [24, 8, '#dd#'], [24, 29, '#dd#'],
  [25, 8, '####'], [25, 29, '####'],
  ...WOMAN_EYES, ...WOMAN_LOW,
  // braid over the shoulder
  [26, 29, '#hh#'], [27, 29, '#kh#'], [28, 29, '#hk#'], [29, 29, '#kh#'], [30, 29, '#hk#'], [31, 29, '#kh#'], [32, 29, '#hk#'],
  [33, 29, '#kh#'], [34, 29, '#hk#'], [35, 29, '#tt#'], [36, 29, '#hh#'], [37, 30, '##'],
];
PORTRAITS.Worker_02 = [...MAN,
  [24, 12, 'sfsfsssddssssfsfs'],
  [26, 11, '#hsssssssssssssssh#'],
  [27, 11, '#hhsshhhhhhhhhsshh#'],
  [28, 12, '#hhhhmmmmmmmhhhh#'],
  [29, 12, '#hhhhhhhhhhhhhhh#'],
  [30, 13, '##hhhhhhhhhhhh#'],
  [31, 15, '#kkkkkkkkk##'],
];
PORTRAITS.Worker_03 = [
  [17, 8, '#hhhhhhssssssssssshhhhhh#'],
  [18, 7, '#hhHhhhssssssssssssshhhHhh#'],
  [19, 7, '#hhhhhsbbbsssssssbbbshhhhh#'],
  [20, 6, '#hHhhhssssssssssssssssshhHhh#'],
  [21, 6, '#hhhhh'], [21, 29, 'hhhhh#'],
  [22, 7, '#hhHh'], [22, 29, 'hHhh#'],
  [23, 6, '#hhhhh'], [23, 29, 'hhhhh#'],
  [24, 6, '#hHhhh'], [24, 29, 'hhhHh#'],
  [25, 7, '#hhhh'], [25, 29, 'hhhh#'],
  [26, 8, '#hh'], [26, 30, 'hh#'],
  [27, 9, '#o'], [27, 30, 'o#'],
  [28, 9, '##'], [28, 30, '##'],
  ...WOMAN_EYES, ...WOMAN_LOW,
];
PORTRAITS.Worker_04 = [
  [17, 9, '#hhhhhhhhhhhhhhhhhhhhh#'],
  [18, 9, '#hhHhhhhhhhhhhhhhhhhhh#'],
  [19, 9, '#hhHhhhhshhhhhhshhhhhh#'],
  [20, 8, '#hhhsssssssssssssssssshhh#'],
  [21, 8, '#hhh'], [21, 29, 'hhh#'], [22, 8, '#hhh'], [22, 29, 'hhh#'], [23, 8, '#hhh'], [23, 29, 'hhh#'], [24, 8, '#hhh'], [24, 29, 'hhh#'],
  [25, 8, '#hhh'], [25, 29, 'hhh#'], [26, 8, '#hh'], [26, 30, 'hh#'], [27, 8, '#hh'], [27, 30, 'hh#'], [28, 8, '#hhh'], [28, 29, 'hhh#'],
  [29, 9, '###'], [29, 29, '###'],
  ...WOMAN_EYES, ...WOMAN_LOW,
];
PORTRAITS.Worker_05 = [...MAN,
  [19, 10, '###bbbbbsssssbbbbb###'],
  [26, 11, '#ssssbbbbbbbbbssss#'],
  [27, 11, '#sssbbbbbbbbbbbsss#'],
  [28, 12, '#ssbbsmmmmmsbbss#'],
];
PORTRAITS.Worker_06 = [...MAN,
  [26, 11, '#hsssssssssssssssh#'],
  [27, 11, '#hhssshhhhhhhssshh#'],
  [28, 12, '#hhhhhdddddhhhhh#'],
  [29, 12, '#hhhhhhhhhhhhhhh#'],
  [30, 13, '##hhhhhhhhhhhh#'],
  [31, 15, '#hhhhhhhhh##'],
];

// ---------- torso templates (art grid 26 x 27, the character faces right) ----------
// Men keep the original boxy torso. Women get their own: narrower shoulders, a bust line, a waist and the hem flaring
// over the hips. Same canvas and pivot as the original, so the rig (arm, neck and backpack joints) is untouched.
// Symbols: a jacket, b highlight, c seam, d/e backpack strap, f shade, g hem, h hem shadow (colours are sampled from
// the character's original Torso.png, so every worker keeps their own jacket colour).
const WOMEN = ['Worker_01', 'Worker_03', 'Worker_04'];
const TORSO_SAMPLES = { a: [6, 2], b: [5, 3], c: [13, 4], d: [4, 5], e: [5, 5], f: [17, 10], g: [5, 20], h: [5, 23] };
const TORSO_F = [
  /* 0*/ '..........................',
  /* 1*/ '.......###########........',
  /* 2*/ '......#aaaaaaaaaaa#.......',
  /* 3*/ '......bbbbbaaaaaaaa#......',
  /* 4*/ '.....#bbbbbaaccaaaaa#.....',
  /* 5*/ '....#deebbbaaccaaaaaa#....',
  /* 6*/ '...#adeebbbaaccaaaaaaa#...',
  /* 7*/ '...#adeebbbaaccaaaaaaaa#..',
  /* 8*/ '...#adeebbbaaccaaaaaabba#.',
  /* 9*/ '...#adeebbbaaccaaaaaabba#.',
  /*10*/ '...#adeebbbaaccaaaaaaaaa#.',
  /*11*/ '...#adeebbbaaccaaaaaaaaf#.',
  /*12*/ '...#adddbbbaaccaaaaaafff#.',
  /*13*/ '....#dddbbbaaccaaaaaaf##..',
  /*14*/ '....#dddbbbaaccaaaaaa#....',
  /*15*/ '.....#ddbbbaaccaaaaaa#....',
  /*16*/ '.....#ddbbbaaccaaaaaa#....',
  /*17*/ '....#dddbbbaaccaaaaaa#....',
  /*18*/ '....#dddbbbaaccaaaaaaa#...',
  /*19*/ '...#adddbbbaaccaaaaaaaa#..',
  /*20*/ '..#aggggggggggggggggggg#..',
  /*21*/ '..#gggggggggggggggggggg#..',
  /*22*/ '..#gggggggggggggggggggg...',
  /*23*/ '...hhhhhhhhhhhhhhhhhhhh...',
  /*24*/ '...hhhhhhhhhhhhhhhhhhhh...',
  /*25*/ '....##################....',
  /*26*/ '..........................'];
// Slimmer near arm for women (upper arm 15 x 21, pivot at art px 6,4; forearm 14 x 19, pivot 6,3). Their shoulder joint
// also sits 3 art px further back (CharacterRig.json + prefabs), so the chest shows in front of the hanging arm.
const UPPER_ARM_SAMPLES = { a: [2, 2], b: [3, 4], c: [5, 13] };
const UPPER_ARM_F = [
  /* 0*/ '...............',
  /* 1*/ '..#######......',
  /* 2*/ '..#aaaaaa#.....',
  /* 3*/ '..#aaaaaaa#....',
  /* 4*/ '..#abbaaaa#....',
  /* 5*/ '..#abbaaaa#....',
  /* 6*/ '..#abbaaaa#....',
  /* 7*/ '..#abbaaaa#....',
  /* 8*/ '..#abbaaaa#....',
  /* 9*/ '..#abbaaaaa#...',
  /*10*/ '..#abbaaaaa#...',
  /*11*/ '..#abbaaaaa#...',
  /*12*/ '...#abaaaaa#...',
  /*13*/ '...#acccccc#...',
  /*14*/ '...#acccccc#...',
  /*15*/ '...#acccccc#...',
  /*16*/ '....#aaaaaa#...',
  /*17*/ '....#aaaa###...',
  /*18*/ '.....#a###.....',
  /*19*/ '.....###.......',
  /*20*/ '...............'];
const FOREARM_SAMPLES = { a: [3, 2], b: [3, 4], c: [5, 12] };
const FOREARM_F = [
  /* 0*/ '..............',
  /* 1*/ '...#######....',
  /* 2*/ '...#aaaaa#....',
  /* 3*/ '...#aaaaa#....',
  /* 4*/ '...#baaaa#....',
  /* 5*/ '...#baaaaa#...',
  /* 6*/ '..#abaaaaa#...',
  /* 7*/ '..#abaaaaa#...',
  /* 8*/ '..#abaaaaa#...',
  /* 9*/ '..#abaaaaa#...',
  /*10*/ '..#abaaaaa#...',
  /*11*/ '...#baaaaa#...',
  /*12*/ '...#accccc#...',
  /*13*/ '....#ccccc#...',
  /*14*/ '....#ccccc#...',
  /*15*/ '....#aaaa##...',
  /*16*/ '....#aa###....',
  /*17*/ '.....##.......',
  /*18*/ '..............'];
// Draws a template with the colours sampled (art px) from a source sprite of the same size.
function drawFrom(name, rows, samples, src) {
  const pal = { '#': OUTLINE }, img = newImg(src.w, src.h);
  for (const [k, [x, y]] of Object.entries(samples)) { const o = (y * 2 * src.w + x * 2) * 4; if (!src.d[o + 3]) throw new Error(name + ': sample ' + k + ' is empty'); pal[k] = [src.d[o], src.d[o + 1], src.d[o + 2]]; }
  if (rows.length * 2 !== src.h) throw new Error(name + ' rows ' + rows.length);
  rows.forEach((r, y) => {
    if (r.length * 2 !== src.w) throw new Error(`${name} row ${y} has ${r.length} chars`);
    [...r].forEach((ch, x) => { if (ch === '.') return; if (!pal[ch]) throw new Error(name + ': unknown symbol ' + ch); put(img, x, y, pal[ch]); });
  });
  return img;
}

// ---------- drawing ----------
function put(img, ax, ay, c) { // one art pixel = 2x2 real pixels; c = null clears
  for (let dy = 0; dy < 2; dy++) for (let dx = 0; dx < 2; dx++) {
    const x = ax * 2 + dx, y = ay * 2 + dy; if (x < 0 || y < 0 || x >= img.w || y >= img.h) continue; const o = (y * img.w + x) * 4;
    if (c) { img.d[o] = c[0]; img.d[o + 1] = c[1]; img.d[o + 2] = c[2]; img.d[o + 3] = 255; } else { img.d[o] = img.d[o + 1] = img.d[o + 2] = img.d[o + 3] = 0; }
  }
}
function drawHead(id) {
  const rows = [...TOP, ...HEADS[id]], pal = palette(CHARS[id]), img = newImg(64, 54);
  if (rows.length !== 27) throw new Error(id + ' head rows ' + rows.length);
  rows.forEach((r, y) => {
    if (r.length !== 32) throw new Error(`${id} head row ${y} has ${r.length} chars: ${r}`);
    [...r].forEach((ch, x) => { if (ch === '.') return; if (!pal[ch]) throw new Error(`${id} head: unknown symbol ${ch}`); put(img, x, y, pal[ch]); });
  });
  return img;
}
function origSkin(id) { // base skin colour of the original variant = most frequent non-outline colour in its Head
  const im = readPNG(path.join(ORIG, 'Characters', id, 'Head.png')), m = {};
  for (let i = 0; i < im.w * im.h; i++) { if (!im.d[i * 4 + 3]) continue; const k = im.d.subarray(i * 4, i * 4 + 3).toString('hex'); if (k === '262b2e') continue; m[k] = (m[k] || 0) + 1; }
  return hex(Object.entries(m).sort((a, b) => b[1] - a[1])[0][0]);
}
function recolourSkin(im, from, to, keep) { // scale every non-kept colour by to/from (preserves the original shading steps)
  const out = { w: im.w, h: im.h, d: Buffer.from(im.d) };
  for (let i = 0; i < im.w * im.h; i++) {
    const o = i * 4; if (!out.d[o + 3]) continue; const k = out.d.subarray(o, o + 3).toString('hex'); if (keep.includes(k)) continue;
    for (let c = 0; c < 3; c++) out.d[o + c] = Math.max(0, Math.min(255, Math.round(out.d[o + c] * to[c] / from[c])));
  }
  return out;
}
function drawPortrait(id) {
  const im = readPNG(path.join(ORIG, 'Portraits', id + '.png')), pal = palette(CHARS[id]);
  const out = { w: im.w, h: im.h, d: Buffer.from(im.d) };
  // neck skin visible inside the collar (original colour sampled at art px 18,33)
  const o0 = (33 * 2 * im.w + 18 * 2) * 4, neck = im.d.subarray(o0, o0 + 3).toString('hex');
  for (let y = 32 * 2; y < im.h; y++) for (let x = 0; x < im.w; x++) {
    const o = (y * im.w + x) * 4;
    if (out.d[o + 3] && out.d.subarray(o, o + 3).toString('hex') === neck) { const c = pal.D; out.d[o] = c[0]; out.d[o + 1] = c[1]; out.d[o + 2] = c[2]; }
  }
  for (let y = 17; y < 32; y++) for (let x = 0; x < 40; x++) put(out, x, y, null);
  for (const [row, col, str] of PORTRAITS[id]) [...str].forEach((ch, i) => {
    if (ch === ' ') return; if (ch === '.') { put(out, col + i, row, null); return; }
    if (!pal[ch]) throw new Error(`${id} portrait: unknown symbol ${ch}`); put(out, col + i, row, pal[ch]);
  });
  return out;
}

// ---------- rig composition (for IdleReference + previews) ----------
const RIG = JSON.parse(fs.readFileSync(path.join(ART, 'CharacterRig.json'), 'utf8'));
function pivotOf(metaFile) { const m = /spritePivot: \{x: ([\d.eE+-]+), y: ([\d.eE+-]+)\}/.exec(fs.readFileSync(metaFile, 'utf8')); return [parseFloat(m[1]), parseFloat(m[2])]; }
function compose(id, getSprite) {
  const v = RIG.variants.find(v => v.id === id), ref = newImg(200, 200), pos = { Root: [0, 0] };
  const rp = pivotOf(path.join(ART, v.idleReference + '.meta')), rx = Math.round(rp[0] * 200), ry = Math.round(rp[1] * 200);
  const byName = Object.fromEntries(v.nodes.map(n => [n.name, n]));
  const world = n => { if (pos[n]) return pos[n]; const nd = byName[n], p = world(nd.parent); return pos[n] = [p[0] + nd.localPositionPixelsUnity[0], p[1] + nd.localPositionPixelsUnity[1]]; };
  for (const n of [...v.nodes].sort((a, b) => a.sortingOrder - b.sortingOrder)) {
    const part = path.basename(n.sprite, '.png'), im = getSprite(part), pv = pivotOf(path.join(ART, n.sprite + '.meta')), w = world(n.name);
    const left = rx + w[0] - Math.round(pv[0] * im.w), bottom = ry + w[1] - Math.round(pv[1] * im.h); // Unity y is up
    blit(ref, im, left, 200 - (bottom + im.h));
  }
  return ref;
}

// ---------- main ----------
const SKIN_PARTS = ['Neck', 'NearForearm', 'FarForearm'];   // sprites with bare skin (hands are gloves)
const KEEP = ['262b2e', '4a5155'];                          // outline + glove cuff
const outputs = {};
for (const id of Object.keys(CHARS)) {
  const parts = {}, from = origSkin(id), to = hex(CHARS[id].skin);
  for (const p of SKIN_PARTS) parts[p] = recolourSkin(readPNG(path.join(ORIG, 'Characters', id, p + '.png')), from, to, KEEP);
  // 'n' in head templates = exact neck colour, so hair-side neck pixels drawn in the head blend into Neck.png
  { const nk = parts.Neck, o = ((nk.h >> 1) * nk.w + (nk.w >> 1)) * 4; CHARS[id].neck = [nk.d[o], nk.d[o + 1], nk.d[o + 2]]; }
  parts.Head = drawHead(id);
  if (WOMEN.includes(id)) {
    const orig = p => readPNG(path.join(ORIG, 'Characters', id, p + '.png'));
    parts.Torso = drawFrom('torso', TORSO_F, TORSO_SAMPLES, orig('Torso'));
    parts.NearUpperArm = drawFrom('upper arm', UPPER_ARM_F, UPPER_ARM_SAMPLES, orig('NearUpperArm'));
    parts.NearForearm = drawFrom('forearm', FOREARM_F, FOREARM_SAMPLES, parts.NearForearm);
  }
  const get = p => parts[p] || readPNG(path.join(ORIG, 'Characters', id, p + '.png'));
  parts.IdleReference = compose(id, get);
  outputs[id] = { parts, portrait: drawPortrait(id) };
  if (!DRY) {
    for (const [p, im] of Object.entries(parts)) writePNG(path.join(ART, 'Characters', id, p + '.png'), im);
    writePNG(path.join(ART, 'Portraits', id + '.png'), outputs[id].portrait);
  }
}

// previews
const ids = Object.keys(CHARS), BG = [150, 150, 160];
function sheet(imgs, k, name) {
  const cw = Math.max(...imgs.map(i => i.w)) + 4, h = Math.max(...imgs.map(i => i.h)) + 4, s = fill(newImg(cw * imgs.length, h), ...BG);
  imgs.forEach((im, i) => blit(s, im, i * cw + 2, 2)); writePNG(path.join(PREV, name + '.png'), scale(s, k));
}
function crop(im, x, y, w, h) { const o = newImg(w, h); for (let j = 0; j < h; j++) im.d.copy(o.d, j * w * 4, ((y + j) * im.w + x) * 4, ((y + j) * im.w + x + w) * 4); return o; }
sheet(ids.map(id => outputs[id].parts.IdleReference), 3, 'new_idle');
const hc = ids.map(id => crop(outputs[id].parts.IdleReference, 56, 0, 84, 84));
sheet(hc.slice(0, 4), 6, 'new_heads_a'); sheet(hc.slice(3), 6, 'new_heads_b');
sheet(ids.map(id => outputs[id].parts.Head), 4, 'new_headsprites');
// torsos alone (the near arm hangs in front of the chest in the idle pose) and the body without the near arm
sheet(ids.map(id => outputs[id].parts.Torso || readPNG(path.join(ORIG, 'Characters', id, 'Torso.png'))), 6, 'new_torsos');
sheet(ids.map(id => crop(outputs[id].parts.IdleReference, 40, 60, 110, 90)), 5, 'new_body');
const NEAR_ARM = ['NearUpperArm', 'NearForearm', 'NearHand', 'Pickaxe'], blank = newImg(2, 2);
sheet(ids.map(id => crop(compose(id, p => NEAR_ARM.includes(p) ? blank : (outputs[id].parts[p] || readPNG(path.join(ORIG, 'Characters', id, p + '.png')))), 40, 60, 110, 90)), 5, 'new_body_noarm');
sheet(ids.slice(0, 4).map(id => outputs[id].portrait), 5, 'new_portraits_a'); sheet(ids.slice(3).map(id => outputs[id].portrait), 5, 'new_portraits_b');

// sanity: composing the untouched originals must reproduce the original IdleReference
let diff = 0; const oc = compose('Player', p => readPNG(path.join(ORIG, 'Characters', 'Player', p + '.png'))), orf = readPNG(path.join(ORIG, 'Characters', 'Player', 'IdleReference.png'));
for (let i = 0; i < oc.d.length; i++) if (oc.d[i] !== orf.d[i]) diff++;
console.log((DRY ? 'dry run (previews only)' : 'wrote Art/Characters + Art/Portraits') + '; composer check vs original IdleReference: ' + diff + ' differing bytes');
