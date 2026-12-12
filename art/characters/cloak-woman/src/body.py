"""Skin: head + neck + chest bib, ears, flat face features, hands."""
import math

from mathutils import Vector

import dims
from geo import (TAU, Part, Spline, bridge, bvh_from_bm, fan, quad, ring,
                 smoothstep, superellipse)

ZC, HH = dims.Z_CHIN, dims.HEAD_H

# ---- head profile tables, keyed by h = (z - chin) / head height -------------
# A soft oval: widest at the cheekbones, tapering through a narrow jaw to a small chin.
FRONT = Spline([(0.0, -0.0700), (0.045, -0.0835), (0.095, -0.0825), (0.135, -0.0872),
                (0.165, -0.0880), (0.20, -0.0885), (0.24, -0.0895), (0.31, -0.0905),
                (0.40, -0.0895), (0.47, -0.0885), (0.55, -0.0945),
                (0.68, -0.0960), (0.80, -0.0900), (0.88, -0.0760), (0.94, -0.0570),
                (0.98, -0.0340)])
BACK = Spline([(0.0, 0.050), (0.10, 0.058), (0.20, 0.068), (0.32, 0.078), (0.45, 0.085),
               (0.58, 0.088), (0.70, 0.088), (0.80, 0.082), (0.88, 0.068), (0.94, 0.050),
               (0.98, 0.030)])
HALFW = Spline([(0.0, 0.0400), (0.06, 0.0460), (0.12, 0.0510), (0.20, 0.0560), (0.28, 0.0605),
                (0.36, 0.0645), (0.46, 0.0675), (0.56, 0.0690), (0.66, 0.0700), (0.74, 0.0690),
                (0.82, 0.0640), (0.88, 0.0550), (0.94, 0.0400), (0.98, 0.0240)])
EFRONT = Spline([(0.0, 1.05), (0.08, 1.00), (0.20, 0.94), (0.35, 0.88), (0.60, 0.86), (1.0, 0.88)])
NOSE = Spline([(0.215, 0.0), (0.238, 0.0030), (0.258, 0.0120), (0.278, 0.0225), (0.298, 0.0235),
               (0.33, 0.0160), (0.39, 0.0080), (0.45, 0.0030), (0.50, 0.0)])
HEAD_YC = 0.004
EYE_H = 0.47           # eye line at about half the head height
EYE_X = 0.0320
MOUTH_H = 0.165
JAW_H = 0.20           # height of the jaw angle; the jawline runs from there down to the chin
NORMAL_C = Vector((0.0, 0.085, ZC + 0.46 * HH))   # face shading normals radiate from here


def _bumps(x, h):
    """Forward (-Y) displacement of face features at lateral x, height h."""
    d = 0.0
    if 0.215 < h < 0.50:
        w = 0.0125 if h < 0.33 else 0.0125 - (h - 0.33) / 0.17 * 0.004
        d += NOSE(h) * math.exp(-(x / w) ** 2)
    # lips and chin: these only shape the profile, the face normals keep the front view flat
    d += 0.0040 * math.exp(-(x / 0.017) ** 2 - ((h - 0.186) / 0.020) ** 2)        # upper lip
    d += 0.0052 * math.exp(-(x / 0.016) ** 2 - ((h - 0.142) / 0.022) ** 2)        # fuller lower lip
    d += 0.0022 * math.exp(-(x / 0.020) ** 2 - ((h - 0.050) / 0.040) ** 2)        # chin
    for sx in (-1, 1):                                                              # eye sockets
        d -= 0.0020 * math.exp(-((x - sx * EYE_X) / 0.018) ** 2 - ((h - EYE_H + 0.01) / 0.06) ** 2)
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
TOP_ROWS = [0.36, 0.40, 0.44, 0.48, 0.53, 0.59, 0.66, 0.73, 0.80, 0.86, 0.91, 0.95, 0.98]
# rings between the jawline and the first planar ring, as heights at the face centre:
# closely spaced through chin, lips and nose so the profile has definition
FACE_ROWS = [0.0, 0.030, 0.060, 0.090, 0.115, 0.135, 0.150, 0.165, 0.178, 0.192, 0.210,
             0.232, 0.250, 0.265, 0.280, 0.295, 0.312, 0.335]


def head_thetas(n=HEAD_COLS, warp=0.38):
    out = []
    for j in range(n):
        phi = TAU * j / n
        out.append(phi - warp * math.sin(phi - 1.5 * math.pi))
    return out


def jaw_h(theta):
    s = math.sin(theta)
    if s < 0:
        return JAW_H * (1 - (-s) ** 1.25)
    return JAW_H + 0.02 * s


