"""Hair: scalp hair in overlapping locks swept back from a centre parting to the tie,
a bushy high ponytail of layered locks with separate tips, a hair tie, flyaways,
and one loose strand framing each side of the face."""
import math

from mathutils import Vector

import body
import dims
from geo import Part, Spline, fan, quad, smoothstep, tube_along

NROW = 12

# hairline height (h = fraction of head height) by angle from the face centre
HAIRLINE = Spline([(0, 0.800), (10, 0.778), (30, 0.690), (45, 0.56), (58, 0.47), (70, 0.42),
                   (80, 0.44), (90, 0.49), (100, 0.49), (110, 0.39), (125, 0.27),
                   (150, 0.18), (180, 0.15)])

# Scalp locks: boundaries in degrees from the parting (same on both sides). Each lock starts
# low, tucked under its neighbour nearer the parting, and ends LOCK_STEP higher, overlapping
# the next one. The small steps give the outline and the shading a combed-back direction.
LOCK_EDGES = [0, 14, 31, 50, 72, 96, 122, 150, 180]
LOCK_STEP = 0.0048
LOCK_JAG = [0.000, 0.010, -0.006, 0.0, 0.0, 0.0, 0.008, -0.006]          # uneven hairline per lock


def _lock_columns():
    """[(theta, degrees from parting, position 0..1 inside its lock, lock index)] around the head."""
    side = []
    for k in range(len(LOCK_EDGES) - 1):
        a0, a1 = LOCK_EDGES[k], LOCK_EDGES[k + 1]
        n_in = max(1, round((a1 - a0) / 6.5))
        for i in range(n_in + 1):
            f = i / n_in
            side.append((a0 + (a1 - a0) * f, f, k))
    cols = [(1.5 * math.pi + math.radians(a), a, f, k) for a, f, k in side]
    cols += [(1.5 * math.pi - math.radians(a), a, f, k) for a, f, k in reversed(side)]
    return cols


def _lock(part, mat, pts, radii, n=6, squash=0.85, lump=0.08, phase=0.0, steps=None):
    """One lock of hair: a tapered, slightly flattened tube through pts, ending in a point."""
    m = len(pts)
    sp = Spline([(i / (m - 1), tuple(p)) for i, p in enumerate(pts)])
    sr = Spline([(i / (m - 1), r) for i, r in enumerate(radii)])
    steps = steps or (m - 1) * 2
    cs = [Vector(sp(i / steps)) for i in range(steps + 1)]
    rs = [max(sr(i / steps), 0.0010) for i in range(steps + 1)]
    bm = part.new()
    tube_along(bm, cs, rs, n=n, mat=mat, up_hint=Vector((1, 0, 0)), squash=squash,
               lump=lump, lumps=3, phase=phase, tip_end=True)
    part.add(bm)


