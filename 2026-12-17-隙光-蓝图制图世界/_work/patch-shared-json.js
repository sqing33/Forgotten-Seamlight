const fs = require('fs');
const path = require('path');
const root = process.argv[2];
const dataDir = path.join(root, 'game', 'Assets', 'StreamingAssets', 'Data');
function readJson(file) {
  const raw = fs.readFileSync(file, 'utf8');
  const trailing = raw.endsWith('\n');
  return { json: JSON.parse(raw), trailing, raw };
}
function writeJson(file, json, trailing, crlf) {
  let text = JSON.stringify(json);
  if (trailing) text += '\n';
  fs.writeFileSync(file, text, 'utf8');
}
// worlds.json: 追加 world.blueprint（不重复）
{
  const file = path.join(dataDir, 'worlds.json');
  const { json, trailing } = readJson(file);
  if (!json.some(w => w.id === 'world.blueprint')) {
    json.push({ id: 'world.blueprint', nameKey: 'world.blueprint.name', ruleNameKey: 'world.blueprint.rule.name', ruleDescKey: 'world.blueprint.rule.desc', viewModes: ['overShoulder'] });
  }
  writeJson(file, json, trailing);
}
// room_templates.json: 追加 3 条战斗模板计划
{
  const file = path.join(dataDir, 'room_templates.json');
  const { json, trailing } = readJson(file);
  const entries = [
    { id: 'room.blueprint.combat.a', nameKey: 'room.blueprint.combat.a.name', world: 'world.blueprint', viewMode: 'overShoulder', functions: ['combat', 'elite', 'hard'] },
    { id: 'room.blueprint.combat.b', nameKey: 'room.blueprint.combat.b.name', world: 'world.blueprint', viewMode: 'overShoulder', functions: ['combat', 'elite', 'hard'] },
    { id: 'room.blueprint.combat.c', nameKey: 'room.blueprint.combat.c.name', world: 'world.blueprint', viewMode: 'overShoulder', functions: ['combat', 'elite', 'hard'] },
  ];
  for (const e of entries) if (!json.some(x => x.id === e.id)) json.push(e);
  writeJson(file, json, trailing);
}
// rooms/index.json: 追加 3 个布局 id
{
  const file = path.join(dataDir, 'rooms', 'index.json');
  const { json, trailing } = readJson(file);
  for (const id of ['blueprint.ots.combat.machine-shop', 'blueprint.ots.combat.assembly-line', 'blueprint.ots.combat.rack-aisle']) {
    if (!json.templates.includes(id)) json.templates.push(id);
  }
  writeJson(file, json, trailing);
}
// run.json: 层 1 世界池追加 world.blueprint / overShoulder
{
  const file = path.join(dataDir, 'run.json');
  const { json, trailing } = readJson(file);
  for (const layer of json.layers) {
    if (!layer.roomCategories) continue;
    if (!layer.roomCategories.some(c => c.world === 'world.blueprint' && c.viewMode === 'overShoulder')) {
      layer.roomCategories.push({ world: 'world.blueprint', viewMode: 'overShoulder' });
    }
  }
  writeJson(file, json, trailing);
}
// zh-Hans.json: 单行大 JSON，用字符串拼接在末尾追加键，避免整文件重排
{
  const file = path.join(dataDir, 'localization', 'zh-Hans.json');
  const raw = fs.readFileSync(file, 'utf8');
  if (!raw.includes('"world.blueprint.name"')) {
    const trailing = raw.endsWith('\n');
    let body = trailing ? raw.slice(0, -1) : raw;
    const close = body.lastIndexOf('}');
    const additions = {
      'world.blueprint.name': '蓝图制图',
      'world.blueprint.rule.name': '放样',
      'world.blueprint.rule.desc': '整间房摊开成一张工程图：蓝底白线按网格铺开，尺寸标注、剖面线与盒体描线随场地放大；机床、传送带与货架按场地面积与周长布置。',
      'room.blueprint.combat.a.name': '蓝图车间',
      'room.blueprint.combat.b.name': '装配线平台',
      'room.blueprint.combat.c.name': '货架巷道',
    };
    let piece = '';
    for (const [k, v] of Object.entries(additions)) piece += ',' + JSON.stringify(k) + ':' + JSON.stringify(v);
    body = body.slice(0, close) + piece + body.slice(close);
    fs.writeFileSync(file, body + (trailing ? '\n' : ''), 'utf8');
  }
}
console.log('patched');
