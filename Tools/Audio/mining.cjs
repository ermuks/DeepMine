// Air movement before the strike. Recordings/Mining/takes.csv identifies each cut.
module.exports=function mining({rate,cut,filter,save}){
    const take=(name,i,...args)=>cut('Mining/'+name+i,...args);
    function mix(id,level,parts){
        const length=Math.max(...parts.map(([a,,ms])=>a.length+Math.round(ms*rate/1000)));
        const out=new Float32Array(length);
        for(const [a,g,ms] of parts){
            const start=Math.round(rate*ms/1000);
            for(let i=0;i<a.length;i++)out[i+start]+=g*a[i];
        }
        // Round individual peaks without extending the strike.
        for(let i=0;i<out.length;i++)out[i]=2*Math.tanh(.5*out[i]);
        // Match the energy of one stroke across takes using a fixed 200ms
        // reference. Cap peaks without compressing the tail.
        let sum=0,peak=0;
        for(const x of out){sum+=x*x;peak=Math.max(peak,Math.abs(x));}
        const rms=Math.sqrt(sum/(rate*.2));
        save(id,out,Math.min(.45,peak*level/rms));
    }
    for(let i=1;i<=3;i++){
        const air=take('swing',i,0,180,1.0,36,210,5100);
        filter(air,230,true);
        mix('swing_'+i,.032,[[air,1,0],[cut('v2_air_03',21,178,.97,42,520,2980),.20,13]]);
    }
};
