"""Hooded cloak: shoulder mantle + back panel as one regular grid, hood (down)
as a rolled cowl with a hanging bag, clasp at the throat."""
import math

from mathutils import Vector

import dims
from geo import (TAU, Part, Spline, bridge, box, dome, fan, lerp, push_out, quad,
                 ring, smooth_noise, smoothstep, tri)

M = 57          # columns of the hanging part (her left -> around the back -> her right)
W = 7           # extra columns per side that only cover the shoulder (the "wings")
K = 7           # mantle rows between the neck ring and the rim
NR = 22         # rows of the hanging part
THICK = 0.006
CLEAR = 0.013
WING_R = 0.064

# hanging part cross-sections: z -> (half width, depth, centre y, end angle deg)
# end angle > 0: the side edge stays behind the arm; < 0: it wraps forward.
PROFILE = Spline([
    (0.26, (0.320, 0.235, 0.000, -30.0)),
    (0.50, (0.310, 0.215, 0.004, -27.0)),
    (0.75, (0.300, 0.190, 0.010, -19.0)),
    (0.95, (0.292, 0.160, 0.015, -6.0)),
    (1.10, (0.286, 0.145, 0.020, 8.0)),
    (1.20, (0.285, 0.135, 0.025, 17.0)),
    (1.31, (0.285, 0.128, 0.025, 19.0)),
])


def _rim_z(u):
    """The rim sits high on the back and lower where it meets the arms."""
    return 1.31 - 0.073 * abs(2 * u - 1) ** 2.5


def _fold(u):
    """Pipe folds: flat crests with steep flanks, so a two-tone shader bands them."""
    x = TAU * u
    s = 0.76 * math.sin(6.0 * x + 0.9) + 0.24 * math.sin(10.5 * x + 2.1)
    pleat = math.tanh(2.5 * s) / math.tanh(2.5)
    env = smoothstep(0.0, 0.05, u) * smoothstep(1.0, 0.95, u)     # front edges hang straight
    return (0.85 * pleat + 0.20 * math.sin(3.2 * x + 4.0)) * env


def _hang_point(u, z, depth01):
    a, b, yc, e = PROFILE(z)
    psi0 = math.radians(e)
    psi = psi0 + (math.pi - 2 * psi0) * u
    c, s = math.cos(psi), math.sin(psi)
    p = Vector((a * c, yc + b * s, z))
    nrm = Vector((b * c, a * s, 0.0)).normalized()
    amp = 0.002 + 0.048 * depth01 ** 0.9
    return p + nrm * (amp * _fold(u))


def _neck_point(col, ncols):
    """Neck ring of the mantle, hidden under the cowl."""
    front = Spline([(0.0, (0.022, -0.104, 1.338)), (0.35, (0.058, -0.086, 1.364)),
                    (0.70, (0.088, -0.046, 1.392)), (1.0, (0.098, 0.004, 1.405))])
    if col < W:
        x, y, z = front(col / W)
        return Vector((x, y, z))
    if col >= ncols - W:
        x, y, z = front((ncols - 1 - col) / W)
        return Vector((-x, y, z))
    psi = math.pi * (col - W) / (M - 1)
    return Vector((0.098 * math.cos(psi), 0.004 + 0.088 * math.sin(psi), 1.405 + 0.012 * math.sin(psi)))


def _wing_rim(side):
    """Rim points of one shoulder wing, from the front edge to the back."""
    def arm(psi_deg, d):
        c, _a, u, v = dims.arm_frame(side, d)
        psi = math.radians(psi_deg)
        return c + u * (WING_R * math.cos(psi)) + v * (WING_R * math.sin(psi))
    # the rim is cut on a slant: short over the top of the arm, longer in front and behind,
    # so it runs smoothly into the side edge of the hanging part (which starts near arm(100, 0.17))
    return [Vector((side * 0.088, -0.136, 1.284)),
            Vector((side * 0.152, -0.110, 1.243)),
            arm(292, 0.20), arm(256, 0.18), arm(218, 0.14), arm(180, 0.11), arm(140, 0.14)]


