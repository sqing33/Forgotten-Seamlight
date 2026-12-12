"""Tunic (with sleeves), trousers, boots, belts + pouch."""
import math

from mathutils import Vector

import dims
from dims import TORSO_E, TORSO_YC, torso_section
from geo import (TAU, Part, box, bridge, dome, fan, quad, ring, smoothstep,
                 spow, superellipse)

N = 16  # cage columns around the torso; col 0 = her left, 4 = back, 12 = front


def _sec(z, i, n=N, shrink=0.0, yc=TORSO_YC, zo=None):
    rx, yf, yb = torso_section(z)
    x, y = superellipse(TAU * i / n, rx - shrink, yf - shrink, yb - shrink, yc, TORSO_E, TORSO_E)
    return Vector((x, y, z if zo is None else zo))


# =============================================================== tunic
def build_tunic():
    part = Part("Tunic", ["CW_Tunic", "CW_Trim"])
    bm = part.new()
    TUNIC, TRIM = 0, 1
    zs = [0.815, 0.90, 0.98, 1.045, 1.085, 1.13, 1.19, 1.24, 1.285, 1.33, 1.375]
    order = [12, 13, 14, 15] + list(range(0, 12)) + [12]      # 17 entries: 12b ... 12a
    slit_dx = {0: 0.036, 1: 0.027, 2: 0.016, 3: 0.005}          # skirt slit half-gap per ring
    vneck = {9: (0.024, 1.318, 0.002), 10: (0.041, 1.366, 0.004)}  # ring -> (dx, z, y lift)
    A, B, C = 8, 9, 10
    rings = []
    for r, z in enumerate(zs):
        row = []
        for k, col in enumerate(order):
            if col == 12 and r in slit_dx:
                s = 1 if k == 0 else -1
                p = _sec(z, 12)
                p.x = s * slit_dx[r]
                # ragged hem: the skirt panels hang a touch lower at the front
                row.append(bm.verts.new(p))
            elif col == 12 and r in vneck:
                s = 1 if k == 0 else -1
                dx, zz, lift = vneck[r]
                p = _sec(zz, 12)
                row.append(bm.verts.new((s * dx, p.y + lift, zz)))
            elif col == 12:
                if k == 0:
                    zz = 1.262 if r == A else z
                    row.append(bm.verts.new(_sec(zz, 12)))
                else:
                    row.append(row[0])
            elif r == B and col in (0, 8):
                row.append(None)                                  # centre of the arm hole
            else:
                p = _sec(z, col)
                if r == 0:
                    p.z += 0.012 * math.sin(col * 2.4 + 0.7)       # slightly uneven hem
                if r == C:
                    # shoulder line: highest next to the neck, lower at the shoulder point
                    p.z += 0.016 * abs(math.sin(TAU * col / N)) ** 1.5
                row.append(bm.verts.new(p))
        rings.append(row)
    # neck opening ring D
    d_ang = {0: 0, 1: 25, 2: 50, 3: 72, 4: 90, 5: 108, 6: 130, 7: 155, 8: 180, 9: 196, 10: 210,
             11: 221, 13: 319, 14: 330, 15: 344}
    rowd = []
    for k, col in enumerate(order):
        ang = d_ang[col] if col != 12 else (310 if k == 0 else 230)
        a = math.radians(ang)
        x = 0.082 * math.cos(a)
        y = 0.004 + (0.064 if math.sin(a) > 0 else 0.078) * math.sin(a)
        rowd.append(bm.verts.new((x, y, 1.412 + 0.017 * math.sin(a))))
    rings.append(rowd)
    D = len(rings) - 1

    def hole(r, k):
        """faces removed for the arm holes: ring pair r..r+1, strip k..k+1"""
        if r not in (A, B):
            return False
        c0, c1 = order[k], order[k + 1]
        return {c0, c1} in ({15, 0}, {0, 1}, {7, 8}, {8, 9})

    for r in range(len(rings) - 1):
        for k in range(16):
            if hole(r, k):
                continue
            quad(bm, rings[r][k], rings[r][k + 1], rings[r + 1][k + 1], rings[r + 1][k], TUNIC)

    def at(r, col):
        return rings[r][order.index(col)]

    # hem: turn the edge inward so it has thickness
    hem = []
    for k, v in enumerate(rings[0]):
        c = Vector((0, TORSO_YC, v.co.z))
        d = (c - v.co)
        d.z = 0
        hem.append(bm.verts.new(v.co + d.normalized() * 0.010 + Vector((0, 0, 0.004))))
    for k in range(16):
        quad(bm, rings[0][k], rings[0][k + 1], hem[k + 1], hem[k], TUNIC)

    # collar: raised trim band around the neck and down the V
    loop = list(rings[D]) + [rings[C][16], rings[B][16], rings[A][16], rings[B][0], rings[C][0]]
    nD = len(rings[D])
    l1, l2, l3 = [], [], []
    for i, v in enumerate(loop):
        p = v.co
        if i < nD:
            rad = Vector((p.x, p.y - 0.004, 0)).normalized()
            w = 1.0 if 0 < i < nD - 1 else 0.6
            p1 = p - rad * 0.006 * w + Vector((0, 0, 0.016 * w))
            p2 = p1 - rad * 0.006 + Vector((0, 0, -0.002))
            p3 = p2 - rad * 0.002 + Vector((0, 0, -0.020))
        elif v is rings[A][16]:
            p1 = p + Vector((0, -0.006, 0.012))
            p2 = p1 + Vector((0, 0.002, 0.005))
            p3 = p2 + Vector((0, 0.010, 0.002))
        else:
            s = 1 if p.x > 0 else -1
            p1 = p + Vector((-s * 0.010, -0.006, 0.003))
            p2 = p1 + Vector((-s * 0.005, 0.002, 0.0))
            p3 = p2 + Vector((-s * 0.001, 0.010, -0.002))
        l1.append(bm.verts.new(p1))
        l2.append(bm.verts.new(p2))
        l3.append(bm.verts.new(p3))
    bridge(bm, loop, l1, TRIM)
    bridge(bm, l1, l2, TRIM)
    bridge(bm, l2, l3, TRIM)

    # sleeves
    arm_rings = [(0.070, 0.056, TUNIC), (0.130, 0.051, TUNIC), (0.200, 0.047, TUNIC),
                 (0.250, 0.0445, TUNIC), (0.280, 0.044, TUNIC), (0.310, 0.0435, TUNIC),
                 (0.380, 0.042, TUNIC), (0.455, 0.038, TUNIC), (0.500, 0.036, TUNIC),
                 (0.506, 0.0405, TRIM), (0.548, 0.0395, TRIM), (0.551, 0.031, TRIM),
                 (0.532, 0.028, TRIM)]
    for side in (1, -1):
        if side == 1:
            prev = [at(A, 0), at(A, 1), at(B, 1), at(C, 1), at(C, 0), at(C, 15), at(B, 15), at(A, 15)]
        else:
            prev = [at(A, 8), at(A, 7), at(B, 7), at(C, 7), at(C, 8), at(C, 9), at(B, 9), at(A, 9)]
        for d, r, mat in arm_rings:
            cur = ring(bm, dims.arm_ring(side, d, r, 8))
            bridge(bm, prev, cur, mat)
            prev = cur
    part.add(bm, subsurf=1)

    # front seam + toggles, laid on the finished surface
    tree = part.bvh()

    def front(x, z):
        loc, _n, _i, _d = tree.ray_cast(Vector((x, -1.0, z)), Vector((0, 1, 0)))
        return loc if loc is not None else Vector((x, TORSO_YC - 0.1, z))

    bm = part.new()
    zs_seam = [1.238 - i * (1.238 - 1.112) / 6 for i in range(7)]
    prev = None
    for z in zs_seam:
        cur = [bm.verts.new(front(-0.0032, z) + Vector((0, -0.0016, 0))),
               bm.verts.new(front(0.0032, z) + Vector((0, -0.0016, 0)))]
        if prev:
            quad(bm, prev[0], prev[1], cur[1], cur[0], TRIM)
        prev = cur
    for z in (1.222, 1.188, 1.154, 1.122):
        xs = [-0.018, -0.009, 0.0, 0.009, 0.018]
        top = [bm.verts.new(front(x, z + 0.0026) + Vector((0, -0.0026, 0))) for x in xs]
        bot = [bm.verts.new(front(x, z - 0.0026) + Vector((0, -0.0026, 0))) for x in xs]
        for i in range(4):
            quad(bm, bot[i], bot[i + 1], top[i + 1], top[i], TRIM)
        for sx in (-0.019, 0.019):
            dome(bm, front(sx, z) + Vector((0, -0.0005, 0)), Vector((0, -1, 0)), Vector((1, 0, 0)),
                 Vector((0, 0, 1)), 0.0048, 0.0058, 0.0058, n=6, rings_n=2, mat=TRIM)
    part.add(bm, orient=lambda c: Vector((0, -1, 0)))
    return part


