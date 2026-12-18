
import json

def save(id_, d):
    d = dict(d); d['id'] = id_
    open('game/Assets/StreamingAssets/Data/rooms/' + id_ + '.json', 'w', encoding='utf-8', newline='').write(
        json.dumps(d, ensure_ascii=False, indent=2) + '\n')
    print('wrote', id_)

# ---------- 折城 (层3 剪纸 H topDown3D) : 折城台 ----------
save('papercut.td3d.boss.fold-city', {
  "description": "折城台:给折城用的折纸城墙场。四角折柱围着中央空场,东西两翼是折起的高纸台,可从南北两条纸坡绕上;城墙上留出可穿的折门。",
  "world": "world.papercut", "viewMode": "topDown3D", "function": "boss",
  "arena": {"size": [44, 42], "wallHeight": 8},
  "walls": [],
  "cover": [
    {"center": [-11, -7], "size": [2.4, 2.4], "height": 4},
    {"center": [11, -7], "size": [2.4, 2.4], "height": 4},
    {"center": [-11, 7], "size": [2.4, 2.4], "height": 4},
    {"center": [11, 7], "size": [2.4, 2.4], "height": 4},
    {"center": [0, -12], "size": [5, 1.2], "height": 1.4},
    {"center": [0, 12], "size": [5, 1.2], "height": 1.4},
    {"center": [-4, 0], "size": [1.4, 3], "height": 1.4},
    {"center": [4, 0], "size": [1.4, 3], "height": 1.4}
  ],
  "platforms": [
    {"center": [-17, 2], "size": [6, 16], "height": 1.2},
    {"center": [17, 2], "size": [6, 16], "height": 1.2}
  ],
  "ramps": [
    {"center": [-17, -7.5], "size": [4, 5], "rise": 1.2, "yaw": 0},
    {"center": [17, -7.5], "size": [4, 5], "rise": 1.2, "yaw": 0}
  ],
  "playerSpawn": {"position": [0, 0, -18], "yaw": 0},
  "enemySpawns": [
    {"position": [0, 0, 5], "tags": ["ground", "boss"]},
    {"position": [-9, 0, 13], "tags": ["ground"]},
    {"position": [9, 0, 13], "tags": ["ground"]},
    {"position": [-14, 0, 4], "tags": ["ground"]},
    {"position": [14, 0, 4], "tags": ["ground"]},
    {"position": [0, 0, 15], "tags": ["ground"]},
    {"position": [-17, 1.2, 4], "tags": ["elevated"]},
    {"position": [17, 1.2, 4], "tags": ["elevated"]}
  ],
  "doors": [{"role": "entry", "position": [0, -21]}, {"role": "exit", "position": [0, 21]}],
  "props": {},
  "rewardSpot": [0, 0, -10]
})

# ---------- 剪影 (层3 剪纸 H topDown3D) : 剪影巷 ----------
save('papercut.td3d.boss.paper-silhouette', {
  "description": "剪影巷:给剪影用的窄巷剪影场。南北贯通的窄巷两侧是薄纸片墙,巷口两座纸楼压住视线;四块剪出的影壁可供绕背。",
  "world": "world.papercut", "viewMode": "topDown3D", "function": "boss",
  "arena": {"size": [40, 44], "wallHeight": 8},
  "walls": [],
  "cover": [
    {"center": [-9, -9], "size": [2, 2], "height": 3.6},
    {"center": [9, -9], "size": [2, 2], "height": 3.6},
    {"center": [-9, 9], "size": [2, 2], "height": 3.6},
    {"center": [9, 9], "size": [2, 2], "height": 3.6},
    {"center": [0, -4], "size": [7, 1.2], "height": 1.3},
    {"center": [0, 4], "size": [7, 1.2], "height": 1.3}
  ],
  "platforms": [
    {"center": [-15, 0], "size": [5, 14], "height": 1.4},
    {"center": [15, 0], "size": [5, 14], "height": 1.4}
  ],
  "ramps": [
    {"center": [-15, -9], "size": [4, 5], "rise": 1.4, "yaw": 0},
    {"center": [15, -9], "size": [4, 5], "rise": 1.4, "yaw": 0}
  ],
  "playerSpawn": {"position": [0, 0, -19], "yaw": 0},
  "enemySpawns": [
    {"position": [0, 0, 2], "tags": ["ground", "boss"]},
    {"position": [-10, 0, 14], "tags": ["ground"]},
    {"position": [10, 0, 14], "tags": ["ground"]},
    {"position": [-13, 0, 3], "tags": ["ground"]},
    {"position": [13, 0, 3], "tags": ["ground"]},
    {"position": [0, 0, 17], "tags": ["ground"]},
    {"position": [-15, 1.4, 2], "tags": ["elevated"]},
    {"position": [15, 1.4, 2], "tags": ["elevated"]}
  ],
  "doors": [{"role": "entry", "position": [0, -22]}, {"role": "exit", "position": [0, 22]}],
  "props": {},
  "rewardSpot": [0, 0, -11]
})