def build_cloak(ctx):
    part = Part("Cloak", ["CW_CloakGreen", "CW_CloakInner", "CW_Metal"])
    GREEN, INNER, METAL = 0, 1, 2
    tunic, body = ctx["tunic_tree"], ctx["body_tree"]
    ncols = M + 2 * W

    # ------------------------------------------------ rim + hanging rows
    hem_noise = smooth_noise(M, 11, passes=1)
    hem_low = smooth_noise(M, 5, passes=4)

    def hem_z(j):
        u = j / (M - 1)
        z = 0.292 + 0.030 * hem_low[j] * 3 + 0.016 * hem_noise[j] - 0.006 * math.cos(TAU * u)
        if j % 9 == 4:
            z += 0.022                              # a few torn notches
        return z

    hang = []   # hang[r][j]
    for r in range(NR + 1):
        row = []
        f = r / NR
        for j in range(M):
            z = lerp(_rim_z(j / (M - 1)), hem_z(j), f)
            row.append(_hang_point(j / (M - 1), z, f))
        hang.append(row)

    rim = _wing_rim(1) + hang[0] + _wing_rim(-1)[::-1]
    neck = [_neck_point(c, ncols) for c in range(ncols)]

    # ------------------------------------------------ mantle: drape over the shoulders
    def ground(x, y):
        loc, _n, _i, _d = tunic.ray_cast(Vector((x, y, 1.62)), Vector((0, 0, -1)))
        return loc.z + CLEAR if loc is not None else -1.0

    mant = []
    for k in range(K + 1):
        s = k / K
        row = []
        for c in range(ncols):
            p = neck[c].lerp(rim[c], s ** 0.92)
            # cloth sags between neck and rim, then rests on whatever is below
            p.z = lerp(neck[c].z, rim[c].z, s ** 1.6)
            row.append(p)
        mant.append(row)
    for _it in range(3):
        for k in range(K + 1):
            for c in range(ncols):
                wing = c < W or c >= ncols - W
                if k == K and not wing:
                    continue                           # rim of the hanging part is fixed
                p = mant[k][c]
                p.z = max(p.z, ground(p.x, p.y))
        new = [[p.copy() for p in row] for row in mant]
        for k in range(1, K):
            for c in range(1, ncols - 1):
                new[k][c].z = (mant[k][c].z * 2 + mant[k - 1][c].z + mant[k + 1][c].z
                               + mant[k][c - 1].z + mant[k][c + 1].z) / 6
        mant = new
    for k in range(K + 1):
        for c in range(ncols):
            wing = c < W or c >= ncols - W
            if k == K and not wing:
                mant[k][c] = rim[c].copy()
                continue
            p = mant[k][c]
            p.z = max(p.z, ground(p.x, p.y))
            p = push_out([p], tunic, CLEAR)[0]
            p = push_out([p], body, CLEAR)[0]
            mant[k][c] = p

    # ------------------------------------------------ faces
    bm = part.new()
    vm = [[bm.verts.new(p) for p in row] for row in mant]
    for k in range(K):
        for c in range(ncols - 1):
            quad(bm, vm[k][c], vm[k][c + 1], vm[k + 1][c + 1], vm[k + 1][c], GREEN)
    prev = vm[K][W:W + M]
    for r in range(1, NR + 1):
        cur = [bm.verts.new(p) for p in hang[r]]
        bridge(bm, prev, cur, GREEN, closed=False)
        prev = cur
    part.add(bm, orient=lambda c: Vector((c.x, c.y - 0.02, c.z - (min(c.z, 1.25) - 0.25))),
             solidify={"thickness": THICK, "mat_offset": 1, "mat_offset_rim": 0})

    _build_cowl(part, ctx)
    _build_clasp(part)
    return part


