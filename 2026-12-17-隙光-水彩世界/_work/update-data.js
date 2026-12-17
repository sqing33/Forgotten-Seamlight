
const fs = require('fs');
const path = require('path');
const data = path.join(process.argv[2], 'game/Assets/StreamingAssets/Data');
function rw(rel, fn) {
  const p = path.join(data, rel);
  const raw = fs.readFileSync(p, 'utf8');
  const obj = JSON.parse(raw);
  const out = fn(obj);
  fs.writeFileSync(p, JSON.stringify(out), 'utf8');
}
// 1) zh-Hans
rw('localization/zh-Hans.json', o => {
  const add = {
    'world.watercolor.name': '水彩',
    'world.watercolor.rule.name': '晕染',
    'world.watercolor.rule.desc': '水色在纸上晕开：湿边积色更浓，留白处透出纸纹。看清浓淡，也别忘了留白。',
    'room.watercolor.combat.a.name': '雨后街心公园',
    'room.watercolor.combat.b.name': '荷塘栈桥',
    'room.watercolor.combat.c.name': '坡地茶园'
  };
  for (const k of Object.keys(add)) {
    if (Object.prototype.hasOwnProperty.call(o, k)) throw new Error('已有键: ' + k);
    o[k] = add[k];
  }
  return o;
});
// 2) worlds
rw('worlds.json', a => {
  if (a.some(w => w.id === 'world.watercolor')) throw new Error('worlds 已有 watercolor');
  a.push({ id: 'world.watercolor', nameKey: 'world.watercolor.name', ruleNameKey: 'world.watercolor.rule.name', ruleDescKey: 'world.watercolor.rule.desc', viewModes: ['overShoulder'] });
  return a;
});
// 3) room_templates
rw('room_templates.json', a => {
  const add = [
    { id: 'room.watercolor.combat.a', nameKey: 'room.watercolor.combat.a.name', world: 'world.watercolor', viewMode: 'overShoulder', functions: ['combat', 'elite', 'hard'] },
    { id: 'room.watercolor.combat.b', nameKey: 'room.watercolor.combat.b.name', world: 'world.watercolor', viewMode: 'overShoulder', functions: ['combat', 'elite', 'hard'] },
    { id: 'room.watercolor.combat.c', nameKey: 'room.watercolor.combat.c.name', world: 'world.watercolor', viewMode: 'overShoulder', functions: ['combat', 'elite', 'hard'] }
  ];
  for (const t of add) { if (a.some(x => x.id === t.id)) throw new Error('已有模板 ' + t.id); }
  return a.concat(add);
});
// 4) rooms/index.json
rw('rooms/index.json', o => {
  const add = ['watercolor.ots.combat.rainpark', 'watercolor.ots.combat.lotuswalk', 'watercolor.ots.combat.teahill'];
  for (const id of add) { if (o.templates.includes(id)) throw new Error('已有布局 ' + id); }
  o.templates.push(...add);
  return o;
});
// 5) run.json
rw('run.json', o => {
  const layer = o.layers[0];
  if (layer.roomCategories.some(c => c.world === 'world.watercolor')) throw new Error('已有类别');
  layer.roomCategories.push({ world: 'world.watercolor', viewMode: 'overShoulder' });
  return o;
});
console.log('data updated');
