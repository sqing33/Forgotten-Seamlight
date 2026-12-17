const fs = require('fs');
const path = require('path');
const crypto = require('crypto');
const OUT = path.resolve('game/Assets/StreamingAssets/Data/rooms');

const D = 0; // helper not used
const rooms = [
  {
    id: 'porcelain.ots.combat.kiln-court',
    description: '窑场庭院。北侧龙窑高台以正南坡道登上，窑身挡住台顶中线；左右坯架长墙分出东西两道走廊，南院与窑前散放釉缸与坯垛作掩体。入口在西，三扇出口在东。',
    world: 'world.porcelain', viewMode: 'overTheShoulder', function: 'combat',
    arena: { size: [40, 30], wallHeight: 7 },
    walls: [
      { center: [0, 8], size: [6, 4], base: 1.4, height: 3.0 },
      { center: [-12, 4], size: [1.5, 8], height: 3.2 },
      { center: [12, 4], size: [1.5, 8], height: 3.2 },
      { center: [-12, -8], size: [1.5, 5], height: 2.8 },
    ],
    cover: [
      { center: [-6, -1], size: [2.4, 2.4], height: 1.6 },
      { center: [6, -1], size: [2.4, 2.4], height: 1.6 },
      { center: [-14, -6], size: [2.2, 2.2], height: 1.5 },
      { center: [14, -6], size: [2.2, 2.2], height: 1.5 },
      { center: [0, -7], size: [3, 2], height: 1.3 },
      { center: [8, 6.5], size: [2, 2], height: 1.8 },
      { center: [-8, 6.5], size: [2, 2], height: 1.8 },
      { center: [-9.5, 0], size: [2.2, 2.2], height: 1.6 },
      { center: [-10.5, 9.2], size: [2, 2], height: 1.8 },
      { center: [-3, -4], size: [2, 2], height: 1.5 },
      { center: [4, -4], size: [2, 2], height: 1.5 },
    ],
    platforms: [
      { center: [0, 7], size: [12, 7], height: 1.4 },
      { center: [-15, 10], size: [5, 4], height: 1.0 },
      { center: [15, 10], size: [5, 4], height: 1.0 },
    ],
    ramps: [
      { center: [0, 2], size: [4, 3], rise: 1.4, yaw: 0 },
    ],
    playerSpawn: { position: [-16.5, 0, 0], yaw: 90 },
    enemySpawns: [
      { position: [-4, 1.4, 5.5], tags: ['elevated'] },
      { position: [4, 1.4, 5.5], tags: ['elevated'] },
      { position: [0, 1.4, 4.8], tags: ['elevated'] },
      { position: [-4.5, 1.4, 8.5], tags: ['elevated'] },
      { position: [8, 0, -10], tags: ['ground'] },
      { position: [-4, 0, -11], tags: ['ground'] },
      { position: [15, 0, -1], tags: ['ground'] },
      { position: [15, 0, 4], tags: ['ground'] },
      { position: [-12, 0, -12], tags: ['ground'] },
      { position: [-8, 0, 12], tags: ['ground'] },
      { position: [4, 0, -10], tags: ['ground'] },
    ],
    doors: [
      { role: 'entry', position: [-20, 0] },
      { role: 'exit', position: [20, -7] },
      { role: 'exit', position: [20, 0] },
      { role: 'exit', position: [20, 7] },
    ],
    props: {},
    rewardSpot: [0, 0, -11.5],
  },
  {
    id: 'porcelain.ots.combat.drying-yard',
    description: '晒坯场。成排长条坯板沿东西向排成三道，板间留出东西贯通的走道；西北角晾坯高台以坡道登上，东侧低台可直接跳上。入口在南，出口在东（两扇）与北。',
    world: 'world.porcelain', viewMode: 'overTheShoulder', function: 'combat',
    arena: { size: [46, 26], wallHeight: 6 },
    walls: [
      { center: [-6, 11], size: [10, 1.2], height: 3.0 },
      { center: [14, -6.5], size: [8, 1.2], height: 2.8 },
    ],
    cover: [
      { center: [-8, -4], size: [12, 1.6], height: 1.6 },
      { center: [6, -4], size: [10, 1.6], height: 1.6 },
      { center: [-11.5, 1.5], size: [8, 1.6], height: 1.6 },
      { center: [-2, 1.5], size: [10, 1.6], height: 1.6 },
      { center: [9, 1.5], size: [8, 1.6], height: 1.6 },
      { center: [-6, 7], size: [10, 1.6], height: 1.6 },
      { center: [8, 7], size: [10, 1.6], height: 1.6 },
      { center: [-2, -8], size: [6, 1.6], height: 1.6 },
      { center: [-16, -8], size: [5, 1.6], height: 1.6 },
    ],
    platforms: [
      { center: [-18, 8], size: [8, 7], height: 1.5 },
      { center: [17, 9], size: [6, 5], height: 1.0 },
    ],
    ramps: [
      { center: [-18, 2.5], size: [3.5, 4], rise: 1.5, yaw: 0 },
    ],
    playerSpawn: { position: [-10, 0, -10], yaw: 0 },
    enemySpawns: [
      { position: [-17, 1.5, 8.5], tags: ['elevated'] },
      { position: [-20, 1.5, 10.5], tags: ['elevated'] },
      { position: [-15.5, 1.5, 6.5], tags: ['elevated'] },
      { position: [-16.5, 1.5, 9.5], tags: ['elevated'] },
      { position: [2, 0, -10], tags: ['ground'] },
      { position: [14, 0, -10.5], tags: ['ground'] },
      { position: [-21, 0, -6], tags: ['ground'] },
      { position: [19, 0, 0], tags: ['ground'] },
      { position: [0, 0, 12], tags: ['ground'] },
      { position: [21, 0, 11], tags: ['ground'] },
    ],
    doors: [
      { role: 'entry', position: [-10, -13] },
      { role: 'exit', position: [23, -4] },
      { role: 'exit', position: [23, 4] },
      { role: 'exit', position: [8, 13] },
    ],
    props: {},
    rewardSpot: [10, 0, 11],
  },
  {
    id: 'porcelain.ots.combat.gallery-corridor',
    description: '展厅回廊。中央展台以东坡道与北坡道登上，台心立核心展柜；外圈回廊由四角高柜、四向展柜、斜角展窗与东、西两道隔断围成，入口在西，出口在东、北、南。',
    world: 'world.porcelain', viewMode: 'overTheShoulder', function: 'combat',
    arena: { size: [36, 36], wallHeight: 7 },
    walls: [
      { center: [-12.5, -5], size: [1.2, 6], height: 3.4 },
      { center: [12.5, 5], size: [1.2, 6], height: 3.4 },
    ],
    cover: [
      { center: [0, 0], size: [3.4, 3.4], base: 1.4, height: 2.6 },
      { center: [-10, 0], size: [2.6, 1.6], height: 1.8 },
      { center: [12, 0], size: [2.6, 1.6], height: 1.8 },
      { center: [0, 13], size: [1.6, 2.6], height: 1.8 },
      { center: [0, -10], size: [1.6, 2.6], height: 1.8 },
      { center: [-11.5, -11.5], size: [2.4, 2.4], height: 2.6 },
      { center: [11.5, -11.5], size: [2.4, 2.4], height: 2.6 },
      { center: [-11.5, 11.5], size: [2.4, 2.4], height: 2.6 },
      { center: [11.5, 11.5], size: [2.4, 2.4], height: 2.6 },
      { center: [-8, 7], size: [2, 2], height: 1.9 },
      { center: [8, -7], size: [2, 2], height: 1.9 },
      { center: [8, 7], size: [2, 2], height: 1.9 },
      { center: [-8, -7], size: [2, 2], height: 1.9 },
    ],
    platforms: [
      { center: [0, 0], size: [12, 12], height: 1.4 },
    ],
    ramps: [
      { center: [7.5, 0], size: [3, 3], rise: 1.4, yaw: -90 },
      { center: [0, 7.5], size: [3, 3], rise: 1.4, yaw: 180 },
    ],
    playerSpawn: { position: [-15, 0, 0], yaw: 90 },
    enemySpawns: [
      { position: [-3.6, 1.4, 3.4], tags: ['elevated'] },
      { position: [3.6, 1.4, 3.4], tags: ['elevated'] },
      { position: [-3.6, 1.4, -3.4], tags: ['elevated'] },
      { position: [3.6, 1.4, -3.4], tags: ['elevated'] },
      { position: [0, 0, -13], tags: ['ground'] },
      { position: [5, 0, 14.5], tags: ['ground'] },
      { position: [-6, 0, 14], tags: ['ground'] },
      { position: [15, 0, 9], tags: ['ground'] },
      { position: [15, 0, -9], tags: ['ground'] },
      { position: [-15, 0, 9], tags: ['ground'] },
      { position: [-15, 0, -9], tags: ['ground'] },
      { position: [15.5, 0, 0], tags: ['ground'] },
      { position: [0, 0, 15.5], tags: ['ground'] },
    ],
    doors: [
      { role: 'entry', position: [-18, 0] },
      { role: 'exit', position: [18, 0] },
      { role: 'exit', position: [0, 18] },
      { role: 'exit', position: [0, -18] },
    ],
    props: {},
    rewardSpot: [6, 0, -14],
  },
];

