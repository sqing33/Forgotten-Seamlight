"""Toon review renders + reference comparisons.

Run standalone:  blender -b --python src/render.py -- [--views a,b,c]
(opens out/cloak_woman.blend), or call render_all() from build.py.
Nothing done here is saved back into the .blend.
"""
import math
import os
import sys

import bpy
import numpy as np
from mathutils import Vector

sys.dont_write_bytecode = True

HERE = os.path.dirname(os.path.abspath(__file__))
if HERE not in sys.path:
    sys.path.insert(0, HERE)

import palette  # noqa: E402

ROOT = os.path.dirname(HERE)
OUT = os.path.join(ROOT, "out")
ROUND = "round3"                      # review round; each round keeps its own folder for before/after
RENDERS = os.path.join(ROOT, "renders", ROUND)
REF = os.path.join(ROOT, "reference", "turnaround.jpg")

BG_HEX = "#EEEDE8"
CAST_SHADOWS = False   # plain N.L banding reads cleaner than EEVEE shadow maps through a hard ramp
KEY_LIGHT = (-0.50, 0.50, 0.70)       # towards the light, in camera space: upper left, well to the side
LINE_RGB = palette.hex_to_linear("#2E1C10")

# ---- reference geometry (pixels in turnaround.jpg) ---------------------------
REF_PX_PER_M = 415.0          # 1.68 m figure spans y 158..855
REF_GROUND_Y = 855.0
REF_CROP_Y = (120.0, 890.0)   # crop rows used for the comparison
REF_CENTER_X = {"front": 286.0, "side": 788.0, "back": 1258.0}
ORTHO_RES = (768, 1024)
ORTHO_H_M = (REF_CROP_Y[1] - REF_CROP_Y[0]) / REF_PX_PER_M        # metres covered vertically
ORTHO_ZC = (REF_GROUND_Y - (REF_CROP_Y[0] + REF_CROP_Y[1]) / 2) / REF_PX_PER_M


# ---- scene setup -----------------------------------------------------------------
def _toon_material(mat):
    hx, _r, _m, emit = palette.PALETTE.get(mat.name, ("#808080", 0, 0, 0))
    col = palette.hex_to_linear(hx)
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    em = nt.nodes.new("ShaderNodeEmission")
    nt.links.new(em.outputs[0], out.inputs["Surface"])
    diff = nt.nodes.new("ShaderNodeBsdfDiffuse")
    diff.inputs["Color"].default_value = (1, 1, 1, 1)
    s2r = nt.nodes.new("ShaderNodeShaderToRGB")
    ramp = nt.nodes.new("ShaderNodeValToRGB")
    ramp.color_ramp.interpolation = "CONSTANT"
    e = ramp.color_ramp.elements
    e[0].position = 0.0
    e[0].color = (0.56, 0.52, 0.55, 1) if emit == 0 else (0.90, 0.66, 0.40, 1)
    e[1].position = 0.22 if emit == 0 else 0.45
    e[1].color = (1, 1, 1, 1) if emit == 0 else (1.12, 1.08, 1.0, 1)
    mul = nt.nodes.new("ShaderNodeVectorMath")
    mul.operation = "MULTIPLY"
    mul.inputs[1].default_value = col
    nt.links.new(diff.outputs[0], s2r.inputs[0])
    nt.links.new(s2r.outputs["Color"], ramp.inputs["Fac"])
    nt.links.new(ramp.outputs["Color"], mul.inputs[0])
    nt.links.new(mul.outputs["Vector"], em.inputs["Color"])
    back = palette.TWO_SIDED.get(mat.name)
    if back:
        # single-layer cloth: the back side shows the lining colour
        geo = nt.nodes.new("ShaderNodeNewGeometry")
        mix = nt.nodes.new("ShaderNodeMix")
        mix.data_type = "VECTOR"           # sockets by index: 0 factor, 4/5 vector A/B, output 1
        mix.inputs[4].default_value = col
        mix.inputs[5].default_value = palette.hex_to_linear(palette.PALETTE[back][0])
        nt.links.new(geo.outputs["Backfacing"], mix.inputs[0])
        nt.links.new(mix.outputs[1], mul.inputs[1])
    mat.use_backface_culling = not back


