"""Hair: cap swept back from a centre parting to the tie, a bushy high ponytail
built from overlapping clumps, a hair tie, and loose strands framing the face."""
import math

from mathutils import Vector

import body
import dims
from geo import TAU, Part, Spline, fan, quad, smooth_noise, smoothstep, tube_along

NC = 48     # columns radiating from the ponytail tie to the hairline
NROW = 10

# hairline height (h = fraction of head height) by angle from the face centre
HAIRLINE = Spline([(0, 0.800), (10, 0.778), (30, 0.690), (45, 0.56), (58, 0.47), (70, 0.42),
                   (80, 0.44), (90, 0.49), (100, 0.49), (110, 0.39), (125, 0.27),
                   (150, 0.18), (180, 0.15)])


def _clump(part, mat, pts, radii, n=8, squash=0.85, lump=0.08, phase=0.0, steps=None):
    """One lock of hair: a tapered, slightly flattened tube through pts."""
    m = len(pts)
    sp = Spline([(i / (m - 1), tuple(p)) for i, p in enumerate(pts)])
    sr = Spline([(i / (m - 1), r) for i, r in enumerate(radii)])
    steps = steps or (m - 1) * 2
    cs = [Vector(sp(i / steps)) for i in range(steps + 1)]
    rs = [max(sr(i / steps), 0.0012) for i in range(steps + 1)]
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

    # ---------------------------------------------------------------- cap
    ridge = smooth_noise(NC, 7, passes=0)
    jag = smooth_noise(NC, 3, passes=0)
    bm = part.new()
    rows = [[] for _ in range(NROW + 1)]     # rows[1..NROW], plus the tucked rim
    for j in range(NC):
        theta = TAU * j / NC
        alpha = abs(((theta - 1.5 * math.pi + math.pi) % TAU) - math.pi)
        adeg = math.degrees(alpha)
        dir_e = (body.head_point(theta, HAIRLINE(adeg) + 0.012 * jag[j]) - C).normalized()   # uneven hairline
        e = scalp(dir_e)
        rim = 0.0045 + 0.0035 * smoothstep(50, 95, adeg)
        front = max(0.0, math.cos(alpha * 1.2)) ** 2
        part_groove = math.exp(-(adeg / 5.0) ** 2)                                           # centre parting
        for k in range(1, NROW + 1):
            t = k / NROW
            d = tie_dir.lerp(dir_e, t).normalized()
            p = scalp(d) if k < NROW else e
            bulk = math.sin(math.pi * t) ** 0.6
            # pulled tight over the ears, fuller on top and at the back
            th = rim + bulk * (0.0070 + 0.0080 * max(0.0, d.z) ** 1.2 + 0.0040 * max(0.0, d.y))
            th += 0.0100 * front * math.exp(-((t - 0.80) / 0.20) ** 2)                        # volume above the forehead
            th += 0.0018 * ridge[j] * math.sin(math.pi * t)                                   # swept-back locks
            th *= 1.0 - 0.50 * part_groove * smoothstep(0.30, 0.60, t)
            rows[k].append(bm.verts.new(p + d * th))
        rows[0].append(bm.verts.new(e + dir_e * 0.0006))                                      # rim tucked to the scalp
    for k in range(1, NROW):
        for j in range(NC):
            jj = (j + 1) % NC
            quad(bm, rows[k][j], rows[k][jj], rows[k + 1][jj], rows[k + 1][j], HAIR)
    for j in range(NC):
        jj = (j + 1) % NC
        quad(bm, rows[NROW][j], rows[NROW][jj], rows[0][jj], rows[0][j], HAIR)
    base = scalp(tie_dir) + tie_dir * 0.010
    fan(bm, rows[1], base, HAIR)
    part.add(bm)

    # ---------------------------------------------------------------- ponytail
    def P(x, y, z):
        return Vector((x, y, z))

    # main lock: rises behind the crown (the bump seen from the front), then falls to the nape
    _clump(part, HAIR, [base, P(0, 0.094, 1.651), P(0, 0.128, 1.654), P(0, 0.158, 1.616),
                        P(0, 0.172, 1.550), P(0, 0.170, 1.480), P(0, 0.160, 1.418)],
           [0.019, 0.026, 0.0295, 0.034, 0.033, 0.027, 0.003], n=10, phase=0.4)
    for side in (-1, 1):
        s = side
        # side locks: kept inside the width of the head, so the front view shows no "bob"
        _clump(part, HAIR, [base + P(s * 0.008, 0, 0), P(s * 0.018, 0.090, 1.638), P(s * 0.030, 0.120, 1.634),
                            P(s * 0.044, 0.148, 1.598), P(s * 0.052, 0.160, 1.545),
                            P(s * 0.046, 0.160, 1.500), P(s * 0.036, 0.154, 1.468)],
               [0.014, 0.020, 0.025, 0.028, 0.025, 0.016, 0.003], n=8, phase=1.0 + s)
        # wisps flicking backwards at the ends
        _clump(part, HAIR, [P(s * 0.022, 0.166, 1.520), P(s * 0.030, 0.182, 1.478), P(s * 0.028, 0.184, 1.445)],
               [0.013, 0.012, 0.002], n=6, phase=2.0 * s)
        # short flyaways on top
        _clump(part, HAIR, [P(s * 0.012, 0.108, 1.652), P(s * 0.034, 0.140, 1.654), P(s * 0.050, 0.164, 1.634)],
               [0.010, 0.009, 0.002], n=5, phase=0.3)
    # under lock, fills the tail between the side locks
    _clump(part, HAIR, [base + P(0, 0.004, -0.012), P(0.006, 0.105, 1.610), P(0.010, 0.138, 1.574),
                        P(0.012, 0.152, 1.510), P(0.008, 0.150, 1.450), P(0.004, 0.144, 1.405)],
           [0.014, 0.022, 0.027, 0.026, 0.018, 0.003], n=8, phase=2.2)

    # hair tie: a leather band around the root of the tail
    up = (P(0, 0.094, 1.645) - base).normalized()
    bm = part.new()
    tube_along(bm, [base + up * 0.004, base + up * 0.011, base + up * 0.018],
               [0.0245, 0.0270, 0.0245], n=12, mat=TIE, up_hint=Vector((1, 0, 0)), squash=0.92)
    part.add(bm)

    # ---------------------------------------------------------------- loose strands
    for side in (-1, 1):
        s = side
        long_ = [body.head_point(1.5 * math.pi + s * math.radians(40), 0.69, inflate=0.006),
                 P(s * 0.066, -0.056, 1.560), P(s * 0.073, -0.047, 1.520),
                 P(s * 0.071, -0.044, 1.482), P(s * 0.062, -0.048, 1.452)]
        short = [body.head_point(1.5 * math.pi + s * math.radians(55), 0.50, inflate=0.006),
                 P(s * 0.074, -0.034, 1.520), P(s * 0.079, -0.026, 1.497), P(s * 0.076, -0.024, 1.478)]
        for pts, r0, tapers in ((long_, 0.0060, (1.0, 1.1, 1.0, 0.75, 0.15)),
                                (short, 0.0046, (1.0, 1.05, 0.8, 0.15))):
            bm = part.new()
            m = len(pts)
            sp = Spline([(i / (m - 1), tuple(p)) for i, p in enumerate(pts)])
            sr = Spline([(i / (m - 1), r0 * k) for i, k in enumerate(tapers)])
            steps = 9
            tube_along(bm, [Vector(sp(i / steps)) for i in range(steps + 1)],
                       [max(sr(i / steps), 0.0008) for i in range(steps + 1)],
                       n=6, mat=HAIR, up_hint=Vector((1, 0, 0)), squash=0.55, tip_end=True)
            part.add(bm)
    return part
