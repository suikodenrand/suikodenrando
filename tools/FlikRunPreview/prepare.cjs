// Private build inputs are local. Embed only the rendered cells and match rules.
const {PNG}=require('pngjs'),fs=require('node:fs'),path=require('node:path')
const assert=require('node:assert/strict'),crypto=require('node:crypto')
const [lab,output]=process.argv.slice(2)
const read=p=>fs.readFileSync(path.resolve(lab,p))
const png=p=>PNG.sync.read(read(p))
const json=p=>JSON.parse(read(p))
const sha=b=>crypto.createHash('sha256').update(b).digest('hex').toUpperCase()
const inputs={...json('../../Hero-Catalogue/tables.json'),...json('../../Hero-Catalogue/scenes.json')}
const manifest=json('manifest.json')
const banks=manifest.catalog.filter(b=>b.file)
assert.deepEqual(banks.map(b=>b.bank),[4,5,6,7,8,9,25,26,28,29,30,46,50,54,59,61,62,72,76])
const lines=[],cells=[]
let multi=0
function add(data,n,im,x0,y0,game){
 const row=data.pattern_table[n],parts=row.obj_table
 assert(parts.length>0&&parts.length<=4)
 if(parts.length>1)multi++
 assert.equal(data.pattern_kazu,data.pattern_table.length)
 for(const o of parts){
   assert(o.flag===0||o.flag===2)
   assert(/^[a-z0-9_]+$/i.test(o.sprite_name))
 }
 // Select the piece with its center nearest the canvas center. Native offsets,
 // mirroring and actor transforms remain unchanged. S2 is foot relative.
 // The study places feet at y=56. Native ladders and scene transitions move
 // the entire pose vertically relative to the actor, including a +40px step.
 const bottom=game===2?Math.max(...parts.map(o=>o.offset_y+o.size_y+1)):0
 const anchors=parts.map((o,i)=>{
   const dx=(game===1?row.center_x+8:0)-o.offset_x-Math.floor((o.size_x+game-1)/2)
   const dy=(game===1?row.center_y+10:-1+bottom)-o.offset_y-Math.floor((o.size_y+game-1)/2)-23
   return {i,dx,dy,flip:!!(o.flag&2)}
 }).sort((a,b)=>Math.abs(a.dx)+Math.abs(a.dy)-Math.abs(b.dx)-Math.abs(b.dy))
 const side=cells.length<96?64:96,pad=(side-64)/2
 const raw=Buffer.alloc(side*side*4),points=[]
 for(let y=0;y<64;y++)for(let x=0;x<64;x++){
   const c=im.data.readUInt32BE(4*((y0+y)*im.width+x0+x))
   if(!c)continue
   assert.equal(c&255,255)
   points.push([x,y,c])
 }
 assert(points.length>100)
 const anchor=anchors.find(a=>points.every(([x,y])=>x+a.dx>=-pad&&x+a.dx<64+pad&&y+a.dy>=-pad&&y+a.dy<64+pad))
 assert(anchor,'No safe anchor for '+data.id+' '+n)
 const {i,dx,dy,flip}=anchor
 for(const [x,y,c] of points)raw.writeUInt32BE(c,4*((pad+63-y-dy)*side+pad+(flip?63-x-dx:x+dx)))
 // Independently project every output pixel back onto the source cell.
 const check=Buffer.alloc(16384),o=parts[i]
 for(let y=-pad;y<64+pad;y++)for(let x=-pad;x<64+pad;x++){
   const c=raw.readUInt32BE(4*((y+pad)*side+x+pad))
   if(!c)continue
   const X=(o.flag===2?63-x:x)+o.offset_x+Math.floor((o.size_x+game-1)/2)-(game===1?row.center_x+8:0)
   const Y=63-y+o.offset_y+Math.floor((o.size_y+game-1)/2)+23-(game===1?row.center_y+10:-1+bottom)
   assert(X>=0&&X<64&&Y>=0&&Y<64)
   check.writeUInt32BE(c,4*(Y*64+X))
 }
 for(let y=0;y<64;y++){
   const start=4*((y0+y)*im.width+x0)
   assert(check.subarray(y*256,y*256+256).equals(im.data.subarray(start,start+256)))
 }
 cells.push(raw)
 lines.push([game,n,data.id,data.anime_kazu,o.sprite_name,o.flag,dx,dy,points.length,data.path,data.pattern_kazu,i,
   ...parts.flatMap(p=>[p.sprite_name,p.flag,p.offset_x,p.offset_y,p.size_x,p.size_y])].join(','))
}
const first=png('../Flik-Run2/Flik-S1.png')
assert(first.width===384&&first.height===512)
for(let n=0;n<48;n++)add(inputs['gsd1-classic-opd_hd-person-shu_field_01'],n,first,(n%6)*64,Math.floor(n/6)*64,1)
for(const b of [banks[1],banks[0],...banks.slice(2)]){
 const data=inputs[b.source],im=png('Frames/'+b.file)
 assert.equal(data.id,b.code);assert.equal(data.sha,b.sha)
 assert.equal(im.width,512)
 const used=new Set(b.rows.filter(r=>r.ready).flatMap(r=>r.frames.map(f=>f.pattern)))
 assert.equal(used.size,b.covered)
 for(let n of [...used].sort((a,b)=>a-b)){
   assert(Object.hasOwn(b.types,n)&&n<data.pattern_kazu)
   add(data,n,im,(n%8)*64,Math.floor(n/8)*64,2)
 }
}
assert.equal(cells.length,388)
const pixels=Buffer.concat(cells),rules=Buffer.from(lines.join('\n'))
fs.writeFileSync(output,pixels);fs.writeFileSync(output+'.csv',rules)
console.log(cells.length+' verified cells including '+multi+' multipart patterns',sha(pixels),sha(rules))
