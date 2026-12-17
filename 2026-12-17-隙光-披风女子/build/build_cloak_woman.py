import bpy, json, math, os, re, struct, sys, time, zlib
import numpy as np
from mathutils import Vector, Matrix, Quaternion, kdtree

t0 = time.time()
argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
FAST = '--fast' in argv
NO_RENDER = '--no-render' in argv

HERE = os.path.dirname(os.path.abspath(__file__))
TASK = os.path.dirname(HERE)
ROOT = os.path.abspath(os.path.join(TASK, '..'))
KNIGHT_FBX = os.path.join(ROOT, 'game', 'Assets', 'Authored', 'Characters', 'KayKitAdventurers', 'Knight.fbx')
OUT_DIR = os.path.join(ROOT, 'game', 'Assets', 'Authored', 'Characters', 'CloakWoman')
if '--out' in argv:
    # 验证复现时把产物写到别的目录,不碰工程里已经导入并验证过的资产。
    OUT_DIR = os.path.abspath(argv[argv.index('--out') + 1])
os.makedirs(OUT_DIR, exist_ok=True)
sc = bpy.context.scene

def log(msg):
    print('__LOG__ ' + msg, flush=True)

# ---------------------------------------------------------------- scene clean
# 模型按分组挂在 9 个空物体下面(各组原点在身体不同高度),删掉空物体会让子物体的世界矩阵失效,所以保留它们。
for o in list(bpy.data.objects):
    if o.type in {'LIGHT', 'CAMERA'} or o.name == '接影地面':
        bpy.data.objects.remove(o, do_unlink=True)

# ---------------------------------------------------------------- knight rig
before = set(bpy.data.objects)
bpy.ops.import_scene.fbx(filepath=KNIGHT_FBX)
imported = [o for o in bpy.data.objects if o not in before]
rigK = next(o for o in imported if o.type == 'ARMATURE')
for o in imported:
    if o is not rigK:
        bpy.data.objects.remove(o, do_unlink=True)
bpy.context.view_layer.update()
MK = rigK.matrix_world.copy()
K = {}
for b in rigK.data.bones:
    ml = b.matrix_local.copy()
    K[b.name] = dict(
        parent=b.parent.name if b.parent else None,
        head=MK @ b.head_local, tail=MK @ b.tail_local,
        rot=MK.to_quaternion() @ ml.to_quaternion(),
        local_rot=(b.parent.matrix_local.to_quaternion().inverted() @ ml.to_quaternion()) if b.parent else ml.to_quaternion(),
        local_pos=(b.parent.matrix_local.inverted() @ ml).to_translation() if b.parent else ml.to_translation(),
        length=b.length)
def depth(name):
    d = 0
    while K[name]['parent']:
        name = K[name]['parent']
        d += 1
    return d
ORDER = sorted(K.keys(), key=lambda n: (depth(n), n))
log('knight bones %d' % len(ORDER))

# ---------------------------------------------------------------- her joints
def V(x, y, z):
    return Vector((x, y, z))
J = {
    'root': V(0, 0, 0),
    'spine': V(0, 0, 1.06),
    'chest': V(0, 0, 1.22),
    'head': V(0, 0.005, 1.47),
}
ENDS = {'chest': V(0, 0, 1.42), 'head': V(0, 0.005, 1.72), 'root': V(0, 0, 0.849)}
for s, sx in (('l', 1.0), ('r', -1.0)):
    J['upperleg.' + s] = V(0.085 * sx, 0.0, 0.935)
    J['lowerleg.' + s] = V(0.10 * sx, -0.005, 0.50)
    J['foot.' + s] = V(0.10 * sx, 0.012, 0.10)
    J['toes.' + s] = V(0.10 * sx, -0.10, 0.03)
    ENDS['toes.' + s] = V(0.10 * sx, -0.19, 0.03)
J['upperarm.r'] = V(-0.155, 0.0, 1.385)
J['lowerarm.r'] = V(-0.197, -0.002, 1.15)
J['wrist.r'] = V(-0.231, -0.064, 0.925)
J['hand.r'] = V(-0.237, -0.080, 0.888)
ENDS['hand.r'] = V(-0.245, -0.10, 0.812)
J['handslot.r'] = V(-0.222, -0.088, 0.885)
J['upperarm.l'] = V(0.155, 0.0, 1.385)
J['lowerarm.l'] = V(0.20, -0.015, 1.16)
J['wrist.l'] = V(0.262, -0.165, 1.08)
J['hand.l'] = V(0.272, -0.185, 1.068)
ENDS['hand.l'] = V(0.292, -0.228, 1.05)
J['handslot.l'] = V(0.277, -0.19, 1.045)

legK = (K['upperleg.l']['head'] - K['foot.l']['head']).length
legH = (J['upperleg.l'] - J['foot.l']).length
K_SCALE = legH / legK
J['hips'] = V(0, 0, K['hips']['head'].z * K_SCALE)
log('leg knight %.4f her %.4f k %.4f hips z %.4f' % (legK, legH, K_SCALE, J['hips'].z))