# =============================================================== trousers
def build_trousers():
    part = Part("Trousers", ["CW_Trousers"])
    bm = part.new()
    yc = dims.LEG_YC
    pel = []
    for z, shrink in ((1.07, 0.012), (1.00, 0.013), (0.93, 0.014), (0.862, 0.016)):
        pel.append(ring(bm, [_sec(z, i, shrink=shrink, yc=yc) for i in range(N)]))
    for a, b in zip(pel, pel[1:]):
        bridge(bm, a, b, 0)
    crotch = bm.verts.new((0.0, yc, 0.800))
    legs = [  # z, cx, rx, ry front, ry back
        (0.775, 0.0900, 0.087, 0.088, 0.092),
        (0.700, 0.0905, 0.080, 0.082, 0.085),
        (0.620, 0.0920, 0.071, 0.074, 0.075),
        (0.550, 0.0940, 0.062, 0.066, 0.064),
        (0.500, 0.0955, 0.057, 0.063, 0.056),
        (0.450, 0.0970, 0.053, 0.056, 0.057),
        (0.385, 0.0985, 0.051, 0.050, 0.057),
    ]
    P = pel[-1]
    for side in (1, -1):
        cols = [12, 13, 14, 15, 0, 1, 2, 3, 4] if side == 1 else [12, 11, 10, 9, 8, 7, 6, 5, 4]
        prev = [crotch] + [P[c] for c in cols]
        for z, cx, rx, ryf, ryb in legs:
            pts = []
            for k in range(10):
                phi = math.radians(180 + 36 * k)
                c, s = math.cos(phi), math.sin(phi)
                pts.append((side * (cx + rx * c), yc + (ryb if s > 0 else ryf) * s, z))
            cur = ring(bm, pts)
            bridge(bm, prev, cur, 0)
            prev = cur
    part.add(bm, subsurf=1)
    return part


