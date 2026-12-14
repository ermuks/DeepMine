// Minimal PNG reader/writer (8-bit, non-interlaced) using only built-in zlib.
const zlib=require('zlib'),fs=require('fs'),path=require('path');
function readPNG(file){const b=fs.readFileSync(file);let p=8,w,h,bd,ct,il,idat=[],plte,trns;
 while(p<b.length){const len=b.readUInt32BE(p),type=b.toString('latin1',p+4,p+8),d=b.subarray(p+8,p+8+len);p+=12+len;
  if(type==='IHDR'){w=d.readUInt32BE(0);h=d.readUInt32BE(4);bd=d[8];ct=d[9];il=d[12];}
  else if(type==='IDAT')idat.push(d);else if(type==='PLTE')plte=d;else if(type==='tRNS')trns=d;else if(type==='IEND')break;}
 if(bd!==8||il!==0)throw new Error('unsupported png '+file);
 const ch={0:1,2:3,3:1,4:2,6:4}[ct],raw=zlib.inflateSync(Buffer.concat(idat)),stride=w*ch,out=Buffer.alloc(w*h*4);
 let prev=Buffer.alloc(stride),q=0;
 for(let y=0;y<h;y++){const f=raw[q++],cur=Buffer.from(raw.subarray(q,q+stride));q+=stride;
  for(let i=0;i<stride;i++){const a=i>=ch?cur[i-ch]:0,bb=prev[i],c=i>=ch?prev[i-ch]:0;let v=cur[i];
   if(f===1)v+=a;else if(f===2)v+=bb;else if(f===3)v+=(a+bb)>>1;else if(f===4){const pp=a+bb-c,pa=Math.abs(pp-a),pb=Math.abs(pp-bb),pc=Math.abs(pp-c);v+=(pa<=pb&&pa<=pc)?a:(pb<=pc?bb:c);}
   cur[i]=v&255;}
  for(let x=0;x<w;x++){const o=(y*w+x)*4;
   if(ct===6){out[o]=cur[x*4];out[o+1]=cur[x*4+1];out[o+2]=cur[x*4+2];out[o+3]=cur[x*4+3];}
   else if(ct===2){out[o]=cur[x*3];out[o+1]=cur[x*3+1];out[o+2]=cur[x*3+2];out[o+3]=255;}
   else if(ct===3){const i=cur[x];out[o]=plte[i*3];out[o+1]=plte[i*3+1];out[o+2]=plte[i*3+2];out[o+3]=trns&&i<trns.length?trns[i]:255;}
   else if(ct===0){out[o]=out[o+1]=out[o+2]=cur[x];out[o+3]=255;}
   else {out[o]=out[o+1]=out[o+2]=cur[x*2];out[o+3]=cur[x*2+1];}}
  prev=cur;}
 return {w,h,d:out};}
const CRC=(()=>{const t=new Uint32Array(256);for(let n=0;n<256;n++){let c=n;for(let k=0;k<8;k++)c=c&1?0xedb88320^(c>>>1):c>>>1;t[n]=c>>>0;}return t;})();
function crc(buf){let c=0xffffffff;for(let i=0;i<buf.length;i++)c=CRC[(c^buf[i])&255]^(c>>>8);return (c^0xffffffff)>>>0;}
function chunk(type,data){const b=Buffer.alloc(12+data.length);b.writeUInt32BE(data.length,0);b.write(type,4,'latin1');data.copy(b,8);b.writeUInt32BE(crc(b.subarray(4,8+data.length)),8+data.length);return b;}
function writePNG(file,img){const {w,h,d}=img,raw=Buffer.alloc((w*4+1)*h);
 for(let y=0;y<h;y++){raw[y*(w*4+1)]=0;d.copy(raw,y*(w*4+1)+1,y*w*4,(y+1)*w*4);}
 const ih=Buffer.alloc(13);ih.writeUInt32BE(w,0);ih.writeUInt32BE(h,4);ih[8]=8;ih[9]=6;
 fs.mkdirSync(path.dirname(file),{recursive:true});
 fs.writeFileSync(file,Buffer.concat([Buffer.from([137,80,78,71,13,10,26,10]),chunk('IHDR',ih),chunk('IDAT',zlib.deflateSync(raw,{level:9})),chunk('IEND',Buffer.alloc(0))]));}
function newImg(w,h){return {w,h,d:Buffer.alloc(w*h*4)};}
function blit(dst,src,dx,dy){for(let y=0;y<src.h;y++)for(let x=0;x<src.w;x++){const X=dx+x,Y=dy+y;if(X<0||Y<0||X>=dst.w||Y>=dst.h)continue;const s=(y*src.w+x)*4;if(src.d[s+3]<128)continue;src.d.copy(dst.d,(Y*dst.w+X)*4,s,s+4);}}
function scale(img,k){const o=newImg(img.w*k,img.h*k);for(let y=0;y<o.h;y++)for(let x=0;x<o.w;x++)img.d.copy(o.d,(y*o.w+x)*4,((y/k|0)*img.w+(x/k|0))*4,((y/k|0)*img.w+(x/k|0))*4+4);return o;}
function fill(img,r,g,b,a=255){for(let i=0;i<img.w*img.h;i++){img.d[i*4]=r;img.d[i*4+1]=g;img.d[i*4+2]=b;img.d[i*4+3]=a;}return img;}
module.exports={readPNG,writePNG,newImg,blit,scale,fill};
