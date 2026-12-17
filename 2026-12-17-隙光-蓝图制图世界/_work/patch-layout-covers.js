const fs=require('fs');
const path=require('path');
const root=process.argv[2];
const dir=path.join(root,'game/Assets/StreamingAssets/Data/rooms');
const patches={
  'blueprint.ots.combat.machine-shop.json': [
    { center: [2.6, -10.4], size: [4.2, 2.2], height: 1.4 },
    { center: [-6, -6], size: [3, 2.6], height: 1.6 },
    { center: [7.5, -6.5], size: [3, 2.4], height: 1.7 },
  ],
  'blueprint.ots.combat.assembly-line.json': [
    { center: [-12, -3], size: [3.5, 2.4], height: 1.7 },
  ],
  'blueprint.ots.combat.rack-aisle.json': [
    { center: [7.2, -10.8], size: [4, 2.2], height: 1.6 },
  ],
};
for(const [file,covers] of Object.entries(patches)){
  const full=path.join(dir,file);
  const j=JSON.parse(fs.readFileSync(full,'utf8'));
  for(const c of covers){
    const exists=j.cover.some(o=>Math.abs(o.center[0]-c.center[0])<0.01 && Math.abs(o.center[1]-c.center[1])<0.01);
    if(!exists) j.cover.push(c);
  }
  fs.writeFileSync(full, JSON.stringify(j,null,2)+'\n','utf8');
  console.log(file,'covers=',j.cover.length);
}