function inside(x, z, sx, sz) { return Math.abs(x) <= sx / 2 && Math.abs(z) <= sz / 2; }
function distToBox(px, pz, b) {
  const hx = b.size[0] / 2, hz = b.size[1] / 2;
  const dx = Math.max(Math.abs(px - b.center[0]) - hx, 0);
  const dz = Math.max(Math.abs(pz - b.center[1]) - hz, 0);
  return Math.sqrt(dx * dx + dz * dz);
}
const problems = [];
for (const r of rooms) {
  const sx = r.arena.size[0], sz = r.arena.size[1];
  const all = [
    ...r.walls.map((b, i) => ({ ...b, tag: 'walls' + i })),
    ...r.cover.map((b, i) => ({ ...b, tag: 'cover' + i })),
    ...r.platforms.map((b, i) => ({ ...b, tag: 'platforms' + i })),
    ...r.ramps.map((b, i) => ({ ...b, tag: 'ramps' + i })),
  ];
  for (const b of all) {
    if (b.center[0] - b.size[0] / 2 < -sx / 2 - 0.01 || b.center[0] + b.size[0] / 2 > sx / 2 + 0.01 ||
        b.center[1] - b.size[1] / 2 < -sz / 2 - 0.01 || b.center[1] + b.size[1] / 2 > sz / 2 + 0.01)
      problems.push(r.id + ' out-of-arena ' + b.tag);
  }
  // box-box overlaps among walls/cover/platforms/ramps footprints (ramps may touch platforms)
  for (let i = 0; i < all.length; i++) for (let j = i + 1; j < all.length; j++) {
    const a = all[i], b = all[j];
    if (a.tag.startsWith('ramps') && b.tag.startsWith('platforms')) continue;
    if (b.tag.startsWith('ramps') && a.tag.startsWith('platforms')) continue;
    if (a.tag.startsWith('platforms') && b.tag.startsWith('platforms')) continue;
    // 立在平台顶面上的盒体（base > 0）与平台重叠是有意的
    const onPlat = (x, y) => (x.tag.startsWith('platforms') && (y.base || 0) > 0.01) || (y.tag.startsWith('platforms') && (x.base || 0) > 0.01);
    if (onPlat(a, b)) continue;
    const ox = Math.min(a.center[0] + a.size[0] / 2, b.center[0] + b.size[0] / 2) - Math.max(a.center[0] - a.size[0] / 2, b.center[0] - b.size[0] / 2);
    const oz = Math.min(a.center[1] + a.size[1] / 2, b.center[1] + b.size[1] / 2) - Math.max(a.center[1] - a.size[1] / 2, b.center[1] - b.size[1] / 2);
    if (ox > 0.02 && oz > 0.02) problems.push(r.id + ' overlap ' + a.tag + ' / ' + b.tag + ' ' + ox.toFixed(2) + ',' + oz.toFixed(2));
  }
  // standing points clearance (0.6 base conservatively; validator uses scaled 0.6 == 0.12 base)
  const pts = [
    { x: r.playerSpawn.position[0], z: r.playerSpawn.position[2], tag: 'playerSpawn', y: 0 },
    { x: r.rewardSpot[0], z: r.rewardSpot[2], tag: 'rewardSpot', y: 0 },
    ...r.enemySpawns.map((s, i) => ({ x: s.position[0], z: s.position[2], tag: 'spawn' + i, y: s.position[1] })),
  ];
  for (const p of pts) {
    if (Math.abs(p.x) > sx / 2 - 0.6 || Math.abs(p.z) > sz / 2 - 0.6) problems.push(r.id + ' ' + p.tag + ' near-wall');
    for (const b of all) {
      const d = distToBox(p.x, p.z, b);
      // skip the platform the point stands on
      if (b.tag.startsWith('platforms') && p.y > 0.01 && Math.abs(b.height - p.y) < 0.01 &&
          inside(p.x - b.center[0], p.z - b.center[1], b.size[0], b.size[1])) continue;
      if (b.tag.startsWith('platforms') && p.y < 0.01 &&
          inside(p.x - b.center[0], p.z - b.center[1], b.size[0], b.size[1]) && (b.base || 0) < 0.01)
        problems.push(r.id + ' ' + p.tag + ' inside platform ' + b.tag);
      if (d < 0.6) problems.push(r.id + ' ' + p.tag + ' close to ' + b.tag + ' d=' + d.toFixed(2));
    }
  }
  // doors
  for (let i = 0; i < r.doors.length; i++) {
    const d = r.doors[i];
    const [dx, dz] = d.position;
    const onX = Math.abs(Math.abs(dx) - sx / 2) < 0.01, onZ = Math.abs(Math.abs(dz) - sz / 2) < 0.01;
    if (!onX && !onZ) problems.push(r.id + ' door not on boundary ' + d.position);
    const along = onX ? Math.abs(dz) : Math.abs(dx);
    const half = onX ? sz / 2 : sx / 2;
    if (along > half - 2.5 / 5) problems.push(r.id + ' door near corner ' + d.position + ' along=' + along + ' half=' + half);
    // stand base: 1.8/5 inward
    const inx = onX ? -Math.sign(dx) : 0, inz = onZ ? -Math.sign(dz) : 0;
    const sx2 = dx + inx * 0.36, sz2 = dz + inz * 0.36;
    for (const b of all) if (distToBox(sx2, sz2, b) < 0.3) problems.push(r.id + ' door stand blocked ' + d.position + ' by ' + b.tag);
    for (let j = 0; j < i; j++) {
      const dd = Math.hypot(dx - r.doors[j].position[0], dz - r.doors[j].position[1]);
      if (dd < 5 / 5) problems.push(r.id + ' doors too close ' + dd);
    }
  }
  // spawn-y support: elevated spawns must sit on a platform top
  for (let i = 0; i < r.enemySpawns.length; i++) {
    const s = r.enemySpawns[i];
    const [x, y, z] = s.position;
    if (s.tags[0] === 'elevated') {
      const ok = r.platforms.some(pl => Math.abs((pl.base || 0) + pl.height - y) < 0.01 &&
        inside(x - pl.center[0], z - pl.center[1], pl.size[0], pl.size[1]));
      if (!ok) problems.push(r.id + ' elevated spawn not on platform ' + i);
    }
    const d = Math.hypot(x - r.playerSpawn.position[0], z - r.playerSpawn.position[2]);
    if (d < 6 / 5 + 0.5) problems.push(r.id + ' spawn too close to player ' + i + ' d=' + d.toFixed(2));
    if (s.tags[0] === 'ground' && y !== 0) problems.push(r.id + ' ground spawn y!=0');
  }
  // ramp slope at base
  for (const ramp of r.ramps) {
    const deg = Math.atan2(ramp.rise, ramp.size[1]) * 180 / Math.PI;
    if (deg > 30) problems.push(r.id + ' ramp steep ' + deg.toFixed(1));
  }
  // max height
  for (const b of all) if ((b.base || 0) + b.height > r.arena.wallHeight) problems.push(r.id + ' too tall ' + b.tag);
}

if (problems.length) { console.log('PROBLEMS:\n' + problems.join('\n')); process.exitCode = 1; }
else console.log('self-check OK for ' + rooms.length + ' rooms');

if (process.argv.includes('--write')) {
  const meta = () => 'fileFormatVersion: 2\nguid: ' + crypto.randomBytes(16).toString('hex') + '\nDefaultImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n';
  for (const r of rooms) {
    const file = path.join(OUT, r.id + '.json');
    fs.writeFileSync(file, JSON.stringify(r, null, 2) + '\n');
    if (!fs.existsSync(file + '.meta')) fs.writeFileSync(file + '.meta', meta());
    console.log('wrote ' + r.id + ' (' + fs.statSync(file).size + ' bytes)');
  }
}
