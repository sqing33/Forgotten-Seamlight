// 只追加油画厚涂世界（world.impasto）自己的键与登记项；不改动其他世界条目。
// 幂等：已存在的条目跳过。用法：node apply-shared-data.mjs
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
const HERE = path.dirname(fileURLToPath(import.meta.url));
const DATA = path.resolve(HERE, '../../game/Assets/StreamingAssets/Data');
const read = (f) => JSON.parse(fs.readFileSync(path.join(DATA, f), 'utf8'));
const write = (f, value) => fs.writeFileSync(path.join(DATA, f), JSON.stringify(value) + '\n', 'utf8');

// 1) 先补 zh-Hans.json 的新世界键（按约定顺序）
const loc = read('localization/zh-Hans.json');
const keys = {
  'world.impasto.name': '油画厚涂',
  'world.impasto.rule.name': '厚涂',
  'world.impasto.rule.desc': '整间屋子是一幅厚涂油画：颜料堆得很厚，色彩浓郁，画布纹理与刮刀痕清晰可见；每一笔都留着刀锋的棱脊。',
  'room.impasto.combat.a.name': '麦田坡地',
  'room.impasto.combat.b.name': '港口码头',
  'room.impasto.combat.c.name': '庭院花园',
};
let locChanged = 0;
for (const [k, v] of Object.entries(keys)) {
  if (!(k in loc)) { loc[k] = v; locChanged++; }
}
write('localization/zh-Hans.json', loc);

// 2) worlds.json 登记世界
const worlds = read('worlds.json');
const worldId = 'world.impasto';
if (!worlds.some((w) => w.id === worldId)) {
  worlds.push({
    id: worldId, nameKey: 'world.impasto.name', ruleNameKey: 'world.impasto.rule.name',
    ruleDescKey: 'world.impasto.rule.desc', viewModes: ['overShoulder'],
  });
}
write('worlds.json', worlds);

// 3) room_templates.json 登记三张战斗房计划
const templates = read('room_templates.json');
const defs = [
  ['room.impasto.combat.a', 'room.impasto.combat.a.name'],
  ['room.impasto.combat.b', 'room.impasto.combat.b.name'],
  ['room.impasto.combat.c', 'room.impasto.combat.c.name'],
];
for (const [id, nameKey] of defs) {
  if (!templates.some((t) => t.id === id)) {
    templates.push({ id, nameKey, world: worldId, viewMode: 'overShoulder', functions: ['combat', 'elite', 'hard'] });
  }
}
write('room_templates.json', templates);

// 4) rooms/index.json 登记三份布局
const index = read('rooms/index.json');
const layoutIds = ['impasto.ots.combat.wheat-slope', 'impasto.ots.combat.harbor-quay', 'impasto.ots.combat.garden-court'];
for (const id of layoutIds) if (!index.templates.includes(id)) index.templates.push(id);
write('rooms/index.json', index);

// 5) run.json 把本世界加入房间类别池
const run = read('run.json');
const categories = run.layers[0].roomCategories;
if (!categories.some((c) => c.world === worldId)) categories.push({ world: worldId, viewMode: 'overShoulder' });
write('run.json', run);

console.log(JSON.stringify({ locChanged, worlds: worlds.length, templates: templates.length, layouts: index.templates.length, categories: categories.length }));