def build_hair(ctx):
    part = Part("Hair", ["CW_Hair", "CW_Leather"])
    HAIR, TIE = 0, 1
    tree = ctx["head_tree"]
    C = dims.HEAD_C
    tie_dir = (dims.PONY_TIE - C).normalized()

    def scalp(d):
        loc, _n, _i, _d = tree.ray_cast(C, d)
        return loc if loc is not None else C + d * 0.09

    # ---------------------------------------------------------------- scalp hair
    cols = _lock_columns()
    nc = len(cols)
    bm = part.new()
    rows = [[] for _ in range(NROW + 1)]     # rows[1..NROW], plus the tucked rim
    for theta, adeg, frac, k in cols:
        alpha = math.radians(adeg)
        dir_e = (body.head_point(theta, HAIRLINE(adeg) + LOCK_JAG[k]) - C).normalized()
        e = scalp(dir_e)
        rim = 0.0045 + 0.0035 * smoothstep(50, 95, adeg)
        front = max(0.0, math.cos(alpha * 1.2)) ** 2
        for r in range(1, NROW + 1):
            t = r / NROW
            d = tie_dir.lerp(dir_e, t).normalized()
            p = scalp(d) if r < NROW else e
            bulk = math.sin(math.pi * t) ** 0.6
            # pulled tight over the ears, fuller on top and at the back
            th = rim + bulk * (0.0070 + 0.0080 * max(0.0, d.z) ** 1.2 + 0.0040 * max(0.0, d.y))
            th += 0.0100 * front * math.exp(-((t - 0.80) / 0.20) ** 2)          # volume above the forehead
            th += LOCK_STEP * frac * smoothstep(0.10, 0.35, t) * (1.0 - 0.45 * smoothstep(0.85, 1.0, t))
            rows[r].append(bm.verts.new(p + d * th))
        rows[0].append(bm.verts.new(e + dir_e * 0.0006))                        # rim tucked to the scalp
    for r in range(1, NROW):
        for j in range(nc):
            jj = (j + 1) % nc
            quad(bm, rows[r][j], rows[r][jj], rows[r + 1][jj], rows[r + 1][j], HAIR)
    for j in range(nc):
        jj = (j + 1) % nc
        quad(bm, rows[NROW][j], rows[NROW][jj], rows[0][jj], rows[0][j], HAIR)
    base = scalp(tie_dir) + tie_dir * 0.010
    fan(bm, rows[1], base, HAIR)
    part.add(bm)

    # ---------------------------------------------------------------- ponytail
    def P(x, y, z):
        return Vector((x, y, z))

    # centre line of the tail (y, z): up and back from the tie, then down to the base of the neck
    line = Spline([(0.00, (base.y, base.z)), (0.12, (0.092, 1.654)), (0.28, (0.126, 1.658)),
                   (0.45, (0.156, 1.618)), (0.62, (0.170, 1.555)), (0.80, (0.169, 1.490)),
                   (1.00, (0.158, 1.415))])
    width = Spline([(0.0, 0.006), (0.15, 0.036), (0.28, 0.048), (0.50, 0.060), (0.70, 0.060), (1.0, 0.044)])
    wrap = Spline([(0.0, 0.0), (0.2, 0.008), (0.5, 0.034), (1.0, 0.040)])     # side locks hug the head
    taper = Spline([(0.0, 0.80), (0.25, 1.0), (0.45, 1.0), (0.75, 0.85), (0.92, 0.45), (1.0, 0.04)])

    def tail_lock(a, length, radius, inner=0.0, flick=0.0, phase=0.0, steps=11):
        cs, rs = [], []
        for i in range(steps + 1):
            f = i / steps
            s = length * f
            y, z = line(s)
            cs.append(P(a * width(s) + flick * f ** 3,
                        y - abs(a) ** 1.5 * wrap(s) - inner * smoothstep(0.1, 0.4, s),
                        z - 0.026 * a * a * min(1.0, s / 0.3) - inner * 0.4 * smoothstep(0.1, 0.4, s)))
            rs.append(max(radius * taper(f), 0.0010))
        bm_ = part.new()
        tube_along(bm_, cs, rs, n=6, mat=HAIR, up_hint=Vector((1, 0, 0)), squash=0.85,
                   lump=0.10, lumps=3, phase=phase, tip_end=True)
        part.add(bm_)

    # outer layer: nine locks fanning out, different lengths, each ending in its own tip
    # (longest in the middle, so the tips make a rounded, ragged end and not a straight cut)
    for i, (a, length, radius) in enumerate(((-0.93, 0.62, 0.021), (-0.72, 0.80, 0.023), (-0.50, 0.92, 0.024),
                                              (-0.27, 0.84, 0.025), (0.00, 1.00, 0.026), (0.24, 0.88, 0.025),
                                              (0.47, 0.95, 0.024), (0.70, 0.76, 0.023), (0.93, 0.60, 0.021))):
        tail_lock(a, length, radius, flick=0.016 * a + 0.004 * math.sin(i * 2.1), phase=i * 0.9)
    # under layer: shorter locks closer to the head
    for i, (a, length, radius) in enumerate(((-0.62, 0.56, 0.022), (-0.20, 0.72, 0.024),
                                              (0.22, 0.66, 0.024), (0.62, 0.52, 0.022))):
        tail_lock(a, length, radius, inner=0.022, flick=-0.006 * a, phase=1.7 + i)

    # flyaways near the tie
    for s in (-1, 1):
        _lock(part, HAIR, [P(s * 0.030, 0.092, 1.632), P(s * 0.058, 0.112, 1.640), P(s * 0.078, 0.136, 1.626)],
              [0.0065, 0.0055, 0.0010], n=4, lump=0.0)
    # wisps at the nape
    # (short, lying close to the neck)
    for x0, x1 in ((-0.030, -0.038), (0.002, 0.004), (0.030, 0.040)):
        _lock(part, HAIR, [P(x0, 0.058, 1.472), P((x0 + x1) / 2, 0.066, 1.455), P(x1, 0.070, 1.440)],
              [0.0065, 0.0055, 0.0010], n=4, lump=0.0)

    # hair tie: a leather band around the root of the tail
    y1, z1 = line(0.12)
    up = (P(0, y1, z1) - base).normalized()
    bm = part.new()
    tube_along(bm, [base + up * 0.004, base + up * 0.011, base + up * 0.018],
               [0.0255, 0.0285, 0.0255], n=12, mat=TIE, up_hint=Vector((1, 0, 0)), squash=0.92)
    part.add(bm)

    # ---------------------------------------------------------------- face-framing strands
    # one per side: thick at the root, passing in front of the ear, tapering to a point at the jaw
    for s in (-1, 1):
        pts = [body.head_point(1.5 * math.pi + s * math.radians(41), 0.68, inflate=0.006),
               P(s * 0.066, -0.055, 1.560), P(s * 0.073, -0.046, 1.520),
               P(s * 0.071, -0.043, 1.482), P(s * 0.063, -0.047, 1.450)]
        m = len(pts)
        sp = Spline([(i / (m - 1), tuple(p)) for i, p in enumerate(pts)])
        sr = Spline([(i / (m - 1), 0.0082 * k) for i, k in enumerate((1.0, 0.95, 0.78, 0.50, 0.06))])
        steps = 10
        bm = part.new()
        tube_along(bm, [Vector(sp(i / steps)) for i in range(steps + 1)],
                   [max(sr(i / steps), 0.0008) for i in range(steps + 1)],
                   n=6, mat=HAIR, up_hint=Vector((1, 0, 0)), squash=0.5, tip_end=True)
        part.add(bm)
    return part
