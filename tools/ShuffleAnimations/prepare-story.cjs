'use strict';
// Local-only. Compile the supplied actor art at its native pixel pitch,
// grouped by the saved role/donor pair so only the current cast is loaded.
const fs=require('node:fs'),path=require('node:path'),zlib=require('node:zlib'),crypto=require('node:crypto');
const assert=require('node:assert/strict');
const {register}=require('./register.cjs');
const sha=b=>crypto.createHash('sha256').update(b).digest();
const hash=b=>sha(b).toString('hex');
const u8=x=>{assert(Number.isInteger(x)&&x>=0&&x<256);return Buffer.from([x])};
const u16=x=>{let b=Buffer.allocUnsafe(2);b.writeUInt16LE(x);return b};
const i16=x=>{let b=Buffer.allocUnsafe(2);b.writeInt16LE(x);return b};
const u32=x=>{let b=Buffer.allocUnsafe(4);b.writeUInt32LE(x);return b};
const text=s=>{
 assert(s&&s.length<128&&/^[a-zA-Z0-9_]+$/.test(s),'Unrecognised stock name '+s);
 return Buffer.concat([u8(s.length),Buffer.from(s,'ascii')]);
};
const gameHash='e093f175eaf3734d293ca0a236c652dd7fcc72ea5fa10d7b21103edf12f11c3a';
function check(root){
 const proof=JSON.parse(fs.readFileSync(path.join(root,'Index','Provenance.json'),'utf8'));
 assert.equal(proof.assembly,gameHash);
}
function spec(f){
 const {op,row}=f,parts=row.obj_table;
 const buf=[u8(f.game),u16(f.bank),text(op.kind),text(op.code),u16(op.n),u16(op.p),u16(f.pattern),
  i16(row.center_x),i16(row.center_y),u8(parts.length)];
 for(const o of parts)buf.push(text(o.sprite_name),u32(o.flag),i16(o.offset_x),i16(o.offset_y),i16(o.size_x),i16(o.size_y));
 buf.push(u8(f.cast.length));
 for(const r of f.cast)buf.push(u8(r.role),u16(r.ordinal),u8(r.slots.length),Buffer.from(r.slots));
 return Buffer.concat(buf);
}
function bump(obj,key,n=1){obj[key]=(obj[key]||0)+n}
function rawBlock(group,actor,cast,perform,stats,proof,alias,foreground){
 let g=group.game,b=group.role,id=actor.id,artist=cast.get(g,id);
 const cells=[],ids=new Map(),picks=[],fronts=[];
 for(let r of group.rows){
  const {art,method}=perform(r,artist,cast);
  const data=register(g,r.row,r.row.obj_table[r.slots[0]],art);
  const dig=hash(data);
  if(!ids.has(dig)){
   ids.set(dig,cells.length);cells.push(data);stats.pixels+=(data.length-4)/4;stats.pictures++;
  }
  const num=ids.get(dig);picks.push(u16(num));
  // Independent, top-down cropped registration and bytes for the verifier.
  if(r.props)r.props.each((x,y,v)=>assert.equal(art.get(x,y),v,'Lost foreground '+r.bank+'.'+r.pattern));
  const top=Buffer.concat([i16(art.x),i16(art.y),u16(art.w),u16(art.h),art.rgba().data]);
  proof.update(top);
  const overlay=foreground(r,art);
  if(overlay){
   fronts.push(u16(r.ordinal),register(g,r.row,r.row.obj_table[r.slots.at(-1)],overlay));
   stats.overprints++;stats.overprintPixels+=overlay.n;
   proof.update(Buffer.concat([i16(overlay.x),i16(overlay.y),u16(overlay.w),u16(overlay.h),overlay.rgba().data]));
  }
  if(alias.has(r)){
   const key=alias.get(r);
   if(key.digest!==null)assert.equal(key.digest,dig,'Ambiguous identical bank '+r.bank+'.'+r.pattern+' for '+actor.tag);
   else key.digest=dig;
  }
  bump(stats.methods,method);stats.drawings++;bump(stats.byGame,g);
 }
 for(let key of alias.values())key.digest=null;
 const raw=Buffer.concat([Buffer.from('SAC4'),u8(g),u8(b),u8(id),u16(group.rows.length),u16(cells.length),...cells,...picks,u16(fronts.length/2),...fronts]);
 assert(raw.length<=67108864);
 const data=zlib.deflateRawSync(raw,{level:6});
 assert(data.length<=16777216);
 stats.raw+=raw.length;stats.compressed+=data.length;stats.maxBlock=Math.max(stats.maxBlock,raw.length);
 return {data,meta:Buffer.concat([u8(g),u8(b),u8(id),u32(data.length),u32(raw.length),sha(data)])};
}
async function prepare(root,out,options={}){
 check(root);
 const imp=f=>require(path.join(root,'src',f+'.cjs'));
 const {assemble,sectionNames}=imp('story/scenes'),{Cast}=imp('story/cast');
 const {analyze}=imp('story/fit'),{perform}=imp('story/acting');
 const {foreground}=imp('story/depth');
 const {write,count,unique}=imp('atlas');
 const {src,rows,groups,frames,tables}=await assemble(undefined,options.sections||sectionNames,options.filter||(()=>true));
 const cast=new Cast(src);
 let act=0,raw=0;
 const summary={actors:groups.size,banks:unique(frames.map(f=>f.bank)).length,patterns:frames.length,roles:rows.length,
  pairs:0,drawings:0,pictures:0,pixels:0,compressed:0,raw:0,maxBlock:0,methods:{},byGame:{},
  depthMasks:rows.filter(r=>r.depth).length,overprints:0,overprintPixels:0,
  perGame:[1,2].map(game=>({game,actors:[...groups.values()].filter(q=>q.game===game).length,
   banks:unique(frames.filter(f=>f.game===game).map(f=>f.bank)).length,
   patterns:frames.filter(f=>f.game===game).length,subjects:rows.filter(r=>r.game===game).length})),
  shared:frames.filter(f=>f.cast.length>1).length,aliases:frames.filter(f=>f.alias).length,
  carry:frames.filter(f=>f.cast.some(r=>r.contact)).length,foregrounds:rows.filter(r=>r.props).length,
  backgrounds:rows.filter(r=>r.back).length,slots:rows.reduce((s,r)=>s+r.slots.length,0),
  maxSlots:Math.max(...frames.map(f=>f.row.obj_table.length))};
 const alias=new Map();
 for(let f of frames)if(f.alias){
  const twin=tables.get(f.alias+'.'+f.pattern);
  for(let r of f.cast){
   let a=twin.cast.find(t=>t.role===r.role),marker=alias.get(a)||{digest:null};alias.set(a,marker);alias.set(r,marker);
  }
 }
 console.log(summary.perGame);
 analyze({src,rows,groups,frames,byActor:new Map(rows.map(r=>[[r.bank,r.pattern,r.role].join('.'),r]))},cast);
 const names=[...groups.values()].sort((a,b)=>a.game-b.game||a.role-b.role);
 const parts=names.map(g=>Buffer.concat([u8(g.game),u8(g.role),u16(g.rows.length)]));
 const proofs=crypto.createHash('sha256'),archive=crypto.createHash('sha256');
 const meta=[],tmp=path.join(out,'StoryAtlas.bin.tmp');
 fs.mkdirSync(out,{recursive:true});
 const fd=fs.openSync(tmp,'w');
 try{
  for(let actor of src.q.cast.filter(a=>['lead','large','shuffle'].includes(a.pool))){
   let used=false;
   for(let group of names){
    if(!group.donors.includes(actor))continue;
    const block=rawBlock(group,actor,cast,perform,summary,proofs,alias,foreground);
    assert.equal(fs.writeSync(fd,block.data),block.data.length);
    archive.update(block.data);meta.push(block.meta);used=true;
   }
   if(used&&++act%10===0)console.log(actor.tag,summary.drawings,'drawings',Math.round(summary.compressed/1048576)+' MiB');
  }
 }finally{fs.closeSync(fd)}
 summary.pairs=meta.length;
 assert.equal(summary.pairs,names.reduce((v,g)=>v+g.donors.length,0));
 assert.equal(summary.drawings,names.reduce((v,g)=>v+g.rows.length*g.donors.length,0));
 const index=Buffer.concat([Buffer.from('ST04'),text(gameHash),u16(groups.size),...parts,u32(meta.length),...meta,u32(frames.length),...frames.map(spec)]);
 summary.proof=proofs.digest('hex');summary.archive=archive.digest('hex');summary.index=hash(index);
 fs.renameSync(tmp,path.join(out,'StoryAtlas.bin'));
 write(path.join(out,'StoryAtlas.index'),index);
 write(path.join(out,'StoryAtlas.info.json'),JSON.stringify(summary,null,2)+'\n');
 console.log(JSON.stringify(summary));
 return summary;
}
if(require.main===module){
 const [atlas,destination]=process.argv.slice(2);
 assert(atlas&&destination,'Usage: node prepare-story.cjs <Hero-Atlas> <private output>');
 prepare(fs.realpathSync(atlas),path.resolve(destination)).catch(e=>{console.error(e);process.exitCode=1});
}
module.exports={prepare};
