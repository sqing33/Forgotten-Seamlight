"""Small geometry toolkit shared by all part builders.

Everything is built with bmesh from explicit vertex rings/grids so the
topology is regular (quad loops) and fully reproducible.
"""
import math
import random

import bmesh
import bpy
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

TAU = math.tau
SHARP_ANGLE = 58.0


# ----------------------------------------------------------------- maths
class Spline:
    """Cubic Hermite (Catmull-Rom tangents) through keys [(t, value)].

    value may be a scalar or a tuple; t must be ascending.
    """

    def __init__(self, keys):
        self.t = np.array([k[0] for k in keys], float)
        self.v = np.array([np.atleast_1d(np.array(k[1], float)) for k in keys])
        n = len(keys)
        m = np.zeros_like(self.v)
        for i in range(n):
            if i == 0:
                m[i] = (self.v[1] - self.v[0]) / (self.t[1] - self.t[0])
            elif i == n - 1:
                m[i] = (self.v[-1] - self.v[-2]) / (self.t[-1] - self.t[-2])
            else:
                m[i] = (self.v[i + 1] - self.v[i - 1]) / (self.t[i + 1] - self.t[i - 1])
        self.m = m
        self.scalar = np.ndim(keys[0][1]) == 0

    def __call__(self, t):
        t = min(max(t, self.t[0]), self.t[-1])
        i = int(np.searchsorted(self.t, t, side="right") - 1)
        i = min(max(i, 0), len(self.t) - 2)
        h = self.t[i + 1] - self.t[i]
        s = (t - self.t[i]) / h
        h00 = 2 * s**3 - 3 * s**2 + 1
        h10 = s**3 - 2 * s**2 + s
        h01 = -2 * s**3 + 3 * s**2
        h11 = s**3 - s**2
        r = h00 * self.v[i] + h10 * h * self.m[i] + h01 * self.v[i + 1] + h11 * h * self.m[i + 1]
        return float(r[0]) if self.scalar else r


def lerp(a, b, t):
    return a + (b - a) * t


def smoothstep(e0, e1, x):
    if e0 == e1:
        return 0.0 if x < e0 else 1.0
    t = min(max((x - e0) / (e1 - e0), 0.0), 1.0)
    return t * t * (3 - 2 * t)


def spow(v, e):
    """Signed power, the building block of superellipses."""
    return math.copysign(abs(v) ** e, v)


def superellipse(theta, rx, ry_front, ry_back, yc=0.0, e_front=1.0, e_back=1.0):
    """Point of a front/back asymmetric superellipse.

    theta = 0 is +X (her left), pi/2 is +Y (back), 3pi/2 is -Y (front).
    """
    c, s = math.cos(theta), math.sin(theta)
    if s >= 0:
        return spow(c, e_back) * rx, yc + spow(s, e_back) * ry_back
    return spow(c, e_front) * rx, yc + spow(s, e_front) * ry_front


def rng(seed):
    return random.Random(seed)


def smooth_noise(n, seed, passes=2):
    """n deterministic values in [-1, 1], lightly smoothed."""
    r = rng(seed)
    v = [r.uniform(-1, 1) for _ in range(n)]
    for _ in range(passes):
        v = [(v[max(i - 1, 0)] + 2 * v[i] + v[min(i + 1, n - 1)]) / 4 for i in range(n)]
    return v


# ----------------------------------------------------------------- bmesh
def ring(bm, pts):
    return [bm.verts.new(p) for p in pts]


def quad(bm, a, b, c, d, mat=0, smooth=True):
    if len({a, b, c, d}) < 4:
        vs = []
        for v in (a, b, c, d):
            if v not in vs:
                vs.append(v)
        if len(vs) < 3:
            return None
        return tri(bm, *vs, mat=mat, smooth=smooth)
    try:
        f = bm.faces.new((a, b, c, d))
    except ValueError:
        return None
    f.material_index = mat
    f.smooth = smooth
    return f


