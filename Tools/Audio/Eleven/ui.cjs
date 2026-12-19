const fs=require('node:fs'),path=require('node:path');
module.exports=function inspect(folder){
    const ids=['hover_1','hover_2','hover_3','click_1','click_2','click_3','toggle_1','toggle_2','paper_1','paper_2',
        'open','back','hire','reject','skills','resumes','crew','atlas','journal','upgrade','install','relic'];
    const failures=[];
    for(const id of ids){
        const wav=fs.readFileSync(path.join(folder,id+'.wav'));
        if(wav.readUInt32LE(24)!==48000||wav.readUInt16LE(22)!==1||wav.readUInt16LE(34)!==16)
            throw Error('Expect mono PCM16 at 48 kHz for '+id);
        const pcm=new Int16Array(wav.buffer,wav.byteOffset+44,(wav.length-44)/2);
        const click=/^click_/.test(id);
        const short=click||id.startsWith('toggle_')||id.startsWith('hover_');
        const window=(short?10:30)*48,frames=[];
        for(let i=0;i+window<=pcm.length;i+=48){
            let sum=0;
            for(let j=0;j<window;j++)sum+=pcm[i+j]**2;
            frames.push(sum);
        }
        const top=Math.max(...frames);
        const db=x=>10*Math.log10(Math.max(1e-10,x/top));
        const attack=frames.findIndex(v=>db(v)>=-23);
        const peak=frames.indexOf(top)+window/96;
        const release=frames.findIndex((v,i)=>i>frames.indexOf(top)&&db(v)<-10);
        const second=release>=0?db(Math.max(...frames.slice(release))):-100;
        const end=Math.max(...Array.from(pcm.slice(-48),Math.abs));
        // Only a simple button has a single contact. A folder turning or an
        // unlock can have several distinct textures before the fade.
        const ok=top>0 && attack<=80 && end<330 && pcm.at(-1)===0 &&
            (!short || (peak<92 && pcm.length<=.19*48000 && second< -6)) &&
            (!click || peak<50);
        console.log([id,'start '+attack+' ms','peak '+peak+' ms','rebound '+second.toFixed(1)+' dB','end '+end,ok?'PASS':'FAIL'].join(', '));
        if(!ok)failures.push(id);
    }
    if(failures.length)throw Error('Review these transients: '+failures.join(', '));
};
