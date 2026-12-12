"""Hair: cap swept back to the tie, high ponytail, loose temple strands."""
import math

from mathutils import Vector

import body
import dims
from geo import TAU, Part, Spline, fan, quad, smooth_noise, smoothstep, tube_along

NC = 40     # columns radiating from the ponytail tie to the hairline
NROW = 9

# hairline height (h = fraction of head height) by angle from the face centre
HAIRLINE = Spline([(0, 0.805), (10, 0.778), (30, 0.690), (45, 0.55), (58, 0.46), (70, 0.41),
                   (80, 0.43), (90, 0.48), (100, 0.48), (110, 0.39), (125, 0.27),
                   (150, 0.17), (180, 0.13)])


def build_hair(ctx):
    part = Part("Hair", ["CW_Hair", "CW_Trim"])
    HAIR, TIE = 0, 1
    tree = ctx["head_tree"]
    C = dims.HEAD_C
    tie_dir = (dims.PONY_TIE - C).normalized()

    def scalp(d):
        loc, _n, _i, _d = tree.ray_cast(C, d)
        return loc if loc is not None else C + d * 0.09

    ridge = smooth_noise(NC, 7, passes=0)
    jag = smooth_noise(NC, 3, passes=0)
    bm = part.new()
    rows = [[] for _ in range(NROW + 1)]     # rows[1..NROW], plus the tucked rim
    for j in range(NC):
        theta = TAU * j / NC
        alpha = abs(((theta - 1.5 * math.pi + math.pi) % TAU) - math.pi)
        adeg = math.degrees(alpha)
        dir_e = (body.head_point(theta, HAIRLINE(adeg) + 0.022 * jag[j]) - C).normalized()   # uneven hairline
        e = scalp(dir_e)
        rim = 0.0040 + 0.0045 * smoothstep(50, 95, adeg)
        side = math.exp(-((adeg - 92) / 40) ** 2)                                           # bushier over the ears
        for k in range(1, NROW + 1):
            t = k / NROW
            d = tie_dir.lerp(dir_e, t).normalized()
            p = scalp(d) if k < NROW else e
            bulk = math.sin(math.pi * t) ** 0.6
            th = rim + bulk * (0.0110 + 0.0130 * abs(d.x) ** 1.5 + 0.0030 * side)       # bushy at the sides
            th += 0.0050 * math.sin(math.pi * t) * max(0.0, math.cos(alpha * 1.3)) ** 2       # fuller on top/front
            th += 0.0040 * ridge[j] * math.sin(math.pi * t)
            rows[k].append(bm.verts.new(p + d * th))
        rows[0].append(bm.verts.new(e + dir_e * 0.0006))                                      # rim tucked to the scalp
    for k in range(1, NROW):
        for j in range(NC):
            jj = (j + 1) % NC
            quad(bm, rows[k][j], rows[k][jj], rows[k + 1][jj], rows[k + 1][j], HAIR)
    for j in range(NC):
        jj = (j + 1) % NC
        quad(bm, rows[NROW][j], rows[NROW][jj], rows[0][jj], rows[0][j], HAIR)
    fan(bm, rows[1], scalp(tie_dir) + tie_dir * 0.012, HAIR)
    part.add(bm)

    # ponytail
    pony = Spline([(0.00, (0.056, 1.622, 0.019)), (0.12, (0.080, 1.640, 0.024)),
                   (0.28, (0.110, 1.646, 0.028)), (0.45, (0.140, 1.633, 0.032)),
                   (0.62, (0.157, 1.596, 0.034)), (0.80, (0.161, 1.540, 0.029)),
                   (0.93, (0.156, 1.500, 0.017)), (1.00, (0.150, 1.474, 0.004))])
    bm = part.new()
    cs, rs = [], []
    for i in range(15):
        y, z, r = pony(i / 14)
        cs.append((0.0, y, z))
        rs.append(r * 1.25)
    tube_along(bm, cs, rs, n=12, mat=HAIR, up_hint=Vector((1, 0, 0)), squash=1 / 1.12,
               lump=0.07, lumps=4, phase=0.6, tip_end=True)
    part.add(bm)
    # scruffy ends
    for (a, b, c, r0) in ((Vector((0.020, 0.160, 1.575)), Vector((0.036, 0.186, 1.530)), Vector((0.040, 0.184, 1.485)), 0.012),
                          (Vector((-0.022, 0.158, 1.560)), Vector((-0.040, 0.178, 1.510)), Vector((-0.042, 0.170, 1.468)), 0.012),
                          (Vector((0.004, 0.166, 1.540)), Vector((0.010, 0.190, 1.500)), Vector((0.006, 0.186, 1.452)), 0.011)):
        bm = part.new()
        tube_along(bm, [a, (a + b) / 2 + Vector((0, 0.004, 0)), b, (b + c) / 2, c],
                   [r0, r0 * 0.95, r0 * 0.8, r0 * 0.5, 0.001], n=5, mat=HAIR,
                   up_hint=Vector((1, 0, 0)), tip_end=True)
        part.add(bm)
    # tie
    bm = part.new()
    cs, rs = [], []
    for s, k in ((0.07, 0.96), (0.10, 1.10), (0.13, 0.96)):
        y, z, r = pony(s)
        cs.append((0.0, y, z))
        rs.append(r * 1.25 * 1.10 * k)
    tube_along(bm, cs, rs, n=10, mat=TIE, up_hint=Vector((1, 0, 0)), squash=1 / 1.12)
    part.add(bm)

    # loose strands at the temples: one long wisp bowing away from the face, one short
    for side in (-1, 1):
        long_ = [body.head_point(1.5 * math.pi + side * math.radians(43), 0.66, inflate=0.008),
                 Vector((side * 0.083, -0.060, 1.556)), Vector((side * 0.095, -0.047, 1.516)),
                 Vector((side * 0.092, -0.042, 1.496)), Vector((side * 0.084, -0.046, 1.478))]
        short = [body.head_point(1.5 * math.pi + side * math.radians(63), 0.48, inflate=0.008),
                 Vector((side * 0.080, -0.026, 1.520)), Vector((side * 0.086, -0.018, 1.495)),
                 Vector((side * 0.083, -0.018, 1.488)), Vector((side * 0.079, -0.022, 1.480))]
        for pts, r0 in ((long_, 0.0048), (short, 0.0040)):
            sp = Spline([(i / 4, tuple(p)) for i, p in enumerate(pts)])
            cs = [Vector(sp(i / 8)) for i in range(9)]
            rs = [r0 * k for k in (1.0, 1.05, 1.05, 1.0, 0.92, 0.80, 0.62, 0.40, 0.1)]
            bm = part.new()
            tube_along(bm, cs, rs, n=6, mat=HAIR, up_hint=Vector((1, 0, 0)), squash=0.6, tip_end=True)
            part.add(bm)
    return part
