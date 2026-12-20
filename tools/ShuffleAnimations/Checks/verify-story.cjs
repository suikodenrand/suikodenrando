'use strict';
// Decode the actual Unity bytes in draw order, invert the quad flags and
// compare a second, top-down hash including the signed world registration.
const path=require('node:path'),fs=require('node:fs'),crypto=require('node:crypto');
const assert=require('node:assert/strict');
const {archive,unpack,screen,tag}=require('./story-reader.cjs');
const [root,out]=process.argv.slice(2);
const source=f=>require(path.resolve(root,'src',f+'.cjs'));
const {Cel,Source}=source('cel'),{collect,identity}=source('story/scenes'),{detect,controls}=source('mixels');
const {csv,home}=source('atlas');
const pending=[],dots=[];
const assembly=JSON.parse(fs.readFileSync(path.join(root,'Index/Provenance.json'))).assembly;
const stack=new Int32Array(512*512);
function fragments(c){
 let n=0,dot=0,all=0,max=0,big=0,area=0;
 const w=c.w,h=c.h,p=c.p.slice();
 for(let k=0;k<p.length;k++){
  if(!p[k])continue;
  let top=1,count=0;stack[0]=k;p[k]=0;
  while(top){
   const i=stack[--top],x=i%w;
   count++;
   for(let a=i-w;a<=i+w;a+=w){
    if(a<0||a>=p.length)continue;
    for(let j=a-(x>0);j<=a+(x<w-1);j++)if(p[j]){p[j]=0;stack[top++]=j}
   }
  }
  n++;if(count<=2)dot+=count;if(count>=15)big++;
  if(count>max)max=count;area+=count;
 }
 return {area,n,dot,big,split:area-max};
}
async function verify(){
 controls();
 const arc=archive(out),src=new Source(),raw=collect(src),{frames,blocks,map,info}=arc;
 const subset=raw.frames.filter(f=>[1242,1312,1332,1567,1688].includes(f.bank));
 await src.loadExtra([...new Set(subset.map(f=>f.key))]);
 const depths=new Map();
 for(const f of subset){
  const r=f.cast[0];
  if(r.slots.length!==2||r.slots[1]<=r.slots[0]+1)continue;
  const [lo,hi]=r.slots,layers=src.layers(f.key,f.pattern),over=layers[hi].cel;
  const pts=[];
  over.each((x,y,color)=>{
   for(let k=hi-1;k>lo;k--){
    const under=layers[k].cel.get(x,y);
    if(under){if(color!==under)pts.push([x,y]);break}
   }
  });
   // The small isolated hand sprite includes one same-color fingertip.
   if(f.bank===1688&&f.pattern===62){
    assert.equal(pts.length,12);
    over.each((x,y,color)=>{if(color===0xbd4a10ff&&layers[1].cel.get(x,y)===color)pts.push([x,y])});
    assert.equal(pts.length,13);
   }
   // Only the island containing Clive's fingers extends over the grip.
   // The separate cape hem is not a hand and must leave the stock visible.
   if(f.bank===1688&&(f.pattern===64||f.pattern===65)){
    assert.equal(pts.length,18);
    const grip=pts.filter(([x])=>x<(f.pattern===64?0:8));
    assert.equal(grip.length,10);
    depths.set(f.bank+'.'+f.pattern+'.'+r.role,grip);
   }else if(pts.length)depths.set(f.bank+'.'+f.pattern+'.'+r.role,pts);
 }
 assert.equal(depths.size,26);assert.equal(info.depthMasks,depths.size);
 assert.equal(arc.gameHash,assembly);
 assert.equal(frames.length,raw.frames.length);assert.equal(map.size,raw.groups.size);
 for(const a of raw.groups.values()){
  let data=map.get(tag(a.game,a.role));
  assert.equal(data.n,a.rows.length);
  assert.deepEqual([...data.donors.keys()].sort((a,b)=>a-b),a.donors.map(x=>x.id).sort((a,b)=>a-b));
 }
 for(let i=0;i<frames.length;i++){
  const f=frames[i],r=raw.frames[i],{op,row}=r;
  assert.deepEqual([f.game,f.bank,f.kind,f.code,f.n,f.p,f.pattern,f.x,f.y],
   [r.game,r.bank,op.kind,op.code,op.n,op.p,r.pattern,row.center_x,row.center_y]);
  assert.deepEqual(f.parts,row.obj_table.map(o=>[o.sprite_name,o.flag,o.offset_x,o.offset_y,o.size_x,o.size_y]));
  assert.deepEqual(f.cast.map(q=>[q.role,q.ordinal,q.slots]),r.cast.map(q=>[q.role,q.ordinal,q.slots]));
  assert(!['player','battle'].includes(f.kind));
 }
 const proof=crypto.createHash('sha256'),rect=Buffer.alloc(8);
 const stats={frames:frames.length,blocks:blocks.length,pictures:0,rendered:0,overprints:0,overprintPixels:0,whole:0,local:0,semi:0,degenerate:0,bounds:0};
 let n=0;
 for(const block of blocks){
  const {section,donor}=block,{pictures,indices,fronts}=unpack(block);
  stats.pictures+=pictures.length;
  const metrics=new Map();
  for(const subject of section.items){
   const {frame:f,slots,role,ordinal}=subject;
   const index=indices[ordinal],image=pictures[index],art=screen(subject,image,Cel);
   assert(art.n>0&&art.w<=256&&art.h<=256);
   if(!metrics.has(index)){
    const checked=detect(art),parts=fragments(art);
    metrics.set(index,{checked,parts});
    if(checked.local)stats.local++;
    if(checked.whole)stats.whole++;
    stats.semi+=checked.semi;
    if(checked.local||checked.whole||checked.semi)pending.push([f.bank,f.pattern,role,donor,checked.whole||0,checked.local||'',checked.semi]);
   }
   const {parts}=metrics.get(index);
   if(parts.big>=2||parts.dot>=3||parts.split>=24) dots.push([f.bank,f.pattern,role,donor,parts.area,parts.big,parts.split,parts.dot,parts.n]);
   if(parts.area<12)stats.degenerate++;
   if(art.x< -512||art.y< -512||art.X>512||art.Y>512)stats.bounds++;
   rect.writeInt16LE(art.x);rect.writeInt16LE(art.y,2);rect.writeUInt16LE(art.w,4);rect.writeUInt16LE(art.h,6);
   proof.update(rect);proof.update(art.rgba().data);stats.rendered++;
   const pts=depths.get(f.bank+'.'+f.pattern+'.'+role);
   assert.equal(fronts.has(ordinal),!!pts);
   if(pts){
    const top=screen({frame:f,slots:[slots.at(-1)]},fronts.get(ordinal),Cel);
    let matched=0;
    for(const [x,y]of pts){
     const val=art.get(x,y);
     // Native field colors use 254 and authored opaque strokes also
     // use 255. Compare all four channels, including the original alpha.
     if(val){assert([254,255].includes(val&255));assert.equal(top.get(x,y),val);matched++}
    }
    assert(matched>0&&matched===top.n,'Broken hand/object overlap '+[f.bank,f.pattern,role,donor]);
    rect.writeInt16LE(top.x);rect.writeInt16LE(top.y,2);rect.writeUInt16LE(top.w,4);rect.writeUInt16LE(top.h,6);
    proof.update(rect);proof.update(top.rgba().data);stats.overprints++;stats.overprintPixels+=matched;
   }
  }
  if(++n%1500===0)console.log(n,'blocks',stats.rendered,'registrations');
 }
 const top=proof.digest('hex');
 assert.equal(top,info.proof,'Artwork or its registration changed during packing.');
 assert.equal(info.pictures,stats.pictures);assert.equal(info.drawings,stats.rendered);
 assert.equal(stats.overprints,1924);assert.equal(stats.overprints,info.overprints);assert.equal(stats.overprintPixels,info.overprintPixels);
 const report=path.resolve(out,'..');
 csv(path.relative(home,path.join(report,'story-grid.csv')),[['Bank','Pattern','Role','Actor','Whole','Local','Alpha'],...pending]);
 csv(path.relative(home,path.join(report,'story-components.csv')),[['Bank','Pattern','Role','Actor','Area','Large','Detached','Tiny','Parts'],...dots]);
 fs.writeFileSync(path.join(report,'story-audit.json'),JSON.stringify({stats,top,components:dots.length},null,2)+'\n');
 console.log(JSON.stringify(stats),'component review rows',dots.length);
 assert.equal(stats.bounds,0);
 assert.equal(stats.degenerate,0);
 assert.equal(stats.whole+stats.local+stats.semi,0,'Inspect pitch and palette before packing.');
}
verify().catch(e=>{console.error(e);process.exitCode=1});
