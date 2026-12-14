// Render UI, sales, transitions and mining from recorded props.
// Original file names, contributors and licences are listed in Credits.txt.
const fs=require('node:fs'),path=require('node:path');

module.exports=function renderRecordings({rate,filter,save,uiOnly,miningOnly}){
    // Isolate one physical movement. Times in ms refer to the decoded source.
    function cut(name,begin,end,speed,attack,lo,hi) {
        const file=fs.readFileSync(path.join(__dirname,'Recordings',name+'.wav'));
        if(file.toString('ascii',8,16)!=='WAVEfmt ' || file.readUInt16LE(20)!==1 ||
            file.readUInt16LE(22)!==1 || file.readUInt32LE(24)!==rate ||
            file.readUInt16LE(34)!==16 || file.toString('ascii',36,40)!=='data')
            throw Error('Expected mono PCM16 at '+rate+' Hz for '+name);
        const x=new Int16Array(file.buffer,file.byteOffset+44,(file.length-44)/2);
        const start=Math.round(rate*begin/1000), stop=Math.round(rate*end/1000);
        if (start<0 || stop>x.length || start>=stop)throw Error('Invalid source cut for '+name);
        const n=Math.floor((stop-start-1)/speed);
        const a=new Float32Array(n+Math.round(.025*rate));
        for(let i=0;i<n;i++){
            const p=start+i*speed, j=Math.floor(p);
            const fadeIn=Math.min(1,i/(rate*attack*.001));
            const fadeOut=Math.min(1,(n-1-i)/(.83*n));
            a[i]=(x[j]+(x[j+1]-x[j])*(p-j))*fadeIn*fadeOut*fadeOut;
        }
        filter(a,lo,true);
        filter(a,hi,false);
        filter(a,hi,false);
        // Match the strongest 10 ms, so a single sharp sample cannot set
        // the balance between paper, wood and moving parts.
        const w=Math.round(rate*.010);
        let total=0,max=0;
        for(let i=0;i<a.length;i++){
            total+=a[i]**2-(i>=w?a[i-w]**2:0);
            max=Math.max(max,total);
        }
        const rms=Math.sqrt(max/w);
        for(let i=0;i<a.length;i++)a[i]/=rms;
        return a;
    }
    function cue(id,level,main,detail,amount=0,delayMs=0){
        const pad=Math.round(delayMs*rate/1000);
        const a=new Float32Array(pad+Math.max(main.length,detail?.length||0));
        let peak=0;
        for(let i=0;i<a.length-pad;i++){
            a[pad+i]=(main[i]||0)+amount*(detail?.[i]||0);
            peak=Math.max(peak,Math.abs(a[pad+i]));
        }
        save(id,a,Math.min(.46,peak*level));
    }

    require('./selected.cjs')({rate,filter,save,uiOnly,miningOnly});
    if(!uiOnly)require('./mining.cjs')({rate,cut,filter,save});
    if(miningOnly)return;

    cue('paper_1',.066,cut('paper_03',163,319,.88,15,210,2650));
    cue('paper_2',.066,cut('paper_04',365,541,.94,16,210,2650));
    cue('reject',.081,cut('v2_wood_hit_02',7,166,.87,12,135,2550));
    cue('hire',.077,cut('paper_02',195,408,.86,23,175,2540),
        cut('wooden_03',33,167,.97,13,155,3110),.73);
    cue('upgrade',.080,cut('tools_02',278,494,.92,15,170,2470),
        cut('zipclick',93,174,.67,10,230,2140),.43);
    cue('sale_1',.079,cut('dice4',0,90,.75,7,140,2190),
        cut('1_Coins',132,244,.64,12,290,2320),.235);
    cue('sale_2',.079,cut('dice3',152,249,.77,10,160,2350),
        cut('5_Coins',86,230,.65,13,280,2260),.235);
    cue('tired',.061,cut('v2_air_03',37,256,.68,10,160,1640));

    // Pouch feedback follows the pick. The rustle and stone share one onset.
    for(const [i,t] of [119,148,373].entries()){
        cue('collect_'+(i+1),.084,cut('paper_04',t,t+126,.93,11,295,2200),
            cut('v2_stones_01',16,98,.76+.045*i,9,205,2240),.70,125);
    }
    cue('full',.084,cut('wooded_box_open',26,148,.77,13,156,2350),
        cut('paper_01',67,192,.87,14,192,2330),.48);
    cue('clear',.062,cut('paper_02',200,438,.70,20,156,2200),
        cut('5_Coins',89,254,.68,16,230,2220),.30);
};