# =============================================================== boots
def build_boots():
    part = Part("Boots", ["CW_Boots"])
    n = 20
    yc = dims.LEG_YC + 0.003
    toe_out = math.radians(12.0)
    # z, rx, r front, r back, front exponent
    rows = [
        (0.412, 0.0575, 0.0575, 0.0590, 1.0),   # inner lip
        (0.442, 0.0660, 0.0670, 0.0670, 1.0),   # rim, inner edge
        (0.444, 0.0790, 0.0810, 0.0790, 1.0),   # rim, outer edge
        (0.395, 0.0770, 0.0790, 0.0770, 1.0),   # cuff
        (0.348, 0.0735, 0.0750, 0.0735, 1.0),   # cuff lower edge
        (0.344, 0.0590, 0.0575, 0.0610, 1.0),   # under the cuff
        (0.310, 0.0560, 0.0540, 0.0600, 1.0),
        (0.250, 0.0520, 0.0500, 0.0560, 1.0),
        (0.190, 0.0470, 0.0460, 0.0500, 1.0),
        (0.140, 0.0430, 0.0440, 0.0460, 1.0),
        (0.105, 0.0410, 0.0460, 0.0460, 1.0),   # ankle
        (0.085, 0.0425, 0.0980, 0.0470, 0.90),  # foot contours
        (0.068, 0.0450, 0.1320, 0.0490, 0.78),
        (0.050, 0.0500, 0.1600, 0.0500, 0.72),
        (0.030, 0.0520, 0.1760, 0.0510, 0.70),
        (0.012, 0.0520, 0.1860, 0.0510, 0.70),
        (0.000, 0.0490, 0.1820, 0.0480, 0.70),
    ]
    for side in (-1, 1):
        bm = part.new()
        rings = []
        for ri, (z, rx, rf, rb, ef) in enumerate(rows):
            cx = side * (0.0985 + (0.44 - z) * 0.004)
            w_toe = smoothstep(0.17, 0.085, z)
            ang = side * toe_out * w_toe
            ca, sa = math.cos(ang), math.sin(ang)
            pts = []
            for k in range(n):
                th = TAU * k / n
                x, y = superellipse(th, rx, rf, rb, 0.0, ef, 1.0)
                # toe-out: rotate the contour about the ankle axis
                xr = x * ca - y * sa
                yr = x * sa + y * ca
                zz = z
                fr = max(0.0, -math.sin(th))
                if ri in (1, 2):
                    zz += 0.016 * fr ** 2            # cuff rises at the front
                elif ri == 3:
                    zz += 0.004 * fr ** 2
                elif ri in (4, 5):
                    zz -= 0.014 * fr ** 4            # and dips to a point below
                if z <= 0.012:
                    # arch between heel and ball, so the heel reads from the side
                    zz += 0.013 * smoothstep(0.022, 0.004, y) * smoothstep(-0.095, -0.070, y)
                pts.append((cx + xr, yc + yr, zz))
            rings.append(ring(bm, pts))
        for a, b in zip(rings, rings[1:]):
            bridge(bm, a, b, 0)
        last = rings[-1]
        c = sum((v.co for v in last), Vector()) / n
        fan(bm, last, c, 0)
        part.add(bm)
    return part


