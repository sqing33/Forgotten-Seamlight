# -*- coding: utf-8 -*-
# QueZhen 首领程序化模型（WP-12b）。Blender 5.2.2 LTS: blender -b --factory-startup --python build_boss_queqhen.py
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

    pigment = make_mat('QueZhen_Pigment')
    seam = make_mat('QueZhen_Seam')

    parts = {}
    parts['Frame_Shell'] = add_obj('Frame_Shell', 'cube', (0,0,1.6), (1.3,0.5,2.2), pigment, seam)
    parts['Frame_Hole'] = add_obj('Frame_Hole', 'cube', (0,-0.3,1.65), (0.55,0.2,0.8), pigment)
    parts['Frame_Edge_L'] = add_obj('Frame_Edge_L', 'cube', (-0.95,0,1.5), (0.15,0.3,2.5), pigment)
    parts['Frame_Edge_R'] = add_obj('Frame_Edge_R', 'cube', (0.95,0,1.5), (0.15,0.3,2.5), pigment)
    parts['Frame_Edge_Top'] = add_obj('Frame_Edge_Top', 'cube', (0,0,2.7), (1.6,0.3,0.2), pigment)
    parts['Frame_Edge_Bottom'] = add_obj('Frame_Edge_Bottom', 'cube', (0,0,0.5), (1.6,0.3,0.2), pigment)
    parts['Frame_Eye'] = add_obj('Frame_Eye', 'sphere', (0,-0.42,2.2), (0.15,0.08,0.15), pigment, seam)
    parts['Frame_Crest'] = add_obj('Frame_Crest', 'torus', (0,0,3.0), (0.7,0.7,0.7), seam)
    parts['Frame_Chunk_A'] = add_obj('Frame_Chunk_A', 'cube', (1.25,0,0.9), (0.3,0.25,0.6), pigment)
    parts['Waist'] = add_obj('Waist', 'cylinder', (0,0,1.1), (0.8,0.8,0.12), pigment)

    def key_rot(obj, f, rx=0.0, ry=0.0, rz=0.0):
        obj.rotation_mode = 'XYZ'
        obj.rotation_euler = (math.radians(rx), math.radians(ry), math.radians(rz))
        obj.keyframe_insert(data_path='rotation_euler', frame=f)
    def key_scale(obj, f, s):
        obj.scale = s
        obj.keyframe_insert(data_path='scale', frame=f)

    # 90 帧单段动作：BossVisual.Pose 按 1..42 一阶段 / 55..90 二阶段取样。
    for f in (1, 42, 90):
        key_rot(parts['Frame_Chunk_A'], f, 0, 0, 0)
    for f, ang in ((19, 60), (26, -20), (28, -25), (42, 0)):
        key_rot(parts['Frame_Chunk_A'], f, 0, ang, 0)
    for f, ang in ((55, 0), (64, 90), (74, -30), (76, -35), (90, 0)):
        key_rot(parts['Frame_Chunk_A'], f, 0, ang, 0)

    for f in (1, 42, 55, 90):
        key_scale(parts['Frame_Crest'], f, (0.15, 0.15, 0.15))
    for f, s in ((64, 1.0), (74, 1.0), (76, 1.1), (90, 1.0)):
        key_scale(parts['Frame_Crest'], f, (s, s, s))

    bpy.ops.object.armature_add(enter_editmode=True, location=(0, 0, 0))
    arm = bpy.context.object
    arm.name = 'Rig'
    arm.data.edit_bones[0].name = 'Root'
    arm.data.edit_bones[0].tail = (0, 0, 0.5)
    bpy.ops.object.mode_set(mode='OBJECT')
    bpy.ops.object.select_all(action='SELECT')
    out = os.path.join(OUT, 'QueZhen.fbx')
    bpy.ops.export_scene.fbx(filepath=out, use_selection=True, object_types={'MESH','EMPTY','ARMATURE'}, bake_anim=True,
                             bake_anim_use_all_bones=True, bake_anim_use_nla_strips=False, bake_anim_use_all_actions=False,
                             add_leaf_bones=False, apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y')
    print('exported', out)

build()