CHILD = {'hips': 'spine', 'spine': 'chest'}
for s in ('l', 'r'):
    CHILD.update({'upperarm.' + s: 'lowerarm.' + s, 'lowerarm.' + s: 'wrist.' + s, 'wrist.' + s: 'hand.' + s,
                  'upperleg.' + s: 'lowerleg.' + s, 'lowerleg.' + s: 'foot.' + s})
ARM_BONES = {'upperarm', 'lowerarm', 'wrist', 'hand'}
IK_PREFIX = ('kneeIK', 'control-', 'heelIK', 'IK-', 'elbowIK', 'handIK')

def her_bone(name):
    kb = K[name]
    ik = name.startswith(IK_PREFIX)
    if ik:
        head = kb['head'] * K_SCALE
    else:
        head = J[name].copy()
    if name in CHILD:
        target = J[CHILD[name]]
    elif name in ENDS:
        target = ENDS[name]
    else:
        target = None
    if target is not None:
        vec = target - head
        length = vec.length
        dirH = vec.normalized()
    else:
        dirH = (kb['tail'] - kb['head']).normalized()
        length = kb['length'] * (K_SCALE if ik else 1.0)
    dirK = (kb['tail'] - kb['head']).normalized()
    if name.split('.')[0] in ARM_BONES and dirK.dot(dirH) < 0.9999:
        rot = dirK.rotation_difference(dirH) @ kb['rot']
    else:
        rot = kb['rot']
    return head, head + dirH * length, rot

# 她的骨架直接建在导入进来的骑士骨架对象里:这个对象的本地空间是 Y 轴向上(对象自带 90° 的 X 旋转),
# 导出时根节点在文件里是单位旋转,和 Knight.fbx 的结构一致(Unity 导入后根节点没有多余旋转,生成器量骨骼高度才对)。
rigH = rigK
arm = rigH.data
bpy.context.view_layer.objects.active = rigH
rigH.animation_data_clear()
bpy.ops.object.mode_set(mode='EDIT')
for eb in list(arm.edit_bones):
    arm.edit_bones.remove(eb)
MINV = rigH.matrix_world.inverted()
MINVQ = MINV.to_quaternion()
for name in ORDER:
    head, tail, rot = her_bone(name)
    lh = MINV @ head
    lt = MINV @ tail
    lrot = MINVQ @ rot
    eb = arm.edit_bones.new(name)
    eb.head = lh
    eb.tail = lt
    eb.matrix = Matrix.Translation(lh) @ lrot.to_matrix().to_4x4()
    eb.length = (lt - lh).length
    if K[name]['parent']:
        eb.parent = arm.edit_bones[K[name]['parent']]
    eb.use_connect = False
    eb.use_deform = True
bpy.ops.object.mode_set(mode='OBJECT')
for pb in rigH.pose.bones:
    pb.rotation_mode = 'QUATERNION'
    pb.location = (0, 0, 0)
    pb.rotation_quaternion = (1, 0, 0, 0)
    pb.scale = (1, 1, 1)
H = {}
SEG = {}
MW = rigH.matrix_world.copy()
for b in arm.bones:
    ml = b.matrix_local.copy()
    H[b.name] = dict(
        local_rot=(b.parent.matrix_local.to_quaternion().inverted() @ ml.to_quaternion()) if b.parent else ml.to_quaternion(),
        local_pos=(b.parent.matrix_local.inverted() @ ml).to_translation() if b.parent else ml.to_translation())
    SEG[b.name] = (MW @ b.head_local, MW @ b.tail_local)
log('her rig built on the knight rig object, local space is Y-up')

# ---------------------------------------------------------------- part rules
def arm_bones(p, side):
    return ['upperarm.' + side, 'lowerarm.' + side, 'wrist.' + side, 'hand.' + side]
def leg_bones(p, side):
    return ['hips', 'upperleg.' + side, 'lowerleg.' + side]
def torso_bones(p, side):
    b = ['hips', 'spine', 'chest']
    if abs(p.x) > 0.12 and p.z > 1.33:
        b.append('upperarm.' + ('l' if p.x > 0 else 'r'))
    return b
def fixed(names):
    return lambda p, side: [n.replace('S', side) for n in names]
HEAD = ['head']
def P(bones, tris=None, smooth=0, **kw):
    d = dict(kind='primary', bones=bones, smooth=smooth)
    if tris is not None:
        d['tris'] = tris
    d.update(kw)
    return d
def A(tris=None, **kw):
    d = dict(kind='accessory', bones=None, smooth=0)
    if tris is not None:
        d['tris'] = tris
    d.update(kw)
    return d
def C(res=2, bev=0, **kw):
    d = dict(kind='accessory', bones=None, smooth=0, res=res, bev=bev)
    d.update(kw)
    return d

