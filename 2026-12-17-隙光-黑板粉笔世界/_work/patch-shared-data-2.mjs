import fs from 'node:fs';
import path from 'node:path';
const ROOT = process.cwd();
const data = path.join(ROOT, 'game/Assets/StreamingAssets/Data');
const read = (p) => fs.readFileSync(p, 'utf8');
const write = (p, s) => fs.writeFileSync(p, s, 'utf8');

// run.json：在敦煌类别后插入（只追加自己世界）
{
  const file = path.join(data, 'run.json');
  const text = read(file);
  const anchor = '{"world":"world.dunhuang","viewMode":"overShoulder"}';
  const at = text.indexOf(anchor);
  if (at < 0) throw new Error('run.json 未找到敦煌类别');
  const after = at + anchor.length;
  write(file, text.slice(0, after) + ',{"world":"world.chalkboard","viewMode":"overShoulder"}' + text.slice(after));
  const parsed = JSON.parse(read(file));
  console.log('run categories =', parsed.layers[0].roomCategories.length,
    'last two =', JSON.stringify(parsed.layers[0].roomCategories.slice(-2)));
}

// zh-Hans.json：追加 6 个中文键
{
  const file = path.join(data, 'localization/zh-Hans.json');
  const text = read(file);
  if (text.includes('world.chalkboard.name')) throw new Error('zh-Hans 已包含黑板粉笔键');
  const tail = text.lastIndexOf('}');
  const addition = ',"world.chalkboard.name":"黑板粉笔","world.chalkboard.rule.name":"粉灰",'
    + '"world.chalkboard.rule.desc":"黑板上的粉笔灰让板面打滑:起步变慢、刹停滑得更远,转向要靠提前量;空中操控不受影响。离房还原。",'
    + '"room.chalkboard.combat.a.name":"粉笔教室","room.chalkboard.combat.b.name":"储物柜长廊","room.chalkboard.combat.c.name":"白线操场"';
  write(file, text.slice(0, tail) + addition + text.slice(tail));
  const parsed = JSON.parse(read(file));
  for (const k of ['world.chalkboard.name','world.chalkboard.rule.name','world.chalkboard.rule.desc',
    'room.chalkboard.combat.a.name','room.chalkboard.combat.b.name','room.chalkboard.combat.c.name']) {
    console.log(k, '=', parsed[k]);
  }
}
