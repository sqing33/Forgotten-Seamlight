"""Hooded cloak.

One single-layer sheet (two-sided material): a mantle that sits on the shoulders
and falls over the upper arms to just above the elbow, running straight into the
long back panel. The hood (down) is a thin collar lying on the shoulders with a
drooping bag behind and a lighter band along its opening. Clasp at the throat.
"""
import math

from mathutils import Vector

import dims
from geo import (TAU, Part, Spline, bridge, box, dome, lerp, push_out, quad,
                 ring, smoothstep, tri)

M = 81            # columns of the back panel (her left -> around the back -> her right)
W = 12            # extra columns per side: the part of the mantle over each arm
K = 10            # mantle rows between the neck and its lower edge
NR = 20           # rows of the back panel below the mantle
CLEAR = 0.012     # how far the cloth floats above the tunic
WING_R = 0.068    # radius of the mantle's lower edge around the upper arm
ELBOW_D = 0.245   # ... and where along the arm it sits (the elbow is at 0.28)
RIM_TOP, RIM_END = 1.30, 1.194

# back panel cross-sections: z -> (half width, depth, centre y, end angle deg)
# end angle > 0: the side edge stays behind the arm; < 0: it wraps forward.
PROFILE = Spline([
    (0.26, (0.336, 0.240, 0.000, -24.0)),
    (0.50, (0.342, 0.222, 0.004, -22.0)),
    (0.75, (0.348, 0.200, 0.010, -16.0)),
    (0.95, (0.352, 0.174, 0.015, -6.0)),
    (1.10, (0.354, 0.150, 0.020, 6.0)),
    (1.20, (0.354, 0.136, 0.024, 14.5)),
    (1.31, (0.354, 0.128, 0.025, 15.0)),
])


def _rim_z(u):
    """Top row of the panel: high on the back, down to elbow height behind the arms."""
    return RIM_TOP - (RIM_TOP - RIM_END) * abs(2 * u - 1) ** 2.2


def _fold(u):
    """Seven pipe folds: flat crests with steep flanks, so two-tone shading bands them."""
    x = TAU * u
    s = 0.80 * math.sin(7.0 * x + 0.6) + 0.20 * math.sin(12.3 * x + 2.1)
    env = smoothstep(0.0, 0.06, u) * smoothstep(1.0, 0.94, u)     # the side edges hang straight
    return math.tanh(1.2 * s) / math.tanh(1.2) * env


def _hang_point(u, z, depth01):
    a, b, yc, e = PROFILE(z)
    psi0 = math.radians(e)
    psi = psi0 + (math.pi - 2 * psi0) * u
    c, s = math.cos(psi), math.sin(psi)
    p = Vector((a * c, yc + b * s, z))
    nrm = Vector((b * c, a * s, 0.0)).normalized()
    amp = 0.012 + 0.042 * depth01 ** 0.5                           # folds start early, deepen toward the hem
    return p + nrm * (amp * _fold(u))


def _hem_z(u):
    """Irregular soft wave; fold crests hang a little lower than the valleys."""
    return (0.288 + 0.026 * math.sin(TAU * 2.3 * u + 0.7) + 0.016 * math.sin(TAU * 5.1 * u + 2.2)
            - 0.012 * _fold(u))


_NECK_FRONT = Spline([(0.0, (0.022, -0.108, 1.338)), (0.35, (0.054, -0.090, 1.360)),
                      (0.70, (0.086, -0.050, 1.380)), (1.0, (0.102, 0.004, 1.388))])


def _neck_point(col, ncols):
    """Neck edge of the mantle, hidden under the hood collar."""
    if col < W:
        x, y, z = _NECK_FRONT(col / W)
        return Vector((x, y, z))
    if col >= ncols - W:
        x, y, z = _NECK_FRONT((ncols - 1 - col) / W)
        return Vector((-x, y, z))
    psi = math.pi * (col - W) / (M - 1)
    return Vector((0.102 * math.cos(psi), 0.004 + 0.076 * math.sin(psi), 1.388 + 0.022 * math.sin(psi)))


