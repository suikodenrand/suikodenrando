'use strict';
// Read-only verification of the deployed HAC2 streams, independent of prepare.cjs.
// Decode each quad in native coordinates and compare with the atlas viewer.
// Usage: node verify-packed.cjs <Hero-Atlas root> <payload directory>
const fs = require('node:fs');
const path = require('node:path');
const zlib = require('node:zlib');
const assert = require('node:assert/strict');
const {createHash} = require('node:crypto');
const args = process.argv.slice(2);
assert.equal(args.length, 2, 'Expected Hero-Atlas root and payload directory');
const [root, payload] = args.map(p => fs.realpathSync(p));
const {data, bank, view, raster, clear} = require(path.join(root, 'src/coverage.cjs'));
const {Cel, join} = require(path.join(root, 'src/cel.cjs'));
const index = data('data/catalog.js', 'INDEX');
const editions = data('data/editions.js', 'EDITIONS');
const ops = JSON.parse(fs.readFileSync(path.join(root, 'work/ops.json')));
const provenance = JSON.parse(fs.readFileSync(path.join(root, 'Index/Provenance.json')));
const actors = index.actors.filter(a => a.pool === 'shuffle');
const programs = index.banks.filter(b => b.rows);
const pick = view();
const hash = bytes => createHash('sha256').update(bytes).digest('hex');
const read = name => fs.readFileSync(path.join(payload, name));
const stats = {actors:0, poses:0, holds:0, extra:0, contacts:0, shifts:0, hides:0,
  folds:0, images:0, pixels:0, bytes:0, maxSize:0, maxParts:0, candidates:0};
const audit = {actorsChecked:0, scenesChecked:0, multiSlot:0, mixedDepth:0, blanks:0, sameKeyAliases:0,
  reversedX:0, reversedY:0, actorProjections:0, retainedPositions:0, foldBehind:0, foldInFront:0};