def tri(bm, a, b, c, mat=0, smooth=True):
    try:
        f = bm.faces.new((a, b, c))
    except ValueError:
        return None
    f.material_index = mat
    f.smooth = smooth
    return f


def bridge(bm, r0, r1, mat=0, closed=True, smooth=True):
    """Quads between two vertex rings of equal length."""
    n = len(r0)
    faces = []
    for i in range(n if closed else n - 1):
        j = (i + 1) % n
        f = quad(bm, r0[i], r0[j], r1[j], r1[i], mat, smooth)
        if f:
            faces.append(f)
    return faces


def loft(bm, rings_pts, mat=0, closed=True, smooth=True):
    """Create rings from point lists and bridge them. Returns the vert rings."""
    rings = [ring(bm, p) for p in rings_pts]
    for a, b in zip(rings, rings[1:]):
        bridge(bm, a, b, mat, closed, smooth)
    return rings


def fan(bm, rng_verts, center, mat=0, smooth=True):
    c = bm.verts.new(center)
    n = len(rng_verts)
    for i in range(n):
        tri(bm, rng_verts[i], rng_verts[(i + 1) % n], c, mat, smooth)
    return c


def islands(bm):
    bm.faces.ensure_lookup_table()
    seen = set()
    out = []
    for f in bm.faces:
        if f.index in seen:
            continue
        stack = [f]
        seen.add(f.index)
        isl = []
        while stack:
            g = stack.pop()
            isl.append(g)
            for e in g.edges:
                for h in e.link_faces:
                    if h.index not in seen:
                        seen.add(h.index)
                        stack.append(h)
        out.append(isl)
    return out


def orient_islands(bm, out_fn):
    """Flip whole islands so that they face out_fn(face_center) on average."""
    bm.faces.index_update()
    bm.normal_update()
    for isl in islands(bm):
        s = 0.0
        for f in isl:
            s += f.calc_area() * f.normal.dot(out_fn(f.calc_center_median()))
        if s < 0:
            bmesh.ops.reverse_faces(bm, faces=isl)
    bm.normal_update()


def bvh_from_bm(bm):
    return BVHTree.FromBMesh(bm, epsilon=0.0)


def bvh_from_object(obj):
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bm.transform(obj.matrix_world)
    tree = BVHTree.FromBMesh(bm, epsilon=0.0)
    return tree, bm  # keep bm alive alongside the tree


def push_out(points, tree, margin):
    """Move points so they sit at least `margin` outside a collider surface."""
    out = []
    for p in points:
        p = Vector(p)
        loc, nor, _idx, dist = tree.find_nearest(p)
        if loc is None:
            out.append(p)
            continue
        d = p - loc
        if d.dot(nor) < 0:  # inside
            p = loc + nor * margin
        elif dist < margin:
            p = loc + (d.normalized() if dist > 1e-6 else nor) * margin
        out.append(p)
    return out


