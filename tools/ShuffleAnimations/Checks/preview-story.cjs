'use strict';
// A local visual comparison. Inspect the actual packaged pose streams and
// render quads from the native origins. Never ship the reference artwork.
const fs=require('node:fs'),path=require('node:path'),assert=require('node:assert/strict');
const zlib=require('node:zlib');
const {archive,cursor,unpack,digest,screen,tag}=require('./story-reader.cjs');
const [root,payload]=process.argv.slice(2).map(x=>fs.realpathSync(x));
const {Cel}=require(path.join(root,'src/cel.cjs'));
const {assemble}=require(path.join(root,'src/story/scenes.cjs'));
const {group}=require(path.join(root,'src/atlas.cjs'));
const out=path.join(root,'Story'),dir=path.join(out,'data');
fs.mkdirSync(dir,{recursive:true});
function write(name,body){
 const filename=path.join(dir,name),tmp=filename+'.writing';
 fs.writeFileSync(tmp,body);fs.renameSync(tmp,filename);
}
function pack(name){
 const sheet=new Map();
 function add(c){
  if(!c||!c.n)return null;
  const key=c.w+'x'+c.h+'-'+digest(c.rgba().data);
  if(!sheet.has(key))sheet.set(key,{c,refs:[]});
  const ref=[0,0,c.w,c.h,c.x,c.y];sheet.get(key).refs.push(ref);
  return ref;
 }
 function save(){
  const cells=[...sheet.values()].sort((a,b)=>b.c.h-a.c.h||b.c.w-a.c.w);
  let x=0,y=0,h=0,w=1024;
  for(const item of cells){
   const {c,refs}=item;
   if(x+c.w>w){x=0;y+=h;h=0}
   for(const ref of refs){ref[0]=x;ref[1]=y}
   x+=c.w;h=Math.max(h,c.h);
  }
  assert(y+h>0&&y+h<=16384,name+' height '+(y+h));
  const page=new Cel(0,0,w,y+h);
  for(const {c,refs}of cells)page.blit(c,refs[0][0]-c.x,refs[0][1]-c.y);
  const png=page.png({deflateLevel:3});
  write(name+'.png',png);
  // Reopen the local file and check every distinct crop. Positions remain
  // in source coordinates. No fractional rescaling or smoothing.
  const verify=Cel.file(path.join(dir,name+'.png'));
  for(const {c,refs}of cells)assert(c.rgba().data.equals(verify.crop(...refs[0].slice(0,4)).rgba().data),name);
  return cells.length;
 }
 return {add,save};
}
const LEAD={1:8,2:1};
function addLead(actor,pack,groups){
 const {id,game,tag:key}=actor,poses={};
 const {b,u,i,s,bytes,text,many,end}=cursor(zlib.inflateRawSync(fs.readFileSync(path.join(payload,key+'.lead'))));
 assert.equal(bytes(4).toString(),'HAC2');assert.equal(b(),game);assert.equal(b(),id);
 const pics=many(u(),()=>{const w=u(),h=u();return {w,h,rgba:bytes(4*w*h)}});
 for(let k=u();k--;){
  const bank=u(),mode=b(),kind=text(),code=text(),n=u(),p=u(),g=groups[bank];
  for(let j=u();j--;){
   const orig=u(),pattern=u(),x=s(),y=s(),count=b(),slot=b(),pic=u(),changes=[];
   const parts=many(count,()=>{
    const part=[text(),i(),s(),s(),s(),s()];
    changes.push([b(),s(),s()]);return part;
   });
   if(!g||mode!==0)continue;
   assert.equal(orig,pattern);assert.equal(g.game,game);assert.equal(g.code,code);
   assert.equal(g.frames[pattern].layers.length,count);
   const rec=screen({frame:{parts,x,y,game},slots:[slot]},pics[pic],Cel);
   poses[bank+'.'+pattern]=[pack.add(rec),changes];
   g.frames[pattern].hero=LEAD[game];
  }
 }
 end();return poses;
}
function roleKey(game,id){return group(game,id)}
function native(data,ctx,assets){
 const {src}=ctx,groups={};
 for(const f of data.frames){
  const {game,bank,code,pattern:p}=f;
  const tf=ctx.tables.get(bank+'.'+p);assert(tf);
  if(!groups[bank]){
   const op=tf.op;
   const frames=op.patterns.map((row,i)=>{
    const layers=src.layers(tf.key,i).map(l=>assets.add(l.cel?.trim()));
    return {layers,cast:[]};
   });
   const seq=op.sequences.map((seq,id)=>({
    id,mode:seq.timer_flg,loop:seq.loop_flg,blend:seq.abe_flg,
    beats:seq.timer_table.map(t=>[t.pattern_no,t.timer])
   }));
   groups[bank]={bank,game,code,kind:op.kind,frames,seq};
  }
  const g=groups[bank],frame=g.frames[p];
  assert.equal(f.cast.length,tf.cast.length);
  for(const [j,a] of f.cast.entries()){
   const r=tf.cast[j];
   assert.deepEqual([a.role,a.ordinal,a.slots],[r.role,r.ordinal,r.slots],bank+'.'+p);
   const {role,ordinal,slots,pose,note,contact}=r;
   frame.cast.push({role,ordinal,slots,pose,note,contact});
  }
  if(tf.alias)frame.alias=tf.alias;
 }
 for(const g of Object.values(groups)){
  for(const seq of g.seq)for(const [p] of seq.beats)assert(g.frames[p],g.bank+'.'+seq.id+' / '+p);
 }
 return groups;
}
async function run(){
 const ctx=await assemble(),data=archive(payload),ref=pack('original');
 assert.equal(ctx.frames.length,data.frames.length);
 const groups=native(data,ctx,ref),games={1:{},2:{}};
 const actors=ctx.src.q.cast.filter(a=>['lead','shuffle','large'].includes(a.pool));
 const donors=new Map();
 for(const a of actors){
  const {id,game,name,tag:key,pool}=a;
  const op=ctx.src.d.ops[a.field],pose=pool==='large'?({49:35,50:5,72:4,74:35})[id]:
    (op.sequences[0].timer_table[1]||op.sequences[0].timer_table[0]).pattern_no;
  const field=ref.add(ctx.src.cel(a.field,pose));assert(field,key);
  const section=data.map.get(tag(game,id));
  games[game][id]={id,name,key,pool,field,options:section?[...section.donors.keys()]:[]};
  donors.set(key,[]);
 }
 for(const block of data.blocks)donors.get(roleKey(block.section.game,block.donor)).push(block);
 const stats={groups:Object.keys(groups).length,actors:actors.length,nativeCrops:ref.save(),draws:0,hero:0,crops:0};
 for(const [j,a]of actors.entries()){
  const sheet=pack(a.tag),index={roles:{},fronts:{},hero:{}};
  for(const block of donors.get(a.tag)){
   const {section}=block,{pictures,indices,fronts}=unpack(block);
   for(const [ordinal,image] of fronts){
    const item=section.items[ordinal];
    const fg=screen({frame:item.frame,slots:[item.slots.at(-1)]},image,Cel);
    index.fronts[section.role+'.'+ordinal]=sheet.add(fg);
    stats.overprints=(stats.overprints||0)+1;
   }
   index.roles[section.role]=section.items.map(item=>{
    const c=screen(item,pictures[indices[item.ordinal]],Cel);
    assert(c.n>0);stats.draws++;return sheet.add(c);
   });
  }
  if(a.pool==='shuffle'){
   index.hero=addLead(a,sheet,groups);stats.hero+=Object.keys(index.hero).length;
  }
  stats.crops+=sheet.save();
  write(a.tag+'.js','window.onStoryActor('+JSON.stringify(a.tag)+','+JSON.stringify(index)+');\n');
  if((j+1)%20===0)console.log(a.tag,stats.draws);
 }
 for(const group of Object.values(groups)){
  const {frames}=group;
  group.members=[...new Set(frames.flatMap(f=>f.cast.map(s=>s.role)))];
  for(const q of group.seq)q.roles=[...new Set(q.beats.flatMap(([p])=>frames[p].cast.map(s=>s.role)))];
 }
 const index={hash:data.info.archive,games,groups,stats,lead:LEAD};
 write('index.js','window.STORY='+JSON.stringify(index)+';\n');
 console.log(stats);
}
run().catch(e=>{console.error(e);process.exitCode=1});
