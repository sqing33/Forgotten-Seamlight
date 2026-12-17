import fs from 'node:fs';
import path from 'node:path';

// 黑板粉笔世界（world.chalkboard）战斗房布局生成器。
// 布局坐标按未放大的基础尺寸写，放大交给核心 RoomLayoutScale（RoomScaleConfig.Factor=5）。
// 掩体 / 平台 / 坡道 / 门位都由“按面积或周长”的规则算出来：不手写零散坐标表。
const ROOT = process.cwd();
const roomsDir = path.join(ROOT, 'game/Assets/StreamingAssets/Data/rooms');
const r2 = (v) => Math.round(v * 100) / 100;
const v2 = (x, z) => [r2(x), r2(z)];
const v3 = (x, y, z) => [r2(x), r2(y), r2(z)];
const box = (center, size, height, extra = {}) => ({ center: v2(...center), size: v2(...size), ...extra, height: r2(height) });
const spawn = (x, y, z, tag) => ({ position: v3(x, y, z), tags: [tag] });
const door = (role, x, z) => ({ role, position: v2(x, z) });

function gridCenters(first, step, count) {
  const out = [];
  for (let i = 0; i < count; i++) out.push(r2(first + step * i));
  return out;
}

// ── 1. 教室：课桌排列（按场地网格铺开）+ 讲台（平台 + 坡道）+ 黑板两侧立柱（墙） ──
function classroom() {
  const W = 44, D = 34, wallHeight = 7;
  const halfX = W / 2, halfZ = D / 2;
  // 课桌：列数/排数/间距按可用场地算（两侧留 7m 过道边距，桌间横纵留 5.5m / 4.8m 走道）。
  const deskW = 4.5, deskD = 2.2, deskH = 1.1;
  const cols = 4, sideMargin = 7;
  const colStep = (W - sideMargin * 2) / (cols - 1);        // 30 / 3 = 10
  const colX = gridCenters(-halfX + sideMargin, colStep, cols); // -15, -5, 5, 15
  const rows = 3, rowStep = 7, firstRowZ = -8;
  // 南端入口前再加一排(与下一排留 4m):×5 后出生点 10m 前方就有课桌掩体。
  const rowZ = [-12, ...gridCenters(firstRowZ, rowStep, rows)]; // -12, -8, -1, 6
  const cover = [];
  for (const z of rowZ) for (const x of colX) cover.push(box([x, z], [deskW, deskD], deskH));

  // 讲台：平台在教室前端中央，坡道从平台南缘接地（坡长 4、升 1.2 → 16.7°）。
  const podium = box([0, 12.5], [12, 5], 1.2);
  const podiumRamp = { center: v2(0, 8), size: v2(4, 4), rise: 1.2, yaw: 0 };
  // 黑板两侧立柱（墙）：按讲台宽度留出 3m 侧缝。
  const pillarX = podium.size[0] / 2 + 3.5;
  const walls = [box([-pillarX, 12], [1.2, 5], 3.4), box([pillarX, 12], [1.2, 5], 3.4)];

  const entry = door('entry', 0, -halfZ);
  const doors = [entry, door('exit', halfX, 0), door('exit', -halfX, 0), door('exit', pillarX + 2.5, halfZ)];

  // 敌人落点：按场地四周 + 中轴分布，讲台顶面给 2 个 elevated。
  const enemySpawns = [
    spawn(-18, 0, 12, 'ground'), spawn(18, 0, 12, 'ground'),
    spawn(-18, 0, 2, 'ground'), spawn(18, 0, 2, 'ground'),
    spawn(-11, 0, 2.5, 'ground'), spawn(11, 0, 2.5, 'ground'),
    spawn(-18, 0, -12, 'ground'), spawn(18, 0, -12, 'ground'),
    spawn(-8, 0, -12, 'ground'), spawn(8, 0, -12, 'ground'),
    spawn(-3, podium.height, podium.center[1], 'elevated'), spawn(3, podium.height, podium.center[1], 'elevated'),
  ];

  return {
    id: 'chalkboard.ots.combat.classroom',
    description: '粉笔教室。十六张课桌按 4×4 网格铺开成掩体(入口前加一排，×5 后出生点近处也有掩体)，北端讲台是带坡道的平台，两侧柱夹着黑板墙；入口在南墙中段，出口在东、西两侧和东北角。',
    world: 'world.chalkboard',
    viewMode: 'overTheShoulder',
    function: 'combat',
    arena: { size: v2(W, D), wallHeight },
    walls,
    cover,
    platforms: [podium],
    ramps: [podiumRamp],
    playerSpawn: { position: v3(0, 0, -halfZ + 1.8), yaw: 0 },
    enemySpawns,
    doors,
    props: {},
    rewardSpot: v3(0, 0, 3),
  };
}

