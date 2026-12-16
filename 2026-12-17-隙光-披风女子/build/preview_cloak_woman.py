import bpy, json, math, os, re, sys
from mathutils import Vector, Quaternion, Matrix

HERE = os.path.dirname(os.path.abspath(__file__))
TASK = os.path.dirname(HERE)
ROOT = os.path.abspath(os.path.join(TASK, '..'))
OUT_DIR = os.path.join(ROOT, 'game', 'Assets', 'Authored', 'Characters', 'CloakWoman')
KNIGHT_FBX = os.path.join(ROOT, 'game', 'Assets', 'Authored', 'Characters', 'KayKitAdventurers', 'Knight.fbx')
argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
TAG = argv[0] if argv else 'pose'

def import_fbx(path):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=path)
    return [o for o in bpy.data.objects if o not in before]

bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
mine = import_fbx(os.path.join(OUT_DIR, 'cloak_woman.fbx'))
rigH = next(o for o in mine if o.type == 'ARMATURE')
body = next(o for o in mine if o.type == 'MESH')
staff = next(o for o in import_fbx(os.path.join(OUT_DIR, 'cloak_woman_staff.fbx')) if o.type == 'MESH')
kn = import_fbx(KNIGHT_FBX)
rigK = next(o for o in kn if o.type == 'ARMATURE')
for o in kn:
    if o is not rigK:
        bpy.data.objects.remove(o, do_unlink=True)

def local_rest(rig):
    out = {}
    for b in rig.data.bones:
        ml = b.matrix_local
        if b.parent:
            pm = b.parent.matrix_local
            out[b.name] = (pm.to_quaternion().inverted() @ ml.to_quaternion(), (pm.inverted() @ ml).to_translation())
        else:
            # 根骨骼没有父骨骼:两套骨架的对象旋转不同(骑士的 Rig 带着 Y 轴向上的换算旋转),所以根骨骼要用世界朝向比。
            out[b.name] = (rig.matrix_world.to_quaternion() @ ml.to_quaternion(), ml.to_translation())
    return out
K = local_rest(rigK)
Hh = local_rest(rigH)
missing = [n for n in K if n not in Hh]
extra = [n for n in Hh if n not in K]
parents_ok = all((rigH.data.bones[n].parent.name if rigH.data.bones[n].parent else None) == (rigK.data.bones[n].parent.name if rigK.data.bones[n].parent else None) for n in K if n in Hh)
body.data.calc_loop_triangles()
groups = sorted(g.name for g in body.vertex_groups)
info = dict(bones=len(Hh), missing=missing, extra=extra, parents_ok=parents_ok, tris=len(body.data.loop_triangles),
            vertices=len(body.data.vertices), vertex_groups=len(groups), staff_tris=len(staff.data.polygons),
            uv_layers=[u.name for u in body.data.uv_layers], materials=[m.name for m in body.data.materials])
print('__INFO__' + json.dumps(info, ensure_ascii=False))

def socket(node, ident):
    for s in node.inputs:
        if s.identifier == ident or s.name == ident:
            return s
    return None

pal = bpy.data.materials.new('preview_palette')
pal.use_nodes = True
bsdf = next(n for n in pal.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
tex = pal.node_tree.nodes.new('ShaderNodeTexImage')
tex.image = bpy.data.images.load(os.path.join(OUT_DIR, 'cloak_woman_palette.png'))
pal.node_tree.links.new(tex.outputs[0], socket(bsdf, 'Base Color'))
socket(bsdf, 'Roughness').default_value = 0.9
for o in (body, staff):
    o.data.materials.clear()
    o.data.materials.append(pal)
# 长杖导出时把坐标轴换算烘进了顶点,导入后物体自带 90° 旋转:先把它还原成世界坐标下的网格,再挂到骨骼上。
staff.data.transform(staff.matrix_world)
staff.matrix_world = Matrix.Identity(4)
staff.parent = rigH
staff.parent_type = 'BONE'
staff.parent_bone = 'handslot.r'
staff.location = (0, -rigH.data.bones['handslot.r'].length, 0)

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

def action_fcurves(a):
    out = []
    for layer in a.layers:
        for strip in layer.strips:
            for cb in strip.channelbags:
                out.extend(cb.fcurves)
    return out

LEG = ((Hh['upperleg.l'][1] - Hh['foot.l'][1]).length) / ((K['upperleg.l'][1] - K['foot.l'][1]).length)
LEG_WORLD = ((rigH.matrix_world @ rigH.data.bones['upperleg.l'].head_local) - (rigH.matrix_world @ rigH.data.bones['foot.l'].head_local)).length / ((rigK.matrix_world @ rigK.data.bones['upperleg.l'].head_local) - (rigK.matrix_world @ rigK.data.bones['foot.l'].head_local)).length
print('__LEG__ local %.4f world %.4f' % (LEG, LEG_WORLD))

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
        data.setdefault(m.group(1), {})[(m.group(2), fc.array_index)] = fc.evaluate(frame)
    for bone, d in data.items():
        if bone not in rigH.pose.bones:
            continue
        pb = rigH.pose.bones[bone]
        if ('rotation_quaternion', 0) in d:
            qk = Quaternion((d[('rotation_quaternion', 0)], d[('rotation_quaternion', 1)], d[('rotation_quaternion', 2)], d[('rotation_quaternion', 3)]))
            pb.rotation_quaternion = Hh[bone][0].inverted() @ (K[bone][0] @ qk)
        if bone == 'hips' and ('location', 0) in d:
            pk = K[bone][1] + K[bone][0] @ Vector((d[('location', 0)], d[('location', 1)], d[('location', 2)]))
            pb.location = Hh[bone][0].inverted() @ (pk * LEG_WORLD - Hh[bone][1])
    bpy.context.view_layer.update()

def shoot(name, eye, target):
    cam.location = eye
    cam.rotation_euler = (Vector(target) - Vector(eye)).to_track_quat('-Z', 'Y').to_euler()
    sc.render.filepath = os.path.join(HERE, '%s_%s.png' % (TAG, name))
    bpy.ops.render.render(write_still=True)
    return sc.render.filepath

poses = [('Idle', 15), ('Running_A', 6), ('Running_A', 18), ('1H_Melee_Attack_Slice_Diagonal', 12),
         ('1H_Melee_Attack_Chop', 22), ('Dodge_Forward', 6), ('Death_A', 22), ('Blocking', 15)]
def find_action(aname):
    # 动作名带导入对象的名前缀;两套骨架同名时骑士的动作会带 .001 后缀,所以按结尾匹配。
    for a in bpy.data.actions:
        if a.name.endswith('|' + aname):
            return a
    return None
rendered = []
for aname, frame in poses:
    act = find_action(aname)
    if act is None:
        print('__MISSING__ ' + aname)
        continue
    apply_pose(act, frame)
    rendered.append(shoot('%s_%02d' % (aname, frame), (1.9, -3.6, 1.5), (0, 0, 0.9)))
act = find_action('Idle')
if act is not None:
    apply_pose(act, 15)
    rendered.append(shoot('Idle_back', (-1.9, 3.6, 1.5), (0, 0, 0.9)))
    rendered.append(shoot('Idle_face', (0.25, -1.3, 1.62), (0, 0, 1.55)))
print('__RESULT__' + json.dumps(dict(rendered=rendered), ensure_ascii=False))
