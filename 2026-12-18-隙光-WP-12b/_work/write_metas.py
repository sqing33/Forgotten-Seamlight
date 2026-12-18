
import uuid, re, os

def new_guid():
    return uuid.uuid4().hex

def copy_template(src, dst):
    t = open(src, encoding='utf-8').read()
    t2 = re.sub(r'^guid: [0-9a-f]{32}$', 'guid: ' + new_guid(), t, count=1, flags=re.M)
    assert t2 != t, src
    os.makedirs(os.path.dirname(dst), exist_ok=True)
    open(dst, 'w', encoding='utf-8', newline='').write(t2)
    print('meta', dst)

base = 'game/Assets/StreamingAssets/Data/'
# folder + handoff
copy_template(base + 'wp12a.meta', base + 'wp12b.meta')
copy_template(base + 'wp12a/boss_pool_handoff.json.meta', base + 'wp12b/boss_pool_handoff.json.meta')
copy_template(base + 'localization/wp12a.zh-Hans.json.meta', base + 'localization/wp12b.zh-Hans.json.meta')

for r in ['papercut.td3d.boss.fold-city', 'papercut.td3d.boss.paper-silhouette', 'papercut.sc25d.boss.stack-bridge',
          'papercut.sc25d.boss.kite-ridge', 'pixel.ss2d.boss.broken-grid', 'pixel.ss2d.boss.missing-frame']:
    copy_template(base + 'rooms/pastoral.ots.boss.bell-meadow.json.meta', base + 'rooms/' + r + '.json.meta')

for m in ['ZheCheng', 'JianYing', 'DieQiao', 'ZhiYuan', 'DuanGe', 'QueZhen']:
    copy_template('game/Assets/Authored/Resources/Bosses/MuZhong.fbx.meta', 'game/Assets/Authored/Resources/Bosses/' + m + '.fbx.meta')
    copy_template('game/Assets/Authored/Resources/Bosses/MuZhong_Pigment.png.meta', 'game/Assets/Authored/Resources/Bosses/' + m + '_Pigment.png.meta')
