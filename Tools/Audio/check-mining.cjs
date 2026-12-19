// node Tools/Audio/check-mining.cjs <before> [after] [after-live] [--check] [--legacy]
// Inputs: PCM16 bank folders, single WAV files, or game.wav + events.csv folders.
// A third path pairs the new WAV bank with a separately recorded listener mix.
// This reads the exported samples as-is, including both channels of stereo captures.
const fs = require('node:fs');
const path = require('node:path');
const db = ratio => 10 * Math.log10(Math.max(1e-14, ratio));

function wav(file) {
    const a = fs.readFileSync(file);
    if (a.toString('ascii',0,4) !== 'RIFF' || a.readUInt16LE(20) !== 1 ||
        a.readUInt16LE(34) !== 16 || a.toString('ascii',36,40) !== 'data' ||
        a.readUInt32LE(40) !== a.length-44) throw Error('Expected PCM16: ' + file);
    const data = new Int16Array(a.buffer, a.byteOffset+44, (a.length-44)/2);
    const rate = a.readUInt32LE(24), channels = a.readUInt16LE(22);
    return { data, rate, channels };
}

// Radix-2 FFT, in place. No amplitude calibration needed for power ratios.
function fft(r,i) {
    const n=r.length;
    for (let x=1,j=0;x<n;x++) {
        let b=n>>1;
        while (j&b) { j^=b; b>>=1; }
        j^=b;
        if (x<j) { const t=r[x]; r[x]=r[j]; r[j]=t; }
    }
    for (let m=1;m<n;m*=2) {
        const c=Math.cos(Math.PI/m),s=-Math.sin(Math.PI/m);
        for (let j=0;j<n;j+=2*m) {
            let u=1,v=0;
            for (let a=j;a<j+m;a++) {
                const b=a+m, re=u*r[b]-v*i[b], im=v*r[b]+u*i[b];
                r[b]=r[a]-re; i[b]=i[a]-im; r[a]+=re; i[a]+=im;
                const next=u*c-v*s; v=v*c+u*s; u=next;
            }
        }
    }
}

function measure({data,rate,channels},start=0,end=data.length/channels/rate) {
    // Hann 32 ms, hop 8 ms, zero pad to the next power of 2. Pad the edges too,
    // so the impact transient contributes as much as the tail.
    const hop=Math.round(rate*.008), length=4*hop;
    const n=2**Math.ceil(Math.log2(length)), hz=rate/n;
    const w=Float64Array.from({length},(_,k)=>.5-.5*Math.cos(2*Math.PI*k/length));
    const re=new Float64Array(n), im=new Float64Array(n), sum=new Float64Array(n/2+2);
    const history=Array.from({length:4},()=>new Float64Array(n/2+1));
    const first=Math.round(start*rate), last=Math.min(Math.round(end*rate),data.length/channels);
    let total=0, bass=0, high=0, treble=0, loudest=0, ring=0, frequency=0;
    for (let t=first-3*hop,frame=0;t<last;t+=hop,frame++) {
        sum.fill(0);
        for (let ch=0;ch<channels;ch++) {
            re.fill(0); im.fill(0);
            for(let j=Math.max(0,first-t);j<Math.min(length,last-t);j++)
                re[j]=w[j]*data[(j+t)*channels+ch];
            fft(re,im);
            for(let b=0;b<=n/2;b++) sum[b+1]+=(re[b]**2+im[b]**2)*(b===0||b===n/2 ? .5 : 1);
        }
        for(let b=1;b<sum.length;b++)sum[b]+=sum[b-1];
        const power=sum.at(-1);
        total+=power; bass+=sum[Math.ceil(250/hz)];
        high+=power-sum[Math.ceil(2500/hz)]; treble+=power-sum[Math.ceil(5000/hz)];
        loudest=Math.max(loudest,power);
        // Flag stationary narrow bands, not ordinary broadband transients. A ~100 Hz
        // slice must carry >=55% of its local ~600 Hz band for four consecutive hops.
        const narrow=Math.floor(50/hz), wide=Math.round(300/hz);
        for(let b=Math.ceil(1000/hz);b<=n/2-wide;b++) {
            const local=sum[b+wide+1]-sum[b-wide], core=sum[b+narrow+1]-sum[b-narrow];
            history[frame%4][b]=core>=.55*local?core:0;
            const persistent=Math.min(history[0][b],history[1][b],history[2][b],history[3][b]);
            if(persistent>ring){ring=persistent;frequency=Math.round(b*hz);}
        }
    }
    if (!(total>0)) throw Error('Silent or empty interval: '+start+'..'+end);
    return {bass:bass/total,high:high/total,treble:treble/total,ring:ring/loudest,frequency};
}

const groups=['earth','sand','softrock','stone','ore','blocked','collect','full','swing','step','rung','land',
    'blast','clear','sale','cave','reject','throw','tired','surface','rain',
    'click','hover','toggle','open','back','paper','hire','upgrade','depart','return'];