let last = 'index';
class Cursor {
  constructor(buf, magic) {
    this.buf = buf;
    this.i = 0;
    assert.equal(this.bytes(4).toString('ascii'), magic, 'Wrong file format');
  }
  u8() { return this.buf.readUInt8(this.i++); }
  u16() { const n = this.buf.readUInt16LE(this.i); this.i += 2; return n; }
  i16() { const n = this.buf.readInt16LE(this.i); this.i += 2; return n; }
  u32() { const n = this.buf.readUInt32LE(this.i); this.i += 4; return n; }
  bytes(n) {
    const start = this.i;
    this.i += n;
    if (this.i > this.buf.length) throw Error('Truncated image or string');
    return this.buf.subarray(start, this.i);
  }
  string() {
    const n = this.u8();
    assert(n > 0 && n < 128, 'Expected a single length byte for BinaryReader.ReadString');
    return this.bytes(n).toString('utf8');
  }
  identity() { return [this.string(), this.string(), this.u16(), this.u16()]; }
  eof() { assert.equal(this.i, this.buf.length, 'Unexpected bytes at end'); }
}
function catalog() {
  const manifest = read('HeroAtlas.index');
  const c = new Cursor(manifest, 'HA02');
  assert.equal(c.string(), provenance.assembly);
  assert.equal(c.u16(), actors.length);
  const entries = new Map();
  for (let i = 0; i < actors.length; ++i) {
    const key = 'S' + c.u8() + '-' + String(c.u8()).padStart(3, '0');
    const raw = c.u32(), size = c.u32(), sha = c.bytes(32).toString('hex');
    assert(!entries.has(key) && raw > 0 && raw < 32 * 1024 * 1024 && size > 0, key);
    entries.set(key, {raw, size, sha});
  }
  const tags = actors.map(a => a.tag).sort();
  assert.deepEqual([...entries.keys()].sort(), tags);
  assert.deepEqual(fs.readdirSync(payload).filter(name => /\.lead$/i.test(name)).sort(), tags.map(t => t + '.lead'));
  const count = c.u16(), signatures = new Set();
  for (let i = 0; i < count; ++i) signatures.add(JSON.stringify(c.identity()));
  c.eof();
  assert.equal(signatures.size, count);
  return {entries, signatures, sha:hash(manifest)};
}
// Expected runtime graph. Pair the lead's actual timer entries with each
// detached donor direction. Shiro rotates 1,2,3,0. Gadget uses 0,1,2,3.
// Ordinary cardinal walks are owned by the host, never custom render steps.
function routes(b, d, donor, native, field) {
  const id = b.id, positions = new Map();
  const add = (runtime, atlas, row) => {
    assert(row && Number.isInteger(runtime) && Number.isInteger(atlas));
    const existing = positions.get(runtime);
    if (existing) {
      assert.equal(existing.atlas, atlas, 'Inconsistent alternate animation');
      assert.equal(existing.row, row);
    } else positions.set(runtime, {atlas, row});
  };
  let signature = [native.kind, native.code, native.n, native.p], motion = 0;
  if (id === 192) {
    motion = 1;
    signature = [field.kind, field.code, 8, 25];
    for (let i = 4; i < 8; ++i) {
      const facing = donor.seq[i % 2 + 2].frames;
      d.seq[i].frames.forEach(([p], j) => add(p, p, field.patterns[facing[j][0]]));
    }
  } else if (id === 964) {
    motion = 1;
    const width = new Set(donor.seq[0].frames.map(f => f[0])).size;
    assert(width === 3 || width === 4);
    signature = [field.kind, field.code, 19, 8 * width + 4];
    const hold = field.patterns[donor.seq[0].frames[1][0]];
    for (let i = 8; i < 11; ++i) {
      for (const [p] of d.seq[i].frames) if (p >= 12) add(4 * width + p - 12, p, hold);
    }
    for (let i = 11; i < 19; ++i) {
      const direction = (i - 11) % 4, face = 2 + direction % 2;
      const cycle = donor.seq[face].frames;
      d.seq[i].frames.forEach(([p], j) => {
        const source = cycle[(j + (i >= 15 ? 2 : 0)) % cycle.length][0];
        add(4 + (direction + 4) * width + source % width, p, field.patterns[source]);
      });
    }
  } else if (id === 965) {
    motion = 2;
    signature = [field.kind, field.code, 19, 48];
    for (let i = 0; i < 8; ++i) {
      const facing = donor.seq[i < 4 ? i : 2 + i % 2].frames;
      const lead = d.seq[i < 4 ? i : i + 7].frames;
      assert.equal(lead.length, 6);
      lead.forEach(([p], j) => add(p, p, field.patterns[facing[[0,0,1,2,2,3][j]][0]]));
    }
  } else {
    if (id === 569) motion = 2;
    for (const p of b.poses) add(p, p, native.patterns[p]);
    if (d.reuse) {
      const start = d.reuse === '17-28' ? 17 : 0;
      const count = d.reuse === '0' ? 1 : 12;
      for (let p = start; p < start + count; p++) {
        assert(!positions.has(p), 'Ambiguous walking hold');
        add(p, p, native.patterns[p]);
      }
    }
  }
  return {positions, signature, motion};
}
function image(c) {
  const w = c.u16(), h = c.u16();
  assert(w && h && w <= 512 && h <= 512 && !(w % 2) && !(h % 2), 'Invalid quad size');
  stats.pixels += w * h;
  stats.images++;
  return {w, h, bytes:c.bytes(w * h * 4)};
}
function object(c, source) {
  const name = c.string(), flag = c.u32(), x = c.i16(), y = c.i16(), w = c.i16(), h = c.i16();
  assert.deepEqual([name, flag, x, y, w, h], [source.sprite_name, source.flag,
    source.offset_x, source.offset_y, source.size_x, source.size_y], 'Native layout mismatch');
  const action = c.u8(), dx = c.i16(), dy = c.i16();
  if (action !== 3) assert(dx === 0 && dy === 0, 'Unexpected transform adjustment');
  return {name, flag, x, y, w, h, action, dx, dy};
}
function same(a, b, why) {
  // A flipped cell may begin at JavaScript's -0, the same coordinate as 0.
  assert.deepEqual([a.x+0,a.y+0,a.w,a.h], [b.x+0,b.y+0,b.w,b.h], why + ' bounds');
  const va = Buffer.from(a.p.buffer,a.p.byteOffset,a.p.byteLength);
  const vb = Buffer.from(b.p.buffer,b.p.byteOffset,b.p.byteLength);
  if (!va.equals(vb)) {
    const i = a.p.findIndex((n,i) => b.p[i] !== n);
    throw Error(why + ' at ' + [a.x + i % a.w, a.y + Math.floor(i / a.w)] +
      ' got ' + a.p[i].toString(16) + ', expected ' + b.p[i].toString(16));
  }
}
// Simulate upload of raw RGBA to Unity, then the mesh flip and local child
// placement. The image carries its registration as transparent padding.
function project(im, part, cx, cy, guide) {
  const plane = new Cel(0,0,im.w,im.h);
  for (let i = 0; i < plane.p.length; ++i) plane.p[i] = im.bytes.readUInt32BE(4*i);
  if (part.flag & 2) audit.reversedX++;
  if (part.flag & 1) audit.reversedY++;
  const centerX = part.x + Math.ceil(part.w / 2), centerY = part.y + Math.ceil(part.h / 2);
  // Native parent mirrors apply to the child centre, the registration
  // origin and both existing UV flips. Test against mirrored viewer pixels.
  const texture = plane.flip(false,true);
  let body;
  for (let f = 0; f < 4; ++f) {
    const mx = (f & 2) ? -1 : 1, my = (f & 1) ? -1 : 1;
    const actual = texture.flip(Boolean((part.flag ^ f)&2), Boolean((part.flag ^ f)&1))
      .at(mx * (centerX - cx) - im.w/2, my * (centerY - cy) - im.h/2).trim();
    same(actual,guide.flip(mx < 0,my < 0),'Actor or folded attachment, parent flip ' + f);
    if (!f) body = actual;
    audit.actorProjections++;
  }
  return body;
}
// Infer each retained native layer from its own original registration, even
// when the preview needs a cropped reference cell. Mirroring the OPD parent
// reverses local deltas. The object's own flip only changes its UV direction.
function retained(part, ref, d, pattern, cx, cy) {
  const slot = ref.slot, pic = d.pics[d.patterns[pattern].parts[slot][0]];
  const crop = pic.crop || [0,0,pic.w,pic.h,0,0];
  const [sx,sy,w,h,l,t] = crop;
  assert.equal(pic.n, part.name);
  assert.equal(pic.w, 2 * Math.ceil(part.w / 2));
  assert.equal(pic.h, 2 * Math.ceil(part.h / 2));
  const ox = (part.flag & 2) ? pic.w - l - w : l;
  const oy = (part.flag & 1) ? pic.h - t - h : t;
  const x = part.x + ox - cx + part.dx, y = part.y + oy - cy + part.dy;
  assert.deepEqual([x,y,w,h,sx,sy,part.flag,pic.url],
    [ref.x,ref.y,ref.w,ref.h,ref.cx,ref.cy,ref.f,ref.url], 'Kept layer position');
  for (let f = 0; f < 4; ++f) {
    const mx = (f & 2) ? -1 : 1, my = (f & 1) ? -1 : 1;
    const u = (part.x + pic.w/2 - cx) * mx + mx * part.dx;
    const v = -(part.y + pic.h/2 - cy) * my - my * part.dy;
    const left = ((part.flag ^ f) & 2) ? pic.w - l - w : l;
    const top = ((part.flag ^ f) & 1) ? pic.h - t - h : t;
    assert.equal(u + left - pic.w/2, mx === 1 ? ref.x : -ref.x - w);
    assert.equal(-v + top - pic.h/2, my === 1 ? ref.y : -ref.y - h);
    audit.retainedPositions++;
  }
  return raster([{x,y,cx:sx,cy:sy,w,h,f:part.flag,url:pic.url}]);
}
function verifyEntry(c, images, seen, aliases, act, atlas, b, d, state, layout, key) {
  const p = c.u16(), runtime = c.u16(), centerX = c.i16(), centerY = c.i16();
  const n = c.u8(), anchor = c.u8(), ix = c.u16();
  last = act.tag + ' ' + b.id + '.' + p + ' -> ' + runtime;
  const route = layout.positions.get(runtime);
  assert(route && route.atlas === p, 'Unexpected deployment route');
  layout.positions.delete(runtime);
  const row = route.row;
  assert.deepEqual([centerX,centerY,n], [row.center_x,row.center_y,row.obj_table.length]);
  assert(n > 0 && n <= 17 && anchor < n && ix < images.length, 'Invalid slot or image');
  const cx = act.game === 1 ? centerX + 8 : 0, cy = act.game === 1 ? centerY + 8 : 0;
  const parts = row.obj_table.map(o => object(c,o));
  seen.add(ix);
  stats.maxParts = Math.max(stats.maxParts, n);
  if (n > 1) audit.multiSlot++;
  // Collisions in the two bath programs must have identical instructions
  // when the exact runtime object table is indistinguishable.
  if (b.id === 697 || b.id === 1816) {
    const identity = JSON.stringify([key,runtime,centerX,centerY,parts.map(o=>[o.name,o.flag,o.x,o.y,o.w,o.h])]);
    const instruction = JSON.stringify([anchor,ix,parts.map(o=>[o.action,o.dx,o.dy])]);
    if (aliases.has(identity)) {
      assert.equal(aliases.get(identity),instruction,'Ambiguous bath alias');
      audit.sameKeyAliases++;
    } else aliases.set(identity,instruction);
  }
  const rec = state.pack[p], hold = !rec;
  assert.equal(!hold, b.poses.includes(p), 'Viewer disagrees on pose');
  if (hold) stats.holds++;
  const expected = Array.from(pick(d,atlas,state,b,p,'output',false));
  const solo = Array.from(pick(d,atlas,state,b,p,'output',true));
  assert(expected.length && solo.length && expected.every(o=>o.url), 'Missing output reference');
  const attachments = expected.filter(o=>o.slot === -2);
  assert(attachments.length <= 1 && (!attachments.length || b.id === 841 || b.id === 842));
  if (attachments.length) {
    stats.folds++;
    if (attachments[0].behind) audit.foldBehind++;
    else audit.foldInFront++;
  }
  const active = hold ? expected : expected.filter(o=>o.slot < 0);
  assert(!attachments.length || active.length === expected.length, 'Attachment spans retained layers');
  const held = hold ? [] : expected.filter(o=>o.slot >= 0);
  const wanted = hold ? [-1] : expected.filter(o=>o.slot !== -2).map(o=>o.slot);
  const expectedAnchor = layout.motion || hold ? 0 :
    rec[8] ?? d.types[p].findIndex(type=>!['gear','partner','effect'].includes(type));
  assert.equal(anchor, expectedAnchor, 'Wrong actor slot');
  const body = project(images[ix],parts[anchor],cx,cy,raster(attachments.length ? active : solo));
  audit.actorsChecked++;
  const layers = [], order = [];
  for (let j = 0; j < n; ++j) {
    const o = parts[j], ref = held.find(h=>h.slot===j), modifier = rec?.[9]?.[j];
    if (j === anchor) {
      assert(!ref && o.action === 1, 'Wrong anchor action');
      layers.push(body);
      order.push(-1);
    } else if (ref) {
      stats.contacts++;
      order.push(j);
      assert.notEqual(modifier,false);
      if (Array.isArray(modifier)) {
        assert.deepEqual([o.action,o.dx,o.dy],[3,modifier[0],modifier[1]], 'Wrong held shift');
        stats.shifts++;
      } else assert.equal(o.action,0,'Expected original layer');
      layers.push(retained(o,ref,d,p,cx,cy));
    } else {
      assert.equal(o.action,2,'Extra visible layer');
      audit.blanks++;
      if (modifier === false) stats.hides++;
    }
  }
  assert.deepEqual(order,wanted,'Composition order');
  if (order[0] !== -1 && order.at(-1) !== -1) audit.mixedDepth++;
  same(join(layers).trim(),raster(expected),'Composite');
  audit.scenesChecked++;
}
function verifyActor(act, manifest, candidates) {
  last = act.tag;
  const entry = manifest.entries.get(act.tag), file = read(act.tag+'.lead');
  assert.equal(file.length, entry.size);
  assert.equal(hash(file), entry.sha, 'Lead digest');
  const raw = zlib.inflateRawSync(file,{maxOutputLength:entry.raw,info:true});
  assert.equal(raw.engine.bytesWritten,entry.size,'Trailing compressed data');
  assert.equal(raw.buffer.length,entry.raw,'Uncompressed size');
  stats.bytes += entry.size;
  stats.maxSize = Math.max(stats.maxSize,entry.raw);
  const c = new Cursor(raw.buffer,'HAC2');
  assert.deepEqual([c.u8(),c.u8()],[act.game,act.id]);
  const images = Array.from({length:c.u16()},()=>image(c));
  const seen = new Set(), aliases = new Map(), donor = bank(act.bank);
  const atlas = data(editions[act.tag].js,'PACKS[' + JSON.stringify(act.tag) + ']');
  const groups = new Map(programs.filter(b=>b.g===act.game).map(b=>[b.id,b]));
  const n = c.u16();
  assert.equal(n,groups.size);
  for (let i = 0; i < n; ++i) {
    const id = c.u16(), motion = c.u8(), signature = c.identity(), entries = c.u16();
    last = act.tag + ' bank ' + id;
    assert(groups.has(id), 'Unexpected or duplicate group');
    const b = groups.get(id), d = bank(id), state = {orig:donor,testing:true,pack:atlas.banks[id]};
    groups.delete(id);
    const layout = routes(b,d,donor,ops[b.k],ops[donor.k]);
    assert.equal(motion,layout.motion);
    assert.deepEqual(signature,layout.signature,'Native signature');
    const key = JSON.stringify(signature);
    candidates.add(key);
    assert.equal(entries,layout.positions.size);
    stats.poses += b.poses.length;
    if (id === 964) stats.extra += entries - b.poses.length;
    for (let j = 0; j < entries; ++j) verifyEntry(c,images,seen,aliases,act,atlas,b,d,state,layout,key);
    assert.equal(layout.positions.size,0);
  }
  c.eof();
  assert.equal(seen.size,images.length,'Unreferenced image');
  stats.actors++;
}
function main() {
  const manifest = catalog(), candidates = new Set();
  for (const a of actors) {
    verifyActor(a,manifest,candidates);
    if (stats.actors % 8 === 0) clear();
    if (stats.actors % 25 === 0) console.log(stats.actors,'of',actors.length,'actors verified');
  }
  last = 'totals';
  assert.deepEqual(candidates,manifest.signatures,'Candidate filter coverage');
  stats.candidates = candidates.size;
  assert.equal(audit.actorsChecked,stats.poses + stats.holds + stats.extra);
  assert.equal(audit.scenesChecked,audit.actorsChecked);
  assert.equal(audit.actorProjections,4 * audit.actorsChecked);
  assert.equal(audit.retainedPositions,4 * stats.contacts);
  assert.deepEqual([stats.actors,stats.poses,stats.holds,stats.extra,stats.shifts,stats.hides,stats.folds],
    [149,155394,5402,8,3920,3542,4938]);
  if (fs.existsSync(path.join(payload,'summary.json'))) {
    assert.deepEqual({...stats,sha256:manifest.sha},JSON.parse(read('summary.json')),'Preparation report mismatch');
  }
  console.log(JSON.stringify({stats,audit,index:manifest.sha},null,2));
}
try { main(); } catch (e) {
  console.error('Verification failed at',last);
  throw e;
}
