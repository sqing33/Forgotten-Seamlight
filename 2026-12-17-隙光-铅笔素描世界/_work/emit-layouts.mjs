// 铅笔素描世界三张战斗房布局:生成 + 按 RoomLayoutValidator 规则预检(基础尺寸,放大交给核心 ×5)。
import { writeFileSync, mkdirSync } from 'node:fs';
import { join } from 'node:path';

const ROOT = join(process.cwd(), 'game', 'Assets', 'StreamingAssets', 'Data', 'rooms');
const WORLD = 'world.sketch';
const TOL = 0.02;

const box = (center, size, height, extra = {}) => ({ center, size, height, ...extra });
const spawn = (position, tags) => ({ position, tags });

// ---------- A. 旧教学楼走廊 ----------
const classroom = {
  id: 'sketch.ots.combat.classroom',
  description: '旧教学楼走廊:一条东西向长廊,两侧是带教室门缺口的隔墙与教室凹间;东端是带西侧坡道的讲台,讲台两侧留出高台射击位。',
  world: WORLD,
  viewMode: 'overTheShoulder',
  function: 'combat',
  arena: { size: [46, 18], wallHeight: 6 },
  walls: [
    // 北侧教室隔墙(z=6,厚 1),门洞宽 3.5
    box([-18.5, 6], [9, 1], 4),
    box([-6.25, 6], [8.5, 1], 4),
    box([5.75, 6], [8.5, 1], 4),
    box([18.25, 6], [9.5, 1], 4),
    // 南侧教室隔墙(z=-6),门洞错开
    box([-18.75, -6], [8.5, 1], 4),
    box([-6.75, -6], [8.5, 1], 4),
    box([5.25, -6], [8.5, 1], 4),
    box([18.0, -6], [10, 1], 4),
  ],
  cover: [
    box([-12, 4.6], [4, 1], 2.2),      // 北侧储物柜
    box([-0.5, 4.6], [2, 1], 2.2),     // 北侧储物柜二
    box([4, 4.5], [3.5, 1], 2.2),      // 书架
    box([-4, 2], [3, 1.4], 1.2),       // 课桌 A
    box([-4, -2], [3, 1.4], 1.2),      // 课桌 B
    box([4, -4.5], [3.5, 1], 2.2),     // 南侧器材柜
  ],
  platforms: [
    box([16, 0], [7, 8], 1.2),         // 讲台
  ],
  ramps: [
    { center: [10.5, 0], size: [3.5, 4], rise: 1.2, yaw: 90 },  // 讲台西侧坡道
  ],
  playerSpawn: { position: [-21.2, 0, 0], yaw: 90 },
  enemySpawns: [
    spawn([-18.5, 0, 7.75], ['ground']),
    spawn([-6.25, 0, 7.75], ['ground']),
    spawn([5.75, 0, 7.75], ['ground']),
    spawn([18.25, 0, 7.75], ['ground']),
    spawn([-18.75, 0, -7.75], ['ground']),
    spawn([-6.75, 0, -7.75], ['ground']),
    spawn([5.25, 0, -7.75], ['ground']),
    spawn([18.0, 0, -7.75], ['ground']),
    spawn([-8, 0, 0], ['ground']),
    spawn([0, 0, 0], ['ground']),
    spawn([2, 0, 0], ['ground']),
    spawn([16, 1.2, -2.5], ['elevated']),
    spawn([16, 1.2, 2.5], ['elevated']),
  ],
  doors: [
    { role: 'entry', position: [-23, 0] },
    { role: 'exit', position: [23, 4.5] },
    { role: 'exit', position: [23, -4.5] },
    { role: 'exit', position: [-12.25, 9] },
  ],
  props: {},
  rewardSpot: [6.5, 0, -3.5],
};

