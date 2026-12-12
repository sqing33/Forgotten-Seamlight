"""Skin: head + neck + chest bib, ears, flat face features, hands."""
import math

from mathutils import Vector

import dims
from geo import (TAU, Part, Spline, bridge, bvh_from_bm, dome, fan, quad, ring,
                 superellipse)

ZC, HH = dims.Z_CHIN, dims.HEAD_H

# ---- head profile tables, keyed by h = (z - chin) / head height -------------
FRONT = Spline([(-0.40, -0.044), (-0.20, -0.040), (-0.08, -0.036), (-0.035, -0.044),
                (0.0, -0.072), (0.035, -0.0845), (0.10, -0.087), (0.16, -0.0905),
                (0.24, -0.092), (0.31, -0.093), (0.45, -0.091), (0.53, -0.096),
                (0.68, -0.098), (0.80, -0.090), (0.88, -0.076), (0.94, -0.057),
                (0.98, -0.034)])
BACK = Spline([(-0.40, 0.056), (-0.20, 0.052), (-0.07, 0.049), (0.0, 0.050),
               (0.10, 0.058), (0.20, 0.068), (0.32, 0.078), (0.45, 0.085),
               (0.58, 0.088), (0.70, 0.088), (0.80, 0.082), (0.88, 0.068),
               (0.94, 0.050), (0.98, 0.030)])
HALFW = Spline([(-0.40, 0.060), (-0.20, 0.053), (-0.07, 0.050), (0.0, 0.050),
                (0.06, 0.054), (0.14, 0.058), (0.22, 0.062), (0.35, 0.066),
                (0.50, 0.069), (0.60, 0.071), (0.70, 0.072), (0.80, 0.067),
                (0.88, 0.056), (0.94, 0.041), (0.98, 0.024)])
EFRONT = Spline([(-0.40, 1.28), (0.0, 1.28), (0.05, 1.22),
                 (0.12, 1.10), (0.25, 0.95), (0.40, 0.86), (0.60, 0.84), (1.0, 0.86)])
NOSE = Spline([(0.21, 0.0), (0.245, 0.003), (0.28, 0.016), (0.31, 0.0205),
               (0.345, 0.016), (0.40, 0.008), (0.47, 0.003), (0.53, 0.0)])
HEAD_YC = 0.004
EYE_H = 0.47
EYE_X = 0.0330
MOUTH_H = 0.165


def _bumps(x, h):
    """Forward (-Y) displacement of face features at lateral x, height h."""
    d = 0.0
    if 0.21 < h < 0.53:
        w = 0.0125 if h < 0.34 else 0.0125 - (h - 0.34) / 0.19 * 0.005
        d += NOSE(h) * math.exp(-(x / w) ** 2)
    # lips
    d += 0.003 * math.exp(-(x / 0.02) ** 2 - ((h - MOUTH_H) / 0.035) ** 2)
    # eye sockets (pushed in)
    for sx in (-1, 1):
        d -= 0.0035 * math.exp(-((x - sx * EYE_X) / 0.017) ** 2 - ((h - EYE_H + 0.01) / 0.06) ** 2)
    return d


def head_point(theta, h, inflate=0.0):
    hw = HALFW(h) + inflate
    x, y = superellipse(theta, hw, -(FRONT(h) - HEAD_YC) + inflate, BACK(h) - HEAD_YC + inflate,
                        HEAD_YC, EFRONT(h), 0.96)
    if math.sin(theta) < 0:
        y -= _bumps(x, h) * abs(math.sin(theta))
    return Vector((x, y, ZC + h * HH + inflate * max(0.0, (h - 0.5) * 2)))


def face_y(x, z):
    """y of the face surface at lateral x and height z (front half)."""
    h = (z - ZC) / HH
    hw = HALFW(h)
    e = EFRONT(h)
    c = min(abs(x) / hw, 0.999) ** (1.0 / e)
    s = math.sqrt(max(0.0, 1 - c * c))
    return HEAD_YC + (FRONT(h) - HEAD_YC) * (s ** e) - _bumps(x, h) * s


