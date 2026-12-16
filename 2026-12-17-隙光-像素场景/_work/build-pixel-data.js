// 构建 PixelData:复制共享 Data(去掉 .meta,避免 GUID 冲突),再追加像素专属条目与布局。
const fs = require("fs");
const path = require("path");
const root = process.argv[2];
const src = path.join(root, "game/Assets/StreamingAssets/Data");
const dst = path.join(root, "game/Assets/StreamingAssets/PixelData");
// 不清目录:只覆盖复制 json,保留已有 .meta,避免 Unity 重建时重新生成 GUID;
// 共享 Data 已删除的表在副本里同步清掉(连 .meta),防止静默过期。
fs.mkdirSync(dst, { recursive: true });
fs.cpSync(src, dst, { recursive: true, filter: (p) => !p.endsWith(".meta") });

function walkJson(dir, rel = "") {
  const out = [];
  for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
    const sub = rel ? rel + "/" + entry.name : entry.name;
    if (entry.isDirectory()) out.push(...walkJson(path.join(dir, entry.name), sub));
    else if (entry.name.endsWith(".json")) out.push(sub);
  }

  return out;
}

const srcJson = new Set(walkJson(src));
for (const rel of walkJson(dst)) {
  // 像素自有布局不在共享源里,不能当过期表清掉。
  if (rel.startsWith("rooms/pixel.") || rel.startsWith("rooms\\pixel.")) continue;
  if (!srcJson.has(rel)) {
    fs.rmSync(path.join(dst, rel), { force: true });
    fs.rmSync(path.join(dst, rel + ".meta"), { force: true });
  }
}

function appendBeforeClose(file, char, entries) {
  const full = path.join(dst, file);
  let text = fs.readFileSync(full, "utf8");
  const idx = text.lastIndexOf(char);
  if (idx < 0) throw new Error("找不到收尾括号: " + file);
  const insert = (text.slice(0, idx).trimEnd().endsWith("[") || text.slice(0, idx).trimEnd().endsWith("{") ? "" : ",") + "\n" + entries + "\n";
  text = text.slice(0, idx) + insert + text.slice(idx);
  JSON.parse(text);
  fs.writeFileSync(full, text);
}

// 1) 世界注册
appendBeforeClose("worlds.json", "]", JSON.stringify({
  id: "world.pixel", nameKey: "world.pixel.name",
  ruleNameKey: "world.pixel.rule.name", ruleDescKey: "world.pixel.rule.desc",
  viewModes: ["topDown2D"],
}, null, 2).split("\n").map((l, i, a) => i === 0 ? l : "  " + l).join("\n"));

// 2) 原生敌人:格跳虫(数据驱动的突进攻击,lunge=2 格)
appendBeforeClose("enemies.json", "]", JSON.stringify({
  id: "enemy.pixel_gridhopper", nameKey: "enemy.pixel_gridhopper.name",
  health: 60,
  poise: { toughness: 18, staggerDuration: 0.4, staggerImmunity: 0, recoveryDelay: 2, recoveryPerSecond: 20 },
  movement: { speed: 3.4, preferredRange: { min: 0, max: 4 } },
  attacks: [{
    id: "hop", delivery: "charge", aim: "target", damage: 10,
    range: { min: 3, max: 9 }, gap: 1.5,
    timeline: {
      windup: 0.7, active: 0.4, recovery: 0.9, lunge: 3.0,
      shape: { kind: "box", length: 1.8, width: 1.3 },
      damageScale: 1, stagger: 8, knockback: 1.5, parryable: false,
    },
  }],
  cost: 8, spawnWeight: 1,
  worlds: ["world.pixel"], viewModes: ["topDown2D"],
}, null, 2).split("\n").map((l, i) => i === 0 ? l : "  " + l).join("\n"));

// 3) 本地化键(仅 PixelData 副本;整合时把这几行并入共享 zh-Hans.json)
appendBeforeClose(path.join("localization", "zh-Hans.json"), "}", [
  '  "world.pixel.name": "像素回廊",',
  '  "world.pixel.rule.name": "量化",',
  '  "world.pixel.rule.desc": "移动、闪避与弹道吸附八方向;闪避固定走三格,格距就是一格的尺度。",',
  '  "enemy.pixel_gridhopper.name": "格跳虫"',
].join("\n"));

// 4) 布局清单追加
appendBeforeClose(path.join("rooms", "index.json"), "]", [
  '    "pixel.td2d.combat.bitworks",',
  '    "pixel.td2d.combat.spires",',
  '    "pixel.td2d.rest.recharge"',
].join("\n"));