def _flat_material(name, hexcol, cull=True):
    mat = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    em = nt.nodes.new("ShaderNodeEmission")
    em.inputs["Color"].default_value = (*palette.hex_to_linear(hexcol), 1)
    nt.links.new(em.outputs[0], out.inputs["Surface"])
    mat.use_backface_culling = cull
    return mat


def _glow_material():
    mat = bpy.data.materials.get("R_Glow") or bpy.data.materials.new("R_Glow")
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    mix = nt.nodes.new("ShaderNodeMixShader")
    tr = nt.nodes.new("ShaderNodeBsdfTransparent")
    em = nt.nodes.new("ShaderNodeEmission")
    em.inputs["Color"].default_value = (*palette.hex_to_linear("#FFD979"), 1)
    em.inputs["Strength"].default_value = 1.0
    tc = nt.nodes.new("ShaderNodeTexCoord")
    gr = nt.nodes.new("ShaderNodeTexGradient")
    gr.gradient_type = "SPHERICAL"
    pw = nt.nodes.new("ShaderNodeMath")
    pw.operation = "POWER"
    pw.inputs[1].default_value = 1.6
    sc = nt.nodes.new("ShaderNodeMath")
    sc.operation = "MULTIPLY"
    sc.inputs[1].default_value = 0.75
    nt.links.new(tc.outputs["Object"], gr.inputs["Vector"])
    nt.links.new(gr.outputs["Fac"], pw.inputs[0])
    nt.links.new(pw.outputs[0], sc.inputs[0])
    nt.links.new(sc.outputs[0], mix.inputs["Fac"])
    nt.links.new(tr.outputs[0], mix.inputs[1])
    nt.links.new(em.outputs[0], mix.inputs[2])
    nt.links.new(mix.outputs[0], out.inputs["Surface"])
    mat.surface_render_method = "BLENDED"
    mat.use_backface_culling = False
    return mat


def setup(scene):
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGB"
    scene.render.image_settings.compression = 90
    scene.render.film_transparent = False
    scene.render.resolution_percentage = 100
    try:
        scene.view_settings.view_transform = "Standard"
        scene.view_settings.look = "None"
    except Exception as ex:  # pragma: no cover
        print("WARN view transform:", ex)
    scene.eevee.taa_render_samples = 24
    # world: flat paper colour for the camera, no light contribution
    world = bpy.data.worlds.new("R_World")
    if world.node_tree is None:
        world.use_nodes = True
    nt = world.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputWorld")
    mix = nt.nodes.new("ShaderNodeMixShader")
    lp = nt.nodes.new("ShaderNodeLightPath")
    b0 = nt.nodes.new("ShaderNodeBackground")
    b0.inputs["Color"].default_value = (0, 0, 0, 1)
    b1 = nt.nodes.new("ShaderNodeBackground")
    b1.inputs["Color"].default_value = (*palette.hex_to_linear(BG_HEX), 1)
    nt.links.new(lp.outputs["Is Camera Ray"], mix.inputs["Fac"])
    nt.links.new(b0.outputs[0], mix.inputs[1])
    nt.links.new(b1.outputs[0], mix.inputs[2])
    nt.links.new(mix.outputs[0], out.inputs["Surface"])
    scene.world = world

    for mat in bpy.data.materials:
        if mat.name.startswith("CW_"):
            _toon_material(mat)

    sun_data = bpy.data.lights.new("R_Sun", "SUN")
    sun_data.energy = math.pi
    sun_data.angle = math.radians(0.5)
    sun_data.shadow_filter_radius = 0.0
    sun_data.shadow_maximum_resolution = 0.0004
    sun_data.use_shadow_jitter = False
    sun_data.use_shadow = CAST_SHADOWS
    sun = bpy.data.objects.new("R_Sun", sun_data)
    scene.collection.objects.link(sun)
    cam_data = bpy.data.cameras.new("R_Cam")
    cam = bpy.data.objects.new("R_Cam", cam_data)
    scene.collection.objects.link(cam)
    scene.camera = cam

    # outline
    scene.render.use_freestyle = True
    scene.render.line_thickness_mode = "ABSOLUTE"
    scene.render.line_thickness = 1.6
    vl = scene.view_layers[0]
    vl.use_freestyle = True
    fs = vl.freestyle_settings
    fs.crease_angle = math.radians(120)
    for ls in list(fs.linesets):
        fs.linesets.remove(ls)
    nol = bpy.data.collections.new("R_NoLines")
    scene.collection.children.link(nol)
    noc = bpy.data.collections.new("R_NoCrease")
    scene.collection.children.link(noc)
    body = bpy.data.objects.get("Body")
    if body:
        noc.objects.link(body)             # skin gets contour lines only, no crease lines
    for name, crease, coll in (("outline", False, nol), ("crease", True, noc)):
        ls = fs.linesets.new(name)
        ls.select_silhouette = not crease
        ls.select_border = not crease
        ls.select_material_boundary = not crease
        ls.select_crease = crease
        ls.select_external_contour = False
        ls.select_contour = False
        ls.linestyle.color = LINE_RGB
        ls.linestyle.thickness = 1.6
        ls.select_by_collection = True
        ls.collection = coll
        ls.collection_negation = "EXCLUSIVE"
        ls.select_by_face_marks = True     # marked faces (eyes, brows, lips) carry no outline
        ls.face_mark_negation = "EXCLUSIVE"
        ls.face_mark_condition = "ONE"
    return cam, sun, nol