// ── 2. 走廊：两侧储物柜（沿长边周长按间距排布，中央留门洞）+ 长凳掩体 + 值日台（带两端坡道）+ 门框短墙 ──
function corridor() {
  const W = 56, D = 26, wallHeight = 7;
  const halfX = W / 2, halfZ = D / 2;
  const lockerW = 6, lockerD = 1.2, lockerH = 2.0, lockerZ = halfZ - 1.2; // 贴北/南墙：11.8
  // 每侧 3 段储物柜：墙端留 3m，柜间留 3m，中央门洞留 2m（站人处离柜 1m）。
  const endMargin = 3, gap = 3, bayHalf = 1;
  const leftStart = -halfX + endMargin + lockerW / 2;      // -25+3 = -22
  const leftXs = [leftStart, leftStart + lockerW + gap, leftStart + 2 * (lockerW + gap)]; // -22, -13, -4
  const rightXs = leftXs.map((x) => -x).reverse();          // 4, 13, 22
  const cover = [];
  for (const z of [lockerZ, -lockerZ]) for (const x of [...leftXs, ...rightXs]) cover.push(box([x, z], [lockerW, lockerD], lockerH));
  // 长凳：四角成对 + 中轴两侧各一条，再沿长边在中段与两端各补一对(×5 后约每 27m 有一张长凳)。
  for (const x of [-23, -18, -11, 11, 18, 23]) for (const z of [-4.5, 4.5]) cover.push(box([x, z], [3, 1.4], 1.0));
  for (const x of [-14, 14]) cover.push(box([x, 0], [3, 1.4], 1.0));

  // 值日台：中央 8×6 平台，两端各一条 3 宽 4 长坡道（19.3°）。
  const platform = box([0, 0], [8, 6], 1.4);
  const ramps = [
    { center: v2(6, 0), size: v2(3, 4), rise: 1.4, yaw: -90 },
    { center: v2(-6, 0), size: v2(3, 4), rise: 1.4, yaw: 90 },
  ];
  // 门框短墙：走廊四分之一与四分之三处各一对，离储物柜 0.7m。
  const stubX = W / 4 - 3;                                   // 11
  const walls = [
    box([-stubX, 8.5], [1, 4], 3.4), box([stubX, 8.5], [1, 4], 3.4),
    box([-stubX, -8.5], [1, 4], 3.4), box([stubX, -8.5], [1, 4], 3.4),
  ];

  const doors = [door('entry', -halfX, 0), door('exit', halfX, 0), door('exit', 0, halfZ), door('exit', 0, -halfZ)];
  const enemySpawns = [
    spawn(-24, 0, 8, 'ground'), spawn(-24, 0, -8, 'ground'),
    spawn(-16, 0, 9, 'ground'), spawn(-16, 0, -9, 'ground'),
    spawn(-10, 0, 0, 'ground'), spawn(10, 0, 0, 'ground'),
    spawn(16, 0, 9, 'ground'), spawn(16, 0, -9, 'ground'),
    spawn(24, 0, 8, 'ground'), spawn(24, 0, -8, 'ground'),
    spawn(-2, platform.height, 0, 'elevated'), spawn(2, platform.height, 0, 'elevated'),
  ];

  return {
    id: 'chalkboard.ots.combat.corridor',
    description: '储物柜长廊。南北两侧各三段储物柜夹出 56×26 的走道，中央是带东西坡道的值日台；六对长凳沿走道中段与两端排布，四段门框短墙把走廊分成三段。入口在西端，出口在东端与南北正中。',
    world: 'world.chalkboard',
    viewMode: 'overTheShoulder',
    function: 'combat',
    arena: { size: v2(W, D), wallHeight },
    walls,
    cover,
    platforms: [platform],
    ramps,
    playerSpawn: { position: v3(-halfX + 1.8, 0, 0), yaw: 90 },
    enemySpawns,
    doors,
    props: {},
    rewardSpot: v3(0, 0, -7.5),
  };
}

