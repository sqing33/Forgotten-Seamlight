const fs = require('fs');
const DATA = 'game/Assets/StreamingAssets/Data';
const read = (rel) => fs.readFileSync(DATA + '/' + rel, 'utf8');
const write = (rel, text) => fs.writeFileSync(DATA + '/' + rel, text);

// 0) 五份共享文件都是紧凑单行 JSON、无尾换行：先确认往返序列化完全一致，避免误改格式。
for (const rel of ['worlds.json', 'rooms/index.json', 'room_templates.json', 'run.json', 'localization/zh-Hans.json']) {
  const text = read(rel);
  if (JSON.stringify(JSON.parse(text)) !== text) {
    console.error('ROUND-TRIP MISMATCH: ' + rel);
    process.exit(1);
  }
}
console.log('round-trip format check OK');

if (!process.argv.includes('--write')) process.exit(0);

// 1) 先补 zh-Hans.json 的新世界键
{
  const loc = JSON.parse(read('localization/zh-Hans.json'));
  const add = {
    'world.porcelain.name': '青花瓷',
    'world.porcelain.rule.name': '釉光',
    'world.porcelain.rule.desc': '白釉为底，钴蓝为纹：缠枝莲、云纹与回纹边饰爬满瓷墙，釉面泛着柔和高光。',
    'room.porcelain.ots.a.name': '窑场庭院',
    'room.porcelain.ots.b.name': '晒坯场',
    'room.porcelain.ots.c.name': '展厅回廊',
  };
  for (const [k, v] of Object.entries(add)) {
    if (Object.prototype.hasOwnProperty.call(loc, k)) { console.error('key exists: ' + k); process.exit(1); }
    loc[k] = v;
  }
  write('localization/zh-Hans.json', JSON.stringify(loc));
  console.log('zh-Hans.json +' + Object.keys(add).length + ' keys');
}

// 2) worlds.json 登记世界
{
  const worlds = JSON.parse(read('worlds.json'));
  if (worlds.some(w => w.id === 'world.porcelain')) { console.error('porcelain already in worlds.json'); process.exit(1); }
  worlds.push({
    id: 'world.porcelain',
    nameKey: 'world.porcelain.name',
    ruleNameKey: 'world.porcelain.rule.name',
    ruleDescKey: 'world.porcelain.rule.desc',
    viewModes: ['overShoulder'],
  });
  write('worlds.json', JSON.stringify(worlds));
  console.log('worlds.json + world.porcelain');
}

// 3) rooms/index.json 登记三张布局模板
{
  const index = JSON.parse(read('rooms/index.json'));
  for (const id of ['porcelain.ots.combat.kiln-court', 'porcelain.ots.combat.drying-yard', 'porcelain.ots.combat.gallery-corridor']) {
    if (index.templates.includes(id)) { console.error('template already indexed: ' + id); process.exit(1); }
    index.templates.push(id);
  }
  write('rooms/index.json', JSON.stringify(index));
  console.log('rooms/index.json +3 templates');
}

// 4) room_templates.json 登记三张战斗房目录项
{
  const templates = JSON.parse(read('room_templates.json'));
  const entries = [
    { id: 'room.porcelain.ots.a', nameKey: 'room.porcelain.ots.a.name', world: 'world.porcelain', viewMode: 'overShoulder', functions: ['combat', 'elite', 'hard'] },
    { id: 'room.porcelain.ots.b', nameKey: 'room.porcelain.ots.b.name', world: 'world.porcelain', viewMode: 'overShoulder', functions: ['combat', 'elite', 'hard'] },
    { id: 'room.porcelain.ots.c', nameKey: 'room.porcelain.ots.c.name', world: 'world.porcelain', viewMode: 'overShoulder', functions: ['combat', 'elite', 'hard'] },
  ];
  for (const e of entries) {
    if (templates.some(t => t.id === e.id)) { console.error('catalog entry exists: ' + e.id); process.exit(1); }
    templates.push(e);
  }
  write('room_templates.json', JSON.stringify(templates));
  console.log('room_templates.json +3 catalog entries');
}

// 5) run.json 层 1 追加 overShoulder 房间类别
{
  const run = JSON.parse(read('run.json'));
  const categories = run.layers[0].roomCategories;
  if (categories.some(c => c.world === 'world.porcelain')) { console.error('porcelain already in run.json'); process.exit(1); }
  categories.push({ world: 'world.porcelain', viewMode: 'overShoulder' });
  write('run.json', JSON.stringify(run));
  console.log('run.json + category world.porcelain/overShoulder (total ' + categories.length + ')');
}
