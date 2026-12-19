// Offline mastering for Deep Mine. Reads completed ElevenLabs takes, never makes a generation request.
// node render.cjs <ffmpeg> <work> <prepare|print|master> [group]
// <work>/source/<generation id>.mp3 contains the original, unmodified downloads.
'use strict';
const fs = require('node:fs'), path = require('node:path'), cp = require('node:child_process');
const [bin, root, mode, group] = process.argv.slice(2);
const R = 48000, work = path.resolve(root), rate = R;
const dest = path.join(work,'master'), cache = path.join(work,'takes');
const ambience = ['surface','rain','cave'];
const music = 'music';
const bed = id => id === music || ambience.includes(id);
const quick = new Set(['click','hover','toggle','step','rung','reject','paper','blocked','swing','back','open','land','hire']);
const tailMs = { hover:116, click:148, toggle:180, step:200, rung:196, swing:215, blocked:240, paper:230, back:260, open:305, hire:320, reject:220, land:265, throw:305, earth:345, softrock:355, ore:425, stone:347, sand:360, collect:354, sale:510, upgrade:536, skills:490, resumes:430, crew:424, atlas:495, journal:478, vein:699, seam:558, wet:625, full:446 };
const limit = 10**(-4.25/20);
const idOf = name => name.replace(/_\d+$/,'').replace(/^stepB$/,'step');
const db = a => 20*Math.log10(Math.max(1e-8,a));
const fmt = a => +a.toFixed(2);
function wave(file, samples, ch, rate=R) {
    const len=samples.length*2, buf=Buffer.alloc(44+len);
    buf.write('RIFF'); buf.writeUInt32LE(len+36,4); buf.write('WAVEfmt ',8);
    buf.writeUInt32LE(16,16);buf.writeUInt16LE(1,20);buf.writeUInt16LE(ch,22);
    buf.writeUInt32LE(rate,24);buf.writeUInt32LE(rate*ch*2,28);
    buf.writeUInt16LE(ch*2,32);buf.writeUInt16LE(16,34);buf.write('data',36);buf.writeUInt32LE(len,40);
    for(let i=0;i<samples.length;i++) buf.writeInt16LE(Math.max(-32768,Math.min(32767,Math.round(samples[i]*32767))),44+2*i);
    fs.writeFileSync(file,buf);
}
function decode(key, id, loop=false) {
    if(!/^[\w-]+$/.test(key))throw Error('Invalid generation');
    const pathIn = path.join(work,'source',key+'.mp3'), ch=bed(id)?2:1;
    const hp = bed(id) ? 35 : ['blast','cavern','partition'].includes(id) ? 50 : 85;
    const filters=['highpass=f='+hp];
    if(!bed(id))filters.push('lowpass=f=15200');
    const cached=path.join(cache,key+'.'+hp+'.f32');
    if(fs.existsSync(cached) && fs.statSync(cached).mtimeMs>fs.statSync(pathIn).mtimeMs){
        const data=fs.readFileSync(cached);
        return new Float32Array(data.buffer,data.byteOffset,data.byteLength/4);
    }
    const b = cp.execFileSync(bin,['-v','error','-nostdin','-threads','1','-i',pathIn,'-af',filters.join(','),'-ar',String(R),'-ac',String(ch),'-f','f32le','-'],{windowsHide:true,maxBuffer:72*1024*1024});
    fs.writeFileSync(cached,b);
    return new Float32Array(b.buffer,b.byteOffset,b.byteLength/4);
}
// ITU-R BS.1770 K-weighting at 48 kHz. Measure the loudest 100 or 200 ms of
// a transient, and the gated programme loudness (400 ms blocks, 75% overlap) of loops.
function levels(s,ch,id) {
    const size=ch===2?19200:quick.has(id)?4800:9600;
    const hop=ch===2?4800:240;
    let pk=0,total=0,peakAt=0;
    const blocks=new Float64Array(Math.ceil(s.length/ch/hop));
    for(let c=0;c<ch;c++){
        let p=0,q=0,m=0,n=0;
        for(let i=c;i<s.length;i+=ch){
            const x=s[i];
            if(Math.abs(x)>pk){pk=Math.abs(x);peakAt=i/ch/R;}
            const a=1.53512485958697*x+p;
            p=-2.69169618940638*x+1.69065929318241*a+q;
            q=1.19839281085285*x-.73248077421585*a;
            const y=a+m;
            m=-2*a+1.99004745483398*y+n;
            n=a-.99007225036621*y;
            blocks[Math.floor(i/ch/hop)]+=y*y;
            total+=y*y;
        }
    }
    const energies=[];
    let max=0,sum=0,top=0;
    for(let i=0;i<blocks.length;i++){
        sum+=blocks[i];
        if(i>=size/hop)sum-=blocks[i-size/hop];
        const energy=sum/size;
        if(energy>max){max=energy;top=(i+1)*hop/R;}
        if(i>=size/hop-1 && energy>1.1725e-7)energies.push(energy);
    }
    const avg=arr=>arr.reduce((a,b)=>a+b,0)/Math.max(1,arr.length);
    const gate=avg(energies)/10;
    const loud=e=>-0.691+10*Math.log10(Math.max(1e-14,e));
    const measure=ch===2?loud(avg(energies.filter(x=>x>gate))):loud(max);
    return {db:measure,peak:db(pk),seconds:s.length/R/ch,window:size/R,top,peakAt,energy:total};
}
function cut(s,id,startOverride,endOverride) {
    const step=96,rms=[];
    let peak=0;
    for(let i=0;i<s.length;i+=step){
        let t=0;
        for(let j=i;j<Math.min(s.length,i+step);j++)t+=s[j]*s[j];
        const v=Math.sqrt(t/step);rms.push(v);peak=Math.max(peak,v);
    }
    if(peak<1e-5)throw Error('Empty take '+id);
    let a=rms.findIndex(v=>v>peak*.047), b=rms.length-1;
    while(b>a && rms[b]<peak*.022)b--;
    const offset=startOverride??Math.max(0,a*.002-.009);
    const end=endOverride??Math.min(b*.002+.044,offset+(tailMs[id]||2200)/1000);
    let out=s.slice(Math.round(offset*R), Math.round(end*R));
    const fade=Math.min(out.length*.34,R*(quick.has(id)?.031:.067));
    for(let i=0;i<out.length;i++)out[i]*=Math.min(1,i/72)*Math.sin(Math.min(1,(out.length-1-i)/fade)*Math.PI/2)**2;
    return {out,at:offset};
}
function wrap(s,id) {
    if(id===music){
        // Preserve the two-minute take, removing codec padding only.
        const len=R*120;
        if(Math.abs(s.length/2-len)>.08*R)throw Error('Wrong duration');
        const out=new Float32Array(2*len);
        out.set(s.subarray(0,out.length));
        for(let i=0;i<len;i++){
            const gain=Math.min(1,i/(R*.009),(len-1-i)/(R*.16));
            if(gain<1){out[2*i]*=gain;out[2*i+1]*=gain;}
        }
        return out;
    }
    const len=Math.floor(s.length/2-.55*R);
    const span=s.length/2-len;
    if(span<.15*R || span>3*R)throw Error('Check loop duration '+id+' '+s.length/2/R);
    const out=s.slice(0,len*2);
    for(let i=0;i<span;i++){
        const angle=i/(span-1)*Math.PI/2;
        for(let c=0;c<2;c++){
            const p=2*i+c;
            out[p]=Math.cos(angle)*s[len*2+p]+Math.sin(angle)*s[p];
        }
    }
    return out;
}
function normalize(s,id,ch,target=-20) {
    const initial=levels(s,ch,id);
    if(initial.db < -90 || !isFinite(initial.db))throw Error('Inaudible '+id);
    let gain=10**((target-initial.db)/20);
    const out=new Float32Array(s.length);
    let met;
    for(let k=0;k<5;k++){
        const knee=.76*limit;
        for(let i=0;i<s.length;i++){
            let v=gain*s[i],a=Math.abs(v);
            out[i]=a<=knee?v:Math.sign(v)*(knee+(limit-knee)*Math.tanh((a-knee)/(limit-knee)));
        }
        met=levels(out,ch,id);
        if(Math.abs(target-met.db)<.05)break;
        gain*=10**((target-met.db)/20);
    }
    return {out,stats:{duration:fmt(met.seconds),window:met.window,loudness:fmt(met.db),peak:fmt(met.peak),sourceLoudness:fmt(initial.db),sourcePeak:fmt(initial.peak),gainDb:fmt(db(gain)),peakTime:fmt(met.peakAt),endDb:fmt(db(Math.abs(out[out.length-1])))}};
}
// These layers are all selected from the same new Foley session. Trim and
// normalize independently before combining, so a faint take cannot disappear.
function effect(id,cue) {
    function part(x){
        const k=x.source||id;
        const clipped=cut(decode(x.key,k),k,x.start,x.end);
        const y=normalize(clipped.out,k,1).out;
        const rate=x.speed||1;
        const n=Math.min(Math.floor((y.length-1)/rate), Math.round((x.length||3)*R));
        const out=new Float32Array(n);
        for(let i=0;i<n;i++){
            const t=i*rate, j=Math.floor(t);
            out[i]=(y[j]+(y[j+1]-y[j])*(t-j))*Math.min(1,(n-1-i)/(R*.025));
        }
        return out;
    }
    const dry=part(cue);
    const parts=(cue.layers||[]).map(x=>({s:part(x),offset:Math.round((x.delay||0)*R),gain:10**(x.db/20)}));
    const size=parts.reduce((n,x)=>Math.max(n,x.offset+x.s.length),dry.length);
    const out=new Float32Array(size);
    out.set(dry);
    for(const x of parts)for(let i=0;i<x.s.length;i++)out[i+x.offset]+=x.s[i]*x.gain;
    // Keep contact transients intact. Fade only the exit to avoid a discontinuity.
    for(let i=0;i<Math.min(out.length,216);i++)out[out.length-1-i]*=i/216;
    return out;
}
// The project checks persistent narrow resonances and the balance of body,
// presence and upper treble in a 32 ms analysis window. Keep the same bands
// for mastering; never change the music's timbre to meet a Foley criterion.
const {measure}=require('../check-mining.cjs');
function filter(s,ch,hz,kind,gain,q=.707){
    const w=2*Math.PI*hz/R, co=Math.cos(w), a=Math.sin(w)/(2*q), A=10**(gain/40);
    let b0,b1,b2,a0,a1,a2;
    if(kind==='notch'){
        b0=1+a*A; b1=-2*co; b2=1-a*A; a0=1+a/A; a1=-2*co; a2=1-a/A;
    }else{
        const u=A+1,v=A-1,t=2*Math.sqrt(A)*a;
        b0=A*(u+v*co+t); b1=-2*A*(v+u*co); b2=A*(u+v*co-t);
        a0=u-v*co+t; a1=2*(v-u*co); a2=u-v*co-t;
    }
    for(let c=0;c<ch;c++){
        let p=0,r=0;
        for(let i=c;i<s.length;i+=ch){
            const x=s[i], y=x*b0/a0+p;
            p=(x*b1-y*a1)/a0+r;
            r=(x*b2-y*a2)/a0;
            s[i]=y;
        }
    }
}
function polish(s,ch,id) {
    if(id===music)return normalize(s,id,ch);
    const filters=[];
    const fx=(hz,kind,gain,q)=>{filters.push([hz,kind,fmt(gain)]);filter(s,ch,hz,kind,gain,q);};
    // Preserve the initial attack and clear room around the other sounds.
    // Cut persistent single frequencies first, rather than damping the entire upper band.
    const metal=['ore','vein','crystal','relic'].includes(id);
    const transient=['hover','click','paper','toggle','swing','step','sand','earth','stone','softrock'].includes(id);
    if(ch===1){
        for(let i=0;i<3;i++){
            const m=measure({data:s,rate:R,channels:ch});
            const ring=db(Math.sqrt(m.ring)), target=metal?-17:-21;
            if(ring<=target || m.frequency<1000)break;
            fx(m.frequency,'notch',Math.max(-10,target-1-ring),9);
        }
        let m=measure({data:s,rate:R,channels:ch});
        if(m.bass>.32 && id!=='blast')fx(320,'shelf',Math.min(9,3+12*(m.bass-.32)));
        // Two bounded passes compensate for bright metal and paper. A broad
        // shelf is only needed outside the target range. No reverb is added.
        for(let pass=0;pass<2;pass++){
            m=measure({data:s,rate:R,channels:ch});
            const hi=db(Math.sqrt(m.high)), air=db(Math.sqrt(m.treble));
            if(hi < -15 && air < -19)fx(2750,'shelf',Math.min(5,-12-hi));
            else if(air > (metal?-11:transient?-14:-12))fx(4540,'shelf',Math.max(-8,(metal?-13:transient?-16:-14)-air));
            else break;
        }
    }
    const result=normalize(s,id,ch);
    result.stats.filters=filters;
    const fade=ch===1?192:50;
    for(let i=0;i<fade;i++)for(let c=0;c<ch;c++){
        const end=result.out.length-1-ch*i-c;
        const mix=i/fade;
        result.out[end]=result.out[end]*mix + (ch===2 ? result.out[1-c]*(1-mix) : 0);
    }
    return result;
}
fs.mkdirSync(cache,{recursive:true});
fs.mkdirSync(dest,{recursive:true});
const read = file => JSON.parse(fs.readFileSync(file,'utf8').replace(/^\ufeff/,''));
const write = (file,value)=>fs.writeFileSync(file,JSON.stringify(value,null,2)+'\n');
if(mode==='prepare'){
    const files=read(path.join(work,group+'.json'));
    for(const [name,keys] of Object.entries(files)){
        const id=idOf(name),ch=bed(id)?2:1;
        for(const [index,key] of keys.entries()){
            const prefix=path.join(cache,name+'-'+(index+1));
            if(fs.existsSync(prefix+'.json') && read(prefix+'.json').key===key)continue;
            const take=decode(key,id,true);
            const cutData=bed(id)?{out:wrap(take,id),at:0}:cut(take,id);
            const {out,stats}=normalize(cutData.out,id,ch);
            wave(prefix+'.wav',out,ch);
            write(prefix+'.json',{key,id,at:cutData.at,...stats});
            if(stats.loudness < -21 || stats.sourcePeak<-55 || stats.peakTime>0.13 && !bed(id))console.log(name,index+1,stats.loudness,stats.peakTime);
        }
    }
}else if(mode==='master'){
    const sel=read(path.join(__dirname,'bank.json'));
    const results={};
    for(const [name,selection] of Object.entries(sel.clips)){
        const {key}=selection;
        const id=idOf(name),ch=bed(id)?2:1;
        const s=bed(id)?wrap(decode(key,id,true),id):effect(id,selection);
        const {out,stats}=polish(s,ch,id);
        wave(path.join(dest,name+'.wav'),out,ch);
        results[name]={key,id,...stats};
    }
    write(path.join(work,'metrics.json'),results);
    console.log('Rendered '+Object.keys(results).length);
}else if(mode==='print'){
    const out=[],ids=group.split(',');
    for(const id of ids){
        const p=path.join(cache,id+'.wav'), wav=fs.readFileSync(p);
        const s=new Int16Array(wav.buffer,wav.byteOffset+44,(wav.length-44)/2);
        const channels=wav.readUInt16LE(22);
        for(let i=0;i<Math.min(s.length,2.2*R*channels);i+=channels)out.push(s[i]/32768);
        for(let i=0;i<.16*R;i++)out.push(0);
    }
    wave(path.join(work,'preview.wav'),out,1);
}else if(mode==='verify'){
    const folder=path.resolve(__dirname,'../../../Assets/DeepMinePrototype/Resources/MineSound');
    const manifest=read(path.join(__dirname,'bank.json'));
    const report={}, outputs=new Set();
    const hash=data=>require('node:crypto').createHash('sha256').update(data).digest('hex');
    for(const name of Object.keys(manifest.clips)){
        const id=idOf(name),ch=bed(id)?2:1;
        const b=fs.readFileSync(path.join(folder,name+'.wav'));
        const digest=hash(b);
        if(outputs.has(digest))throw Error('Duplicate take '+name);
        outputs.add(digest);
        if(digest!==hash(fs.readFileSync(path.join(dest,name+'.wav'))))throw Error('Mismatch with final render '+name);
        if(b.readUInt16LE(22)!==ch||b.readUInt32LE(24)!==R||b.readUInt16LE(34)!==16)throw Error('Invalid PCM '+name);
        const pcm=new Int16Array(b.buffer,b.byteOffset+44,(b.length-44)/2);
        const f=Float32Array.from(pcm,a=>a/32768);
        const v=levels(f,ch,id);
        const boundary=Math.max(...[0,ch-1].map(c=>Math.abs(f[c]-f[f.length-ch+c])));
        if(Math.abs(v.db+20)>1.0 || v.peak> -4 || boundary>.001)
            throw Error(name+' '+JSON.stringify({db:v.db,peak:v.peak,boundary}));
        report[name]={seconds:fmt(v.seconds),window:v.window,level:fmt(v.db),peak:fmt(v.peak),sha256:digest};
    }
    const rows=Object.values(report), gains=rows.map(x=>x.level);
    write(path.join(work,'verified.json'),report);
    console.log(JSON.stringify({clips:rows.length,low:Math.min(...gains),high:Math.max(...gains),
        peak:Math.max(...rows.map(x=>x.peak)),musicSeconds:report.music.seconds}));
}else throw Error('Expected prepare, master, verify or print');