def _neck_ring(z, rx, rf, rb, thetas, yc=0.012):
    return [Vector((*superellipse(th, rx, rf, rb, yc, 1.0, 1.0), z)) for th in thetas]


def build_head(part):
    """Returns a BVH of the bare head (for hair projection)."""
    bm = part.new()
    skin = part.mi("CW_Skin")
    thetas = head_thetas()
    rings = []
    # chest bib (hidden under the tunic, visible in the V neck) and neck base
    for z, shrink, wmax in ((1.225, 0.010, 0.106), (1.275, 0.010, 0.108), (1.325, 0.011, 0.104)):
        rx, yf, yb = dims.torso_section(z)
        rx = min(rx - shrink, wmax)
        pts = []
        for th in thetas:
            x, y = superellipse(th, rx, yf - shrink, yb - shrink, dims.TORSO_YC, dims.TORSO_E, dims.TORSO_E)
            pts.append((x, y, z))
        rings.append(ring(bm, pts))
    rings.append(ring(bm, _neck_ring(1.352, 0.090, 0.066, 0.066, thetas, 0.004)))   # shoulder slope
    rings.append(ring(bm, _neck_ring(1.372, 0.047, 0.042, 0.046, thetas)))
    rings.append(ring(bm, _neck_ring(1.396, 0.0405, 0.036, 0.042, thetas)))
    neck = _neck_ring(ZC - 0.014, 0.0385, 0.038, 0.040, thetas)
    rings.append(ring(bm, neck))
    jaw = [head_point(th, jaw_h(th)) for th in thetas]
    rings.append(ring(bm, [Vector((n.x, n.y, n.z + 0.006)).lerp(
        Vector((j.x, j.y, n.z + 0.006)), 0.22) for j, n in zip(jaw, neck)]))
    shelf = []
    for th, j, n in zip(thetas, jaw, neck):
        # underside of the jaw, running back to the neck. Under the chin it rises a little, which
        # makes the front of the jawline a true contour (outline + shadow on the neck); toward
        # the jaw angle it turns down instead, so that line fades out before it reaches the ear.
        p = j.lerp(n, 0.55)
        front = smoothstep(0.15, 0.45, max(0.0, -math.sin(th)))
        p.z = j.z + 0.003 * front - 0.012 * (1 - front)
        shelf.append(p)
    rings.append(ring(bm, shelf))
    for hf in FACE_ROWS:
        f = hf / TOP_ROWS[0]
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


def face_normal(co, n):
    """Toon-face trick: bend the shading normals of the face toward a sphere so cheek, jaw and
    forehead shade as one soft form, whatever the nose and lips do in profile. Only the
    underside of the jaw keeps its real normals, which is what puts the neck in shadow."""
    h = (co.z - ZC) / HH
    if h < -0.02 or h > 1.1 or abs(co.x) > 0.11:
        return None
    th = math.atan2(co.y - HEAD_YC, co.x)
    above = h - jaw_h(th)
    if n.z < -0.64 and above < 0.03:
        return None
    w = smoothstep(-0.012, 0.012, above) * smoothstep(0.050, 0.005, co.y)
    if w <= 0.0:
        return None
    s = (co - NORMAL_C).normalized()
    return (n * (1 - w) + s * w).normalized()


