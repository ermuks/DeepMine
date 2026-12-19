// node Tools/Audio/check.cjs [directory containing the game's game.wav and events.csv]
const path=require('node:path'),fs=require('node:fs');
const root=path.resolve(__dirname,'../../Assets/DeepMinePrototype/Resources/MineSound');
function wave(file){
    const a=fs.readFileSync(file);
    if(a.toString('ascii',0,4)!=='RIFF'||a.readUInt16LE(20)!==1||a.readUInt16LE(34)!==16||
        a.toString('ascii',36,40)!=='data'||a.readUInt32LE(40)!==a.length-44)throw Error(file);
    const rate=a.readUInt32LE(24),channels=a.readUInt16LE(22),n=(a.length-44)/2/channels;
    const samples=new Int16Array(a.buffer,a.byteOffset+44,n*channels);
    const duration=n/rate;
    function stats(start=0,stop=duration){
        const left=Math.round(rate*start)*channels,right=Math.min(samples.length,Math.round(rate*stop)*channels);
        if (left>=right)throw Error('Empty interval '+file);
        let sum=0,peak=0,clipped=0;
        for(let i=left;i<right;i++){
            const f=samples[i]/32768;
            if(Math.abs(f)>=.9999)clipped++;
            peak=Math.max(peak,Math.abs(f));sum+=f*f;
        }
        const db=val=>Number((20*Math.log10(Math.max(val,.0000001))).toFixed(1));
        return {peakDb:db(peak),rmsDb:db(Math.sqrt(sum/(right-left))),clipped};
    }
    return {rate,channels,duration,stats};
}
const sources=fs.readdirSync(root).filter(n=>n.endsWith('.wav'));
const manifest=require('./Eleven/bank.json').clips;
if (sources.length!==99 || sources.length!==Object.keys(manifest).length ||
    sources.some(f=>!Object.hasOwn(manifest,path.basename(f,'.wav'))))
    throw Error('The audio bank must match the 99 mastered clips.');
for(let i=1;i<=3;i++)if(!sources.includes('hover_'+i+'.wav'))throw Error('Missing hover take '+i);
for(const group of ['earth','sand','softrock','stone','ore'])
    for(let i=1;i<=6;i++)if(!sources.includes(group+'_'+i+'.wav'))throw Error('Missing '+group+' take '+i);
const song=wave(path.join(root,'music.wav'));
if(song.channels!==2 || song.duration!==120) throw Error('Expected a 120-second stereo stream');
for(const file of sources){
    const a=wave(path.join(root,file)),s=a.stats();
    if(s.clipped||s.rmsDb< -45||a.rate!==48000)throw Error(file+JSON.stringify(s));
}
function readEvents(dir){
    return fs.readFileSync(path.join(dir,'events.csv'),'utf8').trim().split(/\r?\n/).slice(1)
        .map(s=>{const [t,name]=s.split(',');return {t:Number(t),name}});
}
function checkMaterials(dir){
    const a=wave(path.join(dir,'game.wav')),events=readEvents(dir);
    const rapid=events.find(e=>e.name==='rapid').t;
    const result={seconds:a.duration,rapid,...a.stats()};
    if(result.clipped||a.channels!==2)throw Error('Invalid material capture');
    for(const id of ['earth','sand','softrock','stone','ore']){
        const hits=events.filter(e=>e.name.startsWith(id+'_'));
        const takes=new Set(hits.map(e=>e.name));
        // The preceding gameplay can leave a material midway through its first shuffle.
        if(hits.length!==12||hits.filter(e=>e.t<rapid).length!==6||takes.size!==6||
            hits.some((e,i)=>!sources.includes(e.name+'.wav')||e.name===hits[i-1]?.name))
            throw Error('Unexpected sequence for '+id);
        const levels=hits.map(e=>a.stats(e.t,e.t+.14).rmsDb);
        result[id]={hits:hits.length,takes:takes.size,minDb:Math.min(...levels),maxDb:Math.max(...levels)};
        if(result[id].minDb< -60)throw Error('Missing or quiet impact for '+id);
    }
    return result;
}
const report={clips:sources.length};
if(process.argv[2]){
    const dir=process.argv[2], a=wave(path.join(dir,'game.wav')),events=readEvents(dir);
    const materials=path.join(dir,'materials');
    if(fs.existsSync(materials))report.materials=checkMaterials(materials);
    const mark=name=>events.find(e=>e.name===name).t;
    report.mix={rate:a.rate,channels:a.channels,seconds:a.duration,...a.stats()};
    report.title=a.stats(mark('menu')+.3,mark('walk')-.1);
    report.muted=a.stats(mark('master_off')+.12,mark('master_on')-.09);
    report.cave=a.stats(mark('underground')+1,mark('end')-.05);
    report.doubleClicks=events.filter(e=>e.name==='click' && events.some(other=>
        (Math.abs(other.t-e.t)<.060 && ['open','back','toggle','return','upgrade','hire','paper','reject','skills','resumes','crew','atlas','journal','install','relic'].includes(other.name)) ||
        (other.name==='depart' && other.t>=e.t && other.t-e.t<.5)));
    report.events=events.reduce((o,e)=>{o[e.name]=(o[e.name]||0)+1;return o},{});
    if(report.doubleClicks.length||report.mix.clipped||report.muted.peakDb> -75||report.title.rmsDb< -60||report.cave.rmsDb< -60||
        !['step','swing','sale','upgrade','hire','depart','return','click','toggle','open','back'].every(k=>report.events[k])||
        !['earth','sand','softrock','stone','ore','seam','wet','vein'].some(k=>report.events[k]))process.exitCode=1;
}
console.log(JSON.stringify(report,null,2));