def aim(cam, loc, target, up="Y"):
    loc, target = Vector(loc), Vector(target)
    cam.location = loc
    cam.rotation_euler = (target - loc).to_track_quat("-Z", up).to_euler()


def aim_sun(sun, cam, l_cam=KEY_LIGHT):
    bpy.context.view_layer.update()
    l_world = cam.matrix_world.to_3x3() @ Vector(l_cam).normalized()
    sun.rotation_euler = l_world.to_track_quat("Z", "Y").to_euler()


# ---- image helpers ----------------------------------------------------------------
def load_px(path):
    img = bpy.data.images.load(path, check_existing=False)
    w, h = img.size
    arr = np.empty(w * h * 4, dtype=np.float32)
    img.pixels.foreach_get(arr)
    bpy.data.images.remove(img)
    return arr.reshape(h, w, 4)[::-1, :, :3].copy()   # top-down rows, RGB


def save_px(arr, path):
    h, w, _ = arr.shape
    rgba = np.ones((h, w, 4), dtype=np.float32)
    rgba[:, :, :3] = arr
    img = bpy.data.images.new("_out", w, h, alpha=False)
    img.pixels.foreach_set(rgba[::-1].ravel())
    img.filepath_raw = path
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)


def sample_bilinear(src, xs, ys, fill):
    """src[h,w,3]; xs, ys float pixel coords (2D arrays). Out-of-range -> fill."""
    h, w, _ = src.shape
    x0 = np.floor(xs).astype(int)
    y0 = np.floor(ys).astype(int)
    fx = (xs - x0)[..., None]
    fy = (ys - y0)[..., None]
    valid = (x0 >= 0) & (x0 < w - 1) & (y0 >= 0) & (y0 < h - 1)
    x0c = np.clip(x0, 0, w - 2)
    y0c = np.clip(y0, 0, h - 2)
    a = src[y0c, x0c]
    b = src[y0c, x0c + 1]
    c = src[y0c + 1, x0c]
    d = src[y0c + 1, x0c + 1]
    out = (a * (1 - fx) + b * fx) * (1 - fy) + (c * (1 - fx) + d * fx) * fy
    out[~valid] = fill
    return out


def reference_crop(view):
    ref = load_px(REF)
    w, h = ORTHO_RES
    src_h = REF_CROP_Y[1] - REF_CROP_Y[0]
    scale = src_h / h
    src_w = w * scale
    x_start = REF_CENTER_X[view] - src_w / 2
    xs, ys = np.meshgrid(x_start + (np.arange(w) + 0.5) * scale - 0.5,
                         REF_CROP_Y[0] + (np.arange(h) + 0.5) * scale - 0.5)
    return sample_bilinear(ref, xs, ys, np.array(palette.hex_to_srgb(BG_HEX), dtype=np.float32))


def make_compare(view):
    left = reference_crop(view)
    right = load_px(os.path.join(RENDERS, f"ortho_{view}.png"))
    h = left.shape[0]
    sep = np.full((h, 6, 3), 0.35, dtype=np.float32)
    save_px(np.concatenate([left, sep, right], axis=1), os.path.join(RENDERS, f"compare_{view}.png"))