HEAD_COLS = 32
TOP_ROWS = [0.35, 0.39, 0.435, 0.48, 0.53, 0.59, 0.66, 0.73, 0.80, 0.86, 0.91, 0.95, 0.98]
JAW_H = 0.17          # height of the jaw angle; the jawline runs from there down to the chin
FACE_ROWS = 9         # rings between the jawline and the first planar ring


def head_thetas(n=HEAD_COLS, warp=0.38):
    out = []
    for j in range(n):
        phi = TAU * j / n
        out.append(phi - warp * math.sin(phi - 1.5 * math.pi))
    return out


def jaw_h(theta):
    s = math.sin(theta)
    if s < 0:
        return JAW_H * (1 - (-s) ** 1.2)
    return JAW_H + 0.03 * s


def _neck_ring(z, rx, rf, rb, thetas, yc=0.010):
    return [Vector((*superellipse(th, rx, rf, rb, yc, 1.0, 1.0), z)) for th in thetas]


def build_head(part):
    """Returns a BVH of the bare head (for hair projection)."""
    bm = part.new()
    skin = part.mi("CW_Skin")
    thetas = head_thetas()
    rings = []
    # chest bib (hidden under the tunic, visible in the V neck) and neck base
    for z, shrink, wmax in ((1.225, 0.010, 0.110), (1.275, 0.010, 0.112), (1.325, 0.011, 0.108)):
        rx, yf, yb = dims.torso_section(z)
        rx = min(rx - shrink, wmax)
        pts = []
        for th in thetas:
            x, y = superellipse(th, rx, yf - shrink, yb - shrink, dims.TORSO_YC, dims.TORSO_E, dims.TORSO_E)
            pts.append((x, y, z))
        rings.append(ring(bm, pts))
    rings.append(ring(bm, _neck_ring(1.356, 0.084, 0.062, 0.062, thetas, 0.002)))   # shoulder slope
    rings.append(ring(bm, _neck_ring(1.372, 0.054, 0.046, 0.050, thetas)))
    rings.append(ring(bm, _neck_ring(1.396, 0.0455, 0.038, 0.045, thetas, 0.012)))
    neck = _neck_ring(ZC - 0.014, 0.0445, 0.042, 0.043, thetas, 0.012)
    rings.append(ring(bm, neck))
    jaw = [head_point(th, jaw_h(th)) for th in thetas]
    rings.append(ring(bm, [Vector((n.x, n.y, n.z + 0.006)).lerp(
        Vector((j.x, j.y, n.z + 0.006)), 0.22) for j, n in zip(jaw, neck)]))
    shelf = []
    for j, n in zip(jaw, neck):          # underside of the jaw, running back to the neck
        p = j.lerp(n, 0.58)
        p.z = j.z + (n.z - j.z) * 0.16
        shelf.append(p)
    rings.append(ring(bm, shelf))
    for k in range(FACE_ROWS):
        f = k / FACE_ROWS
        rings.append(ring(bm, [head_point(th, jaw_h(th) + (TOP_ROWS[0] - jaw_h(th)) * f) for th in thetas]))
    for h in TOP_ROWS:
        rings.append(ring(bm, [head_point(th, h) for th in thetas]))
    for a, b in zip(rings, rings[1:]):
        bridge(bm, a, b, skin)
    fan(bm, rings[-1], (0, HEAD_YC, ZC + HH), skin)
    tree_bm = bm.copy()
    tree = bvh_from_bm(tree_bm)
    part.add(bm)
    return tree, tree_bm


def build_ears(part):
    bm = part.new()
    skin = part.mi("CW_Skin")
    for side in (-1, 1):
        zc = ZC + 0.385 * HH
        base = Vector((side * (HALFW(0.385) - 0.004), 0.016, zc))
        out = Vector((side * 0.92, 0.38, 0.0)).normalized()
        up = Vector((0.0, 0.22, 1.0)).normalized()
        fwd = up.cross(out).normalized()
        dome(bm, base, out, fwd, up, 0.017, 0.0115, 0.027, n=10, rings_n=3, mat=skin)
    part.add(bm)


# ---- flat face features -------------------------------------------------------
def _strip(bm, xs, zt, zb, off, mat, rows=2):
    prev = None
    for x in xs:
        t, b = zt(x), zb(x)
        col = []
        for r in range(rows + 1):
            z = b + (t - b) * r / rows
            col.append(bm.verts.new((x, face_y(x, z) - off, z)))
        if prev is not None:
            for r in range(rows):
                quad(bm, prev[r], col[r], col[r + 1], prev[r + 1], mat)
        prev = col