# ---------- 叠桥 (层4 剪纸 B sideScroll25D) : 叠桥渡 ----------
save('papercut.sc25d.boss.stack-bridge', {
  "description": "叠桥渡:给叠桥用的层叠桥面场。三层纸桥横跨东西:下层宽桥、中层窄桥、上层桥台;桥与桥之间留有可落的空隙。",
  "world": "world.papercut", "viewMode": "sideScroll25D", "function": "boss",
  "arena": {"size": [44, 40], "wallHeight": 8},
  "walls": [],
  "cover": [
    {"center": [-12, 0], "size": [2.4, 2.4], "height": 2.4},
    {"center": [12, 0], "size": [2.4, 2.4], "height": 2.4},
    {"center": [0, -10], "size": [5, 1.2], "height": 2.2},
    {"center": [0, 10], "size": [5, 1.2], "height": 2.2}
  ],
  "platforms": [
    {"center": [0, 14], "size": [14, 5], "height": 1.2},
    {"center": [0, -14], "size": [14, 5], "height": 1.2}
  ],
  "ramps": [
    {"center": [-8, 14], "size": [4, 4], "rise": 1.2, "yaw": 90},
    {"center": [8, 14], "size": [4, 4], "rise": 1.2, "yaw": 270},
    {"center": [-8, -14], "size": [4, 4], "rise": 1.2, "yaw": 90},
    {"center": [8, -14], "size": [4, 4], "rise": 1.2, "yaw": 270}
  ],
  "playerSpawn": {"position": [0, 0, -17], "yaw": 0},
  "enemySpawns": [
    {"position": [0, 0, 4], "tags": ["ground", "boss"]},
    {"position": [-11, 0, 8], "tags": ["ground"]},
    {"position": [11, 0, 8], "tags": ["ground"]},
    {"position": [-13, 0, -4], "tags": ["ground"]},
    {"position": [13, 0, -4], "tags": ["ground"]},
    {"position": [0, 0, 15], "tags": ["ground"]},
    {"position": [0, 1.2, 14], "tags": ["elevated"]},
    {"position": [0, 1.2, -14], "tags": ["elevated"]}
  ],
  "doors": [{"role": "entry", "position": [0, -20]}, {"role": "exit", "position": [0, 20]}],
  "props": {},
  "rewardSpot": [0, 0, -8]
})

# ---------- 纸鸢 (层4 剪纸 B sideScroll25D) : 纸鸢坪 ----------
save('papercut.sc25d.boss.kite-ridge', {
  "description": "纸鸢坪:给纸鸢用的放飞坪。东西两侧是纸鸢形的斜台,中央留出放线的长道;南北两排矮纸墙把场地切成三段。",
  "world": "world.papercut", "viewMode": "sideScroll25D", "function": "boss",
  "arena": {"size": [40, 42], "wallHeight": 8},
  "walls": [],
  "cover": [
    {"center": [-11, 6], "size": [2, 2], "height": 2.6},
    {"center": [11, 6], "size": [2, 2], "height": 2.6},
    {"center": [-11, -6], "size": [2, 2], "height": 2.6},
    {"center": [11, -6], "size": [2, 2], "height": 2.6},
    {"center": [0, 0], "size": [1.2, 5], "height": 1.6}
  ],
  "platforms": [
    {"center": [-14, 0], "size": [5, 12], "height": 1.6},
    {"center": [14, 0], "size": [5, 12], "height": 1.6}
  ],
  "ramps": [
    {"center": [-14, -8.5], "size": [4, 5], "rise": 1.6, "yaw": 0},
    {"center": [14, -8.5], "size": [4, 5], "rise": 1.6, "yaw": 0}
  ],
  "playerSpawn": {"position": [0, 0, -18], "yaw": 0},
  "enemySpawns": [
    {"position": [0, 0, 3], "tags": ["ground", "boss"]},
    {"position": [-9, 0, 13], "tags": ["ground"]},
    {"position": [9, 0, 13], "tags": ["ground"]},
    {"position": [-14, 0, 6], "tags": ["ground"]},
    {"position": [14, 0, 6], "tags": ["ground"]},
    {"position": [0, 0, 16], "tags": ["ground"]},
    {"position": [-14, 1.6, 0], "tags": ["elevated"]},
    {"position": [14, 1.6, 0], "tags": ["elevated"]}
  ],
  "doors": [{"role": "entry", "position": [0, -21]}, {"role": "exit", "position": [0, 21]}],
  "props": {},
  "rewardSpot": [0, 0, -9]
})

