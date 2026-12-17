import fs from 'node:fs';
const root = process.argv[2];
for (const id of ['impasto.ots.combat.wheat-slope','impasto.ots.combat.harbor-quay','impasto.ots.combat.garden-court']) {
  const l = JSON.parse(fs.readFileSync(root + '/game/Assets/StreamingAssets/Data/rooms/' + id + '.json', 'utf8'));
  const p = l.playerSpawn.position;
  const W = l.arena.size[0], D = l.arena.size[1];
  const rows = l.cover.map((c,i) => {
    const dx = c.center[0]-p[0], dz = c.center[1]-p[2];
    return { i, x: c.center[0], z: c.center[1], sx: c.size[0], sz: c.size[1], h: c.height, base: c.base||0, d: +Math.hypot(dx,dz).toFixed(2), dx:+dx.toFixed(1), dz:+dz.toFixed(1) };
  }).sort((a,b)=>a.d-b.d);
  const front = rows.filter(r => r.dz > 0 && Math.abs(r.dx) < r.dz * 1.2);
  const inner = rows.filter(r => Math.abs(r.x) < W/2 - 5 && Math.abs(r.z) < D/2 - 5);
  console.log('=== ' + id + ' W=' + W + ' D=' + D + ' player=' + p[0] + ',' + p[2] + ' cover=' + rows.length);
  console.log('nearest 8: ' + rows.slice(0,8).map(r => r.d + '@(' + r.x + ',' + r.z + ') ' + r.sx + 'x' + r.sz).join(' | '));
  console.log('front nearest 5: ' + front.slice(0,5).map(r => r.d + '@(' + r.x + ',' + r.z + ')').join(' | '));
  console.log('interior(|x|<W/2-5,|z|<D/2-5): ' + inner.length + '  within8m=' + rows.filter(r=>r.d<=8).length + '  within6m=' + rows.filter(r=>r.d<=6).length);
  console.log('scaled front nearest: ' + front.slice(0,3).map(r => (r.d*5).toFixed(1) + 'm').join(', '));
}
