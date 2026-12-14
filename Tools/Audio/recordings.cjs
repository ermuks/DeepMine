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

    if(!uiOnly)require('./mining.cjs')({rate,cut,filter,save});
    if(miningOnly)return;

    // One contact from each of three different rolls of a wooden die.
    cue('click_1',.085,cut('dice3',151,237,.78,10,148,2580),
        cut('paper_02',201,289,.9,12,210,2560),.40);
    cue('click_2',.085,cut('dice4',0,87,.74,6,153,2590),
        cut('paper_02',231,336,.94,14,210,2510),.40);
    cue('click_3',.085,cut('dice1',52,99,.76,10,156,2570),
        cut('paper_02',216,310,.91,13,210,2550),.40);
    cue('toggle_1',.082,cut('v2_switch_01',5,100,.79,7,160,2460));
    cue('toggle_2',.082,cut('v2_switch_02',10,106,.79,7,160,2460));
    cue('open',.085,cut('wooded_box_open',27,147,.97,13,150,3190),
        cut('paper_02',198,386,.94,16,310,2840),.44);
    cue('back',.077,cut('v2_wood_04',17,135,.83,9,150,3170),
        cut('paper_04',118,246,.89,12,260,2750),.31);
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
    cue('depart',.065,cut('tools_01',169,373,.80,23,180,2380));
    cue('return',.064,cut('wooded_box_open',149,355,.86,19,105,2180),
        cut('paper_02',213,453,.79,17,195,2350),.60);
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