// 5) 三张布局
const bitworks = {
  id: "pixel.td2d.combat.bitworks",
  description: "位元工坊:两道竖墙把车间分成三条枪线,中央是方块库,南北掩体形成 peek-a-boo 交叉火力;东西向对射沿网格线展开。",
  world: "world.pixel", viewMode: "topDown2D", function: "combat",
  arena: { size: [30, 18], wallHeight: 4 },
  walls: [
    { center: [-7.5, 0], size: [1.5, 10.5], height: 2.5 },
    { center: [7.5, 0], size: [1.5, 10.5], height: 2.5 },
    { center: [0, 0], size: [4.5, 4.5], height: 2.5 },
  ],
  cover: [
    { center: [-3.75, 5.5], size: [3, 1.5], height: 2.5 },
    { center: [3.75, 5.5], size: [3, 1.5], height: 2.5 },
    { center: [-3.75, -5.5], size: [3, 1.5], height: 2.5 },
    { center: [3.75, -5.5], size: [3, 1.5], height: 2.5 },
    { center: [-11, 5.5], size: [1.5, 1.5], height: 2.5 },
    { center: [-11, -5.5], size: [1.5, 1.5], height: 2.5 },
  ],
  playerSpawn: { position: [-12.5, 0, 0], yaw: 90 },
  enemySpawns: [
    { position: [13, 0, 6], tags: ["ground"] },
    { position: [13, 0, -6], tags: ["ground"] },
    { position: [13, 0, 0], tags: ["ground"] },
    { position: [5, 0, 7.5], tags: ["ground"] },
    { position: [5, 0, -7.5], tags: ["ground"] },
    { position: [-2, 0, 7.5], tags: ["ground"] },
    { position: [-2, 0, -7.5], tags: ["ground"] },
    { position: [4.5, 0, 0], tags: ["ground"] },
    { position: [-4.5, 0, 0], tags: ["ground"] },
  ],
  doors: [
    { role: "entry", position: [-15, 0] },
    { role: "exit", position: [15, 0] },
    { role: "exit", position: [3, 9] },
    { role: "exit", position: [3, -9] },
  ],
  rewardSpot: [-9.5, 0, 0],
  props: {},
};

const spires = {
  id: "pixel.td2d.combat.spires",
  description: "八方向尖塔:中央方碑加八条辐射短墙,把场地切成八条等宽扇廊;绕碑环形走位,所有交火都落在八方向上。",
  world: "world.pixel", viewMode: "topDown2D", function: "combat",
  arena: { size: [24, 24], wallHeight: 4 },
  walls: [
    { center: [0, 0], size: [3, 3], height: 2.5 },
    { center: [6, 0], size: [4.5, 1.5], height: 2.5 },
    { center: [-6, 0], size: [4.5, 1.5], height: 2.5 },
    { center: [0, 6], size: [1.5, 4.5], height: 2.5 },
    { center: [0, -6], size: [1.5, 4.5], height: 2.5 },
    { center: [4.6, 4.6], size: [4.5, 1.5], height: 2.5, yaw: -45 },
    { center: [-4.6, -4.6], size: [4.5, 1.5], height: 2.5, yaw: -45 },
    { center: [-4.6, 4.6], size: [4.5, 1.5], height: 2.5, yaw: 45 },
    { center: [4.6, -4.6], size: [4.5, 1.5], height: 2.5, yaw: 45 },
  ],
  cover: [
    { center: [9, 9], size: [1.5, 1.5], height: 2.5 },
    { center: [9, -9], size: [1.5, 1.5], height: 2.5 },
    { center: [-9, 9], size: [1.5, 1.5], height: 2.5 },
    { center: [-9, -9], size: [1.5, 1.5], height: 2.5 },
  ],
  playerSpawn: { position: [-10, 0, 0], yaw: 90 },
  enemySpawns: [
    { position: [9.5, 0, 0], tags: ["ground"] },
    { position: [9.5, 0, 4], tags: ["ground"] },
    { position: [9.5, 0, -4], tags: ["ground"] },
    { position: [4, 0, 9.5], tags: ["ground"] },
    { position: [-4, 0, 9.5], tags: ["ground"] },
    { position: [-9, 0, 6.5], tags: ["ground"] },
    { position: [-9, 0, -6.5], tags: ["ground"] },
    { position: [0, 0, 9.5], tags: ["ground"] },
    { position: [0, 0, -9.5], tags: ["ground"] },
  ],
  doors: [
    { role: "entry", position: [-12, 0] },
    { role: "exit", position: [12, 0] },
    { role: "exit", position: [0, 12] },
    { role: "exit", position: [0, -12] },
  ],
  rewardSpot: [-7, 0, 3],
  props: {},
};

const recharge = {
  id: "pixel.td2d.rest.recharge",
  description: "充电站:无敌人的休整广场,四块像素盆栽分隔空间;从西入口进,向东出口离开。",
  world: "world.pixel", viewMode: "topDown2D", function: "rest",
  arena: { size: [18, 14], wallHeight: 3.5 },
  walls: [],
  cover: [
    { center: [4, 3.5], size: [1.5, 1.5], height: 2.5 },
    { center: [-4, 3.5], size: [1.5, 1.5], height: 2.5 },
    { center: [4, -3.5], size: [1.5, 1.5], height: 2.5 },
    { center: [-4, -3.5], size: [1.5, 1.5], height: 2.5 },
  ],
  playerSpawn: { position: [-7, 0, 0], yaw: 90 },
  enemySpawns: [],
  doors: [
    { role: "entry", position: [-9, 0] },
    { role: "exit", position: [9, 0] },
  ],
  rewardSpot: [0, 0, 0],
  props: {},
};

for (const layout of [bitworks, spires, recharge]) {
  const file = path.join(dst, "rooms", layout.id + ".json");
  fs.writeFileSync(file, JSON.stringify(layout, null, 2) + "\n");
  JSON.parse(fs.readFileSync(file, "utf8"));
}
console.log("PixelData built at " + dst);
