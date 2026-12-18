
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
        # give a few faces the seam material so submesh 1 exists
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

    pigment = make_mat('MuZhong_Pigment')
    seam = make_mat('MuZhong_Seam')

    parts = {}
    # bell body: big tapered bell from z 0.55 to 2.6
    parts['Bell_Body'] = add_obj('Bell_Body', 'cone', (0, 0, 1.55), (0.85, 0.85, 2.1), pigment, seam)
    parts['Bell_Rim'] = add_obj('Bell_Rim', 'cylinder', (0, 0, 0.62), (0.95, 0.95, 0.18), pigment)
    parts['Bell_Crown'] = add_obj('Bell_Crown', 'sphere', (0, 0, 2.72), (0.22, 0.22, 0.22), pigment)
    parts['Bell_Tongue'] = add_obj('Bell_Tongue', 'sphere', (0, 0, 0.45), (0.16, 0.16, 0.3), pigment)
    parts['Bell_Eye'] = add_obj('Bell_Eye', 'sphere', (0, -0.78, 2.0), (0.14, 0.09, 0.14), pigment, seam)
    parts['Crook_Post'] = add_obj('Crook_Post', 'cylinder', (-1.0, 0.2, 1.35), (0.07, 0.07, 2.7), pigment)
    parts['Crook_Hook'] = add_obj('Crook_Hook', 'torus', (-0.75, 0.2, 2.75), (0.28, 0.28, 0.28), pigment)
    parts['Horn_L'] = add_obj('Horn_L', 'sphere', (-0.82, 0, 2.35), (0.28, 0.15, 0.15), pigment)
    parts['Horn_R'] = add_obj('Horn_R', 'sphere', (0.82, 0, 2.35), (0.28, 0.15, 0.15), pigment)
    parts['Ring_Near'] = add_obj('Ring_Near', 'torus', (0, 0, 0.95), (0.98, 0.98, 0.98), seam)
    parts['Ring_Far'] = add_obj('Ring_Far', 'torus', (0, 0, 1.9), (0.98, 0.98, 0.98), seam)
    parts['Waist'] = add_obj('Waist', 'cylinder', (0, 0, 1.45), (0.80, 0.80, 0.12), pigment)

    # --- animation: clip has 90 frames at 30 fps (89/30 s). Same landmarks as BossVisual.Pose samples.
    # helper to key a rotation/scale for an object at frame f
    def key_rot(obj, f, rx=0.0, ry=0.0, rz=0.0):
        obj.rotation_mode = 'XYZ'
        obj.rotation_euler = (math.radians(rx), math.radians(ry), math.radians(rz))
        obj.keyframe_insert(data_path='rotation_euler', frame=f)
    def key_scale(obj, f, s):
        obj.scale = (obj.scale[0], obj.scale[1], obj.scale[2])  # preserve base
        # scale relative handled via absolute: caller passes tuple
        obj.scale = s
        obj.keyframe_insert(data_path='scale', frame=f)

    # We'll animate a few parts to make windup -> attack -> recovery visible.
    # Base (frame1) all zero rotation. Arm part: Bell_Tongue swings. Ring parts small (folded) until phase2.
    for f in (1, 42, 90):
        key_rot(parts['Bell_Tongue'], f, 0, 0, 0)
    for f, ang in ((19, 60), (26, -20), (28, -25), (42, 0)):
        key_rot(parts['Bell_Tongue'], f, 0, ang, 0)
    # phase2 windup 64 -> 74 -> 76 -> 90
    for f, ang in ((55, 0), (64, 90), (74, -30), (76, -35), (90, 0)):
        key_rot(parts['Bell_Tongue'], f, 0, ang, 0)

    for f in (1, 42, 55, 90):
        key_scale(parts['Ring_Near'], f, (0.15, 0.15, 0.15))
        key_scale(parts['Ring_Far'], f, (0.15, 0.15, 0.15))
    for f, s in ((64, 1.0), (74, 1.0), (76, 1.15), (90, 1.0)):
        key_scale(parts['Ring_Near'], f, (s, s, s))
        key_scale(parts['Ring_Far'], f, (s, s, s))

    # --- export FBX
    bpy.ops.object.armature_add(enter_editmode=True, location=(0, 0, 0))
    arm = bpy.context.object
    arm.name = 'Rig'
    arm.data.edit_bones[0].name = 'Root'
    arm.data.edit_bones[0].tail = (0, 0, 0.5)
    bpy.ops.object.mode_set(mode='OBJECT')
    bpy.ops.object.select_all(action='SELECT')
    out = os.path.join(OUT, 'MuZhong.fbx')
    bpy.ops.export_scene.fbx(filepath=out, use_selection=True, object_types={'MESH','EMPTY','ARMATURE'}, bake_anim=True,
                             bake_anim_use_all_bones=True, bake_anim_use_nla_strips=False, bake_anim_use_all_actions=False,
                             add_leaf_bones=False, apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y')
    print('exported', out)

build()
