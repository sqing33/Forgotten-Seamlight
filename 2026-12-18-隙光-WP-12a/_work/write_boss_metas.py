
import uuid, re
pairs = [('RiftHarvester.fbx.meta','MuZhong.fbx.meta'), ('RiftHarvester_Pigment.png.meta','MuZhong_Pigment.png.meta'),
         ('Inktide.fbx.meta','LiuBai.fbx.meta'), ('Inktide_Pigment.png.meta','LiuBai_Pigment.png.meta')]
base='game/Assets/Authored/Resources/Bosses/'
for src,dst in pairs:
    t=open(base+src,encoding='utf-8').read()
    t=re.sub(r'^guid: [0-9a-f]{32}$', 'guid: '+uuid.uuid4().hex, t, count=1, flags=re.M)
    open(base+dst,'w',encoding='utf-8',newline='').write(t)
    print(dst,'ok', 'guid:', t.splitlines()[1])
