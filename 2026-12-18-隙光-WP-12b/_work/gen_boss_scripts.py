
# -*- coding: utf-8 -*-
# 生成本仓库 Blender 5.2.2 LTS 用的六位 WP-12b 新首领构建脚本（程序化自建，无外部素材）。

TEMPLATE = r'''# -*- coding: utf-8 -*-
# {model} 首领程序化模型（WP-12b）。Blender 5.2.2 LTS: blender -b --factory-startup --python {script}
import bpy, math, os

OUT = os.path.join(os.getcwd(), 'game', 'Assets', 'Authored', 'Resources', 'Bosses')

def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)

def make_mat(name):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    bsdf = m.node_tree.nodes.get('Principled BSDF')
    if bsdf:
        bsdf.inputs['Base Color'].default_value = (1,1,1,1)
    return m

def add_obj(name, kind, loc, scale, mat1, mat2=None):
    if kind == 'sphere':
        bpy.ops.mesh.primitive_uv_sphere_add(segments=24, ring_count=12, radius=1.0, location=loc)
    elif kind == 'cube':
        bpy.ops.mesh.primitive_cube_add(size=1.0, location=loc)
    elif kind == 'cylinder':
        bpy.ops.mesh.primitive_cylinder_add(vertices=24, radius=1.0, depth=1.0, location=loc)
    elif kind == 'cone':
        bpy.ops.mesh.primitive_cone_add(vertices=24, radius1=1.0, radius2=0.15, depth=1.0, location=loc)
    elif kind == 'torus':
        bpy.ops.mesh.primitive_torus_add(major_radius=1.0, minor_radius=0.15, major_segments=24, minor_segments=8, location=loc)
    obj = bpy.context.object
    obj.name = name
    obj.data.name = name + '_mesh'
    obj.scale = scale
    obj.data.materials.append(mat1)
    if mat2 is not None:
        obj.data.materials.append(mat2)
        for i, p in enumerate(obj.data.polygons):
            if i % 5 == 0:
                p.material_index = 1
    return obj

def build():
    reset()
    sc = bpy.context.scene
    sc.frame_start = 1
    sc.frame_end = 90
    sc.render.fps = 30

    pigment = make_mat('{model}_Pigment')
    seam = make_mat('{model}_Seam')

    parts = {{}}
{parts_code}

    def key_rot(obj, f, rx=0.0, ry=0.0, rz=0.0):
        obj.rotation_mode = 'XYZ'
        obj.rotation_euler = (math.radians(rx), math.radians(ry), math.radians(rz))
        obj.keyframe_insert(data_path='rotation_euler', frame=f)
    def key_scale(obj, f, s):
        obj.scale = s
        obj.keyframe_insert(data_path='scale', frame=f)

    # 90 帧单段动作：BossVisual.Pose 按 1..42 一阶段 / 55..90 二阶段取样。
    for f in (1, 42, 90):
        key_rot(parts['{swing}'], f, 0, 0, 0)
    for f, ang in ((19, 60), (26, -20), (28, -25), (42, 0)):
        key_rot(parts['{swing}'], f, 0, ang, 0)
    for f, ang in ((55, 0), (64, 90), (74, -30), (76, -35), (90, 0)):
        key_rot(parts['{swing}'], f, 0, ang, 0)

    for f in (1, 42, 55, 90):
        key_scale(parts['{crest}'], f, (0.15, 0.15, 0.15))
    for f, s in ((64, 1.0), (74, 1.0), (76, 1.1), (90, 1.0)):
        key_scale(parts['{crest}'], f, (s, s, s))

    bpy.ops.object.armature_add(enter_editmode=True, location=(0, 0, 0))
    arm = bpy.context.object
    arm.name = 'Rig'
    arm.data.edit_bones[0].name = 'Root'
    arm.data.edit_bones[0].tail = (0, 0, 0.5)
    bpy.ops.object.mode_set(mode='OBJECT')
    bpy.ops.object.select_all(action='SELECT')
    out = os.path.join(OUT, '{model}.fbx')
    bpy.ops.export_scene.fbx(filepath=out, use_selection=True, object_types={{'MESH','EMPTY','ARMATURE'}}, bake_anim=True,
                             bake_anim_use_all_bones=True, bake_anim_use_nla_strips=False, bake_anim_use_all_actions=False,
                             add_leaf_bones=False, apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y')
    print('exported', out)

build()
'''