def build_face(part):
    bm = part.new()
    white, dark, lips, hair = (part.mi("CW_EyeWhite"), part.mi("CW_EyeDark"),
                               part.mi("CW_Lips"), part.mi("CW_Hair"))
    z0 = ZC + EYE_H * HH
    a = 0.0170
    n = 8
    for side in (-1, 1):
        x0 = side * EYE_X

        def u_of(x):
            return (x - x0) / a * side          # -1 inner corner .. +1 outer corner

        def lid_top(x):
            u = u_of(x)
            return z0 + 0.0084 * max(0.0, 1 - u * u) ** 0.70 + 0.0014 * u

        def lid_bot(x):
            u = u_of(x)
            return z0 - 0.0048 * max(0.0, 1 - u * u) ** 0.9 + 0.0014 * u

        xs = [x0 + a * (-1 + 2 * i / n) for i in range(n + 1)]
        _strip(bm, xs, lid_top, lid_bot, 0.0012, white)
        # iris, clipped by the lids
        ri = 0.0068
        zi = z0 + 0.0014
        xi = x0 - side * 0.0006

        def iris_top(x):
            return min(lid_top(x), zi + math.sqrt(max(1e-9, ri * ri - (x - xi) ** 2)))

        def iris_bot(x):
            return max(lid_bot(x), zi - math.sqrt(max(1e-9, ri * ri - (x - xi) ** 2)))

        xs_i = [xi + ri * math.sin(-math.pi / 2 + math.pi * i / 6) for i in range(7)]
        _strip(bm, xs_i, iris_top, iris_bot, 0.0019, dark)
        # upper lash line with a small outer wing
        xs_l = [x0 + a * side * (-1.0 + 2.2 * i / n) for i in range(n + 1)]

        def lash_top(x):
            u = u_of(x)
            return lid_top(min(max(x, x0 - a), x0 + a)) + 0.0021 * (0.55 + 0.45 * (u + 1) / 2.2) \
                + (0.0012 * (u - 1) / 0.2 if u > 1 else 0.0)

        def lash_bot(x):
            u = u_of(x)
            return lid_top(min(max(x, x0 - a), x0 + a)) - 0.0003 + (0.0016 * (u - 1) / 0.2 if u > 1 else 0.0)

        _strip(bm, xs_l, lash_top, lash_bot, 0.0026, dark, rows=1)
        # brow
        xs_b = [x0 + a * side * (-1.25 + 2.75 * i / n) for i in range(n + 1)]

        def brow_bot(x):
            u = u_of(x)
            return z0 + 0.0172 + 0.0050 * (1 - ((u - 0.30) / 1.25) ** 2)

        def brow_top(x):
            u = u_of(x)
            th = 0.0038 - 0.0024 * (u + 1.25) / 2.75
            return brow_bot(x) + th

        _strip(bm, xs_b, brow_top, brow_bot, 0.0016, hair, rows=1)
    # mouth
    zm = ZC + MOUTH_H * HH
    mw = 0.0170
    xs_m = [mw * (-1 + 2 * i / 10) for i in range(11)]

    def m_top(x):
        u = x / mw
        return zm + 0.0040 * max(0.0, 1 - u * u) ** 0.7 - 0.0006 * math.exp(-(u / 0.18) ** 2)

    def m_bot(x):
        u = x / mw
        return zm - 0.0052 * max(0.0, 1 - u * u) ** 0.8

    _strip(bm, xs_m, m_top, m_bot, 0.0012, lips)
    part.add(bm, orient=lambda c: Vector((0, -1, 0)))


