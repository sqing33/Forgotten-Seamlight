import fs from 'fs';
const dir = process.argv[2];
function load(f){ return JSON.parse(fs.readFileSync(dir + '/' + f, 'utf8')); }
function save(f, data){ fs.writeFileSync(dir + '/' + f, JSON.stringify(data), 'utf8'); }

// worlds.json: 把嵌进 dunhuang viewModes 里的 chalkboard 拿出来，作为独立顶层世界。
const worlds = load('worlds.json');
for (const w of worlds) {
  if (!Array.isArray(w.viewModes)) continue;
  const nested = w.viewModes.filter(x => x && typeof x === 'object');
  if (nested.length) {
    w.viewModes = w.viewModes.filter(x => typeof x === 'string');
    for (const n of nested) if (!worlds.some(x => x.id === n.id)) worlds.push(n);
  }
}
if (!worlds.some(w => w.id === 'world.chalkboard')) {
  worlds.push({ id: 'world.chalkboard', nameKey: 'world.chalkboard.name', ruleNameKey: 'world.chalkboard.rule.name', ruleDescKey: 'world.chalkboard.rule.desc', viewModes: ['overShoulder'] });
}
save('worlds.json', worlds);

// room_templates.json: 把嵌进 dunhuang functions 里的 chalkboard 拿出来，修正 viewMode 后追加。
const rt = load('room_templates.json');
const extra = [];
for (const t of rt) {
  if (!Array.isArray(t.functions)) continue;
  const nested = t.functions.filter(x => x && typeof x === 'object');
  if (nested.length) {
    t.functions = t.functions.filter(x => typeof x === 'string');
    extra.push(...nested);
  }
}
for (const t of extra) {
  t.viewMode = 'overShoulder';
  if (!rt.some(x => x.id === t.id)) rt.push(t);
}
for (const id of ['room.chalkboard.combat.a','room.chalkboard.combat.b','room.chalkboard.combat.c']) {
  if (!rt.some(x => x.id === id)) rt.push({ id, nameKey: id + '.name', world: 'world.chalkboard', viewMode: 'overShoulder', functions: ['combat','elite','hard'] });
}
save('room_templates.json', rt);
console.log('worlds', worlds.length, worlds.map(w => w.id).join(','));
console.log('rt', rt.length, rt.filter(x => x.world === 'world.chalkboard'));