specs = {
 'ZheCheng': dict(script='build_boss_zhecheng.py', swing='City_Gate', crest='Fold_Crest', parts=[
   ("City_Core",'cube',(0,0,1.55),(1.2,1.0,2.9),'two'),
   ("City_Wall_A",'cube',(-0.8,0,1.2),(0.3,0.5,2.0),'p'),
   ("City_Wall_B",'cube',(0.8,0,1.2),(0.3,0.5,2.0),'p'),
   ("City_Gate",'cube',(0,-0.75,1.3),(0.9,0.2,2.2),'p'),
   ("City_Roof",'cone',(0,0,2.75),(0.7,0.7,0.6),'p'),
   ("Tower_L",'cylinder',(-0.95,0.1,1.5),(0.22,0.22,2.6),'p'),
   ("Tower_R",'cylinder',(0.95,0.1,1.5),(0.22,0.22,2.6),'p'),
   ("Tower_Top",'cone',(-0.95,0.1,2.9),(0.3,0.3,0.5),'p'),
   ("Banner_L",'cube',(-1.25,0,1.9),(0.16,0.1,0.9),'p'),
   ("Banner_R",'cube',(1.25,0,1.9),(0.16,0.1,0.9),'p'),
   ("Fold_Crest",'torus',(0,0,2.85),(0.75,0.75,0.75),'s'),
   ("Waist",'cylinder',(0,0,1.0),(0.8,0.8,0.12),'p'),
 ]),
 'JianYing': dict(script='build_boss_jianying.py', swing='Blade_Long', crest='Shade_Crest', parts=[
   ("Shade_Body",'cube',(0,0,1.5),(1.0,0.45,2.7),'two'),
   ("Shade_Head",'sphere',(0,-0.25,2.35),(0.35,0.3,0.35),'two'),
   ("Shade_Arm_L",'cylinder',(-0.7,0,1.5),(0.09,0.09,1.8),'p'),
   ("Shade_Arm_R",'cylinder',(0.7,0,1.5),(0.09,0.09,1.8),'p'),
   ("Blade_Short",'cone',(-0.7,-0.1,0.55),(0.14,0.14,0.6),'s'),
   ("Blade_Long",'cone',(0.7,-0.1,0.45),(0.16,0.16,0.8),'s'),
   ("Shade_Wing_L",'cube',(-0.85,0.05,2.0),(0.25,0.2,1.2),'p'),
   ("Shade_Wing_R",'cube',(0.85,0.05,2.0),(0.25,0.2,1.2),'p'),
   ("Shade_Crest",'torus',(0,0,2.75),(0.65,0.65,0.65),'s'),
   ("Waist",'cylinder',(0,0,1.1),(0.7,0.7,0.12),'p'),
 ]),
 'DieQiao': dict(script='build_boss_dieqiao.py', swing='Bridge_Rail', crest='Bridge_Crest', parts=[
   ("Bridge_Deck",'cube',(0,0,1.55),(1.5,0.6,1.0),'two'),
   ("Bridge_Arch",'torus',(0,0,1.1),(0.85,0.85,0.6),'p'),
   ("Bridge_Pier_L",'cylinder',(-0.75,0,0.7),(0.18,0.18,1.4),'p'),
   ("Bridge_Pier_R",'cylinder',(0.75,0,0.7),(0.18,0.18,1.4),'p'),
   ("Bridge_Pier_M",'cylinder',(0,0,0.7),(0.18,0.18,1.4),'p'),
   ("Bridge_Rail",'cube',(0,0,2.1),(1.2,0.12,0.2),'p'),
   ("Bridge_Upper",'cube',(0,0,2.6),(0.9,0.5,0.3),'p'),
   ("Bridge_Lower",'cube',(0,0,0.45),(1.0,0.5,0.3),'p'),
   ("Bridge_Lamp",'sphere',(0,0,2.95),(0.18,0.18,0.18),'s'),
   ("Bridge_Crest",'torus',(0,0,3.1),(0.6,0.6,0.6),'s'),
   ("Waist",'cylinder',(0,0,1.2),(0.8,0.8,0.12),'p'),
 ]),
 'ZhiYuan': dict(script='build_boss_zhiyuan.py', swing='Kite_Tail_A', crest='Kite_Crest', parts=[
   ("Kite_Body",'cube',(0,0,1.7),(1.0,0.4,2.2),'two'),
   ("Kite_Wing_L",'cone',(-0.9,0,2.0),(0.55,0.3,0.9),'p'),
   ("Kite_Wing_R",'cone',(0.9,0,2.0),(0.55,0.3,0.9),'p'),
   ("Kite_Tail_A",'cylinder',(0,0,0.8),(0.08,0.08,1.0),'p'),
   ("Kite_Tail_B",'cone',(0,0,0.2),(0.25,0.25,0.45),'p'),
   ("Kite_String",'cylinder',(0.8,0.2,1.5),(0.03,0.03,2.4),'p'),
   ("Kite_Spool",'cylinder',(0.8,0.2,0.5),(0.18,0.18,0.3),'p'),
   ("Kite_Eye",'sphere',(0,-0.35,2.35),(0.14,0.09,0.14),'two'),
   ("Kite_Crest",'torus',(0,0,2.85),(0.6,0.6,0.6),'s'),
   ("Kite_Beak",'cone',(0,-0.45,2.1),(0.12,0.12,0.35),'p'),
   ("Waist",'cylinder',(0,0,1.1),(0.7,0.7,0.12),'p'),
 ]),
 'DuanGe': dict(script='build_boss_duange.py', swing='Grid_Bar_H', crest='Grid_Crest', parts=[
   ("Grid_Core",'cube',(0,0,1.75),(1.2,0.55,2.6),'two'),
   ("Grid_Bar_H",'cube',(0,0,1.8),(1.5,0.18,0.2),'p'),
   ("Grid_Bar_V",'cube',(0,0,1.8),(0.2,0.18,1.8),'p'),
   ("Grid_Frame_L",'cube',(-1.05,0,1.5),(0.16,0.35,2.4),'p'),
   ("Grid_Frame_R",'cube',(1.05,0,1.5),(0.16,0.35,2.4),'p'),
   ("Grid_Break_Top",'cube',(0.35,0,2.85),(0.5,0.3,0.3),'p'),
   ("Grid_Break_Bottom",'cube',(-0.35,0,0.55),(0.5,0.3,0.3),'p'),
   ("Grid_Eye",'sphere',(0,-0.4,2.35),(0.16,0.1,0.16),'two'),
   ("Grid_Crest",'torus',(0,0,3.05),(0.75,0.75,0.75),'s'),
   ("Grid_Nail",'cone',(0,0,3.3),(0.16,0.16,0.5),'s'),
   ("Grid_Shard_A",'cube',(1.3,0,0.6),(0.22,0.22,0.5),'p'),
   ("Waist",'cylinder',(0,0,1.15),(0.8,0.8,0.12),'p'),
 ]),
 'QueZhen': dict(script='build_boss_queqhen.py', swing='Frame_Chunk_A', crest='Frame_Crest', parts=[
   ("Frame_Shell",'cube',(0,0,1.6),(1.3,0.5,2.2),'two'),
   ("Frame_Hole",'cube',(0,-0.3,1.65),(0.55,0.2,0.8),'p'),
   ("Frame_Edge_L",'cube',(-0.95,0,1.5),(0.15,0.3,2.5),'p'),
   ("Frame_Edge_R",'cube',(0.95,0,1.5),(0.15,0.3,2.5),'p'),
   ("Frame_Edge_Top",'cube',(0,0,2.7),(1.6,0.3,0.2),'p'),
   ("Frame_Edge_Bottom",'cube',(0,0,0.5),(1.6,0.3,0.2),'p'),
   ("Frame_Eye",'sphere',(0,-0.42,2.2),(0.15,0.08,0.15),'two'),
   ("Frame_Crest",'torus',(0,0,3.0),(0.7,0.7,0.7),'s'),
   ("Frame_Chunk_A",'cube',(1.25,0,0.9),(0.3,0.25,0.6),'p'),
   ("Waist",'cylinder',(0,0,1.1),(0.8,0.8,0.12),'p'),
 ]),
}

for model, s in specs.items():
    lines = []
    for (nm, kind, loc, scale, mat) in s['parts']:
        mat1, mat2 = ('pigment', None)
        if mat == 'two':
            mat1, mat2 = 'pigment', 'seam'
        elif mat == 's':
            mat1 = 'seam'
        call = "    parts['%s'] = add_obj('%s', '%s', %s, %s, %s%s)" % (
            nm, nm, kind, repr(loc).replace(' ', ''), repr(scale).replace(' ', ''), mat1,
            (', ' + mat2) if mat2 else '')
        lines.append(call)
    text = TEMPLATE.format(model=model, script=s['script'], swing=s['swing'], crest=s['crest'], parts_code='\n'.join(lines))
    open('2026-12-18-隙光-WP-12b/_work/' + s['script'], 'w', encoding='utf-8').write(text)
    print('wrote', s['script'])