# ---- views -------------------------------------------------------------------------
def _character_meshes():
    root = bpy.data.objects.get("CloakWoman")
    return [o for o in root.children_recursive if o.type == "MESH"] if root else []


def render_all(views=None):
    scene = bpy.context.scene
    os.makedirs(RENDERS, exist_ok=True)
    cam, sun, nolines = setup(scene)
    staff = bpy.data.objects.get("Staff")
    chars = _character_meshes()

    def shoot(name, res, staff_visible=False):
        scene.render.resolution_x, scene.render.resolution_y = res
        if staff:
            staff.hide_render = not staff_visible
        glow.hide_render = not staff_visible
        if staff and staff_visible:
            # halo disc: faces the camera, sits just behind the crystal
            bpy.context.view_layer.update()
            top = max((staff.matrix_world @ Vector(c)).z for c in staff.bound_box)
            cpos = Vector((staff.location.x, staff.location.y, top - 0.12))
            back = (cpos - cam.matrix_world.translation).normalized()
            glow.location = cpos + back * 0.08
            glow.rotation_euler = cam.rotation_euler
        aim_sun(sun, cam)
        scene.render.filepath = os.path.join(RENDERS, name + ".png")
        bpy.ops.render.render(write_still=True)
        print("RENDERED", name)

    # crystal halo (render only)
    gm = bpy.data.meshes.new("R_Glow")
    import bmesh
    bm = bmesh.new()
    bmesh.ops.create_circle(bm, cap_ends=True, cap_tris=True, segments=48, radius=1.0)
    bm.to_mesh(gm)
    bm.free()
    gm.materials.append(_glow_material())
    glow = bpy.data.objects.new("R_Glow", gm)
    nolines.objects.link(glow)
    glow.scale = (0.17, 0.21, 1.0)

    want = lambda n: views is None or n in views  # noqa: E731
    w, h = ORTHO_RES
    cam.data.type = "ORTHO"
    cam.data.ortho_scale = ORTHO_H_M
    cam.data.clip_start, cam.data.clip_end = 0.1, 100
    ortho = {
        "front": ((0, -10, ORTHO_ZC), (0, 0, ORTHO_ZC)),
        "side": ((10, 0, ORTHO_ZC), (0, 0, ORTHO_ZC)),
        "back": ((0, 10, ORTHO_ZC), (0, 0, ORTHO_ZC)),
    }
    for v, (loc, tgt) in ortho.items():
        if want(f"ortho_{v}") or want(f"compare_{v}"):
            aim(cam, loc, tgt, "Y")
            shoot(f"ortho_{v}", (w, h))
            make_compare(v)

    if want("game_topdown"):
        cam.data.ortho_scale = 1.5
        aim(cam, (0, 0, 10), (0, 0, 0), "Y")
        shoot("game_topdown", (1024, 1024))

    cam.data.type = "PERSP"
    if want("persp_three_quarter"):
        cam.data.lens = 80
        aim(cam, (2.55, -3.75, 1.45), (0, 0, 0.85), "Y")
        shoot("persp_three_quarter", (768, 1024))
    if want("game_over_shoulder"):
        cam.data.lens = 35
        aim(cam, (-0.75, 2.6, 1.95), (0.25, -1.5, 0.9), "Y")
        shoot("game_over_shoulder", (1280, 1024))
    if want("with_staff"):
        cam.data.lens = 74
        aim(cam, (2.3, -4.2, 1.45), (0.25, 0, 0.9), "Y")
        shoot("with_staff", (960, 1024), staff_visible=True)

    if want("face_closeup"):
        # head and shoulders, front and three-quarter, side by side
        import tempfile
        cam.data.type = "ORTHO"
        cam.data.ortho_scale = 0.62
        halves = []
        for nm, loc in (("front", (0, -10, 1.47)), ("q34", (5.7, -8.2, 1.47))):
            aim(cam, loc, (0, 0.0, 1.47), "Y")
            tmp = os.path.join(tempfile.gettempdir(), f"cw_face_{nm}")
            shoot(tmp, (1024, 1024))
            halves.append(load_px(tmp + ".png"))
            os.remove(tmp + ".png")
        sep = np.full((1024, 6, 3), 0.35, dtype=np.float32)
        save_px(np.concatenate([halves[0], sep, halves[1]], axis=1), os.path.join(RENDERS, "face_closeup.png"))

    if want("head_turnaround"):
        # head and shoulders from front, three-quarter, side and back, in one row
        import tempfile
        cam.data.type = "ORTHO"
        cam.data.ortho_scale = 0.66
        tiles = []
        for nm, loc in (("front", (0, -10, 1.46)), ("q34", (5.7, -8.2, 1.46)),
                        ("side", (10, 0.02, 1.46)), ("back", (0, 10, 1.46))):
            aim(cam, loc, (0, 0.02, 1.46), "Y")
            tmp = os.path.join(tempfile.gettempdir(), f"cw_turn_{nm}")
            shoot(tmp, (640, 800))
            tiles.append(load_px(tmp + ".png"))
            os.remove(tmp + ".png")
            tiles.append(np.full((800, 6, 3), 0.35, dtype=np.float32))
        save_px(np.concatenate(tiles[:-1], axis=1), os.path.join(RENDERS, "head_turnaround.png"))

    if views and "debug_head" in views:
        import tempfile
        dbg = os.environ.get("CW_DEBUG_DIR") or os.path.join(tempfile.gettempdir(), "cw")
        cam.data.type = "ORTHO"
        cam.data.ortho_scale = 0.50
        shots = [("head_front", (0, -10, 1.50), (0, 0.02, 1.50), 0.50), ("head_q34", (6, -8, 1.50), (0, 0.02, 1.50), 0.50),
                 ("head_side", (10, 0, 1.50), (0, 0.02, 1.50), 0.50), ("head_back34", (-6, 8, 1.50), (0, 0.02, 1.50), 0.50),
                 ("head_top", (0, -4, 9), (0, 0.02, 1.50), 0.50),
                 ("torso", (-2, -10, 2.6), (0, 0, 1.12), 0.70), ("hand", (8, -6, 4.0), (0.55, -0.05, 0.92), 0.36),
                 ("boots", (5, -9, 2.0), (0, -0.05, 0.22), 0.62), ("hood", (3, 9, 6.0), (0, 0.08, 1.38), 0.62),
                 ("under", (2, -9, -3.0), (0, 0, 0.85), 0.9), ("armpit", (-3, 9, 1.6), (-0.25, 0.0, 1.25), 0.5)]
        for nm, loc, tgt, osc in shots:
            cam.data.ortho_scale = osc
            aim(cam, loc, tgt, "Y")
            scene.render.resolution_x, scene.render.resolution_y = 640, 640
            aim_sun(sun, cam)
            scene.render.filepath = os.path.join(dbg, f"dbg_{nm}.png")
            if staff:
                staff.hide_render = True
            glow.hide_render = True
            bpy.ops.render.render(write_still=True)

    if want("wire_front"):
        base = _flat_material("R_WireBase", "#D9D6CE", cull=False)   # the cloak is a single layer
        line = _flat_material("R_WireLine", "#2A2420")
        for ob in chars:
            for slot in ob.material_slots:
                slot.link = "OBJECT"
                slot.material = base
            wo = bpy.data.objects.new(ob.name + "_wire", ob.data)
            scene.collection.objects.link(wo)
            wo.matrix_world = ob.matrix_world
            for slot in wo.material_slots:
                slot.link = "OBJECT"
                slot.material = line
            md = wo.modifiers.new("w", "WIREFRAME")
            md.thickness = 0.0016
            md.use_replace = True
            md.use_even_offset = False
        scene.render.use_freestyle = False
        cam.data.type = "ORTHO"
        cam.data.ortho_scale = ORTHO_H_M
        aim(cam, *ortho["front"], "Y")
        shoot("wire_front", (w, h))


def _cli_views():
    if "--" not in sys.argv:
        return None
    args = sys.argv[sys.argv.index("--") + 1:]
    if "--views" in args:
        return set(args[args.index("--views") + 1].split(","))
    return None


if __name__ == "__main__":
    bpy.ops.wm.open_mainfile(filepath=os.path.join(OUT, "cloak_woman.blend"))
    render_all(_cli_views())