def build_ears(part):
    skin, dark = part.mi("CW_Skin"), part.mi("CW_EyeDark")
    for side in (-1, 1):
        zc = ZC + 0.385 * HH
        base = Vector((side * (HALFW(0.385) - 0.004), 0.016, zc))
        out = Vector((side * 0.92, 0.38, 0.0)).normalized()
        up = Vector((0.0, 0.22, 1.0)).normalized()
        fwd = (up.cross(out) * -side).normalized()          # toward the face
        ra, rv = 0.014, 0.026

        def ear_pt(frac, psi, lift=0.0, base=base, out=out, up=up, fwd=fwd):
            """frac 0 = crown of the ear .. 1 = where it meets the head; psi 0 = toward the face, 90 deg = up."""
            phi = (math.pi / 2) * frac
            ru = 0.0105 * (1.0 + 0.25 * math.sin(psi))       # wider at the top, narrow at the lobe
            return (base + out * (ra * math.cos(phi) + lift) + fwd * (ru * math.sin(phi) * math.cos(psi))
                    + up * (rv * math.sin(phi) * math.sin(psi)))

        bm = part.new()
        n = 12
        rr = [ring(bm, [ear_pt(i / 3, TAU * k / n) for k in range(n)]) for i in (3, 2, 1)]
        for a_, b_ in zip(rr, rr[1:]):
            bridge(bm, a_, b_, skin)
        fan(bm, rr[-1], ear_pt(0.0, 0.0), skin)
        part.add(bm)
        # one inner line: the fold of the ear, a C that opens toward the face
        bm = part.new()
        prev = None
        for i in range(13):
            psi = math.radians(55 + 200 * i / 12)
            wdt = 0.06 * math.sin(math.pi * i / 12) ** 0.5   # tapers to a point at both ends
            cur = [bm.verts.new(ear_pt(0.58 - wdt, psi, 0.0009)), bm.verts.new(ear_pt(0.58 + wdt, psi, 0.0009))]
            if prev:
                quad(bm, prev[0], prev[1], cur[1], cur[0], dark)
            prev = cur
        part.add(bm, orient=lambda c, o=out: o)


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
    a = 0.0200                              # half width of an eye
    n = 10
    for side in (-1, 1):
        x0 = side * EYE_X

        def u_of(x):
            return (x - x0) / a * side          # -1 inner corner .. +1 outer corner

        def lid_top(x):
            u = u_of(x)
            return z0 + 0.0090 * max(0.0, 1 - u * u) ** 0.62 + 0.0016 * u

        def lid_bot(x):
            u = u_of(x)
            return z0 - 0.0058 * max(0.0, 1 - u * u) ** 0.85 + 0.0016 * u

        xs = [x0 + a * (-1 + 2 * i / n) for i in range(n + 1)]
        _strip(bm, xs, lid_top, lid_bot, 0.0010, white)
        # iris, clipped by the lids
        ri = 0.0092
        zi = z0 + 0.0020
        xi = x0 - side * 0.0008

        def iris_top(x):
            return min(lid_top(x), zi + math.sqrt(max(1e-9, ri * ri - (x - xi) ** 2)))

        def iris_bot(x):
            return max(lid_bot(x), zi - math.sqrt(max(1e-9, ri * ri - (x - xi) ** 2)))

        xs_i = [xi + ri * math.sin(-math.pi / 2 + math.pi * i / 8) for i in range(9)]
        _strip(bm, xs_i, iris_top, iris_bot, 0.0016, dark)
        # small highlight, on the side the key light comes from
        rh = 0.0024
        xh, zh = xi - 0.0034, zi + 0.0030
        xs_h = [xh + rh * math.sin(-math.pi / 2 + math.pi * i / 4) for i in range(5)]
        _strip(bm, xs_h, lambda x: zh + math.sqrt(max(1e-9, rh * rh - (x - xh) ** 2)),
               lambda x: zh - math.sqrt(max(1e-9, rh * rh - (x - xh) ** 2)), 0.0022, white, rows=1)
        # upper lid: a dark line, thickest over the outer half, with a short wing
        xs_l = [x0 + a * side * (-1.0 + 2.22 * i / n) for i in range(n + 1)]

        def lid_line(x):
            return lid_top(min(max(x, x0 - a), x0 + a))

        def lash_top(x):
            u = u_of(x)
            return lid_line(x) + 0.0016 + 0.0020 * smoothstep(-1.0, 0.6, u) + (0.0014 * (u - 1) / 0.22 if u > 1 else 0.0)

        def lash_bot(x):
            u = u_of(x)
            return lid_line(x) - 0.0004 + (0.0026 * (u - 1) / 0.22 if u > 1 else 0.0)

        _strip(bm, xs_l, lash_top, lash_bot, 0.0022, dark, rows=1)
        # brow: thin, arched, close above the eye
        xs_b = [x0 + a * side * (-1.10 + 2.40 * i / n) for i in range(n + 1)]

        def brow_bot(x):
            u = u_of(x)
            return z0 + 0.0158 + 0.0052 * (1 - ((u - 0.20) / 1.25) ** 2)

        def brow_top(x):
            u = u_of(x)
            return brow_bot(x) + 0.0030 - 0.0019 * (u + 1.10) / 2.40

        _strip(bm, xs_b, brow_top, brow_bot, 0.0014, hair, rows=1)
    # mouth: small, upper lip with a slight bow
    zm = ZC + MOUTH_H * HH
    mw = 0.0140
    xs_m = [mw * (-1 + 2 * i / 10) for i in range(11)]

    def m_top(x):
        u = x / mw
        return zm + 0.0036 * max(0.0, 1 - u * u) ** 0.7 - 0.0007 * math.exp(-(u / 0.18) ** 2)

    def m_bot(x):
        u = x / mw
        return zm - 0.0048 * max(0.0, 1 - u * u) ** 0.8

    _strip(bm, xs_m, m_top, m_bot, 0.0010, lips)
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
    part.normal_fn = face_normal
    part.no_line_fn = lambda mat_index: mat_index != 0      # eyes, brows, lips: no ink outline
    return part, head_tree, keep
