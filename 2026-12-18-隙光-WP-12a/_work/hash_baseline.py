
import hashlib, os, json
files = [
 'game/Assets/StreamingAssets/Data/build.json',
 'game/Assets/StreamingAssets/Data/difficulty.json',
 'game/Assets/StreamingAssets/Data/room_templates.json',
 'game/Assets/StreamingAssets/Data/worlds.json',
 'game/Assets/StreamingAssets/Data/rooms/index.json',
 'game/Assets/StreamingAssets/Data/run.json',
 'game/Assets/StreamingAssets/Data/enemies.json',
 'game/Assets/StreamingAssets/Data/affixes.json',
 'game/Assets/StreamingAssets/Data/localization/zh-Hans.json',
]
lines=[]
for f in files:
    b=open(f,'rb').read()
    lines.append(hashlib.sha256(b).hexdigest()+'  '+f)
open('2026-12-18-隙光-WP-12a/验证/基线保护文件.sha256.txt','w',encoding='utf-8').write('\n'.join(lines)+'\n')
print('\n'.join(lines))
