"""Wooden staff with a cord-wrapped amber crystal. Separate object, origin at its foot."""
import math

from mathutils import Vector

from geo import TAU, Part, Spline, bridge, ring, tri, tube_along

SHAFT_TOP = 1.50


def _axis(z):
    return Vector((0.006 * math.sin(z * 4.2 + 0.5), 0.005 * math.sin(z * 3.1 + 2.0), z))


def build_staff():
    part = Part("Staff", ["CW_Wood", "CW_Trim", "CW_Crystal"])
    WOOD, CORD, CRYSTAL = 0, 1, 2
    rad = Spline([(0.0, 0.0125), (0.6, 0.0140), (1.20, 0.0150), (1.40, 0.0165),
                  (1.47, 0.0200), (SHAFT_TOP, 0.0230)])
    # shaft
    bm = part.new()
    zs = [SHAFT_TOP * i / 16 for i in range(17)]
    tube_along(bm, [_axis(z) for z in zs], [rad(z) for z in zs], n=8, mat=WOOD,
               up_hint=Vector((1, 0, 0)), cap_start=True, cap_end=True)
    part.add(bm)
    top = _axis(SHAFT_TOP)
    # three claws holding the crystal
    for k in range(3):
        a = TAU * k / 3 + 0.5
        d = Vector((math.cos(a), math.sin(a), 0))
        pts = [top + d * 0.012 + Vector((0, 0, -0.035)), top + d * 0.030 + Vector((0, 0, 0.012)),
               top + d * 0.040 + Vector((0, 0, 0.058)), top + d * 0.035 + Vector((0, 0, 0.100)),
               top + d * 0.024 + Vector((0, 0, 0.128))]
        bm = part.new()
        tube_along(bm, pts, [0.0095, 0.0090, 0.0078, 0.0060, 0.001], n=5, mat=WOOD,
                   up_hint=Vector((0, 0, 1)) if abs(d.z) < 0.9 else Vector((1, 0, 0)), tip_end=True)
        part.add(bm)
    # crystal: elongated faceted bipyramid
    bm = part.new()
    c = top + Vector((0, 0, 0.012))
    prof = [(0.045, 0.032), (0.095, 0.045), (0.165, 0.028)]
    rings = []
    for dz, r in prof:
        rings.append(ring(bm, [c + Vector((r * math.cos(TAU * i / 6 + 0.3), 0.88 * r * math.sin(TAU * i / 6 + 0.3), dz))
                               for i in range(6)]))
    for a_, b_ in zip(rings, rings[1:]):
        bridge(bm, a_, b_, CRYSTAL, smooth=False)
    lo = bm.verts.new(c)
    hi = bm.verts.new(c + Vector((0.004, 0, 0.262)))
    for i in range(6):
        tri(bm, rings[0][(i + 1) % 6], rings[0][i], lo, CRYSTAL, smooth=False)
        tri(bm, rings[-1][i], rings[-1][(i + 1) % 6], hi, CRYSTAL, smooth=False)
    part.add(bm)
    # cord wrapping: two counter-wound helices
    for turns, z0, z1, steps, ph in ((3.5, 1.215, 1.485, 46, 0.0), (-2.5, 1.255, 1.480, 32, 1.3)):
        pts = []
        for i in range(steps + 1):
            f = i / steps
            z = z0 + (z1 - z0) * f
            a = ph + TAU * turns * f
            r = rad(z) + 0.0035
            pts.append(_axis(z) + Vector((r * math.cos(a), r * math.sin(a), 0)))
        bm = part.new()
        tube_along(bm, pts, [0.0045] * len(pts), n=4, mat=CORD, up_hint=Vector((0, 0, 1)),
                   cap_start=True, cap_end=True)
        part.add(bm)
    return part