def _wing_rim(side):
    """Lower edge of the mantle around one upper arm, from the front edge to the back.

    It runs around the arm just above the elbow, slightly wavy, hanging a little
    below the arm in front, and ends where the back panel's side edge begins."""
    pts = []
    for c in range(W):
        psi = 285.0 - (285.0 - 125.0) * c / W
        r = math.radians(psi)
        # cut on a slant: shorter over the top of the arm, so the outline runs straight into the panel
        d = ELBOW_D - 0.030 * max(0.0, -math.cos(r)) ** 2 + 0.010 * math.sin(c * 1.9 + 0.4)
        cen, _a, u, v = dims.arm_frame(side, d)
        p = cen + u * (WING_R * math.cos(r)) + v * (WING_R * math.sin(r))
        hang = smoothstep(200.0, 285.0, psi)
        p.z -= 0.022 * hang
        p.y -= 0.006 * hang
        pts.append(p)
    return pts


def build_cloak(ctx):
    part = Part("Cloak", ["CW_CloakGreen", "CW_CloakInner", "CW_CloakRim", "CW_Metal"])
    GREEN = 0
    tunic, body = ctx["tunic_tree"], ctx["body_tree"]
    ncols = M + 2 * W

    # ------------------------------------------------ back panel
    hang = []   # hang[r][j]
    for r in range(NR + 1):
        f = r / NR
        row = []
        for j in range(M):
            u = j / (M - 1)
            row.append(_hang_point(u, lerp(_rim_z(u), _hem_z(u), f), f))
        hang.append(row)

    rim = _wing_rim(1) + hang[0] + _wing_rim(-1)[::-1]
    neck = [_neck_point(c, ncols) for c in range(ncols)]

    # ------------------------------------------------ mantle: drape over shoulders and arms
    def ground(x, y):
        loc, _n, _i, _d = tunic.ray_cast(Vector((x, y, 1.62)), Vector((0, 0, -1)))
        return loc.z + CLEAR if loc is not None else -1.0

    def wing_index(c):
        return c if c < W else (ncols - 1 - c if c >= ncols - W else None)

    mant = []
    for k in range(K + 1):
        s = k / K
        row = []
        for c in range(ncols):
            p = neck[c].lerp(rim[c], s ** 0.95)
            wi = wing_index(c)
            if wi is not None and wi < 4:
                # the front edges hang from the clasp and sag before the arm lifts them
                sag = 0.045 * (1 - wi / 4)
                p.z = lerp(neck[c].z, rim[c].z, s) - sag * math.sin(math.pi * s)
            else:
                # elsewhere the cloth stays up near the neck, then rests on whatever is below
                p.z = lerp(neck[c].z, rim[c].z, s ** 1.6)
            row.append(p)
        mant.append(row)

    def fixed(k, c):
        return k == K and wing_index(c) is None          # top row of the panel

    for _it in range(4):
        for k in range(K + 1):
            for c in range(ncols):
                if not fixed(k, c):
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
            if fixed(k, c):
                mant[k][c] = rim[c].copy()
                continue
            p = mant[k][c]
            p.z = max(p.z, ground(p.x, p.y))
            p = push_out([p], tunic, CLEAR)[0]
            mant[k][c] = push_out([p], body, CLEAR)[0]

    # soften the mantle's lower edge over the arms: the collision pass leaves it slightly jagged
    for _it in range(2):
        for cols in (list(range(0, W + 1)), list(range(ncols - W - 1, ncols))):
            for k in (K, K - 1):
                pts = [mant[k][c].copy() for c in cols]
                for i in range(1, len(cols) - 1):
                    if not fixed(k, cols[i]):
                        mant[k][cols[i]] = (pts[i - 1] + pts[i] * 2 + pts[i + 1]) / 4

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
    part.add(bm, orient=_outward)

    _build_hood(part, mant, hang, ncols, ground)
    _build_clasp(part)
    return part


def _outward(c):
    return Vector((c.x, c.y - 0.02, c.z - (min(c.z, 1.25) - 0.25)))


