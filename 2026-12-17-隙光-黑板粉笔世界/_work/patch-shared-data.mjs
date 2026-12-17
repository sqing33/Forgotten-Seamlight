import fs from 'node:fs';
import path from 'node:path';

const ROOT = process.cwd();
const data = path.join(ROOT, 'game/Assets/StreamingAssets/Data');
const read = (p) => fs.readFileSync(p, 'utf8');
const write = (p, s) => fs.writeFileSync(p, s, 'utf8');
const insertBeforeTail = (file, tail, addition) => {
  const text = read(file);
  const at = text.lastIndexOf(tail);
  if (at < 0) throw new Error('未找到预期结尾: ' + file);
  if (text.includes(addition.trim().slice(0, 24))) throw new Error('已包含新增内容: ' + file);
  write(file, text.slice(0, at) + addition + text.slice(at));
  JSON.parse(read(file));
  console.log('patched', path.basename(file));
};

// 1. rooms/index.json：追加 3 个模板 id
insertBeforeTail(path.join(data, 'rooms/index.json'), ']}',
  ',"chalkboard.ots.combat.classroom","chalkboard.ots.combat.corridor","chalkboard.ots.combat.playground"');

// 2. room_templates.json：追加 3 条战斗模板定义（与敦煌 combat 同形）
insertBeforeTail(path.join(data, 'room_templates.json'), ']}',
  ',{"id":"room.chalkboard.combat.a","nameKey":"room.chalkboard.combat.a.name","world":"world.chalkboard","viewMode":"overTheShoulder","functions":["combat","elite","hard"]}'
  + ',{"id":"room.chalkboard.combat.b","nameKey":"room.chalkboard.combat.b.name","world":"world.chalkboard","viewMode":"overTheShoulder","functions":["combat","elite","hard"]}'
  + ',{"id":"room.chalkboard.combat.c","nameKey":"room.chalkboard.combat.c.name","world":"world.chalkboard","viewMode":"overTheShoulder","functions":["combat","elite","hard"]}');

// 3. worlds.json：追加世界定义
insertBeforeTail(path.join(data, 'worlds.json'), ']}',
  ',{"id":"world.chalkboard","nameKey":"world.chalkboard.name","ruleNameKey":"world.chalkboard.rule.name","ruleDescKey":"world.chalkboard.rule.desc","viewModes":["overShoulder"]}');

// 4. run.json：第 1 层类别池追加 chalkboard × overShoulder（只追加自己的类别）
insertBeforeTail(path.join(data, 'run.json'), '{"world":"world.dunhuang","viewMode":"overShoulder"}]',
  ',{"world":"world.chalkboard","viewMode":"overShoulder"}');

// 5. zh-Hans.json：追加 6 个中文键（世界 3 键 + 房间名 3 键）
insertBeforeTail(path.join(data, 'localization/zh-Hans.json'), '}',
  ',"world.chalkboard.name":"黑板粉笔","world.chalkboard.rule.name":"粉灰",'
  + '"world.chalkboard.rule.desc":"黑板上的粉笔灰让板面打滑:起步变慢、刹停滑得更远,转向要靠提前量;空中操控不受影响。离房还原。",'
  + '"room.chalkboard.combat.a.name":"粉笔教室","room.chalkboard.combat.b.name":"储物柜长廊","room.chalkboard.combat.c.name":"白线操场"');

// 复核：逐条列出新键值
const worlds = JSON.parse(read(path.join(data, 'worlds.json')));
const chalk = worlds.find((w) => w.id === 'world.chalkboard');
const loc = JSON.parse(read(path.join(data, 'localization/zh-Hans.json')));
const keys = ['world.chalkboard.name','world.chalkboard.rule.name','world.chalkboard.rule.desc',
  'room.chalkboard.combat.a.name','room.chalkboard.combat.b.name','room.chalkboard.combat.c.name'];
console.log('world =', JSON.stringify(chalk));
for (const k of keys) console.log(k, '=', loc[k]);
