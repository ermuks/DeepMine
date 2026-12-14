// node Validation/ClearMine/preview.cjs [--quiet-ui | --foley-ui]
// Same contacts on the same timeline. Apply each build's in-game cue gains.
const fs = require('node:fs');
const path = require('node:path');
const rate = 32000;
const actions = [
    [.14, 'step_1', .29], [.49, 'step_3', .29], [.84, 'step_2', .29],
    [1.17, 'swing_1', .37], [1.56, 'earth_1', .76],
    [2.20, 'swing_2', .37], [2.59, 'stone_2', .76],
    [3.20, 'swing_3', .37], [3.54, 'ore_3', .76], [3.54, 'collect_1', .26],
    [4.34, 'swing_2', .37], [4.68, 'blocked_1', .46],
    [5.32, 'swing_3', .37], [5.50, 'stone_4', .76],
    [5.62, 'swing_1', .37], [5.80, 'ore_2', .76],
    [6.45, 'sale_1', .55], [7.45, 'click_2', .42], [7.93, 'upgrade', .57],
];
const ui = [
    [.15,'open',.57],[.63,'click_1',.42],[.93,'click_2',.42],[1.28,'click_3',.42],
    [1.76,'toggle_1',.57],[2.22,'toggle_2',.57],[2.79,'back',.57],[3.35,'reject',.35],
    [3.98,'paper_1',.57],[4.56,'hire',.57],[5.46,'upgrade',.57],[6.59,'sale_1',.55],
    [7.87,'return',.64]
];
const gains={step:.22,swing:.23,earth:.49,stone:.59,ore:.59,open:.33,back:.33,click:.25,toggle:.27,reject:.29,paper:.28,
    hire:.43,upgrade:.43,sale:.43,return:.39};

// Apply the 32 kHz K-weighting filters to the meter only. Compare ungated
// energy since both excerpts have exactly the same timing, including gaps.
function meter(pcm) {
    const a = pcm.slice();
    function biquad(b0, b1, b2, a1, a2) {
        let u = 0, v = 0;
        for (let i = 0; i < a.length; i++) {
            const x = a[i], y = b0*x + u;
            u = b1*x - a1*y + v;
            v = b2*x - a2*y;
            a[i] = y;
        }
    }
    biquad(1.5111778996, -2.4648894134, 1.0416332735, -1.5390450963, .6269668560);
    biquad(1, -2, 1, -1.9850896690, .9851453207);
    return Math.sqrt(a.reduce((sum, x) => sum + x*x, 0) / a.length);
}

function render(name, root, cues, current) {
    const pcm = new Float64Array(9 * rate);
    let header;
    for (const [time, cue, oldGain] of cues) {
        const gain=current ? (gains[cue.split('_')[0]] ?? oldGain) : oldGain;
        const wav = fs.readFileSync(path.resolve(__dirname, '../..', root, cue + '.wav'));
        if (wav.toString('ascii', 8, 16) !== 'WAVEfmt ' || wav.readUInt16LE(20) !== 1 ||
            wav.readUInt16LE(22) !== 1 || wav.readUInt32LE(24) !== rate || wav.readUInt16LE(34) !== 16 ||
            wav.toString('ascii', 36, 40) !== 'data' || wav.readUInt32LE(40) !== wav.length - 44)
            throw Error('Expected mono 32 kHz PCM16 from foley.cjs: ' + cue);
        header ??= wav.subarray(0, 44);
        let index = Math.round(time * rate);
        if (index + (wav.length - 44)/2 > pcm.length) throw Error('Tail too long: ' + cue);
        for (let j = 44; j < wav.length; j += 2)
            pcm[index++] += wav.readInt16LE(j) * gain / 32768;
    }
    const peak = pcm.reduce((p, x) => Math.max(p, Math.abs(x)), 0);
    if (!peak) throw Error('Empty reel: ' + name);
    return { name, pcm, header, peak, level: meter(pcm) };
}

const quietUI=process.argv.includes('--quiet-ui');
const foleyUI=process.argv.includes('--foley-ui');
const clearBank='Backups/Before-QuietUI-9c36/MineSound';
const quietBank='Backups/Before-FoleyUI-9c36/MineSound';
const output=foleyUI?path.resolve(__dirname,'../FoleyUI'):quietUI?path.resolve(__dirname,'../QuietUI'):__dirname;
const repeated=[
    [.18,'click_1'],[.57,'click_2'],[.96,'click_3'],
    ...[1,3,2,1,2,3].map((k,i)=>[1.5+i*.125,'click_'+k]),
    [2.75,'toggle_1'],[3.09,'toggle_2'],[3.6,'open'],[4.1,'paper_2'],[4.53,'back'],
    [5,'depart',.41],[5.65,'collect_1',.26],[6.15,'collect_2',.26],[6.65,'collect_3',.26],
    [7.3,'sale_2'],[8,'return']
];
const sets=foleyUI?[['-ui',ui],['-rapid',repeated]]:quietUI?[['-ui',ui]]:[['',actions],['-ui',ui]];
for (const [suffix,cues] of sets) {
const reels = foleyUI || quietUI ? [
    render('before'+suffix, foleyUI?quietBank:clearBank, cues, true),
    render('after'+suffix, foleyUI?'Assets/DeepMinePrototype/Resources/MineSound':quietBank, cues, true),
] : [
    render('before'+suffix, 'Backups/Before-ClearMine-c36/MineSound', cues, false),
    render('after'+suffix, clearBank, cues, true),
];
// Leave at least 2 dB of headroom without compressing any individual sound.
const target = Math.min(...reels.map(r => 10**(-2/20) * r.level / r.peak));
const db = x => (20 * Math.log10(x)).toFixed(2);
for (const {name, pcm, header, peak, level} of reels) {
    const gain = target / level;
    const out = Buffer.alloc(44 + 2 * pcm.length);
    header.copy(out);
    out.writeUInt32LE(out.length - 8, 4);
    out.writeUInt32LE(out.length - 44, 40);
    pcm.forEach((x, i) => out.writeInt16LE(Math.round(x * gain * 32767), 44 + 2*i));
    fs.writeFileSync(path.join(output, name + '.wav'), out);
    console.log(name, 'K-weighted RMS', db(level * gain), 'dBFS, peak', db(peak * gain), 'dBFS');
}
}