// ---------- B. 天台 ----------
const rooftop = {
  id: 'sketch.ots.combat.rooftop',
  description: '天台:西北角是带南侧坡道的水箱高台,场中横竖两条通风管与空调机组作掩体,东北是 0.9 米机座,西南是楼梯间。',
  world: WORLD,
  viewMode: 'overTheShoulder',
  function: 'combat',
  arena: { size: [36, 30], wallHeight: 6 },
  walls: [
    box([-10, -11], [8, 4], 4),      // 楼梯间
  ],
  cover: [
    box([0.5, 8], [9, 1.6], 1.8),    // 横向通风管
    box([9, -3], [1.6, 10], 1.8),    // 纵向通风管
    box([-15, -4], [3, 2], 1.5),     // 空调机组一
    box([-15, 2], [2, 3], 1.5),      // 空调机组二
    box([2, -8], [2.5, 2.5], 1.6),   // 木箱堆
    box([-4, -4], [1.8, 1.8], 1.2),  // 小木箱
  ],
  platforms: [
    box([-9, 7], [8, 8], 2.6),       // 水箱高台
    box([12, 9], [6, 6], 0.9),       // 机座
  ],
  ramps: [
    { center: [-9, 0.5], size: [3.2, 5], rise: 2.6, yaw: 0 },   // 水箱南侧坡道
    { center: [7.75, 9], size: [3, 2.5], rise: 0.9, yaw: 90 },  // 机座西侧坡道(导航代理跨不上 0.9 米台阶)
  ],
  playerSpawn: { position: [2, 0, -13.2], yaw: 0 },
  enemySpawns: [
    spawn([-14, 0, 7], ['ground']),
    spawn([0, 0, 2], ['ground']),
    spawn([-4, 0, -7], ['ground']),
    spawn([14, 0, -12], ['ground']),
    spawn([14, 0, 3], ['ground']),
    spawn([0, 0, 12], ['ground']),
    spawn([5, 0, -4], ['ground']),
    spawn([-15, 0, 10], ['ground']),
    spawn([-11, 2.6, 7], ['elevated']),
    spawn([-7, 2.6, 9], ['elevated']),
    spawn([12, 0.9, 9], ['elevated']),
  ],
  doors: [
    { role: 'entry', position: [2, -15] },
    { role: 'exit', position: [18, 6] },
    { role: 'exit', position: [18, -6] },
    { role: 'exit', position: [-12, 15] },
  ],
  props: {},
  rewardSpot: [0, 0, 0],
};

// ---------- C. 操场看台 ----------
const bleachers = {
  id: 'sketch.ots.combat.bleachers',
  description: '操场看台:北侧三级阶梯看台(每级 0.9 米,西端坡道),南半场是带跨栏掩体的跑道;西南是跳高垫,东南是器材室。',
  world: WORLD,
  viewMode: 'overTheShoulder',
  function: 'combat',
  arena: { size: [44, 34], wallHeight: 6 },
  walls: [
    box([16, -10], [6, 4], 3.5),     // 器材室
  ],
  cover: [
    box([-8, -4], [3, 0.5], 1.1),    // 跨栏一
    box([4, -7], [3, 0.5], 1.1),     // 跨栏二
    box([10, 2], [0.5, 3], 1.1),     // 跨栏三
    box([-12, -14], [3, 0.5], 1.1),  // 跨栏四
    box([0, 6], [2.4, 1.2], 1.4),    // 裁判台
  ],
  platforms: [
    box([0, 10], [36, 3], 0.9),       // 看台第一级
    box([0, 12.75], [36, 2.5], 1.8),  // 看台第二级
    box([0, 15.25], [36, 2.5], 2.7),  // 看台第三级
    box([-16, -10], [5, 4], 0.6),     // 跳高垫
  ],
  ramps: [
    { center: [-15, 7.25], size: [3, 2.5], rise: 0.9, yaw: 0 },     // 看台西端坡道(地面→第一级)
    { center: [-14, 10.25], size: [3, 2.5], rise: 0.9, base: 0.9, yaw: 0 },  // 第一级→第二级
    { center: [-14, 13.0], size: [3, 2.0], rise: 0.9, base: 1.8, yaw: 0 },   // 第二级→第三级
  ],
  playerSpawn: { position: [0, 0, -15.2], yaw: 0 },
  enemySpawns: [
    spawn([-8, 0.9, 10], ['elevated']),
    spawn([10, 0.9, 10], ['elevated']),
    spawn([0, 1.8, 12.75], ['elevated']),
    spawn([-12, 2.7, 15.25], ['elevated']),
    spawn([12, 2.7, 15.25], ['elevated']),
    spawn([-16, 0.6, -10], ['elevated']),
    spawn([-10, 0, 2], ['ground']),
    spawn([0, 0, 0], ['ground']),
    spawn([10, 0, -2], ['ground']),
    spawn([-6, 0, -12], ['ground']),
    spawn([8, 0, -13], ['ground']),
    spawn([-14, 0, -6], ['ground']),
    spawn([14, 0, 5], ['ground']),
  ],
  doors: [
    { role: 'entry', position: [0, -17] },
    { role: 'exit', position: [22, 0] },
    { role: 'exit', position: [-22, -6] },
    { role: 'exit', position: [22, 8] },
  ],
  props: {},
  rewardSpot: [0, 0, -6],
};

