// Field recordings only. Recordings/Mining/takes.csv identifies each cut.
module.exports=function mining({rate,cut,filter,save}){
    const take=(name,i,...args)=>cut('Mining/'+name+i,...args);
    function mix(id,level,parts){
        const length=Math.max(...parts.map(([a,,ms])=>a.length+Math.round(ms*rate/1000)));
        const out=new Float32Array(length);
        for(const [a,g,ms] of parts){
            const start=Math.round(rate*ms/1000);
            for(let i=0;i<a.length;i++)out[i+start]+=g*a[i];
        }
        // Round individual stone spikes without extending the strike.
        for(let i=0;i<out.length;i++)out[i]=2*Math.tanh(.5*out[i]);
        // Match the energy of one stroke across takes using a fixed 200ms
        // reference. Cap peaks without compressing the tail.
        let sum=0,peak=0;
        for(const x of out){sum+=x*x;peak=Math.max(peak,Math.abs(x));}
        const rms=Math.sqrt(sum/(rate*.2));
        save(id,out,Math.min(.45,peak*level/rms));
    }
    for(let i=1;i<=6;i++){
        // Soft soil gives way continuously. Keep the grit below the trowel.
        mix('earth_'+i,.043,[
            [take('trowel',i,0,247,.94,16,172,3740),1,0],
            [take('grit',i,0,194,.77,20,330,3240),.68,24]
        ]);
        // One dry contact. The splitting rock adds weight below the rubble.
        mix('stone_'+i,.036,[
            [take('stone',i,0,192,.87,9,130,3540),1,0],
            [take('split',1,0,154,.94,4,112,3100),.61,6],
            [take('gravel',i,0,165,.93,12,185,2870),.33,29]
        ]);
        // Vary the chip timing per take. A little loose gravel softens
        // the gap between the contact and the fragment breaking free.
        const chipDelay=[44,36,48,33,45,39][i-1];
        mix('ore_'+i,.034,[
            [take('pick',i,0,118,.86,9,140,2430),.83,0],
            [take('pick',i,13,94,.72,9,1900,3390),.135,14],
            [take('vein',i,0,112,.81,9,320,2670),.66,6],
            [take('shards',i,0,148,.87,11,180,3380),.42,chipDelay],
            [take('gravel',i,6,185,.85,18,210,2840),.16,26]
        ]);
    }
    for(let i=1;i<=3;i++){
        const air=take('swing',i,0,180,1.0,36,210,5100);
        filter(air,230,true);
        mix('swing_'+i,.032,[[air,1,0],[cut('v2_air_03',21,178,.97,42,520,2980),.20,13]]);
    }
    for(let i=1;i<=2;i++)mix('blocked_'+i,.033,[
        [take('stop',i,0,137,.82,10,115,3590),1,0],
        [take('gravel',i,0,112,.95,12,240,3900),.32,7]
    ]);
};
