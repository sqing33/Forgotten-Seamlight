
import json

def save(id_, d):
    d = dict(d); d['id'] = id_
    open('game/Assets/StreamingAssets/Data/rooms/' + id_ + '.json', 'w', encoding='utf-8', newline='').write(
        json.dumps(d, ensure_ascii=False, indent=2) + '\n')
    print('rewrote', id_)

# SideScroll2D = 单一竖直平面(z 固定为 0)。所有站位/门/奖励点都落在 z=0 这条线上。
save('pixel.ss2d.boss.broken-grid', {
  "description": "断格场:给断格用的断格阵。竖直平面上一排排断开的格子墙,只留斜角一格空地;东西两端各有一排断格柱。",
  "world": "world.pixel", "viewMode": "sideScroll2D", "function": "boss",
  "arena": {"size": [44, 40], "wallHeight": 6},
  "walls": [],
  "cover": [
    {"center": [-8, 0], "size": [2, 2], "height": 2.4},
    {"center": [8, 0], "size": [2, 2], "height": 2.4},
    {"center": [0, 0], "size": [1.4, 2.4], "height": 1.4},
    {"center": [-15, 0], "size": [2, 2], "height": 2.4}
  ],
  "platforms": [],
  "ramps": [],
  "playerSpawn": {"position": [-18, 0, 0], "yaw": 0},
  "enemySpawns": [
    {"position": [0, 0, 0], "tags": ["ground", "boss"]},
    {"position": [-12, 0, 0], "tags": ["ground"]},
    {"position": [12, 0, 0], "tags": ["ground"]},
    {"position": [18, 0, 0], "tags": ["ground"]},
    {"position": [-4, 0, 0], "tags": ["ground"]},
    {"position": [4, 0, 0], "tags": ["ground"]},
    {"position": [16, 0, 0], "tags": ["ground"]}
  ],
  "doors": [{"role": "entry", "position": [-22, 0]}, {"role": "exit", "position": [22, 0]}],
  "props": {},
  "rewardSpot": [-10, 0, 0]
})

save('pixel.ss2d.boss.missing-frame', {
  "description": "缺帧间:给缺帧用的缺帧走廊。竖直平面中央一扇缺了一格的空框门,两侧各有一道不连续的框边。",
  "world": "world.pixel", "viewMode": "sideScroll2D", "function": "boss",
  "arena": {"size": [44, 40], "wallHeight": 6},
  "walls": [],
  "cover": [
    {"center": [-10, 0], "size": [2, 2], "height": 2.4},
    {"center": [10, 0], "size": [2, 2], "height": 2.4},
    {"center": [0, 0], "size": [1.4, 2.4], "height": 1.4},
    {"center": [16, 0], "size": [2, 2], "height": 2.4}
  ],
  "platforms": [],
  "ramps": [],
  "playerSpawn": {"position": [-18, 0, 0], "yaw": 0},
  "enemySpawns": [
    {"position": [0, 0, 0], "tags": ["ground", "boss"]},
    {"position": [-12, 0, 0], "tags": ["ground"]},
    {"position": [12, 0, 0], "tags": ["ground"]},
    {"position": [18, 0, 0], "tags": ["ground"]},
    {"position": [-4, 0, 0], "tags": ["ground"]},
    {"position": [4, 0, 0], "tags": ["ground"]},
    {"position": [14, 0, 0], "tags": ["ground"]}
  ],
  "doors": [{"role": "entry", "position": [-22, 0]}, {"role": "exit", "position": [22, 0]}],
  "props": {},
  "rewardSpot": [-10, 0, 0]
})