# ---------------------------------------------------------------- hood (down)
COWL = Spline([
    #  beta : cx, cy, cz, radial radius, vertical radius
    (0.00, (0.000, 0.150, 1.335, 0.066, 0.110)),
    (0.18, (0.055, 0.135, 1.365, 0.058, 0.095)),
    (0.38, (0.092, 0.076, 1.418, 0.041, 0.050)),
    (0.58, (0.105, 0.006, 1.428, 0.034, 0.040)),
    (0.80, (0.086, -0.068, 1.392, 0.027, 0.030)),
    (1.00, (0.032, -0.118, 1.342, 0.015, 0.016)),
])


def _build_cowl(part, ctx):
    GREEN, INNER = 0, 1
    bm = part.new()
    ns, nsec = 40, 12
    path = []
    for i in range(ns + 1):
        beta = -1 + 2 * i / ns
        cx, cy, cz, rr, rz = COWL(abs(beta))
        path.append((beta, Vector((math.copysign(cx, beta) if beta else 0.0, cy, cz)), rr, rz))
    rings = []
    for i, (beta, c, rr, rz) in enumerate(path):
        a = path[max(i - 1, 0)][1]
        b = path[min(i + 1, ns)][1]
        t = Vector((b.x - a.x, b.y - a.y, 0)).normalized()
        er = Vector((t.y, -t.x, 0))
        if er.dot(Vector((c.x, c.y - 0.01, 0))) < 0:
            er = -er
        bag = smoothstep(0.50, 0.08, abs(beta))
        pts = []
        for k in range(nsec):
            sg = TAU * k / nsec
            cr, sr = math.cos(sg), math.sin(sg)
            out = rr * cr * (1 - 0.45 * bag * max(0.0, -sr)) - bag * 0.32 * rz * sr   # bag droops back, tapers to a point
            up = rz * sr
            # dent on top of the bag = the hood opening
            dent = bag * 0.046 * math.exp(-((sg - math.radians(108)) / math.radians(40)) ** 2)
            out -= dent * math.cos(sg) * -1 * 0.4
            up -= dent
            pts.append(c + er * out + Vector((0, 0, up)))
        rings.append(ring(bm, pts))
    for i, (a, b) in enumerate(zip(rings, rings[1:])):
        in_bag = abs(path[i][0] + 1 / ns) < 0.30
        for k in range(nsec):
            # neck-facing side is lining colour; on the bag the dark patch widens into the hood's mouth
            mat = INNER if k in ((2, 3, 4, 5, 6) if in_bag else (4, 5, 6)) else GREEN
            quad(bm, a[k], a[(k + 1) % nsec], b[(k + 1) % nsec], b[k], mat)
    fan(bm, rings[0], path[0][1], GREEN)
    fan(bm, rings[-1], path[-1][1], GREEN)
    # keep it out of the body
    for v in bm.verts:
        p = push_out([v.co], ctx["tunic_tree"], 0.004)[0]
        v.co = push_out([p], ctx["body_tree"], 0.004)[0]
    part.add(bm)


def _build_clasp(part):
    METAL = 2
    bm = part.new()
    y = -0.138
    z = 1.340
    for sx in (-1, 1):
        dome(bm, Vector((sx * 0.040, y + 0.004, z)), Vector((0, -1, 0)), Vector((1, 0, 0)),
             Vector((0, 0, 1)), 0.006, 0.0125, 0.0125, n=10, rings_n=2, mat=METAL)
    box(bm, Vector((0, y, z)), (0.030, 0.0022, 0.0028), mat=METAL)
    # small pendant in the middle
    c = Vector((0, y - 0.001, z - 0.012))
    top = bm.verts.new(c + Vector((0, 0, 0.011)))
    bot = bm.verts.new(c + Vector((0, 0, -0.013)))
    mid = ring(bm, [c + Vector((0.007 * math.cos(a), 0.004 * math.sin(a), 0))
                    for a in (0, math.pi / 2, math.pi, 1.5 * math.pi)])
    for i in range(4):
        tri(bm, mid[i], mid[(i + 1) % 4], top, METAL, smooth=False)
        tri(bm, mid[(i + 1) % 4], mid[i], bot, METAL, smooth=False)
    part.add(bm)
