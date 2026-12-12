"""Shared body landmarks (metres, Z up, character faces -Y, her left is +X)."""
import math

from mathutils import Matrix, Vector

from geo import Spline, smoothstep

HEIGHT = 1.68

# head
Z_CHIN = 1.434
HEAD_H = 0.207                          # chin to top of the skull (hair adds ~1.5 cm, the ponytail ~4)
HEAD_C = Vector((0.0, -0.005, 1.542))   # rough centre, used for radial projections
PONY_TIE = Vector((0.0, 0.066, 1.622))  # where the ponytail leaves the skull

# torso cross-sections (the tunic surface): z -> (half width, front depth, back depth)
# waist at the belt, a modest bust, hips, then the skirt of the tunic flaring to the hem
TORSO_YC = -0.012
_TORSO = Spline([
    (0.80, (0.201, 0.120, 0.134)),
    (0.815, (0.200, 0.120, 0.134)),
    (0.90, (0.184, 0.113, 0.126)),
    (0.98, (0.158, 0.101, 0.109)),
    (1.045, (0.116, 0.084, 0.088)),
    (1.085, (0.100, 0.078, 0.081)),
    (1.13, (0.106, 0.084, 0.085)),
    (1.19, (0.120, 0.104, 0.092)),
    (1.24, (0.132, 0.123, 0.097)),
    (1.285, (0.139, 0.110, 0.100)),
    (1.33, (0.150, 0.087, 0.098)),
    (1.375, (0.148, 0.064, 0.085)),
])
TORSO_E = 0.85  # superellipse exponent (<1 = slightly boxy)


def torso_section(z):
    rx, yf, yb = _TORSO(z)
    return float(rx), float(yf), float(yb)


# arms (A-pose)
ARM_ANGLE = math.radians(40.0)
ELBOW_BEND = math.radians(6.0)
SHOULDER_L = Vector((0.152, -0.005, 1.360))
UPPER_LEN = 0.28
FORE_LEN = 0.25
WRIST_D = UPPER_LEN + FORE_LEN


def arm_frame(side, d):
    """(center, axis, u, v) at distance d from the shoulder.

    u points to the inner/under side of the arm, v to the back.
    """
    sa, ca = math.sin(ARM_ANGLE), math.cos(ARM_ANGLE)
    a = Vector((side * sa, 0.0, -ca))
    u = Vector((-side * ca, 0.0, -sa))
    v = Vector((0.0, 1.0, 0.0))
    a2 = (a * math.cos(ELBOW_BEND) + Vector((0, -1, 0)) * math.sin(ELBOW_BEND)).normalized()
    v2 = (v - a2 * a2.dot(v)).normalized()
    s = Vector((side * SHOULDER_L.x, SHOULDER_L.y, SHOULDER_L.z))
    w = smoothstep(UPPER_LEN - 0.04, UPPER_LEN + 0.04, d)
    if d <= UPPER_LEN:
        c = s + a * d
    else:
        c = s + a * UPPER_LEN + a2 * (d - UPPER_LEN)
    axis = (a * (1 - w) + a2 * w).normalized()
    vv = (v * (1 - w) + v2 * w).normalized()
    return c, axis, u, vv


def arm_ring(side, d, r, n=8, squash=1.0):
    """n points around the arm, starting under the arm and going via the back."""
    c, _axis, u, v = arm_frame(side, d)
    pts = []
    for k in range(n):
        psi = math.tau * k / n
        pts.append(c + u * (r * math.cos(psi)) + v * (r * squash * math.sin(psi)))
    return pts


def hand_matrix(side):
    c, axis, u, v = arm_frame(side, WRIST_D)
    x = axis
    y = -v          # thumb forward
    z = -u          # back of the hand, up/outward
    m = Matrix((
        (x.x, y.x, z.x, c.x),
        (x.y, y.y, z.y, c.y),
        (x.z, y.z, z.z, c.z),
        (0, 0, 0, 1),
    ))
    return m


# legs
LEG_X = 0.095
LEG_YC = -0.015
