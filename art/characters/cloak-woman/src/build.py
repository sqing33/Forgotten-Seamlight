"""Entry point: builds the cloak woman from scratch, exports, renders.

    blender -b --python art/characters/cloak-woman/src/build.py -- [options]

options:
    --no-render          build + export only
    --views a,b,c        render only these images (names without .png)
    --parts a,b,c        debug: build only some parts (body,hair,tunic,trousers,
                         boots,belts,cloak,staff); exports are skipped
"""
import os
import sys
import time

import bpy

sys.dont_write_bytecode = True      # keep src/ free of __pycache__

HERE = os.path.dirname(os.path.abspath(__file__))
if HERE not in sys.path:
    sys.path.insert(0, HERE)

import palette  # noqa: E402

ROOT = os.path.dirname(HERE)
OUT = os.path.join(ROOT, "out")
TRI_BUDGET = (12000, 28000)
STAFF_BUDGET = 1500


def args_after_dashes():
    return sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []


def opt(args, name):
    return args[args.index(name) + 1] if name in args else None


def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0
    return scene


def tri_count(ob):
    return sum(len(p.vertices) - 2 for p in ob.data.polygons)


def mesh_checks(ob):
    """(degenerate faces, loose verts, edges with >2 faces, open edges, inward closed islands)"""
    import bmesh
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    degenerate = sum(1 for f in bm.faces if f.calc_area() < 1e-10)
    loose = sum(1 for v in bm.verts if not v.link_faces)
    nonman = sum(1 for e in bm.edges if len(e.link_faces) > 2)
    open_e = sum(1 for e in bm.edges if len(e.link_faces) == 1)
    import geo
    inward = 0
    for isl in geo.islands(bm):
        edges = {e for f in isl for e in f.edges}
        if any(len(e.link_faces) != 2 for e in edges):
            continue                                    # open shell: volume sign is not meaningful
        vol = 0.0
        for f in isl:
            vs = [v.co for v in f.verts]
            for i in range(1, len(vs) - 1):
                vol += vs[0].dot(vs[i].cross(vs[i + 1])) / 6.0
        if vol < 0:
            inward += 1
    bm.free()
    return degenerate, loose, nonman, open_e, inward


def report(root, staff):
    print("=" * 60)
    print("REPORT")
    total = 0
    zmin, zmax = 1e9, -1e9
    ok_scale = True
    objs = [o for o in root.children_recursive if o.type == "MESH"]
    for ob in objs:
        n = tri_count(ob)
        total += n
        for v in ob.data.vertices:
            z = (ob.matrix_world @ v.co).z
            zmin, zmax = min(zmin, z), max(zmax, z)
        sc = tuple(round(s, 6) for s in ob.scale)
        if sc != (1.0, 1.0, 1.0):
            ok_scale = False
        quads = sum(1 for p in ob.data.polygons if len(p.vertices) == 4)
        dg, lo_, nm, oe, inw = mesh_checks(ob)
        if not ob.data.uv_layers:
            print(f"REPORT  WARNING {ob.name} has no UV layer")
        print(f"REPORT  {ob.name:10s} tris={n:6d}  verts={len(ob.data.vertices):6d}  quads={quads:6d}/"
              f"{len(ob.data.polygons):6d}  mats={len(ob.data.materials)}  scale={sc}  "
              f"degenerate={dg} loose={lo_} nonmanifold={nm} open_edges={oe} inward_islands={inw}")
    lo, hi = TRI_BUDGET
    print(f"REPORT  character total tris = {total}  (budget {lo}-{hi}: {'OK' if lo <= total <= hi else 'OUT OF BUDGET'})")
    print(f"REPORT  character bbox z = {zmin:.4f} .. {zmax:.4f}  height = {zmax - zmin:.4f} m")
    if staff:
        n = tri_count(staff)
        zs = [(staff.matrix_world @ v.co).z for v in staff.data.vertices]
        sc = tuple(round(s, 6) for s in staff.scale)
        if sc != (1.0, 1.0, 1.0):
            ok_scale = False
        print(f"REPORT  Staff      tris={n:6d}  (budget <{STAFF_BUDGET}: {'OK' if n < STAFF_BUDGET else 'OUT OF BUDGET'})"
              f"  height={max(zs) - min(zs):.4f} m  scale={sc}")
    rs = tuple(round(s, 6) for s in root.scale)
    print(f"REPORT  root '{root.name}' scale={rs} rot={tuple(round(r, 6) for r in root.rotation_euler)}")
    print(f"REPORT  unapplied scale check: {'PASS (all objects scale 1,1,1)' if ok_scale and rs == (1.0, 1.0, 1.0) else 'FAIL'}")
    print("=" * 60)