function inspect(dir,live=dir) {
    if (fs.statSync(dir).isFile()) return {sample:[measure(wav(dir))]};
    const result={},bank={};
    for (const file of fs.readdirSync(dir).sort()) {
        const group=file.replace(/(_\d+)?\.wav$/,'');
        if (!file.endsWith('.wav') || !groups.includes(group)) continue;
        const clip=wav(path.join(dir,file));
        (bank[group]??=[]).push(clip);
        (result[group]??=[]).push(measure(clip));
    }
    // Fixed stress cases at the original gains, simultaneous at nominal pitch.
    // Compare identical conditions even when in-game volume or timing changes.
    function overlap(name, hits, alerts, gain) {
        for (const a of hits||[]) for (const b of alerts||[]) {
            if(a.rate!==b.rate||a.channels!==1||b.channels!==1) throw Error('Expected mono one-shots at the same rate');
            const data=Float64Array.from({length:Math.max(a.data.length,b.data.length)},
                (_,i)=>.84*(a.data[i]||0)+gain*(b.data[i]||0));
            (result[name]??=[]).push(measure({...a,data}));
        }
    }
    overlap('ore+pickup',bank.ore,bank.collect,.51);
    overlap('blocked+full',bank.blocked,bank.full,.69);
    if (fs.existsSync(path.join(live,'game.wav'))) {
        const game=wav(path.join(live,'game.wav'));
        const marks=fs.readFileSync(path.join(live,'events.csv'),'utf8').trim().split(/\r?\n/).slice(1).map(row=>row.split(','));
        const at=(name,after=-1)=>Number(marks.find(e=>e[1]===name&&+e[0]>after)?.[0]);
        result['live-dig']=[measure(game,at('dig'),at('sale')-.07)];
        result['live-crew']=[measure(game,at('depart')+.5,at('return',at('depart'))-.07)];
        result['live-deep']=[measure(game,at('underground'),at('end'))];
    }
    if (!Object.keys(result).length) throw Error('No mining samples: '+dir);
    return result;
}

function line(clips) {
    if (!clips) return '';
    const mean=key=>db(clips.reduce((s,c)=>s+c[key],0)/clips.length).toFixed(1).padStart(6);
    const worst=clips.reduce((a,b)=>a.ring>=b.ring?a:b);
    const peak=worst.ring ? db(worst.ring).toFixed(1) : '-';
    const bass=clips.reduce((s,c)=>s+c.bass,0)/clips.length;
    return [(100*bass).toFixed(1).padStart(5)+'%',mean('high'),mean('treble'),peak.padStart(6),String(worst.frequency||'-').padStart(5)].join(' ');
}
module.exports = { measure };
if (require.main === module) {
const check=process.argv.includes('--check');
const legacy=process.argv.includes('--legacy');
const [before,after,live]=process.argv.slice(2).filter(arg=>arg!=='--check' && arg!=='--legacy');
if (!before) throw Error('Usage: node Tools/Audio/check-mining.cjs <before> [after] [after-live]');
const old=inspect(before),next=after?inspect(after,live):{};
console.log('Energy below 250 Hz (%) and above each cutoff (dB), equal weight per take. Ring = worst sustained narrow peak above 1 kHz relative to the loudest frame (dB).');
const header=' <250   2.5k+    5k+   Ring    Hz';
console.log('Group        '+header+(after?'    -> '+header:''));
for (const group of new Set([...Object.keys(old),...Object.keys(next)]))
    console.log(group.padEnd(13)+line(old[group]).padEnd(33)+(after?'    -> '+line(next[group]):''));

// Project regression limits for individual mining cues. Do not treat these as
// perceptual scores or apply a one-shot threshold to the mixed music track.
if (check) {
    const current=after?next:old;
    if(live && !current['live-dig']) throw Error('Missing listener capture: '+live);
    for (const group of [...groups,'ore+pickup','blocked+full']) {
        if(legacy && group==='hover')continue;
        if(!current[group]?.length) throw Error('Missing group: '+group);
        for(const [index,clip] of current[group].entries()) {
            // Keep a presence band for repeated impacts. Limit the very bright
            // edge separately so a muffled or silent attack cannot "win".
            const strike=['earth','sand','softrock','stone','ore','ore+pickup','blocked','step','swing'].includes(group);
            const high=db(clip.high), air=db(clip.treble), ring=db(clip.ring);
            // The earlier quiet bank used an upper limit of -22 dB at 5 kHz.
            // The clear bank needs a *floor* for pick and UI detail. Keep an
            // upper bound too, and reject a lingering whistle separately.
            const metal=group==='ore'||group==='ore+pickup';
            const contact=['earth','sand','softrock','stone','click','hover','toggle'].includes(group)||metal;
            const texture=['swing','throw','surface','rain','cave'].includes(group);
            const previous=(strike && (high < -22 || clip.bass>.45)) || high > -10 || air > -22 || ring > -21;
            const clear=(contact && (clip.bass>.45 || high < -16 || air < -20)) ||
                (strike && (high < -19 || air < -22 || clip.bass>.45)) ||
                high > (texture ? -1 : -4) || air > (texture ? -4 : -9) ||
                ring > (metal ? -16 : -21);
            if (legacy ? previous : clear) {
                console.error('Check '+group+' #'+(index+1)+': '+line([clip]));
                process.exitCode=1;
            }
        }
    }
}
}
