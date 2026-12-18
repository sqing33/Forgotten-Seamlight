
import json

def load(p):
    return json.loads(open(p, encoding='utf-8').read())

# pastoral boss room for mu_zhong, based on the threshing-floor dimensions
base = load('game/Assets/StreamingAssets/Data/rooms/pastoral.ots.boss.threshing-floor.json')
r1 = json.loads(json.dumps(base))
r1['id'] = 'pastoral.ots.boss.bell-meadow'
r1['description'] = '牧钟坡:给牧钟用的环形钟声场地。中央是一整圈空地,四角粗石柱可以躲钟声扩环;东西两侧各有一条带坡道的矮田埂,可在扩环后绕到坡上。'
# 让两张田园首领房不是同一张图: 四角柱往内收一点、换两根矮墙的位置
r1['cover'] = [
  {"center": [-10, -4], "size": [2, 2], "height": 4},
  {"center": [10, -4], "size": [2, 2], "height": 4},
  {"center": [-10, 14], "size": [2, 2], "height": 4},
  {"center": [10, 14], "size": [2, 2], "height": 4},
  {"center": [-5, -14], "size": [5, 1], "height": 1.2},
  {"center": [5, -14], "size": [5, 1], "height": 1.2},
  {"center": [0, 10], "size": [3, 1], "height": 1.2}
]
open('game/Assets/StreamingAssets/Data/rooms/pastoral.ots.boss.bell-meadow.json','w',encoding='utf-8').write(
    json.dumps(r1, ensure_ascii=False, indent=2) + '\n')

# ink boss room for liu_bai, based on the ink pool layout
base2 = load('game/Assets/StreamingAssets/Crossing/rooms/ink.fp.boss.pool.json')
r2 = json.loads(json.dumps(base2))
r2['id'] = 'ink.fp.boss.blank-sheet'
r2['description'] = '留白庭:给留白用的扇面留缝场。南口对准首领,四角砚柱把扇面切成可绕的缺口;两翼绕行坡南北都可上下,坡顶可望见场心。'
r2['cover'] = [
  {"center": [-8, -7], "size": [2, 2], "height": 2.6},
  {"center": [-8, 8], "size": [2, 2], "height": 2.6},
  {"center": [8, -7], "size": [2, 2], "height": 2.6},
  {"center": [8, 8], "size": [2, 2], "height": 2.6},
  {"center": [0, -10], "size": [3, 1], "height": 1.2},
  {"center": [0, 10], "size": [3, 1], "height": 1.2}
]
open('game/Assets/StreamingAssets/Data/rooms/ink.fp.boss.blank-sheet.json','w',encoding='utf-8').write(
    json.dumps(r2, ensure_ascii=False, indent=2) + '\n')
print('wrote boss rooms')
