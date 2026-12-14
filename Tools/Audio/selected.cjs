// Render the seven supplied WAVs. Times refer to the original 48 kHz recordings.
const fs = require('node:fs'), path = require('node:path');
const source = name => path.join(__dirname,'Recordings','Selected',name+'.wav');
function read(name) {
    const wav = fs.readFileSync(source(name));
    if (wav.toString('ascii',0,4)!=='RIFF' || wav.toString('ascii',8,12)!=='WAVE') throw Error(name);
    let start, size;
    // The source WAVs contain LIST metadata between the format and samples.
    for (let p=12; p+8<=wav.length;) {
        const id=wav.toString('ascii',p,p+4), n=wav.readUInt32LE(p+4);
        if (id==='fmt ' && (wav.readUInt16LE(p+8)!==1 || wav.readUInt16LE(p+10)!==2 ||
            wav.readUInt32LE(p+12)!==48000 || wav.readUInt16LE(p+22)!==16)) throw Error('Expected stereo PCM16: '+name);
        if (id==='data') { start=p+8; size=n; break; }
        p+=8+n+(n&1);
    }
    if(!size || start+size>wav.length) throw Error('Missing samples: '+name);
    return Float32Array.from({length:size/4},(_,i)=>
        (wav.readInt16LE(start+i*4)+wav.readInt16LE(start+i*4+2))/65536);
}

module.exports = function selected({rate,save,filter,uiOnly,miningOnly}) {
    const bank = new Map();
    const sinc = x => Math.abs(x)<1e-7 ? 1 : Math.sin(Math.PI*x)/(Math.PI*x);
    const samples = ms => Math.round(ms*rate/1000);
    function extract(name,begin,end,speed,attack,release) {
        if(!bank.has(name))bank.set(name,read(name));
        const x=bank.get(name), first=Math.round(begin*48), last=Math.round(end*48);
        if(first<0 || last>x.length || last<=first)throw Error('Invalid source range: '+name);
        const step=48000*speed/rate, len=Math.floor((last-first)/step);
        const out=new Float32Array(len+samples(22));
        const cutoff=.92/step;
        for(let i=0;i<len;i++) {
            const p=first+step*i, k=Math.floor(p);
            let v=0;
            for(let j=Math.max(first,k-15);j<=Math.min(last-1,k+16);j++)
                v+=x[j]*cutoff*sinc((j-p)*cutoff)*sinc((j-p)/16);
            const fade=Math.min(1,i/samples(attack),(len-1-i)/samples(release));
            out[i]=v*Math.sin(fade*Math.PI/2)**2;
        }
        return out;
    }
    function render(id,a,energy,hp,lp) {
        if(hp)filter(a,hp,true);
        if(lp){filter(a,lp,false);filter(a,lp,false);}
        // Equalise one action, including the decay. Leave silence after the fade.
        a.fill(0,a.length-samples(16));
        if(id.startsWith('earth_')){
            // Round the brief pick contact so it doesn't suppress the quieter soil texture.
            const knee=Math.max(...a.map(Math.abs))*.65;
            for(let i=0;i<a.length;i++)a[i]=knee*Math.tanh(a[i]/knee);
        }
        let peak=0,sum=0;
        for(const x of a){sum+=x*x;peak=Math.max(peak,Math.abs(x));}
        save(id,a,Math.min(.46,peak*energy/Math.sqrt(sum/samples(200))));
    }
    // The general pick has a narrow, sustained overtone near 2.21 kHz.
    // Reduce just that band, following the small rate change of each variation.
    function softenRing(a,speed) {
        const w=2*Math.PI*2210*speed/rate, gain=10**(-12/40);
        const alpha=Math.sin(w)/(2*5), k=1/(1+alpha/gain);
        const b0=(1+alpha*gain)*k, b1=-2*Math.cos(w)*k;
        const b2=(1-alpha*gain)*k, a2=(1-alpha/gain)*k;
        let u=0,v=0;
        for(let i=0;i<a.length;i++){
            const x=a[i], y=x*b0+u;
            u=b1*(x-y)+v;
            v=x*b2-y*a2;
            a[i]=y;
        }
    }

    if(!miningOnly) {
        for(const [i,speed] of [1,.986,1.015].entries())
            render('click_'+(i+1),extract('click',84,241,speed,4,49),.028,70,0);
        for(const [i,speed] of [1.045,.968].entries())
            render('toggle_'+(i+1),extract('click',84,211,speed,4,43),.023,70,0);

        // The named change sound is a four-second swell. Keep the moving core and
        // speed it up by 12–19%, including a gentle lead-in and a clean release.
        for(const [id,start,end,speed,level] of [
            ['open',866,1347,1.16,.047], ['back',916,1320,1.19,.041],
            ['depart',808,1442,1.12,.041], ['return',842,1401,1.15,.039]
        ])render(id,extract('change',start,end,speed,91,164),level,116,0);
    }
    if(uiOnly)return;

    // Each family keeps its own recording. Small changes in speed and decay
    // produce six variations without combining different material strikes.
    const cuts=[
        // family, start, end, attack, release, energy, low cut, high cut
        ['earth',  94,333,5,94,.041, 80,2380],
        ['sand',    0,153,3,74,.036, 95,2850],
        ['softrock',207,409,6,82,.036,105,3550],
        ['stone', 107,342,4,93,.033,100,2580],
        ['ore',    67,338,5,95,.031,110,2430]
    ];
    for(const [id,start,end,attack,release,energy,hp,lp] of cuts) {
        for(const [i,speed] of [1,.966,1.021,.984,1.035,.948].entries()){
            const a=extract(id,start,end+[0,-15,18,10,-18,24][i],speed,attack,release);
            if(id==='stone')softenRing(a,speed);
            if(id==='sand'){
                // Keep the sand falling after the initial strike, bring it closer to contact.
                const grit=extract('sand',391,619,speed,36,105);
                const m=samples(36+i*2), mix=new Float32Array(m+grit.length);
                mix.set(a);
                for(let j=0;j<grit.length;j++)mix[m+j]+=grit[j]*1.12;
                render(id+'_'+(i+1),mix,energy,hp,lp);
            }else{
                render(id+'_'+(i+1),a,energy,hp,lp);
            }
        }
    }
    for(const [i,speed] of [.91,.97].entries())
        render('blocked_'+(i+1),extract('softrock',207,339,speed,6,62),.031,105,3240);
};
