
const fs = require('fs');
const DIR = process.argv[2];
const SCALE = 5;
const CLEAR = 0.6, TOL = 0.02, DOOR_OFF = 1.8, CLR_H = 2, MIN_SPAWN_DIST = 6;
function load(id){ return JSON.parse(fs.readFileSync(DIR + '/' + id + '.json','utf8')); }
function boxFoot(b){ return {cx:b.center[0]*SCALE, cz:b.center[1]*SCALE, sx:b.size[0]*SCALE, sz:b.size[1]*SCALE, h:b.height, base:b.base||0, yaw:b.yaw||0}; }
function platFoot(p){ return {cx:p.center[0]*SCALE, cz:p.center[1]*SCALE, sx:p.size[0]*SCALE, sz:p.size[1]*SCALE, h:p.height, base:p.base||0, yaw:p.yaw||0, top:(p.base||0)+p.height}; }
// distance point to axis-aligned rect (yaw 0); for yaw !=0 rotate point
function distToRect(cx,cz,sx,sz,yaw,x,z){
  let dx=x-cx, dz=z-cz;
  if (yaw) { const r=-yaw*Math.PI/180, c=Math.cos(r), s=Math.sin(r); const nx=dx*c-dz*s, nz=dx*s+dz*c; dx=nx; dz=nz; }
  const ox=Math.max(Math.abs(dx)-sx/2,0), oz=Math.max(Math.abs(dz)-sz/2,0);
  return Math.sqrt(ox*ox+oz*oz);
}
function checkCoverage(id){
  const raw = load(id);
  const halfX = raw.arena.size[0]*SCALE/2, halfZ = raw.arena.size[1]*SCALE/2;
  const issues = [];
  const boxes = raw.cover.map((c,i)=>({name:'cover['+i+']', ...boxFoot(c)}));
  const walls = (raw.walls||[]).map((w,i)=>({name:'walls['+i+']', ...boxFoot(w)}));
  const plats = (raw.platforms||[]).map((p,i)=>({name:'platforms['+i+']', ...platFoot(p)}));
  const ramps = (raw.ramps||[]).map((r,i)=>({name:'ramps['+i+']', ...boxFoot(r)}));
  // inside arena
  for (const c of boxes){
    for (const s of [-1,1]) for (const t of [-1,1]){
      const x=c.cx+s*c.sx/2, z=c.cz+t*c.sz/2;
      if (Math.abs(x)>halfX+TOL || Math.abs(z)>halfZ+TOL) issues.push(c.name+' 超出场地');
    }
    if (c.h < 1.0) issues.push(c.name+' 低于1米不算掩体');
  }
  // standing points
  const points = [];
  points.push({name:'playerSpawn', x:raw.playerSpawn.position[0]*SCALE, z:raw.playerSpawn.position[2]*SCALE, y:0});
  (raw.enemySpawns||[]).forEach((s,i)=>points.push({name:'enemySpawns['+i+']', x:s.position[0]*SCALE, z:s.position[2]*SCALE, y:s.position[1]}));
  points.push({name:'rewardSpot', x:raw.rewardSpot[0]*SCALE, z:raw.rewardSpot[2]*SCALE, y:0});
  // doors
  (raw.doors||[]).forEach((d,i)=>{
    const x=d.position[0]*SCALE, z=d.position[1]*SCALE;
    let ix=0, iz=0;
    if (Math.abs(Math.abs(x)-halfX)<=TOL) ix = -Math.sign(x); else iz = -Math.sign(z);
    points.push({name:'door['+i+']stand', x:x+ix*DOOR_OFF, z:z+iz*DOOR_OFF, y:0});
  });
  for (const pt of points){
    const bottom = pt.y + TOL, top = pt.y + CLR_H;
    for (const b of [...walls, ...boxes, ...plats]){
      if (bottom < b.base + b.h && top > b.base){
        const d = distToRect(b.cx,b.cz,b.sx,b.sz,b.yaw,pt.x,pt.z);
        if (d <= CLEAR) issues.push(pt.name+' 距 '+b.name+' 仅 '+d.toFixed(2)+' m(需 >0.6)');
      }
    }
  }
  // enemy spawn min distance from player
  const ps = points.find(p=>p.name==='playerSpawn');
  (raw.enemySpawns||[]).forEach((s,i)=>{
    const d = Math.hypot(s.position[0]*SCALE-ps.x, s.position[2]*SCALE-ps.z);
    if (d < MIN_SPAWN_DIST) issues.push('enemySpawns['+i+'] 距玩家出生点 '+d.toFixed(2)+' < 6');
  });
  // cover overlaps with platform/ramp/walls or each other (advisory overlap)
  const overlaps = [];
  for (let i=0;i<boxes.length;i++) for (let j=i+1;j<boxes.length;j++){
    const a=boxes[i], b=boxes[j];
    const ox = Math.min(a.cx+a.sx/2,b.cx+b.sx/2)-Math.max(a.cx-a.sx/2,b.cx-b.sx/2);
    const oz = Math.min(a.cz+a.sz/2,b.cz+b.sz/2)-Math.max(a.cz-a.sz/2,b.cz-b.sz/2);
    if (ox>0 && oz>0) overlaps.push(a.name+' 与 '+b.name+' 重叠 '+ox.toFixed(1)+'x'+oz.toFixed(1));
  }
  for (const b of boxes) for (const p of [...plats,...ramps,...walls]){
    const ox = Math.min(b.cx+b.sx/2,p.cx+p.sx/2)-Math.max(b.cx-b.sx/2,p.cx-p.sx/2);
    const oz = Math.min(b.cz+b.sz/2,p.cz+p.sz/2)-Math.max(b.cz-p.sz/2,p.cz-p.sz/2);
    if (ox>0 && oz>0) overlaps.push(b.name+' 与 '+p.name+' 重叠 '+ox.toFixed(1)+'x'+oz.toFixed(1));
  }
  // distances from player spawn to cover footprint (scaled)
  const dists = boxes.map((b,i)=>({i, d:distToRect(b.cx,b.cz,b.sx,b.sz,0,ps.x,ps.z)})).sort((a,b)=>a.d-b.d);
  const within = r => dists.filter(x=>x.d<=r).length;
  console.log('=== '+id+' cover='+boxes.length+' platforms='+plats.length+' ramps='+ramps.length);
  console.log('  最近掩体(距玩家出生点): '+dists.slice(0,6).map(x=>'#'+x.i+'='+x.d.toFixed(1)+'m').join(', '));
  console.log('  40m内掩体数='+within(40)+'  30m内='+within(30)+'  60m内='+within(60));
  if (issues.length) console.log('  校验问题('+issues.length+'):\n   - '+issues.join('\n   - ')); else console.log('  校验: 通过(数据级)');
  if (overlaps.length) console.log('  重叠提示('+overlaps.length+'): '+overlaps.slice(0,10).join('; '));
}
for (const id of ['watercolor.ots.combat.rainpark','watercolor.ots.combat.lotuswalk','watercolor.ots.combat.teahill']) checkCoverage(id);
