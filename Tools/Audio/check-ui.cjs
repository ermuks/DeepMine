// node Tools/Audio/check-ui.cjs [bank directory]
// A single playback event can still contain a second hard contact.
const fs=require('node:fs'),path=require('node:path');
const folder=process.argv[2] || path.resolve(__dirname,'../../Assets/DeepMinePrototype/Resources/MineSound');
const cues=['click_1','click_2','click_3','toggle_1','toggle_2','open','back','reject',
    'paper_1','paper_2','hire','upgrade','sale_1','sale_2','depart','return','tired',
    'collect_1','collect_2','collect_3','full','clear'];
console.log('cue,peak_ms_after_onset,after_decay_peak_db,last_10ms_peak_pcm,max_periodicity,check');
for(const id of cues){
    const wav=fs.readFileSync(path.join(folder,id+'.wav'));
    if(wav.readUInt16LE(22)!==1 || wav.readUInt32LE(24)!==32000 || wav.readUInt16LE(34)!==16 ||
        wav.toString('ascii',36,40)!=='data')throw Error('Expected mono PCM16 at 32 kHz: '+id);
    const pcm=new Int16Array(wav.buffer,wav.byteOffset+44,(wav.length-44)/2);
    // The pouch sound is deliberately placed after the pick strikes.
    const data=pcm.subarray(id.startsWith('collect_')?125*32:0);
    const energy=[];
    // Average over 10 ms to avoid treating a short fluctuation within a
    // continuous noise burst as a release. Step one millisecond at a time.
    const window=320;
    for(let i=0;i+window<=data.length;i+=32){
        let sum=0;
        for(let j=i;j<i+window;j++)sum+=data[j]**2;
        energy.push(sum);
    }
    const peak=Math.max(...energy);
    const db=x=>10*Math.log10(Math.max(1e-12,x/peak));
    const peakTime=energy.indexOf(peak)+window/64;
    // Once the main sound has fallen by 10 dB it must not jump back to
    // within 6 dB of its maximum, even if the second contact is louder.
    const start=energy.findIndex(x=>db(x)>=-6);
    const release=energy.findIndex((x,i)=>i>start && db(x)<-10);
    const rebound=release<0?0:db(Math.max(...energy.slice(release)));
    const tail=Math.max(...Array.from(data.slice(-320),Math.abs));
    // The previous pitch sweeps were below the 1 kHz ringing test. Compare
    // the waveform with itself at 1–4 ms lags to catch that specific sound.
    const power=data.reduce((s,v)=>s+v*v,0);
    let repeat=0;
    for(let lag=32;lag<=128;lag++){
        let cross=0;
        for(let i=lag;i<data.length;i++)cross+=data[i]*data[i-lag];
        repeat=Math.max(repeat,cross/power);
    }
    const ok=peak>0 && peakTime<=50 && rebound< -6 && tail===0 && repeat<.45;
    console.log([id,peakTime,rebound.toFixed(1),tail,repeat.toFixed(3),ok?'PASS':'FAIL'].join(','));
    if(!ok)process.exitCode=1;
}
