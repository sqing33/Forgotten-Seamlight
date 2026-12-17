
const fs = require('fs');
const root = process.argv[2];
for (const id of ['watercolor.ots.combat.rainpark','watercolor.ots.combat.lotuswalk','watercolor.ots.combat.teahill']) {
  const j = JSON.parse(fs.readFileSync(root + '/game/Assets/StreamingAssets/Data/rooms/' + id + '.json', 'utf8'));
  console.log(id, 'arena=' + j.arena.size.join('x'), 'wallH=' + j.arena.wallHeight, 'walls=' + j.walls.length, 'cover=' + j.cover.length, 'platforms=' + j.platforms.length, 'ramps=' + j.ramps.length, 'spawns=' + j.enemySpawns.length, 'elevated=' + j.enemySpawns.filter(s => s.tags.includes('elevated')).length, 'doors=' + j.doors.length);
}
for (const name of ['watercolor-world-tests.xml', 'watercolor-scene-shots.xml']) {
  const x = fs.readFileSync(root + '/2026-12-17-隙光-水彩世界/验证/' + name, 'utf8');
  console.log('--- ' + name);
  console.log((x.match(/<test-run[^>]*>/) || [''])[0]);
  const re = /<test-case[^>]*>/g;
  let m;
  while ((m = re.exec(x))) {
    const tag = m[0];
    const name = (tag.match(/name="([^"]+)"/) || [])[1];
    const result = (tag.match(/result="([^"]+)"/) || [])[1];
    const dur = (tag.match(/duration="([^"]+)"/) || [])[1];
    console.log('  ', name, result, dur);
  }
}
