
import json
for id_ in ['papercut.sc25d.boss.stack-bridge', 'papercut.sc25d.boss.kite-ridge']:
    p = 'game/Assets/StreamingAssets/Data/rooms/' + id_ + '.json'
    d = json.load(open(p, encoding='utf-8'))
    hx = d['arena']['size'][0] // 2
    d['doors'] = [{"role": "entry", "position": [-hx, 0]}, {"role": "exit", "position": [hx, 0]}]
    open(p, 'w', encoding='utf-8', newline='').write(json.dumps(d, ensure_ascii=False, indent=2) + '\n')
    print(id_, d['doors'])