# =============================================================== belts
def build_belts(ctx):
    part = Part("Belts", ["CW_Leather", "CW_Metal", "CW_Trim"])
    LEATHER, METAL, TRIM = 0, 1, 2
    tree = ctx["tunic_tree"]
    yc = TORSO_YC
    segs = 32

    def radial(theta):
        return Vector((math.cos(theta), math.sin(theta), 0.0))

    def surf_radius(theta, z):
        rad = radial(theta)
        o = Vector((0, yc, z)) + rad * 0.30
        loc, nor, _i, _d = tree.ray_cast(o, -rad)
        if loc is None or nor.dot(rad) < 0.05:
            return None
        return (loc - Vector((0, yc, z))).dot(rad)

    def surf_ring(zfn, thetas):
        rs = [surf_radius(t, zfn(t)) for t in thetas]
        m = len(rs)
        for i in range(m):                      # fill gaps (e.g. the skirt slit)
            if rs[i] is None:
                a = b = None
                for d in range(1, m):
                    if a is None and rs[(i - d) % m] is not None:
                        a = rs[(i - d) % m]
                    if b is None and rs[(i + d) % m] is not None:
                        b = rs[(i + d) % m]
                    if a is not None and b is not None:
                        break
                rs[i] = ((a or b or 0.12) + (b or a or 0.12)) / 2
        return rs

    def band(zfn, half_h, off, thetas, mat, closed=True):
        bm = part.new()
        rows = []
        for dz, o in ((-half_h - 0.0018, 0.0003), (-half_h, off), (half_h, off), (half_h + 0.0018, 0.0003)):
            rs = surf_ring(lambda t: zfn(t) + dz, thetas)
            rows.append(ring(bm, [Vector((0, yc, zfn(t) + dz)) + radial(t) * (r + o)
                                  for t, r in zip(thetas, rs)]))
        for a, b in zip(rows, rows[1:]):
            bridge(bm, a, b, mat, closed)
        part.add(bm, orient=lambda c: Vector((c.x, c.y - yc, 0)))

    thetas = [TAU * (k + 0.5) / segs for k in range(segs)]
    z1 = 1.085
    band(lambda t: z1, 0.0185, 0.0062, thetas, LEATHER)
    z2 = lambda t: 1.004 + 0.036 * math.cos(t - math.radians(8))  # noqa: E731  high on her left, low on her right
    band(z2, 0.0115, 0.0052, thetas, LEATHER)

    # buckle: rectangular frame + prong
    bm = part.new()
    front_r = surf_radius(1.5 * math.pi + 0.06, z1) or 0.09
    bc = Vector((0.0, yc - front_r - 0.0095, z1))
    W, H, T = 0.027, 0.031, 0.0085
    corners = [(-1, -1), (1, -1), (1, 1), (-1, 1)]
    secs = []
    for sx, sz in corners:
        o = Vector((sx * W, 0, sz * H))
        i = Vector((sx * (W - T), 0, sz * (H - T)))
        secs.append(ring(bm, [bc + o + Vector((0, -0.004, 0)), bc + o + Vector((0, 0.004, 0)),
                              bc + i + Vector((0, 0.004, 0)), bc + i + Vector((0, -0.004, 0))]))
    for k in range(4):
        bridge(bm, secs[k], secs[(k + 1) % 4], METAL, smooth=False)
    box(bm, bc + Vector((0.004, -0.003, 0)), (W - 0.004, 0.0022, 0.0028), mat=METAL)
    part.add(bm)

    # hanging strap end of the lower belt, her left front
    bm = part.new()
    th0 = math.radians(292)
    half = 0.011 / 0.13
    prev = None
    ztop = z2(th0) + 0.004
    for i, (dz, wscale) in enumerate(((0.0, 1.0), (-0.025, 1.0), (-0.05, 1.0), (-0.072, 1.0), (-0.088, 0.1))):
        z = ztop + dz
        cur = []
        for s in (-1, 1):
            t = th0 + s * half * wscale
            r = surf_radius(t, z) or 0.14
            cur.append(bm.verts.new(Vector((0, yc, z)) + radial(t) * (r + 0.0075)))
        if prev:
            quad(bm, prev[0], prev[1], cur[1], cur[0], LEATHER)
        prev = cur
    part.add(bm, orient=lambda c: Vector((c.x, c.y - yc, 0)), solidify={"thickness": 0.004})
    bm = part.new()
    r = surf_radius(th0, ztop - 0.06) or 0.14
    dome(bm, Vector((0, yc, ztop - 0.06)) + radial(th0) * (r + 0.0075), radial(th0),
         Vector((-math.sin(th0), math.cos(th0), 0)), Vector((0, 0, 1)), 0.004, 0.0045, 0.0045,
         n=6, rings_n=2, mat=METAL)
    part.add(bm)

    # pouch on her right hip
    thp = math.radians(228)
    zb = z2(thp)
    rt = surf_radius(thp, zb) or 0.15
    rb = surf_radius(thp, zb - 0.115) or 0.17
    p_top = Vector((0, yc, zb)) + radial(thp) * rt
    p_bot = Vector((0, yc, zb - 0.115)) + radial(thp) * rb
    up = (p_top - p_bot).normalized()
    nrm = (radial(thp) - up * up.dot(radial(thp))).normalized()
    tan = up.cross(nrm).normalized()
    hw, hh, depth = 0.054, 0.066, 0.046
    pc = p_top - up * (hh - 0.012) + nrm * 0.002

    def pouch_pt(a, size, dn):
        c, s = math.cos(a), math.sin(a)
        tu = spow(c, 0.55) * hw * size
        vu = spow(s, 0.55) * hh * size
        belly = 1.0 - 0.28 * (vu / hh + 1) / 2          # deeper at the bottom
        return pc + tan * tu + up * vu + nrm * (dn * depth * belly)

    bm = part.new()
    m = 20
    rr = []
    for size, dn in ((1.0, -0.15), (1.0, 0.72), (0.95, 0.92), (0.80, 1.0)):
        rr.append(ring(bm, [pouch_pt(TAU * k / m, size, dn) for k in range(m)]))
    for a, b in zip(rr, rr[1:]):
        bridge(bm, a, b, LEATHER)
    fan(bm, rr[-1], pc + nrm * depth * 0.90 + up * (-0.2 * hh), LEATHER)
    part.add(bm)

    # flap
    bm = part.new()
    cols, rows_n = 8, 5
    grid = []
    for i in range(cols + 1):
        tu = -1.05 + 2.1 * i / cols
        v_low = -0.12 - 0.30 * (1 - abs(tu / 1.05) ** 2.2)      # rounded lower edge
        v_high = 1.04
        col = []
        for j in range(rows_n + 1):
            f = j / rows_n
            vu = v_low + (v_high - v_low) * f
            belly = 1.0 - 0.28 * (vu + 1) / 2
            edge = max(abs(tu) / 1.05, max(0.0, vu / 1.06)) ** 6
            dn = depth * belly * (1.0 - 0.22 * edge) + 0.0065
            if j == rows_n:
                dn *= 0.55                                      # wraps over the top
            col.append(bm.verts.new(pc + tan * (tu * hw) + up * (vu * hh) + nrm * dn))
        grid.append(col)
    for i in range(cols):
        for j in range(rows_n):
            quad(bm, grid[i][j], grid[i + 1][j], grid[i + 1][j + 1], grid[i][j + 1], LEATHER)
    part.add(bm, orient=lambda c: nrm, solidify={"thickness": 0.005})
    bm = part.new()
    sc = pc + up * (-0.30 * hh) + nrm * (depth * 0.86 + 0.0065)
    dome(bm, sc, nrm, tan, up, 0.005, 0.0062, 0.0062, n=8, rings_n=2, mat=METAL)
    part.add(bm)
    return part