RULES = [
    (['面部 | 颧骨 · 鼻梁 · 下颌'], P(fixed(HEAD), 2800, face_gradient=True)),
    (['耳廓'], P(fixed(HEAD), 110)),
    (['耳窝'], P(fixed(HEAD), 70)),
    (['杏眼 · 巩膜'], P(fixed(HEAD), 200)),
    (['虹膜 · 分层'], P(fixed(HEAD), 160)),
    (['眼神光'], P(fixed(HEAD), 16)),
    (['唇弓'], P(fixed(HEAD), 140)),
    (['束起的发根'], P(fixed(HEAD), 900)),
    (['发束'], P(fixed(HEAD), 58)),
    (['扎发'], P(fixed(HEAD), 140)),
    (['颈肩'], P(fixed(['chest', 'head']), 700, smooth=8)),
    (['亚麻衫 · 斜领'], P(torso_bones, 1400, smooth=8)),
    (['植鞣革 · 束身衣'], P(torso_bones, 1100, smooth=8)),
    (['主腰带', '斜挎皮带'], P(fixed(['hips', 'spine']), 320, smooth=6)),
    (['皮质肩带'], P(torso_bones, 120, smooth=6)),
    (['侧袋 · 风琴褶'], P(fixed(['hips', 'spine']), 220, smooth=4)),
    (['皮袋翻盖', '后腰收带'], P(fixed(['hips', 'spine']), 130, smooth=3)),
    (['长袖'], P(arm_bones, 480, smooth=6)),
    (['皮护臂'], P(arm_bones, 220, smooth=4)),
    (['右掌 · 下垂', '左掌 · 握持'], P(arm_bones, 220, smooth=2)),
    (['长裤'], P(leg_bones, 800, smooth=8)),
    (['靴筒 · 软褶'], P(fixed(['upperleg.S', 'lowerleg.S', 'foot.S']), 700, smooth=6)),
    (['靴 · 脚背与鞋头'], P(fixed(['lowerleg.S', 'foot.S', 'toes.S']), 480, smooth=4)),
    (['双层靴底'], P(fixed(['foot.S', 'toes.S']), 180, smooth=2)),
    (['开衩裙片'], P(fixed(['hips', 'upperleg.S', 'lowerleg.S']), 300, smooth=8, solid=True)),
    (['后幅 | 腰下瀑布褶'], P(fixed(['chest', 'spine', 'hips', 'upperleg.l', 'upperleg.r', 'lowerleg.l', 'lowerleg.r']), 1100, smooth=12, solid=True)),
    (['风摆 | 垂手侧'], P(fixed(['chest', 'spine', 'hips', 'upperarm.r', 'lowerarm.r', 'upperleg.r', 'lowerleg.r']), 800, smooth=12, solid=True)),
    (['风摆 | 杖侧'], P(fixed(['chest', 'spine', 'hips', 'upperarm.l', 'lowerarm.l', 'upperleg.l', 'lowerleg.l']), 800, smooth=12, solid=True)),
    (['落肩兜帽'], P(fixed(['chest', 'head']), 350, smooth=8, solid=True)),
    (['穿绳孔'], A(12)), (['带袢'], A(36)), (['铜钉', '饰钉', '揿钮', '护腕铜钉'], A(12)),
    (['带孔'], A(8)), (['绳结'], A(24)), (['护腕环带'], A(40)), (['翻口与靴带'], A(50)),
    (['右手指', '左手指 · 环握'], A(110)), (['右拇指', '左拇指'], A(90)),
    (['斗篷扣座'], A(60)), (['铜圈'], A(40)), (['蜜蜡嵌珠'], A(30)), (['固定铜扣', '铆花'], A(24)),
    (['耳轮'], C(2, 0, tris=40)), (['下睑'], C(2, 0, tris=60)), (['眼窝'], C(2, 0, tris=40)), (['鼻翼'], C(2, 0, tris=30)),
    (['唇缝'], C(2, 0, tris=60)), (['锁骨'], C(2, 0, tris=50)), (['扣针'], C(2, 0, tris=30)), (['系绳'], C(2, 0, tris=50)),
    (['兜帽绊带'], C(2, 0, tris=40)), (['系扣皮绳'], C(2, 0, tris=40)), (['睫尖'], C(2, 0, tris=20)),
    (['上睫羽'], C(2, 0, tris=90)), (['眉峰'], C(2, 0, tris=60)),
    (['碎刘海'], C(2, 1, tris=60)),
    (['束带'], C(2, 0, tris=40)),
    (['铸造方扣'], C(2, 1, tris=120, sharp=40)),
    (['双折领边'], C(3, 0, tris=200)), (['折返呢边'], C(3, 0, tris=120)), (['波浪底边'], C(3, 0, tris=200)), (['后幅锁边'], C(3, 0, tris=120)),
    (['榛木杖 · 杖芯'], P(None, 260, group='staff')),
    (['缠箍'], P(None, 36, group='staff')),
    (['原石 · 切割晶面'], P(None, 110, group='staff', sharp=20)),
    (['木质托爪'], P(None, 50, group='staff')),
    (['晶棱'], C(2, 0, tris=24, group='staff')), (['杖柄皮绳'], C(2, 0, tris=150, group='staff')),
]
LOOKUP = {}
for names, spec in RULES:
    for n in names:
        LOOKUP[n] = spec

