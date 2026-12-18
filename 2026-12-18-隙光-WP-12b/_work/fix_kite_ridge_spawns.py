
import json
p = 'game/Assets/StreamingAssets/Data/rooms/papercut.sc25d.boss.kite-ridge.json'
d = json.load(open(p, encoding='utf-8'))
rep = {(0,0,3): (0,0,7), (-10,0,6): (-7,0,6), (10,0,6): (7,0,6)}
for s in d['enemySpawns']:
    k = tuple(s['position'])
    if k in rep: s['position'] = list(rep[k])
open(p, 'w', encoding='utf-8', newline='').write(json.dumps(d, ensure_ascii=False, indent=2) + '\n')
print('fixed')
