# -*- coding: utf-8 -*-
# JianYing 首领程序化模型（WP-12b）。Blender 5.2.2 LTS: blender -b --factory-startup --python build_boss_jianying.py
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

    pigment = make_mat('JianYing_Pigment')
    seam = make_mat('JianYing_Seam')

    parts = {}
    parts['Shade_Body'] = add_obj('Shade_Body', 'cube', (0,0,1.5), (1.0,0.45,2.7), pigment, seam)
    parts['Shade_Head'] = add_obj('Shade_Head', 'sphere', (0,-0.25,2.35), (0.35,0.3,0.35), pigment, seam)
    parts['Shade_Arm_L'] = add_obj('Shade_Arm_L', 'cylinder', (-0.7,0,1.5), (0.09,0.09,1.8), pigment)
    parts['Shade_Arm_R'] = add_obj('Shade_Arm_R', 'cylinder', (0.7,0,1.5), (0.09,0.09,1.8), pigment)
    parts['Blade_Short'] = add_obj('Blade_Short', 'cone', (-0.7,-0.1,0.55), (0.14,0.14,0.6), seam)
    parts['Blade_Long'] = add_obj('Blade_Long', 'cone', (0.7,-0.1,0.45), (0.16,0.16,0.8), seam)
    parts['Shade_Wing_L'] = add_obj('Shade_Wing_L', 'cube', (-0.85,0.05,2.0), (0.25,0.2,1.2), pigment)
    parts['Shade_Wing_R'] = add_obj('Shade_Wing_R', 'cube', (0.85,0.05,2.0), (0.25,0.2,1.2), pigment)
    parts['Shade_Crest'] = add_obj('Shade_Crest', 'torus', (0,0,2.75), (0.65,0.65,0.65), seam)
    parts['Waist'] = add_obj('Waist', 'cylinder', (0,0,1.1), (0.7,0.7,0.12), pigment)

    def key_rot(obj, f, rx=0.0, ry=0.0, rz=0.0):
        obj.rotation_mode = 'XYZ'
        obj.rotation_euler = (math.radians(rx), math.radians(ry), math.radians(rz))
        obj.keyframe_insert(data_path='rotation_euler', frame=f)
    def key_scale(obj, f, s):
        obj.scale = s
        obj.keyframe_insert(data_path='scale', frame=f)

    # 90 帧单段动作：BossVisual.Pose 按 1..42 一阶段 / 55..90 二阶段取样。
    for f in (1, 42, 90):
        key_rot(parts['Blade_Long'], f, 0, 0, 0)
    for f, ang in ((19, 60), (26, -20), (28, -25), (42, 0)):
        key_rot(parts['Blade_Long'], f, 0, ang, 0)
    for f, ang in ((55, 0), (64, 90), (74, -30), (76, -35), (90, 0)):
        key_rot(parts['Blade_Long'], f, 0, ang, 0)

    for f in (1, 42, 55, 90):
        key_scale(parts['Shade_Crest'], f, (0.15, 0.15, 0.15))
    for f, s in ((64, 1.0), (74, 1.0), (76, 1.1), (90, 1.0)):
        key_scale(parts['Shade_Crest'], f, (s, s, s))

    bpy.ops.object.armature_add(enter_editmode=True, location=(0, 0, 0))
    arm = bpy.context.object
    arm.name = 'Rig'
    arm.data.edit_bones[0].name = 'Root'
    arm.data.edit_bones[0].tail = (0, 0, 0.5)
    bpy.ops.object.mode_set(mode='OBJECT')
    bpy.ops.object.select_all(action='SELECT')
    out = os.path.join(OUT, 'JianYing.fbx')
    bpy.ops.export_scene.fbx(filepath=out, use_selection=True, object_types={'MESH','EMPTY','ARMATURE'}, bake_anim=True,
                             bake_anim_use_all_bones=True, bake_anim_use_nla_strips=False, bake_anim_use_all_actions=False,
                             add_leaf_bones=False, apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y')
    print('exported', out)

build()