def base_name(n):
    return re.sub(r'\.\d+$', '', n)

def side_of(obj):
    bb = [obj.matrix_world @ Vector(c) for c in obj.bound_box]
    return 'l' if sum(v.x for v in bb) / 8.0 > 0 else 'r'

# ---------------------------------------------------------------- face colours
face_obj = bpy.data.objects['面部 | 颧骨 · 鼻梁 · 下颌']
ca = face_obj.data.color_attributes[0]
face_pts = [face_obj.matrix_world @ v.co for v in face_obj.data.vertices]
face_cols = np.array([d.color[:3] for d in ca.data], dtype=np.float64)
mu = face_cols.mean(0)
X = face_cols - mu
_, _, vt = np.linalg.svd(X, full_matrices=False)
gdir = vt[0]
proj = X @ gdir
tmin, tmax = float(proj.min()), float(proj.max())
face_t = (proj - tmin) / (tmax - tmin)
face_resid = float(np.abs(X - np.outer(proj, gdir)).max())
face_kd = kdtree.KDTree(len(face_pts))
for i, p in enumerate(face_pts):
    face_kd.insert(p, i)
face_kd.balance()
log('face gradient residual %.4f' % face_resid)

# ---------------------------------------------------------------- materials
def socket(node, ident):
    for s in node.inputs:
        if s.identifier == ident or s.name == ident:
            return s
    return None