# ---------- 断格 (层5 像素 P sideScroll2D, 裂源终局) : 断格场 ----------
save('pixel.ss2d.boss.broken-grid', {
  "description": "断格场:给断格用的断格阵。竖直平面上一排排断开的格子墙,只留斜角一格空地;上下两条格子平台由短梯相连。",
  "world": "world.pixel", "viewMode": "sideScroll2D", "function": "boss",
  "arena": {"size": [40, 40], "wallHeight": 6},
  "walls": [],
  "cover": [
    {"center": [-8, 0], "size": [2, 2], "height": 2.4},
    {"center": [8, 0], "size": [2, 2], "height": 2.4},
    {"center": [0, -8], "size": [4, 1.2], "height": 2.4},
    {"center": [0, 8], "size": [4, 1.2], "height": 2.4}
  ],
  "platforms": [
    {"center": [0, 14], "size": [12, 4], "height": 1.4},
    {"center": [0, -14], "size": [12, 4], "height": 1.4}
  ],
  "ramps": [
    {"center": [-7, 14], "size": [4, 4], "rise": 1.4, "yaw": 90},
    {"center": [7, 14], "size": [4, 4], "rise": 1.4, "yaw": 270},
    {"center": [-7, -14], "size": [4, 4], "rise": 1.4, "yaw": 90},
    {"center": [7, -14], "size": [4, 4], "rise": 1.4, "yaw": 270}
  ],
  "playerSpawn": {"position": [0, 0, 0], "yaw": 0},
  "enemySpawns": [
    {"position": [5, 0, 0], "tags": ["ground", "boss"]},
    {"position": [-14, 0, 0], "tags": ["ground"]},
    {"position": [14, 0, 0], "tags": ["ground"]},
    {"position": [-7, 0, 0], "tags": ["ground"]},
    {"position": [7, 0, 0], "tags": ["ground"]},
    {"position": [0, 0, -12], "tags": ["ground"]},
    {"position": [0, 1.4, 14], "tags": ["elevated"]},
    {"position": [0, 1.4, -14], "tags": ["elevated"]}
  ],
  "doors": [{"role": "entry", "position": [0, -20]}, {"role": "exit", "position": [0, 20]}],
  "props": {},
  "rewardSpot": [0, 0, -4]
})

# ---------- 缺帧 (层5 像素 P sideScroll2D) : 缺帧间 ----------
save('pixel.ss2d.boss.missing-frame', {
  "description": "缺帧间:给缺帧用的缺帧走廊。中央一扇缺了一格的空框门,两侧各有一道不连续的框边;上下两格窄台可从缺口跳上。",
  "world": "world.pixel", "viewMode": "sideScroll2D", "function": "boss",
  "arena": {"size": [44, 40], "wallHeight": 6},
  "walls": [],
  "cover": [
    {"center": [-10, 0], "size": [2, 2], "height": 2.4},
    {"center": [10, 0], "size": [2, 2], "height": 2.4},
    {"center": [0, 9], "size": [5, 1.2], "height": 2.4},
    {"center": [0, -9], "size": [5, 1.2], "height": 2.4}
  ],
  "platforms": [
    {"center": [-14, 0], "size": [5, 10], "height": 1.4},
    {"center": [14, 0], "size": [5, 10], "height": 1.4}
  ],
  "ramps": [
    {"center": [-14, -7.5], "size": [4, 4], "rise": 1.4, "yaw": 0},
    {"center": [14, -7.5], "size": [4, 4], "rise": 1.4, "yaw": 0}
  ],
  "playerSpawn": {"position": [0, 0, 0], "yaw": 0},
  "enemySpawns": [
    {"position": [-5, 0, 0], "tags": ["ground", "boss"]},
    {"position": [15, 0, 0], "tags": ["ground"]},
    {"position": [-15, 0, 0], "tags": ["ground"]},
    {"position": [8, 0, 0], "tags": ["ground"]},
    {"position": [-8, 0, 0], "tags": ["ground"]},
    {"position": [0, 0, 13], "tags": ["ground"]},
    {"position": [-14, 1.4, 0], "tags": ["elevated"]},
    {"position": [14, 1.4, 0], "tags": ["elevated"]}
  ],
  "doors": [{"role": "entry", "position": [0, -20]}, {"role": "exit", "position": [0, 20]}],
  "props": {},
  "rewardSpot": [0, 0, -4]
})
