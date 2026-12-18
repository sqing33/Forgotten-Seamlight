
import json

def edit(rid, fn):
    p = 'game/Assets/StreamingAssets/Data/rooms/' + rid + '.json'
    d = json.load(open(p, encoding='utf-8'))
    fn(d)
    open(p, 'w', encoding='utf-8', newline='').write(json.dumps(d, ensure_ascii=False, indent=2) + '\n')
    print('fixed', rid)

def fix_fold(d):
    for r in d['ramps']:
        r['center'][1] = -8.5
edit('papercut.td3d.boss.fold-city', fix_fold)

def fix_jian(d):
    for r in d['ramps']:
        r['center'][1] = -9.5
edit('papercut.td3d.boss.paper-silhouette', fix_jian)

def fix_die(d):
    d['ramps'] = [
        {'center': [-5, 9], 'size': [4, 5], 'rise': 1.2, 'yaw': 0},
        {'center': [5, 9], 'size': [4, 5], 'rise': 1.2, 'yaw': 0},
        {'center': [-5, -9], 'size': [4, 5], 'rise': 1.2, 'yaw': 180},
        {'center': [5, -9], 'size': [4, 5], 'rise': 1.2, 'yaw': 180},
    ]
edit('papercut.sc25d.boss.stack-bridge', fix_die)
