
import subprocess, json

orig = subprocess.check_output(['git','show','HEAD:game/Assets/StreamingAssets/Data/crossing/enemies.json']).decode('utf-8')
data = json.loads(orig)
liu = [e for e in json.loads(open('game/Assets/StreamingAssets/Data/crossing/enemies.json',encoding='utf-8').read()) if e['id']=='enemy.boss.liu_bai'][0]
text = json.dumps(liu, ensure_ascii=False, indent=2)
text = '\n'.join('  '+line for line in text.split('\n'))
# indent the whole object by 2 spaces to match array element level
assert orig.rstrip().endswith('}\n]')
body = orig.rstrip()
# strip final ']' then append
idx = body.rfind('\n]')
assert idx != -1
new = body[:idx] + ',\n  ' + text.lstrip('\n') + '\n]\n'
# verify JSON
json.loads(new)
open('game/Assets/StreamingAssets/Data/crossing/enemies.json','w',encoding='utf-8',newline='').write(new)
print('rewritten, chars', len(new))
