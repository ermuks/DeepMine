// usage: node preview.js <srcRoot> <outName> <scale> <file1> <file2> ...   (files relative to each variant / or Portraits)
const {readPNG,writePNG,newImg,blit,scale,fill}=require('./png');
const [root,out,k,...files]=process.argv.slice(2);const V=['Player','Worker_01','Worker_02','Worker_03','Worker_04','Worker_05','Worker_06'];
const rows=files.map(f=>V.map(v=>readPNG(f==='PORTRAIT'?`${root}/Portraits/${v}.png`:`${root}/Characters/${v}/${f}.png`)));
const cw=Math.max(...rows.flat().map(i=>i.w))+4,W=cw*V.length,H=rows.reduce((s,r)=>s+r[0].h+4,0);
const sheet=fill(newImg(W,H),150,150,160);let y=2;
for(const r of rows){r.forEach((im,i)=>blit(sheet,im,i*cw+2,y));y+=r[0].h+4;}
writePNG(`preview/${out}.png`,scale(sheet,+k));
