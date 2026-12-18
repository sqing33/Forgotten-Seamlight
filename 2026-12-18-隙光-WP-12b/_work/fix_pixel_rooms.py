
import json
for rid in ['pixel.ss2d.boss.broken-grid', 'pixel.ss2d.boss.missing-frame']:
    p = 'game/Assets/StreamingAssets/Data/rooms/' + rid + '.json'
    d = json.load(open(p, encoding='utf-8'))
    d['cover'] = [c for c in d['cover'] if c['center'] != [0, 0]]
    d['rewardSpot'] = [-6, 0, 0]
    open(p, 'w', encoding='utf-8', newline='').write(json.dumps(d, ensure_ascii=False, indent=2) + '\n')
    print('fixed', rid, [c['center'] for c in d['cover']])
