// Edward MacDowell, To a Wild Rose, Woodland Sketches Op.51 No.1.
// Schmidt No.47, plate P.L.J. 403 a, pp.2–3 (1896, renewal 1924).
// https://archive.org/details/woodlandsketches02macd/page/n5/mode/2up
// Two synchronized stems, rendered with single-note VSCO 2 CE samples (CC0).
const fs=require('node:fs'), path=require('node:path');
const {rate,buffer,pos,save,rand,room}=require('./foley.cjs');

// Bar, upper part and durations in eighths. 2/4 throughout.
// Leave out the octave ascent in bars 21–28 and thin the inner voices.
const a=[
    [[57,64,69],[73,76,76],[1,1,2]],
    [[57,62,64,68],[71,76,76],[1,1,2]],
    [[54,61,69],[73,76,78,81]],
    [[54,59,63,69],[78,73],[2,2]],
];
const answer=[
    [[52,56,62],[66,71,71],[1,1,2]],
    [[49,56,64],[73,68],[2,2]],
    [[52,56,62],[66,71,71],[1,1,2]],
    [[45,52,61],[69],[4]],
];
const theme=[...a,...answer];
const turn=[
    [[49,56,59,68],[76,75],[3,1]],
    [[49,56,64],[74,69,69],[1,1,2]],
    [[49,55,62],[73,71,69,71]],
    [[49,54,64],[73,76],[2,2]],
];
const score=[
    ...theme,
    ...a.slice(0,3),[a[3][0],[80,78],[2,2]],
    [[52,61,69],[81,78],[2,2]],[[49,56,64],[76,73],[2,2]],
    ...answer.slice(2),
    [[57,61,68],[76,71],[3,1]],[[54,57,62],[74,69,69],[1,1,2]],
    [[54,55,62],[73,71,69,71]],[[52,57,61,64],[73,76],[2,2]],
    ...theme,...turn,...turn,
    [[49,55,62],[73,71,69,71]],[[49,54,64],[73,76],[2,2]],
    [[63,66,69,73],[80],[4]],[[52,56,62],[64],[4]],
    [[45,52,61],[66,69],[1,9]],[[],[]],[[],[]],
];
const lengths=score.map((_,i)=>60/(71+2*Math.sin(i*.61))*
    ([7,15,19,27,35].includes(i)?1.16:i>=38?1.27:1));
const duration=lengths.reduce((s,x)=>s+x*2,0)+2.8;
const stereo=()=>[buffer(duration),buffer(duration)];
const keys=stereo(), mallet=stereo();

function instrument(name,roots) {
    return roots.map(root=>{
        const wav=fs.readFileSync(path.join(__dirname,'VSCO',name+'-'+root+'.wav'));
        return {root,data:new Int16Array(wav.buffer,wav.byteOffset+44,(wav.length-44)/2)};
    });
}
const piano=instrument('upright',[43,48,55,60,67,72,79]);
const bars=instrument('marimba',[65,72,79,83]);
function play(pair,midi,time,hold,gain,pan) {
    const bar=pair===mallet;
    const {root,data}=(bar?bars:piano).reduce((a,b)=>
        Math.abs(midi-a.root)<=Math.abs(midi-b.root)?a:b);
    const speed=44100/rate*2**((midi-root)/12);
    const start=pos(time), attack=pos(bar?.012:.008);
    const end=pos(hold), damper=Math.exp(-1/(rate*(bar?.14:.20)));
    const n=Math.min(Math.floor((data.length-1)/speed),end+pos(1.45),pair[0].length-start);
    let release=1,soft=0;
    for(let i=0;i<n;i++){
        const x=i*speed,j=Math.floor(x);
        const raw=data[j]+(data[j+1]-data[j])*(x-j);
        soft+=(raw-soft)*(bar?.34:.59);
        if(i>end)release*=damper;
        const s=soft/32768*gain*release*Math.min(1,i/attack);
        pair[0][start+i]+=s*Math.sqrt(1-pan);
        pair[1][start+i]+=s*Math.sqrt(pan);
    }
}

let time=.16;
for(const [i,[chord,melody,steps]] of score.entries()){
    const beat=lengths[i];
    const level=i>=38?.69:i>=36?.84:.90+.12*Math.sin((i%8)*.9);
    for(const [j,note] of chord.entries()){
        // Roll the printed voicing gently. Omit a few middle notes on each return.
        if(j===1 && chord.length>2 && (i<2 || (i>=20&&i<28)))continue;
        const delay=j*(i<8?.034:.058)+rand(0,.009);
        play(keys,note,time+delay,beat*(i===40?4.8:1.88)-delay,
            level*(j===0?.57:.39),.5+(note-58)*.011);
    }
    let offset=0;
    for(const [j,note] of melody.entries()){
        const length=(steps?.[j]??1)*beat*.5;
        // Hand the tune back to the keys for the second phrase and coda.
        const onKeys=(i>=8&&i<16)||(i>=28&&i<32)||i>=38;
        play(onKeys?keys:mallet,note,time+offset+rand(.012,.028),length*.97,
            level*(j===0?.65:.53)*rand(.94,1.04),.57+(note-73)*.009);
        offset+=length;
    }
    time+=2*beat;
}
for (const [id,tracks,target] of [['roseKeys',keys,.096],['roseMallet',mallet,.068]]){
    for(const [side,track] of tracks.entries()){
        room(track,side?[31,57,86]:[23,49,73],.105);
        const dry=track.slice();
        for(let p=0;p<6;p++){
            const n=pos(.065+.011*p+rand(.001,.009)), line=new Float32Array(n);
            let lp=0;
            for(let i=0,j=0;i<track.length;i++){
                lp+=.39*(line[j]-lp);
                line[j]=dry[i]+.69*lp;
                track[i]+=lp*.049;
                if(++j===n)j=0;
            }
        }
    }
    save(id,tracks,0,target,true);
}