# ------------------------------------------------------------ part builder
class Part:
    """Accumulates finished geometry for one mesh object."""

    def __init__(self, name, mat_names):
        self.name = name
        self.mat_names = list(mat_names)
        self.bm = bmesh.new()
        self.normal_fn = None     # fn(co, corner_normal) -> Vector or None: custom shading normals
        self.no_line_fn = None    # fn(material_index) -> bool: faces the outline pass should skip

    def mi(self, mat_name):
        return self.mat_names.index(mat_name)

    def new(self):
        return bmesh.new()

    def _materials(self):
        return [bpy.data.materials[n] for n in self.mat_names]

    def add(self, bm, subsurf=0, orient=None, recalc=True, solidify=None):
        """Finalize a sub-mesh (normals, optional modifiers) and append it.

        subsurf   Catmull-Clark levels applied to the cage.
        orient    fn(center)->Vector, islands are flipped to face it.
        solidify  dict(thickness=, mat_offset=) gives open sheets a back face.
        """
        bmesh.ops.remove_doubles(bm, verts=bm.verts[:], dist=1e-6)
        bmesh.ops.dissolve_degenerate(bm, edges=bm.edges[:], dist=1e-6)
        stray = [v for v in bm.verts if not v.link_faces]
        if stray:
            bmesh.ops.delete(bm, geom=stray, context="VERTS")
        if recalc:
            bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
        if orient is not None:
            orient_islands(bm, orient)
        if not subsurf and not solidify:
            me = bpy.data.meshes.new("_tmp")
            bm.to_mesh(me)
            self.bm.from_mesh(me)
            bpy.data.meshes.remove(me)
            bm.free()
            return
        me = bpy.data.meshes.new("_tmp")
        bm.to_mesh(me)
        bm.free()
        for m in self._materials():
            me.materials.append(m)
        ob = bpy.data.objects.new("_tmp", me)
        bpy.context.scene.collection.objects.link(ob)
        if solidify:
            md = ob.modifiers.new("solid", "SOLIDIFY")
            md.thickness = solidify["thickness"]
            md.offset = -1.0
            md.use_even_offset = True
            md.use_quality_normals = True
            md.use_rim = True
            md.material_offset = solidify.get("mat_offset", 0)
            md.material_offset_rim = solidify.get("mat_offset_rim", 0)
        if subsurf:
            md = ob.modifiers.new("sub", "SUBSURF")
            md.levels = subsurf
            md.render_levels = subsurf
            md.boundary_smooth = "ALL"
        dg = bpy.context.evaluated_depsgraph_get()
        dg.update()
        self.bm.from_object(ob, dg)
        bpy.data.objects.remove(ob)
        bpy.data.meshes.remove(me)

    def bvh(self):
        return BVHTree.FromBMesh(self.bm, epsilon=0.0)

    def finish(self, parent=None, collection=None):
        me = bpy.data.meshes.new(self.name)
        bmesh.ops.remove_doubles(self.bm, verts=self.bm.verts[:], dist=1e-6)
        self.bm.normal_update()
        # hard creases (cuff rims, belt edges, hems) keep split normals; everything else is smooth
        for e in self.bm.edges:
            if len(e.link_faces) == 2 and e.calc_face_angle(0.0) > math.radians(SHARP_ANGLE):
                e.smooth = False
        # UVs: box projection in metres (1 UV unit = 1 m, the texture must repeat). Each face is
        # projected along the axis its normal is closest to. That gives the same texel density
        # on every part, which is what a tiling paper-grain / wash texture needs; it is not a
        # layout for painted detail.
        uv = self.bm.loops.layers.uv.new("UVMap")
        for f in self.bm.faces:
            n = f.normal
            ax = max(range(3), key=lambda i: abs(n[i]))
            iu, iv = ((1, 2), (0, 2), (0, 1))[ax]
            for lp in f.loops:
                lp[uv].uv = (lp.vert.co[iu], lp.vert.co[iv])
        self.bm.to_mesh(me)
        for m in self._materials():
            me.materials.append(m)
        me.update()
        if self.normal_fn is not None:
            # per-corner custom normals (exported with the FBX), e.g. a face bent toward a sphere
            cn = [c.vector.copy() for c in me.corner_normals]
            out = []
            for li, loop in enumerate(me.loops):
                n = self.normal_fn(me.vertices[loop.vertex_index].co, cn[li])
                out.append(tuple(n if n is not None else cn[li]))
            me.normals_split_custom_set(out)
        if self.no_line_fn is not None:
            # Freestyle face marks (a render hint only): lets flat face shapes go without outlines
            attr = me.attributes.get("freestyle_face") or me.attributes.new("freestyle_face", "BOOLEAN", "FACE")
            attr.data.foreach_set("value", [bool(self.no_line_fn(p.material_index)) for p in me.polygons])
        ob = bpy.data.objects.new(self.name, me)
        (collection or bpy.context.scene.collection).objects.link(ob)
        if parent is not None:
            ob.parent = parent
        return ob