def export_fbx(path, objects):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objects:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={"EMPTY", "MESH"},
        apply_unit_scale=True, apply_scale_options="FBX_SCALE_UNITS",
        axis_forward="-Z", axis_up="Y", bake_space_transform=True,
        use_mesh_modifiers=True, mesh_smooth_type="FACE", use_tspace=False,
        add_leaf_bones=False, bake_anim=False, path_mode="AUTO")
    print("EXPORTED", os.path.relpath(path, ROOT))


def main():
    t0 = time.time()
    args = args_after_dashes()
    only = opt(args, "--parts")
    only = set(only.split(",")) if only else None
    want = lambda n: only is None or n in only  # noqa: E731

    scene = reset_scene()
    palette.create_materials()
    root = bpy.data.objects.new("CloakWoman", None)
    root.empty_display_type = "PLAIN_AXES"
    root.empty_display_size = 0.2
    scene.collection.objects.link(root)

    import body
    import clothes
    import cloak
    import hair
    import staff as staff_mod

    ctx = {}
    body_part, head_tree, _keep = body.build_body()
    ctx["head_tree"] = head_tree
    tunic_part = clothes.build_tunic()
    ctx["tunic_tree"] = tunic_part.bvh()
    ctx["body_tree"] = body_part.bvh()
    parts = []
    if want("body"):
        parts.append(body_part)
    if want("hair"):
        parts.append(hair.build_hair(ctx))
    if want("tunic"):
        parts.append(tunic_part)
    if want("trousers"):
        parts.append(clothes.build_trousers())
    if want("boots"):
        parts.append(clothes.build_boots())
    if want("belts"):
        parts.append(clothes.build_belts(ctx))
    if want("cloak"):
        parts.append(cloak.build_cloak(ctx))
    for p in parts:
        p.finish(parent=root)
    staff = None
    if want("staff"):
        staff = staff_mod.build_staff().finish()
        staff.name = "Staff"
        staff.location = (0.80, -0.10, 0.0)
    bpy.context.view_layer.update()
    print(f"BUILD done in {time.time() - t0:.1f}s")
    report(root, staff)

    if only is None:
        os.makedirs(OUT, exist_ok=True)
        blend = os.path.join(OUT, "cloak_woman.blend")
        bpy.context.preferences.filepaths.save_version = 0      # no .blend1 backups
        bpy.ops.wm.save_as_mainfile(filepath=blend, check_existing=False)
        print("SAVED", os.path.relpath(blend, ROOT))
        export_fbx(os.path.join(OUT, "cloak_woman.fbx"), [root] + [o for o in root.children_recursive])
        loc = staff.location.copy()
        staff.location = (0, 0, 0)          # staff exports at its own origin
        export_fbx(os.path.join(OUT, "staff.fbx"), [staff])
        staff.location = loc

    if "--no-render" not in args:
        import render
        v = opt(args, "--views")
        render.render_all(set(v.split(",")) if v else None)
    print(f"ALL done in {time.time() - t0:.1f}s")


if __name__ == "__main__":
    main()