# ---------------------------------------------------------------- hood (down)
def _build_hood(part, mant, hang, ncols, ground):
    """The lowered hood, as a second layer of cloth laid on the cloak.

    It is defined in the cloak's own grid coordinates (column, distance from the neck edge)
    and offset along the cloak's normal, so it follows the shoulders and never cuts through:
    a dark floor inside the opening, a lighter rolled band along the opening's edge, and
    outside that a collar on the shoulders that swells into the hanging bag at the back."""
    GREEN, INNER, RIM = 0, 1, 2
    c0 = (ncols - 1) / 2.0

    def column(c):
        """Points down column c: mantle rows, then (for back columns) the panel rows."""
        pts = [mant[k][c] for k in range(K + 1)]
        if W <= c < W + M:
            pts += [hang[r][c - W] for r in range(1, NR + 1)]
        return pts

    cols = [column(c) for c in range(ncols)]
    arcs = []
    for pts in cols:
        d = [0.0]
        for a_, b_ in zip(pts, pts[1:]):
            d.append(d[-1] + (b_ - a_).length)
        arcs.append(d)

    def surf(c, dist):
        pts, d = cols[c], arcs[c]
        dist = min(max(dist, 0.0), d[-1] - 1e-6)
        i = 0
        while d[i + 1] < dist:
            i += 1
        return pts[i].lerp(pts[i + 1], (dist - d[i]) / max(d[i + 1] - d[i], 1e-9))

    def normal(c, dist):
        cl, cr = max(c - 1, 0), min(c + 1, ncols - 1)
        du = surf(cr, dist) - surf(cl, dist)
        dv = surf(c, dist + 0.012) - surf(c, max(dist - 0.012, 0.0))
        n = du.cross(dv)
        if n.length < 1e-9:
            return Vector((0, 0, 1))
        n.normalize()
        return n if n.dot(_outward(surf(c, dist))) > 0 else -n

    BAND = 0.034
    bm = part.new()
    inner, base, nrm, off, bagws = [], [], [], [], []
    for c in range(ncols):
        q = abs(c - c0) / c0                                   # 0 at the back centre, 1 at the clasp
        bagw = max(0.0, 1 - q / 0.42)                          # the bag lives on the back
        taper = 0.30 + 0.70 * smoothstep(1.0, 0.86, q)         # everything narrows toward the clasp
        lip = (0.020 + 0.085 * max(0.0, 1 - q / 0.72) ** 1.3) * taper     # opening edge: a V down the back
        band = BAND * taper
        outer = 0.036 * taper + 0.125 * bagw ** 1.1            # collar width / length of the bag
        crest = 0.011 + 0.022 * bagw                           # how far the rolled edge stands off
        # inner row: reaches in over the tunic collar so no gap shows around the neck
        n0 = mant[0][c]
        pin = Vector((n0.x * 0.80, 0.004 + (n0.y - 0.004) * 0.80, n0.z))
        pin.z = max(pin.z - 0.004, ground(pin.x, pin.y) - 0.004)
        inner.append(pin)
        samples = [(0.0, 0.007), (lip * 0.5, 0.007), (lip, 0.007),
                   (lip + band * 0.5, crest * 0.75), (lip + band, crest)]
        for i in range(1, 7):
            t = i / 6
            h = crest * (1 - t) ** 0.8 + 0.066 * bagw ** 0.7 * math.sin(math.pi * t ** 1.5) ** 0.9 + 0.003
            samples.append((lip + band + outer * t, h))
        base.append([surf(c, dist) for dist, _h in samples])
        nrm.append([normal(c, dist) for dist, _h in samples])
        off.append([h for _d, h in samples])
        bagws.append(bagw)
    # the bag stands well off the cloak, so its offset direction must not follow every fold
    for _it in range(6):
        sm = [[n.copy() for n in col] for col in nrm]
        for c in range(1, ncols - 1):
            if bagws[c] > 0.0:
                for j in range(len(nrm[c])):
                    sm[c][j] = (nrm[c - 1][j] + nrm[c][j] * 2 + nrm[c + 1][j]).normalized()
        nrm = sm
    grid = [[inner[c]] + [base[c][j] + nrm[c][j] * off[c][j] for j in range(len(base[c]))]
            for c in range(ncols)]
    nrow = len(grid[0])
    vg = [[bm.verts.new(p) for p in col] for col in grid]
    for c in range(ncols - 1):
        for j in range(nrow - 1):
            mat = INNER if j < 3 else (RIM if j < 5 else GREEN)
            quad(bm, vg[c][j], vg[c + 1][j], vg[c + 1][j + 1], vg[c][j + 1], mat)
    part.add(bm, orient=_outward)


def _build_clasp(part):
    METAL = 3
    bm = part.new()
    y = -0.134
    z = 1.340
    for sx in (-1, 1):
        dome(bm, Vector((sx * 0.037, y + 0.004, z)), Vector((0, -1, 0)), Vector((1, 0, 0)),
             Vector((0, 0, 1)), 0.006, 0.0120, 0.0120, n=10, rings_n=2, mat=METAL)
    box(bm, Vector((0, y, z)), (0.028, 0.0022, 0.0028), mat=METAL)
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