// ── 3. 操场：看台（沿北侧周长铺开的平台 + 两端坡道）+ 球架/球门柱 + 跨栏/球筐掩体 ──
function playground() {
  const W = 48, D = 36, wallHeight = 7;
  const halfX = W / 2, halfZ = D / 2;
  // 看台：北侧 30 宽平台，两端各一条 4 宽 3 长坡道（21.8°）。
  const standW = 30, standD = 5, standH = 1.2, standZ = halfZ - 3.5; // 14.5
  const platform = box([0, standZ], [standW, standD], standH);
  const rampHalf = 3 / 2, rampW = 4;
  const rampX = standW / 2 + rampHalf;                       // 15 + 1.5 = 16.5
  const ramps = [
    { center: v2(rampX, standZ), size: v2(rampW, 3), rise: standH, yaw: -90 },
    { center: v2(-rampX, standZ), size: v2(rampW, 3), rise: standH, yaw: 90 },
  ];
  // 球架：东西两端各一根篮球架立柱（3.8m 高掩体）+ 篮板（墙）。
  const hoopX = 18.9, backboardX = 19.8;
  const walls = [box([-backboardX, 0], [0.5, 2.4], 3.5), box([backboardX, 0], [0.5, 2.4], 3.5)];
  const cover = [
    box([-hoopX, 0], [1.2, 1.2], 3.8), box([hoopX, 0], [1.2, 1.2], 3.8),
    // 足球门柱：南侧球门前两根立柱。
    box([-5, -15.8], [0.6, 0.6], 2.4), box([5, -15.8], [0.6, 0.6], 2.4),
  ];
  // 跨栏：按场地四等分的四个象限各一个（3.5×1.4，1m 高）。
  for (const x of [-10, 10]) for (const z of [-4.5, 4.5]) cover.push(box([x, z], [3.5, 1.4], 1.0));
  // 球筐：中圈两侧各一只（2×2，1.2m 高），再向南北各补一对。
  cover.push(box([-4, 9], [2, 2], 1.2), box([4, -9], [2, 2], 1.2));
  for (const x of [-9, 9]) for (const z of [-5, 8]) cover.push(box([x, z], [2, 2], 1.2));
  // 南端入口前的一排跨栏:×5 后出生点正前方就有掩体。
  for (const x of [-8, 0, 8]) cover.push(box([x, -12.5], [3.5, 1.4], 1.0));

  const doors = [door('entry', 0, -halfZ), door('exit', halfX, 0), door('exit', -halfX, 0), door('exit', halfX - 3, halfZ)];
  const enemySpawns = [
    spawn(-21, 0, 10, 'ground'), spawn(21, 0, -10, 'ground'),
    spawn(-12, 0, -8, 'ground'), spawn(12, 0, 8, 'ground'),
    spawn(-6, 0, 4, 'ground'), spawn(6, 0, -4, 'ground'),
    spawn(-20, 0, -8, 'ground'), spawn(20, 0, 8, 'ground'),
    spawn(0, 0, 3.5, 'ground'), spawn(-13, 0, 1, 'ground'), spawn(13, 0, -1, 'ground'),
    spawn(-4, platform.height, standZ, 'elevated'), spawn(4, platform.height, standZ, 'elevated'),
  ];

  return {
    id: 'chalkboard.ots.combat.playground',
    description: '白线操场。北侧 30m 看台是带两端坡道的平台，东西各一根篮球架与篮板，南侧球门两根门柱夹着入口；入口前有一排跨栏，跨栏与球筐散布在球场各象限。出口在东、西两侧和东北角。',
    world: 'world.chalkboard',
    viewMode: 'overTheShoulder',
    function: 'combat',
    arena: { size: v2(W, D), wallHeight },
    walls,
    cover,
    platforms: [platform],
    ramps,
    playerSpawn: { position: v3(0, 0, -halfZ + 1.8), yaw: 0 },
    enemySpawns,
    doors,
    props: {},
    rewardSpot: v3(0, 0, -3.5),
  };
}

const layouts = [classroom(), corridor(), playground()];
for (const layout of layouts) {
  const file = path.join(roomsDir, layout.id + '.json');
  fs.writeFileSync(file, JSON.stringify(layout, null, 2) + '\n', 'utf8');
  console.log(layout.id, 'arena', layout.arena.size.join('x'), 'walls', layout.walls.length, 'cover', layout.cover.length,
    'platforms', layout.platforms.length, 'ramps', layout.ramps.length, 'spawns', layout.enemySpawns.length,
    'doors', layout.doors.length);
}
