"""Round-trip check of the exports: re-imports out/*.fbx into an empty scene and
prints what a consumer would get (objects, triangles, size, facing).

    blender -b --python art/characters/cloak-woman/src/verify.py
"""
import os

import bpy
from mathutils import Vector

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, "out")


def summarize(label):
    meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    lo = Vector((1e9, 1e9, 1e9))
    hi = Vector((-1e9, -1e9, -1e9))
    tris = 0
    mats = set()
    for o in meshes:
        tris += sum(len(p.vertices) - 2 for p in o.data.polygons)
        mats.update(m.name for m in o.data.materials if m)
        for v in o.data.vertices:
            w = o.matrix_world @ v.co
            lo = Vector(map(min, lo, w))
            hi = Vector(map(max, hi, w))
    empties = [o.name for o in bpy.context.scene.objects if o.type == "EMPTY"]
    scales = {tuple(round(s, 4) for s in o.scale) for o in bpy.context.scene.objects}
    print(f"VERIFY {label}: meshes={sorted(o.name for o in meshes)} empties={empties}")
    print(f"VERIFY {label}: tris={tris} materials={len(mats)} object scales={sorted(scales)}")
    print(f"VERIFY {label}: UV layers per mesh = {sorted({len(o.data.uv_layers) for o in meshes})}, "
          f"custom normals on {sum(1 for o in meshes if o.data.has_custom_normals)} mesh(es)")
    print(f"VERIFY {label}: bbox min=({lo.x:.3f},{lo.y:.3f},{lo.z:.3f}) max=({hi.x:.3f},{hi.y:.3f},{hi.z:.3f})")
    return meshes


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=os.path.join(OUT, "cloak_woman.fbx"))
    meshes = summarize("character")
    boots = next((o for o in meshes if o.name.startswith("Boots")), None)
    if boots:
        # toes are the most forward (-Y) part of the boots when she faces -Y
        ys = [(boots.matrix_world @ v.co).y for v in boots.data.vertices if (boots.matrix_world @ v.co).z < 0.03]
        print(f"VERIFY character: boot sole y range {min(ys):.3f}..{max(ys):.3f} "
              f"-> faces {'-Y (as built)' if -min(ys) > max(ys) else '+Y (FLIPPED)'}")
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=os.path.join(OUT, "staff.fbx"))
    summarize("staff")


if __name__ == "__main__":
    main()