def material_color(m):
    if m is None or not m.node_tree:
        return Vector((0.8, 0.8, 0.8))
    bsdf = next((n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED'), None)
    if bsdf is None:
        return Vector((0.8, 0.8, 0.8))
    bc = socket(bsdf, 'Base Color')
    if bc.is_linked:
        ramps = []
        stack = [l.from_node for l in bc.links]
        seen = set()
        while stack:
            n = stack.pop()
            if n.name in seen:
                continue
            seen.add(n.name)
            if n.type == 'VALTORGB':
                ramps.append(n.color_ramp)
            for i in n.inputs:
                for l in i.links:
                    stack.append(l.from_node)
        if ramps:
            els = ramps[0].elements
            total = sum(e.position for e in els) or 1.0
            col = Vector((0.0, 0.0, 0.0))
            for e in els:
                col += Vector(e.color[:3]) * e.position
            return col / total
    return Vector(bc.default_value[:3])

FACE_MAT = '面部 · 顶点晕染'
placeholder = bpy.data.materials.new('cloak_woman_palette')
placeholder.use_nodes = True
used_mats = set()

# ---------------------------------------------------------------- process parts
def eval_mesh(obj):
    dg = bpy.context.evaluated_depsgraph_get()
    dg.update()
    return bpy.data.meshes.new_from_object(obj.evaluated_get(dg), depsgraph=dg)

def replace_mesh(obj, me):
    old = obj.data
    obj.modifiers.clear()
    obj.data = me
    bpy.data.meshes.remove(old)

parts = []
dropped = []
for obj in list(bpy.data.objects):
    if obj.type not in {'MESH', 'CURVE'}:
        continue
    base = base_name(obj.name)
    spec = LOOKUP.get(base)
    # 虹膜最外圈的深色层只比虹膜大一毫米,减面后会塌成黑块盖住眼睛,直接去掉。
    if base == '虹膜 · 分层' and obj.name in ('虹膜 · 分层', '虹膜 · 分层.003'):
        dropped.append(obj.name)
        bpy.data.objects.remove(obj, do_unlink=True)
        continue
    if spec is None:
        dropped.append(obj.name)
        bpy.data.objects.remove(obj, do_unlink=True)
        continue
    if obj.type == 'CURVE':
        obj.data.resolution_u = spec['res']
        obj.data.bevel_resolution = spec['bev']
        for sp in obj.data.splines:
            sp.resolution_u = spec['res']
    solid = None
    for m in obj.modifiers:
        if m.type == 'SUBSURF':
            m.levels = 1
        elif m.type == 'SOLIDIFY':
            solid = dict(thickness=m.thickness, offset=m.offset, mat_off=m.material_offset,
                         rim_off=m.material_offset_rim, use_rim=m.use_rim, use_rim_only=m.use_rim_only)
            m.show_viewport = False
    me = eval_mesh(obj)
    me.transform(obj.matrix_world)
    new = bpy.data.objects.new(obj.name + '_p', me)
    sc.collection.objects.link(new)
    me.calc_loop_triangles()
    n0 = len(me.loop_triangles)
    if 'tris' in spec and not FAST and n0 > spec['tris']:
        mod = new.modifiers.new('dec', 'DECIMATE')
        mod.decimate_type = 'COLLAPSE'
        mod.ratio = spec['tris'] / float(n0)
        mod.use_collapse_triangulate = True
        replace_mesh(new, eval_mesh(new))
        me = new.data
    if spec.get('solid') and solid is not None:
        mod = new.modifiers.new('sol', 'SOLIDIFY')
        sign = 1.0 if solid['thickness'] >= 0 else -1.0
        mod.thickness = sign * max(abs(solid['thickness']), 0.008)
        mod.offset = solid['offset']
        mod.material_offset = solid['mat_off']
        mod.material_offset_rim = solid['rim_off']
        mod.use_rim = True
        mod.use_rim_only = False
        replace_mesh(new, eval_mesh(new))
        me = new.data
    me = new.data
    me.polygons.foreach_set('use_smooth', [True] * len(me.polygons))
    me.set_sharp_from_angle(angle=math.radians(spec.get('sharp', 60)))
    me.calc_loop_triangles()
    for mat in me.materials:
        if mat is not None:
            used_mats.add(mat.name)
    parts.append(dict(obj=new, spec=spec, base=base, side=side_of(obj), tris=len(me.loop_triangles), src=obj.name))
    bpy.data.objects.remove(obj, do_unlink=True)
log('parts %d dropped %d tris %d' % (len(parts), len(dropped), sum(p['tris'] for p in parts)))
by_base = {}
for p in parts:
    b = by_base.setdefault(p['base'], [0, 0])
    b[0] += 1
    b[1] += p['tris']
log('breakdown ' + json.dumps(sorted(([k, v[0], v[1]] for k, v in by_base.items()), key=lambda r: -r[2]), ensure_ascii=False))

# ---------------------------------------------------------------- palette
def lin2srgb(c):
    c = max(0.0, min(1.0, c))
    return 12.92 * c if c <= 0.0031308 else 1.055 * (c ** (1 / 2.4)) - 0.055
def srgb8(c):
    return int(round(lin2srgb(c) * 255))
cells = sorted(m for m in used_mats if m != FACE_MAT)
CELL = {name: (i % 8, i // 8) for i, name in enumerate(cells)}
assert len(cells) <= 56, 'too many materials for the palette: %d' % len(cells)
W = Hh = 256
rows = [bytearray(W * 4) for _ in range(Hh)]
for name, (cx, cy) in CELL.items():
    col = material_color(bpy.data.materials.get(name))
    px = bytes([srgb8(col.x), srgb8(col.y), srgb8(col.z), 255])
    for y in range(cy * 32, cy * 32 + 32):
        rows[y][cx * 32 * 4:(cx * 32 + 32) * 4] = px * 32
# 渐变条铺满整行(32 像素高):双线性采样在行中心取样时,上下相邻的黑色透明行会按一半权重混进来。
for x in range(W):
    t = max(0.0, min(1.0, (x - 8) / 240.0))
    col = mu + gdir * (tmin + t * (tmax - tmin))
    px = bytes([srgb8(col[0]), srgb8(col[1]), srgb8(col[2]), 255])
    for y in range(7 * 32, 8 * 32):
        rows[y][x * 4:x * 4 + 4] = px
def write_png(path, w, h, rows):
    raw = b''.join(b'\x00' + bytes(r) for r in rows)
    def chunk(tag, data):
        return struct.pack('>I', len(data)) + tag + data + struct.pack('>I', zlib.crc32(tag + data) & 0xffffffff)
    with open(path, 'wb') as f:
        f.write(b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', w, h, 8, 6, 0, 0, 0)) + chunk(b'IDAT', zlib.compress(raw, 9)) + chunk(b'IEND', b''))
PALETTE_PATH = os.path.join(OUT_DIR, 'cloak_woman_palette.png')
write_png(PALETTE_PATH, W, Hh, rows)
log('palette %s cells %d' % (PALETTE_PATH, len(cells)))

def cell_uv(name):
    cx, cy = CELL[name]
    return ((cx * 32 + 16) / 256.0, 1.0 - (cy * 32 + 16) / 256.0)

# ---------------------------------------------------------------- uv + single slot
for p in parts:
    obj = p['obj']
    me = obj.data
    while len(me.uv_layers) > 0:
        me.uv_layers.remove(me.uv_layers[0])
    for attr in list(me.color_attributes):
        me.color_attributes.remove(attr)
    uvl = me.uv_layers.new(name='UVMap')
    names = [m.name if m is not None else None for m in me.materials]
    grad = p['spec'].get('face_gradient', False)
    vt_per_vertex = None
    if grad:
        vt_per_vertex = [float(face_t[face_kd.find(v.co)[1]]) for v in me.vertices]
    for poly in me.polygons:
        mname = names[poly.material_index] if names else None
        if grad:
            for li in poly.loop_indices:
                t = vt_per_vertex[me.loops[li].vertex_index]
                uvl.data[li].uv = ((8 + t * 240) / 256.0, 1.0 - (7 * 32 + 16) / 256.0)
        else:
            uv = cell_uv(mname) if mname in CELL else (0.5 / 256.0, 1.0 - 0.5 / 256.0)
            for li in poly.loop_indices:
                uvl.data[li].uv = uv
    me.materials.clear()
    me.materials.append(placeholder)
    me.polygons.foreach_set('material_index', [0] * len(me.polygons))
    me.update()
log('uv done')

# ---------------------------------------------------------------- weights
def seg_dist(p, seg):
    a, b = seg
    ab = b - a
    denom = ab.length_squared
    t = 0.0 if denom < 1e-12 else max(0.0, min(1.0, (p - a).dot(ab) / denom))
    return (p - (a + ab * t)).length

prim_pts = []
prim_w = []
for p in parts:
    if p['spec']['kind'] != 'primary' or p['spec']['bones'] is None:
        continue
    obj = p['obj']
    me = obj.data
    nv = len(me.vertices)
    bones_fn = p['spec']['bones']
    names = set()
    per_vertex = []
    for v in me.vertices:
        cand = bones_fn(v.co, p['side'])
        per_vertex.append(cand)
        names.update(cand)
    names = sorted(names)
    idx = {n: i for i, n in enumerate(names)}
    Wt = np.zeros((nv, len(names)), dtype=np.float64)
    for vi, v in enumerate(me.vertices):
        best = min(per_vertex[vi], key=lambda n: seg_dist(v.co, SEG[n]))
        Wt[vi, idx[best]] = 1.0
    edges = np.array([e.vertices[:] for e in me.edges], dtype=np.int64).reshape(-1, 2)
    for _ in range(p['spec']['smooth']):
        acc = np.zeros_like(Wt)
        cnt = np.zeros(nv)
        if len(edges):
            np.add.at(acc, edges[:, 0], Wt[edges[:, 1]])
            np.add.at(acc, edges[:, 1], Wt[edges[:, 0]])
            np.add.at(cnt, edges[:, 0], 1)
            np.add.at(cnt, edges[:, 1], 1)
        mask = cnt > 0
        Wt[mask] = 0.5 * Wt[mask] + 0.5 * acc[mask] / cnt[mask][:, None]
    weights = []
    for vi in range(nv):
        row = Wt[vi]
        top = np.argsort(row)[::-1][:4]
        d = {names[j]: float(row[j]) for j in top if row[j] > 0.02}
        s = sum(d.values())
        weights.append({k: v / s for k, v in d.items()})
    groups = {n: obj.vertex_groups.new(name=n) for n in names}
    for vi, d in enumerate(weights):
        for n, w in d.items():
            groups[n].add([vi], w, 'REPLACE')
        prim_pts.append(me.vertices[vi].co.copy())
        prim_w.append(d)
    p['weights'] = weights
log('primary weights done, vertices %d' % len(prim_pts))

kd = kdtree.KDTree(len(prim_pts))
for i, co in enumerate(prim_pts):
    kd.insert(co, i)
kd.balance()
for p in parts:
    spec = p['spec']
    if spec['kind'] != 'accessory':
        continue
    obj = p['obj']
    me = obj.data
    names = set()
    weights = []
    for v in me.vertices:
        d = prim_w[kd.find(v.co)[1]]
        weights.append(d)
        names.update(d.keys())
    groups = {n: obj.vertex_groups.new(name=n) for n in sorted(names)}
    for vi, d in enumerate(weights):
        for n, w in d.items():
            groups[n].add([vi], w, 'REPLACE')
    p['weights'] = weights
log('accessory weights done')
_allnames = set()
for p in parts:
    _allnames.update(g.name for g in p['obj'].vertex_groups)
log('distinct group names before join %d %s' % (len(_allnames), json.dumps(sorted(_allnames))))
for p in parts:
    if p['base'] in ('长袖', '长裤', '面部 | 颧骨 · 鼻梁 · 下颌', '后幅 | 腰下瀑布褶'):
        log('part %s groups %s' % (p['src'], json.dumps([g.name for g in p['obj'].vertex_groups])))

# ---------------------------------------------------------------- join
def join(objs, name):
    bpy.context.view_layer.update()
    for o in bpy.context.view_layer.objects:
        if o is not None:
            o.select_set(False)
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.join()
    res = bpy.context.view_layer.objects.active
    res.name = name
    res.data.name = name
    return res

body_parts = [p for p in parts if p['spec'].get('group') != 'staff']
staff_parts = [p for p in parts if p['spec'].get('group') == 'staff']
shaft_part = next(p for p in staff_parts if p['base'] == '榛木杖 · 杖芯')
spts = np.array([v.co[:] for v in shaft_part['obj'].data.vertices], dtype=np.float64)
body = join([p['obj'] for p in body_parts], 'CloakWoman')
staff = join([p['obj'] for p in staff_parts], 'CloakWomanStaff')
body.data.calc_loop_triangles()
staff.data.calc_loop_triangles()
log('joined body tris %d staff tris %d' % (len(body.data.loop_triangles), len(staff.data.loop_triangles)))
gc = {}
for v in body.data.vertices:
    for g in v.groups:
        nm = body.vertex_groups[g.group].name
        gc[nm] = gc.get(nm, 0) + 1
log('joined groups ' + json.dumps(sorted(gc.items(), key=lambda kv: -kv[1]), ensure_ascii=False))
co = np.array([v.co[:] for v in body.data.vertices])
BODY_MIN_Z = float(co[:, 2].min())
BODY_MAX_Z = float(co[:, 2].max())
log('joined bbox ' + json.dumps([[round(float(co[:, k].min()), 3), round(float(co[:, k].max()), 3)] for k in range(3)]))
log('uv layers ' + json.dumps([u.name for u in body.data.uv_layers]))

# ---------------------------------------------------------------- staff grip
sm = spts.mean(0)
_, _, svt = np.linalg.svd(spts - sm, full_matrices=False)
sdir = Vector(svt[0])
if sdir.z < 0:
    sdir = -sdir
sproj = (spts - sm) @ np.array(sdir)
bottom = sm + np.array(sdir) * float(sproj.min())
grip = Vector(bottom) + sdir * 0.50
q_align = sdir.rotation_difference(Vector((0, 0, 1)))
staff.data.transform(q_align.to_matrix().to_4x4() @ Matrix.Translation(-grip))
staff.data.update()
staff_length = float(sproj.max() - sproj.min())
log('staff length %.3f grip at 0.50 from the bottom' % staff_length)

# ---------------------------------------------------------------- rig + export
# 网格数据换到骨架的本地空间(Y 轴向上),作为骨架的子物体且本地变换为单位:文件里网格节点相对根节点没有旋转,与骑士一致。
body.data.transform(MINV)
body.data.update()
body.parent = rigH
amod = body.modifiers.new('Armature', 'ARMATURE')
amod.object = rigH

def export(objs, path, armature, bake=False):
    bpy.context.view_layer.update()
    for o in bpy.context.view_layer.objects:
        if o is not None:
            o.select_set(False)
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True,
        object_types={'ARMATURE', 'MESH'} if armature else {'MESH'},
        bake_anim=False, add_leaf_bones=False, mesh_smooth_type='OFF',
        use_mesh_modifiers=True, use_tspace=False, use_custom_props=False,
        # 单位换算写进文件头(UnitScaleFactor),对象变换不带 100 倍缩放:和 Knight.fbx 的结构一致,
        # Unity 导入后骨架根节点缩放为 1、髋部位置曲线与骑士在同一套单位里。
        apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y',
        primary_bone_axis='Y', secondary_bone_axis='X', use_armature_deform_only=False,
        path_mode='AUTO', embed_textures=False, bake_space_transform=bake)
BODY_PATH = os.path.join(OUT_DIR, 'cloak_woman.fbx')
STAFF_PATH = os.path.join(OUT_DIR, 'cloak_woman_staff.fbx')
export([rigH, body], BODY_PATH, True)
# 长杖是普通网格:把坐标轴换算烘进顶点,节点在文件里不带旋转(和骑士的剑一样,运行时挂到手上按单位旋转摆)。
export([staff], STAFF_PATH, False, bake=True)

# 身高取合并后、换到骨架本地空间之前的网格高度(Blender 世界坐标的 Z)。
manifest = dict(
    k_scale=K_SCALE, leg_knight=legK, leg_her=legH,
    hips_z=J['hips'].z, body_min_z=BODY_MIN_Z, body_max_z=BODY_MAX_Z,
    body_tris=len(body.data.loop_triangles), body_vertices=len(body.data.vertices),
    staff_tris=len(staff.data.loop_triangles), staff_length=staff_length, staff_grip_from_bottom=0.50,
    bones=ORDER, palette_cells=CELL, face_gradient_residual=face_resid,
    dropped=sorted(dropped), fast=FAST,
    files=dict(body=BODY_PATH, staff=STAFF_PATH, palette=PALETTE_PATH))
with open(os.path.join(HERE, 'cloak_woman_manifest.json'), 'w', encoding='utf-8') as f:
    json.dump(manifest, f, ensure_ascii=False, indent=1)
log('exported %s (%d bytes)' % (BODY_PATH, os.path.getsize(BODY_PATH)))
_before = set(bpy.data.objects)
bpy.ops.import_scene.fbx(filepath=BODY_PATH)
_imp = [o for o in bpy.data.objects if o not in _before]
_im = next(o for o in _imp if o.type == 'MESH')
_ir = next(o for o in _imp if o.type == 'ARMATURE')
_co = np.array([(_im.matrix_world @ v.co)[:] for v in _im.data.vertices])
log('reimport bbox ' + json.dumps([[round(float(_co[:, k].min()), 3), round(float(_co[:, k].max()), 3)] for k in range(3)]))
log('reimport rig euler ' + json.dumps([round(v, 3) for v in _ir.matrix_world.to_euler()]) + ' mesh parent ' + (_im.parent.name if _im.parent else 'None') + ' local euler ' + json.dumps([round(v, 3) for v in _im.matrix_local.to_euler()]))
for o in _imp:
    bpy.data.objects.remove(o, do_unlink=True)

# ---------------------------------------------------------------- preview renders
def action_fcurves(a):
    out = []
    for layer in a.layers:
        for strip in layer.strips:
            for cb in strip.channelbags:
                out.extend(cb.fcurves)
    return out

def apply_pose(action, frame):
    for pb in rigH.pose.bones:
        pb.rotation_mode = 'QUATERNION'
        pb.rotation_quaternion = (1, 0, 0, 0)
        pb.location = (0, 0, 0)
        pb.scale = (1, 1, 1)
    data = {}
    for fc in action_fcurves(action):
        m = re.match(r'pose\.bones\["([^"]+)"\]\.(\w+)', fc.data_path)
        if not m:
            continue
        d = data.setdefault(m.group(1), {})
        d[(m.group(2), fc.array_index)] = fc.evaluate(frame)
    for bone, d in data.items():
        if bone not in rigH.pose.bones:
            continue
        pb = rigH.pose.bones[bone]
        if ('rotation_quaternion', 0) in d:
            qk = Quaternion((d[('rotation_quaternion', 0)], d[('rotation_quaternion', 1)], d[('rotation_quaternion', 2)], d[('rotation_quaternion', 3)]))
            q_unity = K[bone]['local_rot'] @ qk
            pb.rotation_quaternion = H[bone]['local_rot'].inverted() @ q_unity
        if bone == 'hips' and ('location', 0) in d:
            pk = K[bone]['local_pos'] + K[bone]['local_rot'] @ Vector((d[('location', 0)], d[('location', 1)], d[('location', 2)]))
            pb.location = H[bone]['local_rot'].inverted() @ (pk * K_SCALE - H[bone]['local_pos'])
    bpy.context.view_layer.update()

rendered = []
if not NO_RENDER:
    pal = bpy.data.materials.new('preview_palette')
    pal.use_nodes = True
    bsdf = next(n for n in pal.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
    tex = pal.node_tree.nodes.new('ShaderNodeTexImage')
    tex.image = bpy.data.images.load(PALETTE_PATH)
    pal.node_tree.links.new(tex.outputs[0], socket(bsdf, 'Base Color'))
    socket(bsdf, 'Roughness').default_value = 0.9
    body.data.materials.clear()
    body.data.materials.append(pal)
    staff.data.materials.clear()
    staff.data.materials.append(pal)
    staff.parent = rigH
    staff.parent_type = 'BONE'
    staff.parent_bone = 'handslot.r'
    slot_len = arm.bones['handslot.r'].length
    staff.location = (0, -slot_len, 0)
    world = sc.world or bpy.data.worlds.new('W')
    sc.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes.get('Background')
    if bg:
        bg.inputs[0].default_value = (0.5, 0.53, 0.58, 1)
        bg.inputs[1].default_value = 1.0
    sun = bpy.data.lights.new('SunP', 'SUN')
    sun.energy = 3.0
    so = bpy.data.objects.new('SunP', sun)
    sc.collection.objects.link(so)
    so.rotation_euler = (math.radians(52), 0, math.radians(30))
    bpy.ops.mesh.primitive_plane_add(size=12, location=(0, 0, 0))
    ground = bpy.context.active_object
    gm = bpy.data.materials.new('ground')
    gm.use_nodes = True
    gb = next(n for n in gm.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
    socket(gb, 'Base Color').default_value = (0.32, 0.34, 0.36, 1)
    ground.data.materials.append(gm)
    cam_data = bpy.data.cameras.new('CamP')
    cam_data.lens = 50
    cam = bpy.data.objects.new('CamP', cam_data)
    sc.collection.objects.link(cam)
    sc.camera = cam
    sc.render.engine = 'BLENDER_EEVEE'
    sc.render.resolution_x = 540
    sc.render.resolution_y = 720
    sc.view_settings.view_transform = 'Standard'
    def shoot(name, eye, target):
        cam.location = eye
        cam.rotation_euler = (Vector(target) - Vector(eye)).to_track_quat('-Z', 'Y').to_euler()
        sc.render.filepath = os.path.join(HERE, 'pose_' + name + '.png')
        bpy.ops.render.render(write_still=True)
        rendered.append(sc.render.filepath)
    poses = [('Idle', 15), ('Running_A', 6), ('Running_A', 18), ('1H_Melee_Attack_Slice_Diagonal', 12),
             ('1H_Melee_Attack_Chop', 22), ('Dodge_Forward', 6), ('Death_A', 22), ('2H_Melee_Idle', 15), ('Blocking', 15)]
    eye = (1.9, -3.6, 1.5)
    for aname, frame in poses:
        act = bpy.data.actions.get('Rig|' + aname)
        if act is None:
            log('missing action ' + aname)
            continue
        apply_pose(act, frame)
        shoot('%s_%02d' % (aname, frame), eye, (0, 0, 0.9))
    act = bpy.data.actions.get('Rig|Idle')
    if act is not None:
        apply_pose(act, 15)
        shoot('Idle_back', (-1.9, 3.6, 1.5), (0, 0, 0.9))
        shoot('Idle_face', (0.25, -1.3, 1.62), (0, 0, 1.55))

print('__RESULT__' + json.dumps(dict(
    body=BODY_PATH, staff=STAFF_PATH, palette=PALETTE_PATH,
    body_tris=manifest['body_tris'], staff_tris=manifest['staff_tris'],
    k=K_SCALE, hips_z=J['hips'].z, height=manifest['body_max_z'] - manifest['body_min_z'],
    rendered=rendered, seconds=round(time.time() - t0, 1)), ensure_ascii=False))
