// node Tools/Audio/foley.cjs   (no packages or audio downloads)
// Render mechanical contacts, breaking grit and continuous environments to PCM.
const fs = require('node:fs'), path = require('node:path'), crypto = require('node:crypto');
const root = path.resolve(__dirname, '../../Assets/DeepMinePrototype/Resources/MineSound');
fs.mkdirSync(root, { recursive:true });
const rate = 32000;
const buffer = sec => new Float32Array(Math.round(rate * sec));
const uid = name => crypto.createHash('md5').update('deepmine.audio/' + name).digest('hex');
const meta = (name, body) => fs.writeFileSync(path.join(root,name)+'.meta',
    'fileFormatVersion: 2\nguid: '+uid(name)+'\n'+body+'  userData: \n  assetBundleName: \n  assetBundleVariant: \n');
meta('../MineSound', 'folderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n');
let seed = 9331;
const rand = (lo=0, hi=1) => lo+(hi-lo)*((seed=(Math.imul(seed,1664525)+1013904223)>>>0)/4294967296);
const noise = () => rand(-1,1)+rand(-1,1)+rand(-1,1);
const pos = seconds => Math.round(rate*seconds);
function save(name, data, target=.63, level=0, music=false) {
    const tracks=Array.isArray(data)?data:[data], n=tracks.length, len=tracks[0].length;
    let peak=0, sum=0;
    for (const a of tracks) {
        let avg=0;
        for(let i=0;i<len;i++){
            avg+=.003*(a[i]-avg);
            a[i]=(a[i]-avg)*Math.min(1,i/24,(len-1-i)/144);
            peak=Math.max(peak,Math.abs(a[i]));
            sum+=a[i]*a[i];
        }
    }
    if(!Number.isFinite(peak)||!peak) throw Error('Empty or invalid '+name);
    const rms=Math.sqrt(sum/(n*len));
    const gain=level?Math.min(.89/peak, level/rms):target/peak;
    const out=Buffer.alloc(44+2*len*n);
    out.write('RIFF');out.writeUInt32LE(out.length-8,4);out.write('WAVEfmt ',8);
    out.writeUInt32LE(16,16);out.writeUInt16LE(1,20);out.writeUInt16LE(n,22);
    out.writeUInt32LE(rate,24);out.writeUInt32LE(2*rate*n,28);out.writeUInt16LE(2*n,32);
    out.writeUInt16LE(16,34);out.write('data',36);out.writeUInt32LE(out.length-44,40);
    for(let i=0;i<len;i++) for(let ch=0;ch<n;ch++)
        out.writeInt16LE(Math.round(32767*gain*tracks[ch][i]),44+2*(i*n+ch));
    const file=name+'.wav';
    fs.writeFileSync(path.join(root,file),out);
    // One-shots are ready in memory. Environments decompress during playback, the score streams.
    meta(file, `AudioImporter:
  externalObjects: {}
  serializedVersion: 7
  defaultSettings:
    serializedVersion: 2
    loadType: ${music?2:n===2?1:0}
    sampleRateSetting: 0
    sampleRateOverride: 32000
    compressionFormat: ${n===2?1:0}
    quality: 0.72
    conversionMode: 0
    preloadAudioData: ${music?0:1}
  platformSettingOverrides: {}
  forceToMono: 0
  normalize: 0
  loadInBackground: 0
  ambisonic: 0
  3D: 0
`);
    console.log(name,(len/rate).toFixed(2), 's', (20*Math.log10(peak*gain)).toFixed(1),'dB peak',
        (20*Math.log10(rms*gain)).toFixed(1),'dB RMS');
}
// Random pressure pulses between two cutoffs, with a soft onset and a falling tail.
function brush(a,at,d,lo,hi,g,attack=.003) {
    const b=1-Math.exp(-6.283*lo/rate), c=1-Math.exp(-6.283*hi/rate);
    const start=pos(at), n=Math.min(a.length-start,pos(d)), amp=g*Math.sqrt(rate/(hi-lo))*.42;
    let l=0,r=0,s=0;
    for(let i=0;i<n;i++){
        r+=c*(noise()-r);s+=c*(r-s);l+=b*(s-l);
        const decay=1-i/n;
        a[i+start]+=amp*(s-l)*Math.min(1,i/(attack*rate))*decay*decay*decay;
    }
}
// Short, damped wooden contacts for the surface and the cart.
function wood(a,at,pitch,g,life) {
    const start=pos(at),n=Math.min(a.length-start,pos(life*5));
    const excitation=Array.from({length:48},noise);
    for (const [k,f] of [143,352,526,946,1520,2731].entries()) {
        const freq=f*pitch*rand(.965,1.035);
        if(freq>13500) continue;
        const r=Math.exp(-rand(.92,1.18)*(1+k*.11)/(rate*life));
        const angle=2*Math.PI*freq/rate, coeff=2*r*Math.cos(angle);
        const strength=g*rand(.8,1.2)*Math.sin(angle)*.095/(1+k*.21);
        let y1=0,y2=0;
        for(let i=0;i<n;i++) {
            const y=coeff*y1-r*r*y2+(i<48?excitation[i]*(1-i/48):0);
            a[start+i]+=y*strength*(1-i/n); y2=y1;y1=y;
        }
    }
    brush(a,at,.021,800,3400,.24*g,.0006);
}
// Short pressure pulse for physical contacts and droplets.
function pop(a,at,start,end,life,g) {
    const first=pos(at), n=Math.min(a.length-first,pos(life*6));
    let phase=0;
    for(let i=0;i<n;i++){
        const t=i/(life*rate);
        phase+=2*Math.PI*(end+(start-end)*Math.exp(-t*1.45))/rate;
        const pressure=Math.sin(phase)+.23*Math.sin(phase*2.22)*Math.exp(-t);
        a[first+i]+=g*pressure*Math.min(1,i/(rate*.0014))*Math.exp(-t)*(1-i/n);
    }
}
// The pick compresses the ground, followed by many small, irregular fractures.
function impact(a,at,size,g) {
    const softness=rand(.85,1.12)*size;
    pop(a,at,620/size,204/size,.012*softness,.69*g);
    brush(a,at,.127*softness,94/size,348/size,.50*g,.002);
    brush(a,at+.001,.069*softness,270/size,930/size,.42*g,.0012);
    brush(a,at,.019*softness,1020/size,3580/size,.32*g,.0006);
}
function debris(a,at,n,spread,g,size=1){
    for(let i=0;i<n;i++) {
        const t=rand()**1.45, start=at+t*spread, mass=rand(.64,1.23)*size;
        const gain=g*rand(.34,1)*(1-.61*t);
        brush(a,start,rand(.014,.039)*mass,480/mass,1310/mass,gain,.0008);
        if(mass>1)brush(a,start+.002,.045*mass,220,558,gain*.64);
    }
}
// A single Butterworth section at each end. Roll off rumble independently
// from the short, broadband edge of a contact. No resonant boost.
function filter(a,cutoff,highpass) {
    const k=Math.tan(Math.PI*cutoff/rate), norm=1/(1+Math.SQRT2*k+k*k);
    const b=highpass?norm:k*k*norm, b1=highpass?-2*b:2*b;
    const a1=2*(k*k-1)*norm, a2=(1-Math.SQRT2*k+k*k)*norm;
    let z1=0,z2=0;
    for(let i=0;i<a.length;i++){
        const x=a[i], y=b*x+z1;
        z1=b1*x-a1*y+z2;
        z2=b*x-a2*y;
        a[i]=y;
    }
}
function room(a,delays,send) {
    const dry=a.slice();
    for(const ms of delays){
        const lag=pos(ms/1000);let state=0;
        for(let i=lag;i<a.length;i++){state+=.45*(dry[i-lag]-state);a[i]+=send*state}
        send*=.78;
    }
}
function series(name,count,seconds,draw,peak=.60,cutoff=4900,low=135) {
    for(let i=1;i<=count;i++) {
        const id=count===1?name:name+'_'+i;
        seed=parseInt(uid(id).slice(0,8),16);
        const a=buffer(seconds);
        draw(a);
        filter(a,low,true);
        filter(a,cutoff,false);
        save(id,a,peak);
    }
}
function stomp(a,t,size,g) {
    impact(a,t,size,g);
    brush(a,t+.009,.102,550,1910,.31*g,.008);
}
function effects(){
    series('step',5,.19,a=>{
        stomp(a,.004,rand(.87,1.09),.86);
        debris(a,.012,8,.080,.17);
    },.49,4200,155);
    series('rung',3,.18,a=>{
        pop(a,.004,958*.59,610*.59,.010,.43);
        brush(a,.004,.016,1150,4260,.31*.43,.00065);
        brush(a,.004+.007,.032,515,1940,.21*.43,.002);
        brush(a,rand(.026,.046),.087,280,954,.31,.007);
    },.44,3900,175);
    series('land',2,.33,a=>{
        stomp(a,.001,1.16,.86);stomp(a,.033,.89,.57);
        debris(a,.038,14,.159,.22,1.08);
    },.58,4400,95);
    series('blast',2,1.04,a=>{
        // The pressure wave recedes before another crew blast can fire.
        brush(a,.001,.116,640,2660,.78,.005);
        brush(a,.002,.46,72,260,1.15,.009);
        brush(a,.015,.435,222,1010,.83,.016);
        brush(a,.11,.48,93,312,.39,.041);
        debris(a,.079,26,.65,.36,1.29);
        room(a,[61,112,197],.11);
    },.72,4200,72);
    series('throw',1,.32,a=>{
        brush(a,0,.223,325,1280,.61,.053);brush(a,.059,.177,970,2680,.27);
        debris(a,.042,5,.16,.09);
    },.54,2900,195);
}
function environment(name, seconds) {
    seed=parseInt(uid(name).slice(0,8),16);
    const bed=[buffer(seconds+2),buffer(seconds+2)];
    const both=fn=>bed.forEach(fn);
    const length=pos(seconds), lap=pos(2);
    function air(lo,hi,gain,swells){
        for(const a of bed){
            let low=0, high=0, soft=0;
            const c1=1-Math.exp(-6.283*lo/rate),c2=1-Math.exp(-6.283*hi/rate);
            const gain0=gain*Math.sqrt(rate/(hi-lo))*.45;
            let g=rand(.58,.97),goal=g;
            for(let i=0;i<a.length;i++){
                if(i%Math.floor(rate*swells*.48)===0)goal=rand(.23,1);
                g+=(goal-g)*3/(rate*swells);
                high+=c2*(noise()-high);soft+=c2*(high-soft);low+=c1*(soft-low);
                a[i]+=(soft-low)*gain0*g;
            }
        }
    }
    if(name==='surface'){
        air(110,325,.16,2.7);air(230,820,.093,1.7);air(940,3880,.03,.88);
        // Leaves, grit, distant creaking timber.
        for(let i=0;i<86;i++)brush(bed[i%2],rand(0,seconds+1),rand(.16,.86),900,4700,rand(.009,.053),.074);
        for(const a of bed)for(let i=0;i<a.length;i++){
            const cycle=i/length*2*Math.PI;
            a[i]*=.72+.24*Math.sin(3*cycle)+.16*Math.cos(5*cycle);
        }
        for(const t of [3.4,11.37,19.21]){
            const side=rand(.25,.75);
            for(let i=0;i<21;i++){
                const time=t+i*.009+i*i*.00067;
                const pitch=.63+i*.012+rand(-.05,.05);
                both((a,k)=>wood(a,time,pitch,(k?side:1-side)*rand(.021,.09),.019));
            }
        }
    } else if(name==='cave'){
        air(88,240,.12,3.8);air(192,520,.10,1.75);air(650,1800,.033,2.4);
        for(const at of [1.34,5.82,6.03,10.38,15.44,16.87,22.09,22.6,25.12]){
            const pan=rand(.12,.88), weight=rand(.74,1.18);
            both((a,k)=>{
                const g=weight*(k?pan:1-pan);
                pop(a,at+k*.0004,480*weight,985*weight,.024,.21*g);
                brush(a,at+.006,.128,320,875,.076*g);
                debris(a,at+.028,4,.085,.032*g);
            });
        }
        for(const at of [3.6,13.58,19.2])both(a=>debris(a,at,9,.64,.081,1.19));
        room(bed[0],[67,138,193,278],.20);
        room(bed[1],[89,116,166,246],.20);
    } else {
        air(95,810,.11,.91);air(415,2810,.085,.73);
        for(let j=0;j<6100;j++)brush(bed[j%2],rand(0,seconds+1.9),rand(.018,.084),rand(280,1150),rand(1580,3450),rand(.011,.154),.0014);
        for(let j=0;j<125;j++)brush(bed[j%2],rand(0,seconds+1.8),.058,218,690,.094,.002);
    }
    both(a=>{
        filter(a,name==='cave'?112:155,true);
        filter(a,name==='rain'?2800:3950,false);
    });
    // The portion following the loop end crossfades through the start, at equal power.
    for(const a of bed)for(let i=0;i<lap;i++){
        const theta=i/lap*Math.PI*.5;
        a[i]=Math.cos(theta)*a[length+i]+Math.sin(theta)*a[i];
    }
    save(name,bed.map(a=>a.subarray(0,length)),0,.095);
}
module.exports={rate,buffer,noise,pos,brush,save,rand,room};
if (require.main===module) {
    const uiOnly=process.argv.includes('--ui-only'), miningOnly=process.argv.includes('--mining-only');
    require('./recordings.cjs')({rate,filter,save,uiOnly,miningOnly});
    if(uiOnly||miningOnly)return;
    effects();
    environment('surface',24);
    environment('cave',27);
    environment('rain',18);
}
