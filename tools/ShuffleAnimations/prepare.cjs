'use strict';
// Local bridge from a verified Hero Atlas workspace to one private test DLL.
// Geometry is established before export. No scaling, resampling or image
// decoding in the native render hook. Do not check the payload into source.
const fs = require('node:fs'), path = require('node:path'), zlib = require('node:zlib');
const assert = require('node:assert/strict');
const [input, destination] = process.argv.slice(2);
assert(input && destination, 'Usage: node prepare.cjs <Hero-Atlas> <private output>');
const root = fs.realpathSync(input), out = path.resolve(destination);
const {read, write, sha} = require(path.join(root, 'src/atlas.cjs'));
const {Cel, Source, join} = require(path.join(root, 'src/cel.cjs'));
const editions = read('editions'), src = new Source(), proofs = read('verify');
const records = new Map(), stats = {actors:0, poses:0, holds:0, extra:0, contacts:0,
  shifts:0, hides:0, folds:0, images:0, pixels:0, bytes:0, maxSize:0, maxParts:0};
const gameHash = 'e093f175eaf3734d293ca0a236c652dd7fcc72ea5fa10d7b21103edf12f11c3a';
const json = f => JSON.parse(fs.readFileSync(path.join(root, f), 'utf8'));
assert.equal(json('Index/Provenance.json').assembly, gameHash);
assert(proofs.passed && proofs.scope === 'all' && proofs.pixelMatches === 155394);
assert.equal(read('mixels-final').summary.local, 0);
assert.equal(read('mixels-final').summary.whole, 0);
const names = src.lib.actors.filter(a => a.pool === 'shuffle').map(a => a.tag).sort();
assert.deepEqual(names, Object.keys(editions).sort());
assert.equal(names.length, 149);
const u8 = n => { assert(Number.isInteger(n) && n >= 0 && n < 256); return Buffer.from([n]); };
const u16 = n => { const b=Buffer.allocUnsafe(2); b.writeUInt16LE(n); return b; };
const i16 = n => { const b=Buffer.allocUnsafe(2); b.writeInt16LE(n); return b; };
const u32 = n => { const b=Buffer.allocUnsafe(4); b.writeUInt32LE(n); return b; };
function text(s) {
  assert(s && /^[a-zA-Z0-9_]+$/.test(s), 'Unexpected native name ' + JSON.stringify(s));
  return Buffer.concat([u8(s.length), Buffer.from(s, 'ascii')]);
}
function groupKey(code, motion, bank, n, p) {
  const identity = Buffer.concat([text(bank.kind),text(bank.code),u16(n),u16(p)]);
  records.set(identity.toString('hex'), identity);
  return Buffer.concat([u16(code),u8(motion),identity]);
}
function fieldRoutes(game, actor, id, op, field, takes) {
  // [original pattern in the reference, runtime number, actual layout]
  const native = Object.keys(takes.patterns).map(Number);
  stats.poses += native.length;
  const ordinary = [192,569,964,965].includes(id);
  if (!ordinary || id === 569) {
    const holds = !ordinary ? Object.keys(takes.holds ?? takes.fieldSteps ?? {}).map(Number) : [];
    assert(!holds.some(p => native.includes(p)));
    stats.holds += holds.length;
    return [groupKey(id,id===569?2:0,op,op.n,op.p), native.concat(holds).sort((a,b)=>a-b).map(p => [p,p,op.patterns[p]])];
  }
  if (game === 1) {
    assert(id===192 && field.n===4 && field.p===12);
    return [groupKey(id,1,field,8,25),native.map(p => [p,p,field.patterns[6+(p-13)%6]])];
  }
  // The detached S2 views retain the original donor bank name, objects and
  // pivot. They do not expose the donor's event/battle poses to the lead.
  const width = field.p===16 ? 4 : 3;
  const at = (direction, beat) => field.patterns[field.sequences[direction].timer_table[beat].pattern_no];
  if (id === 965) {
    return [groupKey(id,2,field,19,48),native.map(p=>{
      const direction = Math.floor(p/6), facing = direction<4 ? direction : 2+(direction&1);
      return [p,p,at(facing,[0,0,1,2,2,3][p%6])];
    })];
  }
  assert.equal(id,964);
  const routes = [0,1,2,3].map(i => [12+i,4*width+i,at(0,1)]);
  for (let d=0;d<4;d++) {
    const face=2+(d&1), steps=field.sequences[face].timer_table;
    for (let j=0;j<width;j++) {
      const beat=steps.findIndex(t => t.pattern_no === face*width+j);
      assert(beat>=0 && beat<4);
      routes.push([16+3*d+[0,1,2,1][beat],4+width*(4+d)+j,field.patterns[face*width+j]]);
    }
  }
  assert.deepEqual([...new Set(routes.map(r=>r[0]))].sort((a,b)=>a-b),native);
  stats.extra += routes.length-native.length;
  return [groupKey(id,1,field,19,8*width+4),routes];
}
const {register}=require('./register.cjs');
let cloth;
function pose(t, pages, g, p) {
  const take = g.patterns[p];
  let body;
  if (take) body=pages[take.page].crop(...take.crop).at(...take.xy);
  else {
    // A few story cues borrow a specific ordinary step. Keep the cast
    // member's own field art rather than the lead's shoulders or shoes.
    const phase=(g.holds??g.fieldSteps)[p];
    assert(Number.isInteger(phase));
    body=src.cel(t.field,phase);
  }
  const extra=t.attachments?.parts[g.bank]?.[p];
  if (extra) {
    assert(g.bank===841||g.bank===842);
    assert.equal(t.attachments.url,'data/handheld/Folds.png');
    cloth??=Cel.file(path.join(root,t.attachments.url));
    const fold=cloth.crop(extra.cx,extra.cy,extra.w,extra.h).flip(!!(extra.f&2),!!(extra.f&1)).at(extra.x,extra.y);
    body=join(extra.behind?[fold,body]:[body,fold]).trim();
    stats.folds++;
  }
  return body;
}
function compile(tag) {
  const manifest=editions[tag], actor=src.cast.get(tag), game=actor.game;
  const t=json(path.join(manifest.folder,'Takes.json'));
  assert.equal(t.format,'hero-atlas/1'); assert.equal(t.actor,tag); assert.equal(t.field,actor.field);
  assert(manifest.full && Object.keys(t.groups).length===(game===1?16:85));
  const pages=t.pages.map(v=>{
    const file=path.join(root,manifest.folder,v.name);
    assert.equal(sha(fs.readFileSync(file)),v.sha256,file);
    const c=Cel.file(file);assert(c.w===v.width&&c.h===v.height);return c;
  });
  const fields=src.d.ops[t.field], pictures=[], ids=new Map(), groups=[];
  for (const [k,g] of Object.entries(t.groups)) {
    const b=src.d.ops[k], id=g.bank;
    assert(b.game===game && b.ref===g.program && src.lib.ids[k]===id && src.q.programs[k]);
    const [header,routes]=fieldRoutes(game,actor,id,b,fields,g);
    const rules=[header,u16(routes.length)];
    for (const [p,n,row] of routes) {
      const take=g.patterns[p], keep=take?.keep??[], motion=[192,569,964,965].includes(id);
      const slot=motion ? 0 : take?.slot??0;
      const pieces=row.obj_table;
      stats.maxParts=Math.max(stats.maxParts,pieces.length);
      assert(pieces.length>0 && pieces.length<=17 && !keep.includes(slot) && slot>=0 && slot<pieces.length);
      if(motion) assert(!keep.length&&!take?.tweaks);
      const body=pose(t,pages,g,p), data=register(game,row,pieces[slot],body);
      const key=sha(data);
      if(!ids.has(key)){
        ids.set(key,pictures.length);pictures.push(data);
        stats.images++;stats.pixels+=(data.length-4)/4;
      }
      rules.push(u16(p),u16(n),i16(row.center_x),i16(row.center_y),u8(pieces.length),u8(slot),u16(ids.get(key)));
      for(const [j,o] of pieces.entries()){
        const delta=take?.tweaks?.[j];
        if(Array.isArray(delta))assert(keep.includes(j)&&delta.length===2);
        const action=j===slot?1:!keep.includes(j)?2:delta?3:0;
        if(keep.includes(j))stats.contacts++;
        if(action===3)stats.shifts++;
        if(delta===false)stats.hides++;
        const [dx,dy]=action===3?delta:[0,0];
        rules.push(text(o.sprite_name),u32(o.flag),i16(o.offset_x),i16(o.offset_y),i16(o.size_x),i16(o.size_y),
          u8(action),i16(dx),i16(dy));
      }
    }
    groups.push(Buffer.concat(rules));
  }
  const raw=Buffer.concat([Buffer.from('HAC2'),u8(game),u8(actor.id),u16(pictures.length),...pictures,u16(groups.length),...groups]);
  const bytes=zlib.deflateRawSync(raw,{level:6});
  write(path.join(out,tag+'.lead'),bytes);
  stats.maxSize=Math.max(stats.maxSize,raw.length);
  stats.actors++;stats.bytes+=bytes.length;
  if(stats.actors%15===0||stats.actors===names.length)console.log(stats.actors,tag,raw.length,bytes.length);
  return Buffer.concat([u8(game),u8(actor.id),u32(raw.length),u32(bytes.length),Buffer.from(sha(bytes),'hex')]);
}
fs.mkdirSync(out,{recursive:true});
const entries=names.map(compile);
assert.equal(stats.poses,155394);assert.equal(stats.holds,74*73);assert.equal(stats.extra,8);
assert.equal(stats.shifts,3920);assert.equal(stats.hides,3542);assert.equal(stats.maxParts,17);
assert.equal(stats.folds,4938);assert(stats.maxSize<32*1024*1024);
const catalog=Buffer.concat([Buffer.from('HA02'),text(gameHash),u16(entries.length),...entries,u16(records.size),...records.values()]);
write(path.join(out,'HeroAtlas.index'),catalog);
write(path.join(out,'summary.json'),JSON.stringify({...stats,candidates:records.size,sha256:sha(catalog)},null,2)+'\n');
console.log('Complete',stats,'candidate keys',records.size);