# ------------------------------------------------------------ primitives
def tube_along(bm, centers, radii, n=8, mat=0, cap_start=False, cap_end=False,
               up_hint=Vector((1, 0, 0)), squash=1.0, lump=0.0, lumps=3, phase=0.0,
               tip_end=False, smooth=True):
    """Loft a tube of n sides along a polyline of centers with per-point radii.

    squash scales the cross-section along the binormal; lump adds a cos
    ripple around the section (hair strands).
    """
    centers = [Vector(c) for c in centers]
    m = len(centers)
    rings_ = []
    prev_n1 = None
    for i, c in enumerate(centers):
        if i == 0:
            t = centers[1] - centers[0]
        elif i == m - 1:
            t = centers[-1] - centers[-2]
        else:
            t = centers[i + 1] - centers[i - 1]
        t.normalize()
        n1 = up_hint - t * up_hint.dot(t)
        if n1.length < 1e-5:
            n1 = prev_n1 if prev_n1 is not None else Vector((0, 1, 0))
        n1.normalize()
        prev_n1 = n1
        n2 = t.cross(n1)
        r = radii[i]
        pts = []
        for k in range(n):
            a = TAU * k / n
            rr = r * (1 + lump * math.cos(lumps * a + phase))
            pts.append(c + n1 * (rr * math.cos(a)) + n2 * (rr * squash * math.sin(a)))
        if tip_end and i == m - 1:
            break
        rings_.append(ring(bm, pts))
    for a, b in zip(rings_, rings_[1:]):
        bridge(bm, a, b, mat, True, smooth)
    if cap_start:
        fan(bm, rings_[0], centers[0], mat, smooth)
    if tip_end:
        fan(bm, rings_[-1], centers[-1], mat, smooth)
    elif cap_end:
        fan(bm, rings_[-1], centers[-1], mat, smooth)
    return rings_


def box(bm, center, half, axes=None, mat=0, smooth=False):
    """Axis-aligned (or custom-axes) box."""
    c = Vector(center)
    ax = axes or (Vector((1, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, 1)))
    vs = {}
    for i in (-1, 1):
        for j in (-1, 1):
            for k in (-1, 1):
                vs[(i, j, k)] = bm.verts.new(c + ax[0] * half[0] * i + ax[1] * half[1] * j + ax[2] * half[2] * k)
    f = [((-1, -1, -1), (-1, 1, -1), (1, 1, -1), (1, -1, -1)),
         ((-1, -1, 1), (1, -1, 1), (1, 1, 1), (-1, 1, 1)),
         ((-1, -1, -1), (1, -1, -1), (1, -1, 1), (-1, -1, 1)),
         ((1, 1, -1), (-1, 1, -1), (-1, 1, 1), (1, 1, 1)),
         ((-1, 1, -1), (-1, -1, -1), (-1, -1, 1), (-1, 1, 1)),
         ((1, -1, -1), (1, 1, -1), (1, 1, 1), (1, -1, 1))]
    for q in f:
        quad(bm, *[vs[k] for k in q], mat=mat, smooth=smooth)
    return vs


def dome(bm, center, axis, u, v, ra, ru, rv, n=8, rings_n=3, mat=0, smooth=True):
    """Open-based half ellipsoid bulging along `axis` (studs, ears)."""
    c = Vector(center)
    rr = []
    for i in range(rings_n, 0, -1):
        phi = (math.pi / 2) * i / rings_n  # 90deg = base
        pts = []
        for k in range(n):
            a = TAU * k / n
            pts.append(c + axis * (ra * math.cos(phi)) + u * (ru * math.sin(phi) * math.cos(a))
                       + v * (rv * math.sin(phi) * math.sin(a)))
        rr.append(ring(bm, pts))
    for a_, b_ in zip(rr, rr[1:]):
        bridge(bm, a_, b_, mat, True, smooth)
    fan(bm, rr[-1], c + axis * ra, mat, smooth)
    return rr
