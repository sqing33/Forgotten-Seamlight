const fs=require('fs');
const cands={
  "blueprint.ots.combat.machine-shop.json": [
    { center: [2.6, -10.4], size: [4.2, 2.2], height: 1.4 },
    { center: [-6, -6], size: [3, 2.6], height: 1.6 },
    { center: [7.5, -6.5], size: [3, 2.4], height: 1.7 },
  ],
  "blueprint.ots.combat.assembly-line.json": [
    { center: [-12, -3], size: [3.5, 2.4], height: 1.7 },
  ],
  "blueprint.ots.combat.rack-aisle.json": [
    { center: [7.2, -10.8], size: [4, 2.2], height: 1.6 },
  ],
};
function aabb(c,size){return {x1:c[0]-size[0]/2,x2:c[0]+size[0]/2,z1:c[1]-size[1]/2,z2:c[1]+size[1]/2};}
function distToRect(px,pz,r){const dx=Math.max(r.x1-px,0,px-r.x2);const dz=Math.max(r.z1-pz,0,pz-r.z2);return Math.hypot(dx,dz);}
function gap(a,b){const dx=Math.max(a.x1-b.x2,b.x1-a.x2,0);const dz=Math.max(a.z1-b.z2,b.z1-a.z2,0);return Math.hypot(dx,dz);}
for(const [file,list] of Object.entries(cands)){
  const j=JSON.parse(fs.readFileSync(file,'utf8'));
  const all=[];
  for(const c of j.cover) all.push({kind:'cover',...aabb(c.center,c.size)});
  for(const p of j.platforms) all.push({kind:'platform',...aabb(p.center,p.size)});
  for(const r of j.ramps) all.push({kind:'ramp',...aabb(r.center,r.size)});
  const half=j.arena.size.map(v=>v/2);
  const ps={x:j.playerSpawn.position[0],z:j.playerSpawn.position[2]};
  const doors=j.doors.map(d=>{const inset=1.8;let x=d.position[0],z=d.position[1];if(z<0)z+=inset;else if(z>0)z-=inset;else if(x>0)x-=inset;else x+=inset;return {x,z};});
  console.log('==',file);
  for(const c of list){
    const r=aabb(c.center,c.size);
    const issues=[];
    if(Math.abs(c.center[0])+c.size[0]/2>half[0]-1.2||Math.abs(c.center[1])+c.size[1]/2>half[1]-1.2) issues.push('arena margin');
    for(const o of all){const g=gap(r,o);if(g<1.0) issues.push('gap '+o.kind+' '+g.toFixed(2));}
    const dps=distToRect(ps.x,ps.z,r); if(dps<0.8) issues.push('playerSpawn '+dps.toFixed(2));
    for(const s of j.enemySpawns){const d=distToRect(s.position[0],s.position[2],r);if(d<1.5) issues.push('enemySpawn '+d.toFixed(2)+' @'+s.position[0]+','+s.position[2]);}
    for(const d of doors){const dd=distToRect(d.x,d.z,r);if(dd<2.0) issues.push('door '+dd.toFixed(2));}
    const dr=distToRect(j.rewardSpot[0],j.rewardSpot[2],r); if(dr<1.5) issues.push('reward '+dr.toFixed(2));
    console.log(' cand',JSON.stringify(c.center),issues.length?issues.join('; '):'OK','baseEdgeDist',dps.toFixed(2),'scaled',(dps*5).toFixed(1));
  }
  const cov=j.cover.concat(list).map(c=>aabb(c.center.map(v=>v*5),c.size.map(v=>v*5)));
  const sx=ps.x*5, sz=ps.z*5;
  const dists=cov.map(r=>distToRect(sx,sz,r)).sort((a,b)=>a-b);
  console.log('  scaled nearest cover edges:',dists.slice(0,6).map(v=>v.toFixed(1)),'count<=40m',dists.filter(v=>v<=40).length,'count<=60m',dists.filter(v=>v<=60).length);
}