// ============ 预检(复刻 RoomLayoutValidator 的主要规则) ============
const rules = { minArenaSide: 12, maxArenaSide: 80, minWallHeight: 3, clearance: 0.6, clearanceHeight: 2, bossClearance: 3,
  enemyMinFromPlayer: 6, doorCornerMargin: 2.5, doorMinSpacing: 5, maxExits: 3, maxSlope: 30, minRampWidth: 2,
  maxJumpStep: 1, minCover3D: 3, minCoverHeight: 1, minPlatforms3D: 1, minPlatformHeight: 0.5, minSpawns: 8,
  minExitsCombat: 3, doorStandOff: 1.8, adjacencyGap: 0.15, rampFootProbe: 0.3 };

const toWorld = (center, local, yaw = 0) => {
  const a = yaw * Math.PI / 180;
  const c = Math.cos(a), s = Math.sin(a);
  return [center[0] + local[0] * c + local[1] * s, center[1] - local[0] * s + local[1] * c];
};
const footprintCorners = (b) => {
  const [hx, hz] = [b.size[0] / 2, b.size[1] / 2];
  return [[-hx, -hz], [hx, -hz], [hx, hz], [-hx, hz]].map(([lx, lz]) => toWorld(b.center, [lx, lz], b.yaw || 0));
};
// 点到旋转矩形的水平距离
function distToFootprint(b, p) {
  const [x, z] = p;
  const yaw = b.yaw || 0, a = yaw * Math.PI / 180;
  const c = Math.cos(a), s = Math.sin(a);
  const dx = x - b.center[0], dz = z - b.center[1];
  const lx = dx * c - dz * s, lz = dx * s + dz * c;
  const ex = Math.max(Math.abs(lx) - b.size[0] / 2, 0), ez = Math.max(Math.abs(lz) - b.size[1] / 2, 0);
  return Math.sqrt(ex * ex + ez * ez);
}
const rampDir = (r) => { const a = (r.yaw || 0) * Math.PI / 180; return [Math.sin(a), Math.cos(a)]; };
const rampEnd = (r, sign, probe) => { const d = rampDir(r); const t = sign * (r.size[1] / 2 + probe); return [r.center[0] + d[0] * t, r.center[1] + d[1] * t]; };

