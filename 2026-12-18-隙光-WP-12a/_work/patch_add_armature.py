
import re
for f in ['2026-12-18-隙光-WP-12a/_work/build_boss_muzhong.py', '2026-12-18-隙光-WP-12a/_work/build_boss_liubai.py']:
    t = open(f, encoding='utf-8').read()
    old = "    bpy.ops.object.select_all(action='SELECT')\n    out = os.path.join(OUT,"
    new = "    bpy.ops.object.armature_add(enter_editmode=True, location=(0, 0, 0))\n    arm = bpy.context.object\n    arm.name = 'Rig'\n    arm.data.edit_bones[0].name = 'Root'\n    arm.data.edit_bones[0].tail = (0, 0, 0.5)\n    bpy.ops.object.mode_set(mode='OBJECT')\n    bpy.ops.object.select_all(action='SELECT')\n    out = os.path.join(OUT,"
    assert old in t
    t = t.replace(old, new)
    t = t.replace("object_types={'MESH','EMPTY'}", "object_types={'MESH','EMPTY','ARMATURE'}")
    open(f, 'w', encoding='utf-8').write(t)
    print('patched', f)
