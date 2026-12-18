
import json
fixes = {
 'papercut.td3d.boss.fold-city': {0: [[-14,0,4],[-10,0,4]], 1: [[14,0,4],[10,0,4]]},
 'papercut.td3d.boss.paper-silhouette': {0: [[-13,0,3],[-10,0,3]], 1: [[13,0,3],[10,0,3]]},
 'papercut.sc25d.boss.stack-bridge': {0: [[0,0,15],[8,0,10]]},
 'papercut.sc25d.boss.kite-ridge': {0: [[-14,0,6],[-10,0,6]], 1: [[14,0,6],[10,0,6]]},
}
for rid, changes in fixes.items():
    p = 'game/Assets/StreamingAssets/Data/rooms/' + rid + '.json'
    d = json.load(open(p, encoding='utf-8'))
    for idx, (old, new) in changes.items():
        # find spawn by old position
        hit = [s for s in d['enemySpawns'] if s['position'] == old]
        assert len(hit) == 1, (rid, old, hit)
        hit[0]['position'] = new
    open(p, 'w', encoding='utf-8', newline='').write(json.dumps(d, ensure_ascii=False, indent=2) + '\n')
    print('fixed', rid)
