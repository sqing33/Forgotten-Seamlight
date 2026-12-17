// 铅笔素描世界共享数据接线:只加本世界自己的键/条目,不动别的世界。
import { readFileSync, writeFileSync, existsSync } from 'node:fs';
import { randomBytes } from 'node:crypto';
import { join } from 'node:path';

const DATA = join(process.cwd(), 'game', 'Assets', 'StreamingAssets', 'Data');
const read = (p) => readFileSync(p, 'utf8');
const write = (p, obj, trailing) => writeFileSync(p, JSON.stringify(obj) + (trailing ? '\n' : ''));

// 0. 先确认文件尾部换行习惯
for (const f of ['worlds.json', 'room_templates.json', 'run.json', 'rooms/index.json', 'localization/zh-Hans.json']) {
  const t = read(join(DATA, f));
  console.log(f, 'endsWithNewline=' + t.endsWith('\n'));
}

const TRAIL = { worlds: read(join(DATA, 'worlds.json')).endsWith('\n'), rt: read(join(DATA, 'room_templates.json')).endsWith('\n'),
  run: read(join(DATA, 'run.json')).endsWith('\n'), idx: read(join(DATA, 'rooms/index.json')).endsWith('\n'), zh: read(join(DATA, 'localization/zh-Hans.json')).endsWith('\n') };

// 1. 先补 zh-Hans.json 的 6 个键
const zhPath = join(DATA, 'localization', 'zh-Hans.json');
const zh = JSON.parse(read(zhPath));
const zhKeys = {
  'world.sketch.name': '铅笔素描',
  'world.sketch.rule.name': '石墨显影',
  'world.sketch.rule.desc': '整个世界是一页未上色的铅笔稿:没有色彩,只有石墨线条与排线阴影。任何一次命中都会在纸上留下炭笔痕迹——敌我都一样。离房擦去。',
  'room.sketch.combat.a.name': '旧教学楼走廊',
  'room.sketch.combat.b.name': '天台水箱',
  'room.sketch.combat.c.name': '操场看台',
};
for (const [k, v] of Object.entries(zhKeys)) { if (!(k in zh)) zh[k] = v; }
write(zhPath, zh, TRAIL.zh);

// 2. worlds.json 登记 world.sketch
const worldsPath = join(DATA, 'worlds.json');
const worlds = JSON.parse(read(worldsPath));
if (!worlds.some(w => w.id === 'world.sketch')) {
  worlds.push({ id: 'world.sketch', nameKey: 'world.sketch.name', ruleNameKey: 'world.sketch.rule.name', ruleDescKey: 'world.sketch.rule.desc', viewModes: ['overShoulder'] });
}
write(worldsPath, worlds, TRAIL.worlds);

// 3. room_templates.json 登记三张战斗模板
const rtPath = join(DATA, 'room_templates.json');
const rt = JSON.parse(read(rtPath));
for (const n of ['a', 'b', 'c']) {
  const id = 'room.sketch.combat.' + n;
  if (!rt.some(t => t.id === id)) {
    rt.push({ id, nameKey: id + '.name', world: 'world.sketch', viewMode: 'overShoulder', functions: ['combat', 'elite', 'hard'] });
  }
}
write(rtPath, rt, TRAIL.rt);

// 4. run.json 追加 world.sketch × overShoulder 房间类别
const runPath = join(DATA, 'run.json');
const run = JSON.parse(read(runPath));
const cats = run.layers[0].roomCategories;
if (!cats.some(c => c.world === 'world.sketch')) cats.push({ world: 'world.sketch', viewMode: 'overShoulder' });
write(runPath, run, TRAIL.run);

// 5. rooms/index.json 登记三个模板 id
const idxPath = join(DATA, 'rooms', 'index.json');
const idx = JSON.parse(read(idxPath));
const ids = ['sketch.ots.combat.classroom', 'sketch.ots.combat.rooftop', 'sketch.ots.combat.bleachers'];
for (const id of ids) if (!idx.templates.includes(id)) idx.templates.push(id);
write(idxPath, idx, TRAIL.idx);

// 6. 布局 json 的 unity meta
const meta = (guid) => 'fileFormatVersion: 2\nguid: ' + guid + '\nDefaultImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n';
for (const id of ids) {
  const mp = join(DATA, 'rooms', id + '.json.meta');
  if (!existsSync(mp)) writeFileSync(mp, meta(randomBytes(16).toString('hex')));
}
console.log('data wired: zh keys=6, world.sketch, room.sketch.combat.a/b/c, run category, index ids=' + idx.templates.length + ', templates=' + rt.length);
