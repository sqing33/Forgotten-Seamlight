# -*- coding: utf-8 -*-
# DieQiao 首领程序化模型（WP-12b）。Blender 5.2.2 LTS: blender -b --factory-startup --python build_boss_dieqiao.py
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

    pigment = make_mat('DieQiao_Pigment')
    seam = make_mat('DieQiao_Seam')

    parts = {}
    parts['Bridge_Deck'] = add_obj('Bridge_Deck', 'cube', (0,0,1.55), (1.5,0.6,1.0), pigment, seam)
    parts['Bridge_Arch'] = add_obj('Bridge_Arch', 'torus', (0,0,1.1), (0.85,0.85,0.6), pigment)
    parts['Bridge_Pier_L'] = add_obj('Bridge_Pier_L', 'cylinder', (-0.75,0,0.7), (0.18,0.18,1.4), pigment)
    parts['Bridge_Pier_R'] = add_obj('Bridge_Pier_R', 'cylinder', (0.75,0,0.7), (0.18,0.18,1.4), pigment)
    parts['Bridge_Pier_M'] = add_obj('Bridge_Pier_M', 'cylinder', (0,0,0.7), (0.18,0.18,1.4), pigment)
    parts['Bridge_Rail'] = add_obj('Bridge_Rail', 'cube', (0,0,2.1), (1.2,0.12,0.2), pigment)
    parts['Bridge_Upper'] = add_obj('Bridge_Upper', 'cube', (0,0,2.6), (0.9,0.5,0.3), pigment)
    parts['Bridge_Lower'] = add_obj('Bridge_Lower', 'cube', (0,0,0.45), (1.0,0.5,0.3), pigment)
    parts['Bridge_Lamp'] = add_obj('Bridge_Lamp', 'sphere', (0,0,2.95), (0.18,0.18,0.18), seam)
    parts['Bridge_Crest'] = add_obj('Bridge_Crest', 'torus', (0,0,3.1), (0.6,0.6,0.6), seam)
    parts['Waist'] = add_obj('Waist', 'cylinder', (0,0,1.2), (0.8,0.8,0.12), pigment)

    def key_rot(obj, f, rx=0.0, ry=0.0, rz=0.0):
        obj.rotation_mode = 'XYZ'
        obj.rotation_euler = (math.radians(rx), math.radians(ry), math.radians(rz))
        obj.keyframe_insert(data_path='rotation_euler', frame=f)
    def key_scale(obj, f, s):
        obj.scale = s
        obj.keyframe_insert(data_path='scale', frame=f)

    # 90 帧单段动作：BossVisual.Pose 按 1..42 一阶段 / 55..90 二阶段取样。
    for f in (1, 42, 90):
        key_rot(parts['Bridge_Rail'], f, 0, 0, 0)
    for f, ang in ((19, 60), (26, -20), (28, -25), (42, 0)):
        key_rot(parts['Bridge_Rail'], f, 0, ang, 0)
    for f, ang in ((55, 0), (64, 90), (74, -30), (76, -35), (90, 0)):
        key_rot(parts['Bridge_Rail'], f, 0, ang, 0)

    for f in (1, 42, 55, 90):
        key_scale(parts['Bridge_Crest'], f, (0.15, 0.15, 0.15))
    for f, s in ((64, 1.0), (74, 1.0), (76, 1.1), (90, 1.0)):
        key_scale(parts['Bridge_Crest'], f, (s, s, s))

    bpy.ops.object.armature_add(enter_editmode=True, location=(0, 0, 0))
    arm = bpy.context.object
    arm.name = 'Rig'
    arm.data.edit_bones[0].name = 'Root'
    arm.data.edit_bones[0].tail = (0, 0, 0.5)
    bpy.ops.object.mode_set(mode='OBJECT')
    bpy.ops.object.select_all(action='SELECT')
    out = os.path.join(OUT, 'DieQiao.fbx')
    bpy.ops.export_scene.fbx(filepath=out, use_selection=True, object_types={'MESH','EMPTY','ARMATURE'}, bake_anim=True,
                             bake_anim_use_all_bones=True, bake_anim_use_nla_strips=False, bake_anim_use_all_actions=False,
                             add_leaf_bones=False, apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y')
    print('exported', out)

build()
