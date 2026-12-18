
import json, subprocess, hashlib, os

def show(path):
    return subprocess.check_output(['git','show','HEAD:'+path]).decode('utf-8')

checks = []
for f in ['game/Assets/StreamingAssets/Data/build.json','game/Assets/StreamingAssets/Data/difficulty.json',
          'game/Assets/StreamingAssets/Data/room_templates.json','game/Assets/StreamingAssets/Data/worlds.json',
          'game/Assets/StreamingAssets/Data/rooms/index.json','game/Assets/StreamingAssets/Data/localization/zh-Hans.json']:
    cur=open(f,'rb').read(); base=subprocess.check_output(['git','show','HEAD:'+f])
    ok=cur==base
    checks.append((f, ok, hashlib.sha256(cur).hexdigest()[:16]))
    print(('OK  ' if ok else 'DIFF'), f)

# run.json: only layer 1 bossCandidates differs; layer 5 candidate untouched etc
b=json.loads(show('game/Assets/StreamingAssets/Data/run.json')); c=json.loads(open('game/Assets/StreamingAssets/Data/run.json',encoding='utf-8').read())
print('run layer5 bossCandidates baseline:', b['layers'][4]['bossCandidates'])
print('run layer5 bossCandidates current :', c['layers'][4]['bossCandidates'])
print('layer5 equal:', b['layers'][4]==c['layers'][4])
for i in [2,3]:
    print('layer',i+1,'unchanged:', b['layers'][i]==c['layers'][i])
print('layer1 candidates now:', c['layers'][0]['bossCandidates'])
print('layer2 candidates now:', c['layers'][1]['bossCandidates'])
print('layer1 baseline candidates:', b['layers'][0]['bossCandidates'])

# enemies: all baseline entries unchanged + only new boss appended
for file in ['game/Assets/StreamingAssets/Data/enemies.json','game/Assets/StreamingAssets/Data/crossing/enemies.json']:
    bb=json.loads(show(file)); cc=json.loads(open(file,encoding='utf-8').read())
    bid=[x['id'] for x in bb]; cid=[x['id'] for x in cc]
    print(file,'new ids:', [x for x in cid if x not in bid])
    print(' baseline entries unchanged:', all(cc[cid.index(x)]==bb[bid.index(x)] for x in bid))

# wp11 affixes untouched
b=json.loads(show('game/Assets/StreamingAssets/Data/affixes.json')); c=json.loads(open('game/Assets/StreamingAssets/Data/affixes.json',encoding='utf-8').read())
print('affixes unchanged:', b==c, 'count', len(c))