# ---- hands ----------------------------------------------------------------------
def _hand_cage(bm, mat):
    """Right hand cage. +X to the fingertips, +Y thumb side, +Z back of hand."""
    xs = [-0.040, -0.008, 0.028, 0.064, 0.094]
    ws = [0.047, 0.052, 0.074, 0.086, 0.084]
    ts = [0.040, 0.036, 0.033, 0.030, 0.025]
    rings = []
    for x, w, t in zip(xs, ws, ts):
        top, bot = [], []
        for i in range(5):
            f = -0.5 + i / 4
            arch = 1.0 - 0.9 * (2 * f) ** 2 * 0.35
            top.append(bm.verts.new((x, w * f, t / 2 * arch)))
            bot.append(bm.verts.new((x, w * f, -t / 2 * arch)))
        rings.append(top + bot[::-1])        # T0..T4, B4..B0
    for k, (r0, r1) in enumerate(zip(rings, rings[1:])):
        for i in range(10):
            if k == 1 and i == 4:
                continue                      # thumb grows from this quad
            j = (i + 1) % 10
            quad(bm, r0[i], r0[j], r1[j], r1[i], mat)
    # thumb
    base = [rings[1][4], rings[2][4], rings[2][5], rings[1][5]]
    bc = sum((v.co for v in base), Vector()) / 4
    X = Vector((1, 0, 0))
    dth = Vector((0.62, 0.62, -0.30)).normalized()
    prev = base
    d = dth.copy()
    c = bc.copy()
    for seg, (step, a, b) in enumerate(((0.020, 0.0135, 0.0125), (0.026, 0.0118, 0.0108),
                                        (0.026, 0.0105, 0.0092), (0.014, 0.0070, 0.0062))):
        if seg >= 1:
            d = (d + Vector((0.20, -0.10, -0.06))).normalized()   # curl forward
        c = c + d * step
        e1 = (X - d * X.dot(d)).normalized()
        e2 = d.cross(e1)
        if e2.z < 0:
            e2 = -e2
        cur = [bm.verts.new(c - e1 * a + e2 * b), bm.verts.new(c + e1 * a + e2 * b),
               bm.verts.new(c + e1 * a - e2 * b), bm.verts.new(c - e1 * a - e2 * b)]
        bridge(bm, prev, cur, mat)
        prev = cur
    quad(bm, *prev, mat=mat)
    # fingers: pinky, ring, middle, index
    K = rings[-1]
    T, B = K[:5], K[5:][::-1]
    lengths = [0.058, 0.073, 0.080, 0.072]
    yaws = [-9.0, -3.5, 0.5, 5.0]
    scale = [0.86, 0.97, 1.0, 0.98]
    for i in range(4):
        slot = [T[i], T[i + 1], B[i + 1], B[i]]
        c = sum((v.co for v in slot), Vector()) / 4
        yaw = math.radians(yaws[i])
        pitch = math.radians(12.0)
        e1 = Vector((-math.sin(yaw), math.cos(yaw), 0.0))
        a = 0.0090 * scale[i]
        b = 0.0092 * scale[i]
        L = lengths[i]
        prev = slot
        pos = c.copy()
        last_s = 0.0
        for s, bend, taper in ((0.17, 0.0, 1.0), (0.44, 16.0, 0.96), (0.72, 12.0, 0.90),
                               (0.93, 0.0, 0.80), (1.0, 0.0, 0.50)):
            d = Vector((math.cos(yaw) * math.cos(pitch), math.sin(yaw) * math.cos(pitch), -math.sin(pitch)))
            pos = pos + d * (s - last_s) * L
            last_s = s
            e2 = d.cross(e1)
            if e2.z < 0:
                e2 = -e2
            cur = [bm.verts.new(pos - e1 * a * taper + e2 * b * taper),
                   bm.verts.new(pos + e1 * a * taper + e2 * b * taper),
                   bm.verts.new(pos + e1 * a * taper - e2 * b * taper),
                   bm.verts.new(pos - e1 * a * taper - e2 * b * taper)]
            bridge(bm, prev, cur, mat)
            prev = cur
            pitch += math.radians(bend)
        quad(bm, *prev, mat=mat)


def build_hands(part):
    skin = part.mi("CW_Skin")
    for side in (-1, 1):
        bm = part.new()
        _hand_cage(bm, skin)
        bm.transform(dims.hand_matrix(side))
        part.add(bm, subsurf=1)


def build_body():
    part = Part("Body", ["CW_Skin", "CW_EyeWhite", "CW_EyeDark", "CW_Lips", "CW_Hair"])
    head_tree, keep = build_head(part)
    build_ears(part)
    build_face(part)
    build_hands(part)
    return part, head_tree, keep
