'use strict';
const assert = require('node:assert/strict');
const u16 = n => { const b=Buffer.allocUnsafe(2); b.writeUInt16LE(n); return b; };
function register(game, row, part, c) {
  // Screen-space top-left in Hero Atlas. Align on the original quad centre.
  // Unity uploads bottom-up. Undo only the embedded flags, leaving parent
  // flips, animation transforms, collision and depth to the game.
  const cx=part.offset_x+((part.size_x+1)>>1)-(game===1?row.center_x+8:0);
  const cy=part.offset_y+((part.size_y+1)>>1)-(game===1?row.center_y+8:0);
  const w=2*Math.max(cx-c.x,c.X-cx), h=2*Math.max(cy-c.y,c.Y-cy);
  assert(w>0&&h>0&&w<=512&&h<=512&&c.n>0);
  const bytes=Buffer.alloc(4*w*h);
  c.each((x,y,v)=>{
    const u=x-cx+w/2, t=y-cy+h/2;
    assert(u>=0&&u<w&&t>=0&&t<h);
    const col=(part.flag&2)?w-1-u:u, line=(part.flag&1)?t:h-1-t;
    bytes.writeUInt32BE(v,4*(line*w+col));
  });
  return Buffer.concat([u16(w),u16(h),bytes]);
}
module.exports = {register};
