
import hashlib, subprocess, json

def show(path):
    return subprocess.check_output(['git', 'show', 'HEAD:' + path]).decode('utf-8')

out = []
ok = True
for line in open('2026-12-18-隙光-WP-12b/验证/基线保护文件.sha256.txt', encoding='utf-8').read().splitlines():
    expected, f = line.split('  ', 1)
    if f.endswith('/enemies.json'):
        continue
    cur = hashlib.sha256(open(f, 'rb').read()).hexdigest()
    same = cur == expected
    out.append(('OK   ' if same else 'DIFF ') + f)
    if not same: ok = False

b = json.loads(show('game/Assets/StreamingAssets/Data/enemies.json'))
c = json.loads(open('game/Assets/StreamingAssets/Data/enemies.json', encoding='utf-8').read())
bid = [x['id'] for x in b]; cid = [x['id'] for x in c]
new_ids = [x for x in cid if x not in bid]
out.append('enemies.json (WP-12b 允许追加): new ids: ' + repr(new_ids))
unchanged = all(c[cid.index(x)] == b[bid.index(x)] for x in bid)
out.append('enemies.json baseline entries unchanged: ' + str(unchanged))
out.append('enemies.json new ids expected six: ' + str(new_ids == ['enemy.boss.zhe_cheng','enemy.boss.jian_ying','enemy.boss.die_qiao','enemy.boss.zhi_yuan','enemy.boss.duan_ge','enemy.boss.que_zhen']))

ce = json.loads(show('game/Assets/StreamingAssets/Data/crossing/enemies.json'))
cf = json.loads(open('game/Assets/StreamingAssets/Data/crossing/enemies.json', encoding='utf-8').read())
out.append('crossing/enemies.json unchanged: ' + str(ce == cf))

aff = json.loads(open('game/Assets/StreamingAssets/Data/affixes.json', encoding='utf-8').read())
out.append('affixes.json unchanged: ' + str(json.loads(show('game/Assets/StreamingAssets/Data/affixes.json')) == aff) + ' count ' + str(len(aff)))

idx = json.loads(open('game/Assets/StreamingAssets/Data/rooms/index.json', encoding='utf-8').read())['templates']
new_rooms = ['papercut.td3d.boss.fold-city','papercut.td3d.boss.paper-silhouette','papercut.sc25d.boss.stack-bridge','papercut.sc25d.boss.kite-ridge','pixel.ss2d.boss.broken-grid','pixel.ss2d.boss.missing-frame']
out.append('rooms/index contains any wp12b room: ' + str(any(x in idx for x in new_rooms)))
tpl = json.loads(open('game/Assets/StreamingAssets/Data/room_templates.json', encoding='utf-8').read())
newtpl = ['room.papercut.boss.fold-city','room.papercut.boss.paper-silhouette','room.papercut.boss.stack-bridge','room.papercut.boss.kite-ridge','room.pixel.boss.broken-grid','room.pixel.boss.missing-frame']
out.append('room_templates contains any wp12b template: ' + str(any(x['id'] in newtpl for x in tpl)))
w = json.loads(open('game/Assets/StreamingAssets/Data/worlds.json', encoding='utf-8').read())
d = {x['id']: x['viewModes'] for x in w}
out.append('world.papercut viewModes: ' + repr(d['world.papercut']))
out.append('world.pixel viewModes: ' + repr(d['world.pixel']))
out.append('world.ink in worlds: ' + str('world.ink' in d))
out.append('')
out.append('ALL PROTECTED (excluding allowed enemies append) OK: ' + str(ok and unchanged))
open('2026-12-18-隙光-WP-12b/验证/保护文件对比.txt', 'w', encoding='utf-8').write('\n'.join(out) + '\n')
print('\n'.join(out))