function validate(L) {
  const errs = [];
  const E = (msg) => errs.push(msg);
  const halfX = L.arena.size[0] / 2, halfZ = L.arena.size[1] / 2;
  if (L.arena.size[0] < rules.minArenaSide || L.arena.size[0] > rules.maxArenaSide || L.arena.size[1] < rules.minArenaSide || L.arena.size[1] > rules.maxArenaSide) E('arena size ' + L.arena.size);
  if (L.arena.wallHeight < rules.minWallHeight) E('wall height');
  const boxesOf = (list) => list || [];
  for (const [name, list] of [['walls', boxesOf(L.walls)], ['cover', boxesOf(L.cover)], ['platforms', boxesOf(L.platforms)]]) {
    list.forEach((b, i) => {
      if (b.size[0] <= 0 || b.size[1] <= 0) E(name + i + ' size');
      if (b.height <= 0) E(name + i + ' height');
      const base = b.base || 0;
      if (base < 0) E(name + i + ' base');
      if (base + b.height > L.arena.wallHeight + TOL) E(name + i + ' top above wall');
      for (const [cx, cz] of footprintCorners(b)) if (Math.abs(cx) > halfX + TOL || Math.abs(cz) > halfZ + TOL) E(name + i + ' outside arena corner ' + cx + ',' + cz);
    });
  }
  // 坡道
  (L.ramps || []).forEach((r, i) => {
    if (r.size[0] < rules.minRampWidth) E('ramp' + i + ' width');
    const slope = Math.atan2(r.rise, r.size[1]) * 180 / Math.PI;
    if (slope > rules.maxSlope + 1e-4) E('ramp' + i + ' slope ' + slope.toFixed(1));
    for (const [cx, cz] of footprintCorners(r)) if (Math.abs(cx) > halfX + TOL || Math.abs(cz) > halfZ + TOL) E('ramp' + i + ' outside arena');
    const foot = rampEnd(r, -1, rules.rampFootProbe);
    const support = supportHeight(L, foot, null);
    if (Math.abs(support - (r.base || 0)) > TOL) E('ramp' + i + ' foot support ' + support + ' != base ' + (r.base || 0));
  });
  // 支援高度(只算地面与平台)
  function supportHeight(L, p, ignore) {
    let best = 0;
    (L.platforms || []).forEach((b, i) => {
      if (ignore && ignore.kind === 'platform' && ignore.index === i) return;
      if (distToFootprint(b, p) <= TOL) best = Math.max(best, (b.base || 0) + b.height);
    });
    return best;
  }
  // 几何净空
  function clearOfGeometry(p, y, radius, label) {
    const check = (b, kind, i) => {
      const d = distToFootprint(b, p);
      if (d < radius - 1e-6) {
        const lo = b.base || 0, hi = lo + b.height;
        if (hi > y + TOL && lo < y + rules.clearanceHeight - TOL) E(label + ': 离 ' + kind + '[' + i + '] 仅 ' + d.toFixed(2) + ' 米');
      }
    };
    boxesOf(L.walls).forEach((b, i) => check(b, 'wall', i));
    boxesOf(L.cover).forEach((b, i) => check(b, 'cover', i));
    boxesOf(L.platforms).forEach((b, i) => check(b, 'platform', i));
    (L.ramps || []).forEach((r, i) => {
      const b = { center: r.center, size: r.size, height: r.rise, yaw: r.yaw || 0 };
      const d = distToFootprint(b, p);
      if (d < 0.05) E(label + ': 在坡道 ' + i + ' 上');
    });
  }
  function standingPoint(label, pos, radius, isGround) {
    const [x, , z] = pos;
    if (Math.abs(x) > halfX - rules.clearance + 1e-6 || Math.abs(z) > halfZ - rules.clearance + 1e-6) E(label + ': 离围墙不到 0.6 米');
    const support = supportHeight(L, [x, z], null);
    if (Math.abs(pos[1] - support) > TOL) E(label + ': y=' + pos[1] + ' 但脚下表面是 ' + support);
    clearOfGeometry([x, z], pos[1], radius, label);
  }
  standingPoint('playerSpawn', L.playerSpawn.position, rules.clearance);
  const playerXZ = [L.playerSpawn.position[0], L.playerSpawn.position[2]];
  if ((L.enemySpawns || []).length < rules.minSpawns) E('enemySpawns < 8');
  (L.enemySpawns || []).forEach((s, i) => {
    const lbl = 'enemySpawns[' + i + ']';
    const isGround = s.tags.includes('ground'), isElev = s.tags.includes('elevated');
    if (isGround === isElev) E(lbl + ' tags');
    if (isGround && s.position[1] > TOL) E(lbl + ' ground y');
    if (isElev && s.position[1] <= TOL) E(lbl + ' elevated y');
    standingPoint(lbl, s.position, rules.clearance);
    const d = Math.hypot(s.position[0] - playerXZ[0], s.position[2] - playerXZ[1]);
    if (d < rules.enemyMinFromPlayer) E(lbl + ' 距玩家出生点仅 ' + d.toFixed(2));
  });
  // 门
  const doors = L.doors || [];
  const entries = doors.filter(d => d.role === 'entry').length, exits = doors.filter(d => d.role === 'exit').length;
  if (entries !== 1) E('entries=' + entries);
  if (exits < rules.minExitsCombat || exits > rules.maxExits) E('exits=' + exits);
  doors.forEach((d, i) => {
    const [x, z] = d.position;
    let inward = null;
    if (Math.abs(Math.abs(x) - halfX) <= TOL && Math.abs(z) < halfZ - TOL) inward = [-Math.sign(x), 0];
    else if (Math.abs(Math.abs(z) - halfZ) <= TOL && Math.abs(x) < halfX - TOL) inward = [0, -Math.sign(z)];
    if (!inward) { E('doors[' + i + '] 不在边界上'); return; }
    const along = Math.abs(inward[0]) > 0.5 ? z : x;
    const halfSide = Math.abs(inward[0]) > 0.5 ? halfZ : halfX;
    if (Math.abs(along) > halfSide - rules.doorCornerMargin) E('doors[' + i + '] 离拐角太近');
    for (let j = 0; j < i; j++) { const dd = Math.hypot(x - doors[j].position[0], z - doors[j].position[1]); if (dd < rules.doorMinSpacing) E('doors[' + i + '] 与 [' + j + '] 仅隔 ' + dd.toFixed(2)); }
    const stand = [x + inward[0] * rules.doorStandOff, z + inward[1] * rules.doorStandOff];
    if (supportHeight(L, stand, null) > TOL) E('doors[' + i + '] 门前站立点被平台占着');
    else clearOfGeometry(stand, 0, rules.clearance, 'doors[' + i + '] 门前站立点');
  });
  // 奖励点
  standingPoint('rewardSpot', L.rewardSpot, rules.clearance);
  // 3D 承诺:掩体、平台可达
  const covers = boxesOf(L.cover).filter(b => b.height >= rules.minCoverHeight).length;
  if (covers < rules.minCover3D) E('covers<3');
  const platforms = boxesOf(L.platforms), reachable = platforms.map(() => false);
  const standsOn = (p, h) => { for (let i = 0; i < platforms.length; i++) { const b = platforms[i]; if (reachable[i] && Math.abs((b.base || 0) + b.height - h) <= TOL && distToFootprint(b, p) <= TOL) return true; } return false; };
  const adjacent = (a, b) => {
    const pts = [];
    const [hx, hz] = [a.size[0] / 2, a.size[1] / 2];
    for (let i = 0; i < 8; i++) { const t = (i + 0.5) / 8 - 0.5; pts.push(toWorld(a.center, [t * a.size[0], hz], a.yaw || 0), toWorld(a.center, [t * a.size[0], -hz], a.yaw || 0), toWorld(a.center, [hx, t * a.size[1]], a.yaw || 0), toWorld(a.center, [-hx, t * a.size[1]], a.yaw || 0)); }
    return pts.some(p => distToFootprint(b, p) <= rules.adjacencyGap);
  };
  let changed = true;
  while (changed) {
    changed = false;
    for (let i = 0; i < platforms.length; i++) {
      if (reachable[i]) continue;
      const p = platforms[i], top = (p.base || 0) + p.height;
      let ok = false;
      if ((p.base || 0) <= TOL && top <= rules.maxJumpStep + TOL) ok = true;
      for (const r of (L.ramps || [])) {
        if (!ok && Math.abs((r.base || 0) + r.rise - top) <= TOL) {
          const head = rampEnd(r, 1, 0);
          if (distToFootprint(p, head) <= rules.adjacencyGap && ((r.base || 0) <= TOL || standsOn(rampEnd(r, -1, rules.rampFootProbe), r.base || 0))) ok = true;
        }
      }
      for (let o = 0; o < platforms.length && !ok; o++) {
        if (o === i || !reachable[o]) continue;
        if (top - ((platforms[o].base || 0) + platforms[o].height) <= rules.maxJumpStep + TOL && adjacent(p, platforms[o])) ok = true;
      }
      if (ok) { reachable[i] = true; changed = true; }
    }
  }
  platforms.forEach((p, i) => { if (!reachable[i]) E('platforms[' + i + '] 不可达'); });
  if (!platforms.some((p, i) => reachable[i] && (p.base || 0) + p.height >= rules.minPlatformHeight)) E('无可用平台');
  // 坡道与平台搭接提示(信息)
  console.log((errs.length ? 'FAIL ' : 'OK   ') + L.id + ' ' + (L.arena.size[0] + '×' + L.arena.size[1]) + ' 平台可达=' + JSON.stringify(reachable));
  errs.forEach(e => console.log('   - ' + e));
  return errs;
}

let total = 0;
for (const L of [classroom, rooftop, bleachers]) {
  total += validate(L).length;
  writeFileSync(join(ROOT, L.id + '.json'), JSON.stringify(L, null, 2) + '\n');
}
if (total > 0) { process.exitCode = 1; console.log('共 ' + total + ' 个问题'); } else console.log('全部通过预检并已写出 3 个布局文件');
