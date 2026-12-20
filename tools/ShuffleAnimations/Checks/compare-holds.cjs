'use strict';
// Decode both endpoints of the held actions from the shipped cells in
// game coordinates. Native effect / background slots remain independent.
const path=require('node:path'),assert=require('node:assert/strict');
const {archive,tag,unpack,screen}=require('./story-reader.cjs');
const [root,out]=process.argv.slice(2);
const source=file=>require(path.resolve(root,'src',file+'.cjs'));
const {Cel}=source('cel'),{assemble,identity}=source('story/scenes');
const {anchor,equal}=source('story/holds');
const specific=[
 [346,28,10,11],[340,45,2,4],[340,45,17,18],[332,2,6,14],
 [267,20,3,4],[331,4,12,24],[340,17,10,12],[340,17,8,13],
 [1694,26,1,4,7],
 [1564,45,0,14],[1564,45,1,19,20,21,22,23,24],[1564,45,3,25,26,27,28,29,30],
 [1564,45,5,31,32,33,34,35,36],
 [1687,6,36,70],[1687,6,37,69],[1687,6,40,68],[1687,6,45,67],
 [1687,6,46,66],[1687,6,54,56,58,60,61,62,63,64,65],[1687,6,55,59]
];
async function main(){
 const ctx=await assemble(),arc=archive(out),pairs=new Map();
 anchor(ctx);
 function add(q,r){
  assert(q&&r);assert(r.role===q.role&&q.bank===r.bank);
  assert(equal(r.original,q.original),'Different source at '+identity(r));
  const list=pairs.get(r.owner.tag)||[];
  list.push([q,r]);pairs.set(r.owner.tag,list);
 }
 for(const r of ctx.rows)if(r.heldAt){assert(!r.heldAt.heldAt);add(r.heldAt,r)}
 for(const [b,role,p,...others]of specific){
  for(const t of others)add(ctx.byActor.get([b,p,role].join('.')),ctx.byActor.get([b,t,role].join('.')));
 }
 const stats={pairs:0,I:0,II:0,prone:0,flashes:0};
 for(const [key,group]of ctx.groups){
  const tasks=pairs.get(key)||[];
  const flashes=group.rows.filter(r=>[1060,1646].includes(r.bank)&&r.flash&&r.natural!=null);
  if(!tasks.length&&!flashes.length)continue;
  stats.pairs+=tasks.length;
  const section=arc.map.get(tag(group.game,group.role));
  for(const [actor,block]of section.donors){
   const {pictures,indices}=unpack(block),decoded=new Map();
   function art(r){
    if(decoded.has(r.ordinal))return decoded.get(r.ordinal);
    const x=section.items[r.ordinal];
    assert.equal(x.frame.bank,r.bank);assert.equal(x.frame.pattern,r.pattern);
    const c=screen(x,pictures[indices[r.ordinal]],Cel);
    decoded.set(r.ordinal,c);return c;
   }
   for(const [q,r]of tasks){
    assert(equal(art(r),art(q)),identity(q)+' to '+identity(r)+' drift for '+actor);
    stats[group.game===1?'I':'II']++;
   }
   if(group.game===2&&group.role===26){
    const views=group.rows.filter(r=>r.bank===1694).map(art);
    assert.equal(views.length,10);
    for(const c of views)assert.equal(c.Y,views[0].Y,'Moving ground at 1694 for '+actor);
    assert(!equal(views[0],views[3]),'Missing lift at 1694 for '+actor);
    if(![42,48,75,76,77,78,79].includes(actor)){
     const feet=views[0].filter((x,y,c)=>x>=17&&y>=-10?c:0);
     assert(feet.n>0,'Missing boot '+actor);
     for(const frame of views)feet.each((x,y,c)=>assert.equal(frame.get(x,y),c,'Sliding boot '+actor));
    }
    stats.prone+=views.length;
   }
   for(const r of flashes){
    const q=ctx.byActor.get([r.bank,r.natural,r.role].join('.'));
    const live=art(q),fx=art(r),dx=r.original.x-q.original.x,dy=r.original.y-q.original.y;
    assert.equal(live.n,fx.n,'Flash area '+identity(r)+' '+actor);
    live.each((x,y)=>assert(fx.get(x+dx,y+dy),'Flash movement '+identity(r)+' '+actor));
    stats.flashes++;
   }
  }
 }
 assert(stats.I===600&&stats.II>7400&&stats.prone===740&&stats.flashes>=148);
 console.log(JSON.stringify(stats));
}
main().catch(e=>{console.error(e);process.exitCode=1});
