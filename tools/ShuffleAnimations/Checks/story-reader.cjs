'use strict';
const assert=require('node:assert/strict'),fs=require('node:fs'),path=require('node:path'),crypto=require('node:crypto');
const {inflateRawSync}=require('node:zlib');
const digest=b=>crypto.createHash('sha256').update(b).digest('hex');
const tag=(game,role)=>game+'-'+role;
function cursor(buf){
 let off=0;
 const bytes=n=>{assert(n>=0&&off+n<=buf.length);off+=n;return buf.subarray(off-n,off)};
 const b=()=>bytes(1)[0],s=()=>bytes(2).readInt16LE(),u=()=>bytes(2).readUInt16LE(),i=()=>bytes(4).readUInt32LE();
 const many=(n,fn)=>Array.from({length:n},fn);
 const text=()=>bytes(b()).toString('ascii');
 return {b,s,u,i,bytes,text,many,end:()=>assert.equal(off,buf.length)};
}
function archive(out){
 const load=f=>fs.readFileSync(path.join(out,'StoryAtlas.'+f));
 const info=JSON.parse(load('info.json')),data=load('bin'),header=load('index');
 assert.equal(digest(data),info.archive);assert.equal(digest(header),info.index);
 const {b,s,u,i,bytes,text,many,end}=cursor(header);
 assert.equal(bytes(4).toString(),'ST04');const gameHash=text();
 const map=new Map();
 for(let k=u();k--;){
  const game=b(),role=b(),n=u(),name=tag(game,role);
  assert(!map.has(name));map.set(name,{game,role,n,items:new Array(n),donors:new Map()});
 }
 let offset=0;
 const blocks=many(i(),()=>{
  const game=b(),role=b(),donor=b(),size=i(),raw=i(),hash=bytes(32).toString('hex');
  const section=map.get(tag(game,role));
  assert(section&&!section.donors.has(donor)&&raw<=67108864&&size>0);
  const body=data.subarray(offset,offset+size);
  assert.equal(body.length,size);assert.equal(digest(body),hash);offset+=size;
  const block={section,donor,body,raw};
  section.donors.set(donor,block);
  return block;
 });
 assert.equal(offset,data.length);
 const frames=many(i(),()=>{
  const game=b(),bank=u(),kind=text(),code=text(),n=u(),p=u(),pattern=u(),x=s(),y=s();
  const parts=many(b(),()=>[text(),i(),s(),s(),s(),s()]);
  let frame={game,bank,kind,code,n,p,pattern,x,y,parts};
  const taken=new Set();
  frame.cast=many(b(),()=>{
   const role=b(),ordinal=u(),slots=[...bytes(b())],part=map.get(tag(game,role));
   assert(part&&ordinal<part.n&&!part.items[ordinal]&&slots.length);
   for(const slot of slots){assert(slot<parts.length&&!taken.has(slot));taken.add(slot)}
   const member={role,ordinal,slots,frame};
   part.items[ordinal]=member;return member;
  });
  return frame;
 });
 end();
 for(const sub of map.values())assert.equal(sub.items.filter(Boolean).length,sub.n);
 return {info,gameHash,data,frames,blocks,map};
}
function unpack(block){
 const {section,donor,raw,body}=block;
 const packed=inflateRawSync(body,{maxOutputLength:raw});
 assert.equal(packed.length,raw);
 const {bytes,b,u,many,end}=cursor(packed);
 assert.equal(bytes(4).toString(),'SAC4');
 assert.equal(b(),section.game);assert.equal(b(),section.role);assert.equal(b(),donor);
 assert.equal(u(),section.n);
 const image=()=>{
  const w=u(),h=u();assert(w&&h&&w<=512&&h<=512&&!(w%2||h%2));
  return {w,h,rgba:bytes(w*h*4)};
 };
 const pictures=many(u(),image);
 const indices=many(section.n,()=>u());
 const fronts=new Map();
 for(let k=u();k--;){
  const i=u(),member=section.items[i];
  assert(member&&member.slots.length===2&&member.slots[1]>member.slots[0]+1&&!fronts.has(i));
  fronts.set(i,image());
 }
 end();
 assert(indices.every(i=>i<pictures.length)&&new Set(indices).size===pictures.length);
 return {pictures,indices,fronts};
}
function screen(item,image,Cel){
 const {frame,slots}=item;
 const [name,flags,left,top,w,h]=frame.parts[slots[0]];
 const ox=frame.game===1?frame.x+8:0,oy=frame.game===1?frame.y+8:0;
 const x=left-ox+Math.ceil(w/2)-image.w/2,y=top-oy+Math.ceil(h/2)-image.h/2;
 const c=new Cel(x,y,image.w,image.h);
 for(let i=0,k=0;i<image.h;i++){
  const row=(flags&1?i:image.h-1-i)*image.w;
  for(let j=0;j<image.w;j++,k+=4){
   const pixel=image.rgba.readUInt32BE(k);
   if(pixel)c.p[row+(flags&2?image.w-1-j:j)]=pixel;
  }
 }
 return c.trim();
}
module.exports={archive,unpack,screen,cursor,digest,tag};
