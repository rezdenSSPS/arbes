# Map "Alpine": a snowed-in mountain base, 76 x 76 m, Red in the north, Blue in the south (point symmetric).
#
#   middle  a frozen lake in a shallow bowl: fastest way across, little cover
#   west / east  a two-storey chalet each: ground floor to run through, a balcony with stairs on both sides
#   beside them  a snow trench from each camp to the lake shore, and a lookout hill on the other side
#
# Run:  Blender -b --python build_alpine.py -- <out.fbx> <out.blend> [render_dir]
# Coordinates: x = east, y = north (metres, centre of the arena = 0, 0).
import math
import os
import random
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import airsoft_bpy as A  # noqa: E402

HALF = 38.0
OUTER = 60.0
CAMP = (0.0, 30.5)
CHALET = (-24.0, 7.0)          # west chalet (east = point mirror)
HILL = (24.0, 19.0)            # Red's lookout hill (Blue's = point mirror)
HILL_H = 2.7
LAKE = (12.0, 8.0, 20.0)       # half axes and rotation of the ice
LAKE_Z = -0.75
TRENCH = [(-6.5, 23.5), (-10.5, 17.5), (-9.0, 11.5), (-6.0, 6.0)]
CROSSING = (-9.75, 14.5)       # where the trench banks are trodden down
SKI_HUT = (0.6, 20.3)          # blocks the straight view from camp to camp
PYLON = (-15.0, 21.0)


def sym(p):
    return (-p[0], -p[1])


def smoothstep(e0, e1, x):
    t = max(0.0, min(1.0, (x - e0) / (e1 - e0)))
    return t * t * (3 - 2 * t)


# ───────────────────────── terrain height ─────────────────────────
def _raw(x, y):
    return (0.50 * math.sin(x * 0.095 + 0.4) * math.cos(y * 0.090 + 0.2)
            + 0.28 * math.sin(x * 0.17 - y * 0.19 + 0.6)
            + 0.10 * math.cos(x * 0.41 + y * 0.37))


def base_height(x, y):
    h = 0.45 * (_raw(x, y) + _raw(-x, -y))
    out = max(abs(x), abs(y)) - (HALF - 0.5)
    if out > 0:
        h += 0.11 * out ** 1.55          # the valley sides
    return h


FLAT = []      # (cx, cy, radius, falloff, target height)


def init_flats():
    FLAT.clear()
    zc, zh = base_height(*CAMP), base_height(*CHALET)
    for s in (1, -1):
        FLAT.append((CAMP[0] * s, CAMP[1] * s, 9.0, 4.0, zc))
        for dx, dy, r in ((0, 0, 6.3), (-6.5, -4.3, 2.6), (6.5, 4.3, 2.6)):
            FLAT.append(((CHALET[0] + dx) * s, (CHALET[1] + dy) * s, r, 3.0, zh))


def lake_d(x, y):
    """0 at the centre, 1 at the shore."""
    a = math.radians(LAKE[2])
    u, v = x * math.cos(a) + y * math.sin(a), -x * math.sin(a) + y * math.cos(a)
    return math.hypot(u / LAKE[0], v / LAKE[1])


def _seg_dist(p, a, b):
    dx, dy = b[0] - a[0], b[1] - a[1]
    t = max(0.0, min(1.0, ((p[0] - a[0]) * dx + (p[1] - a[1]) * dy) / (dx * dx + dy * dy)))
    return math.hypot(p[0] - (a[0] + t * dx), p[1] - (a[1] + t * dy))


def trench_dist(x, y):
    d = 99.0
    for s in (1, -1):
        for a, b in zip(TRENCH, TRENCH[1:]):
            d = min(d, _seg_dist((x * s, y * s), a, b))
    return d


def trench_depth(x, y):
    """1.3 m deep, fading out towards the camp end (a ramp) and into the lake bowl."""
    d = trench_dist(x, y)
    if d > 4.6:
        return 0.0
    s = 1 if y > 0 else -1
    ramp = 1.0 - smoothstep(18.0, 23.5, y * s)
    # steep banks, trodden down to a slope one can walk halfway along (a crossing)
    c = math.hypot(x * s - CROSSING[0], y * s - CROSSING[1])
    outer = 2.1 + 2.4 * (1.0 - smoothstep(1.6, 4.2, max(0.0, c - d * 0.6)))
    return 1.3 * ramp * (1.0 - smoothstep(1.15, outer, d))


def height(x, y):
    h = base_height(x, y)
    for cx, cy, r, f, z in FLAT:
        w = 1.0 - smoothstep(r, r + f, math.hypot(x - cx, y - cy))
        if w > 0:
            h = h * (1 - w) + z * w
    for s in (1, -1):
        d = math.hypot(x - HILL[0] * s, y - HILL[1] * s)
        w = 1.0 - smoothstep(3.6, 12.5, d)
        h += HILL_H * w
    h -= trench_depth(x, y)
    w = 1.0 - smoothstep(1.0, 1.42, lake_d(x, y))
    return h * (1 - w) + LAKE_Z * w


# ───────────────────────── ground ─────────────────────────
PATHS = [[(3.0, 25.0), (9.0, 17.0), (12.0, 9.0)], [(-8.0, 27.0), (-18.0, 17.0), (-22.0, 12.0)], [(-24.0, 2.0), (-14.0, -3.5)],
         [(-5.0, 15.8), (-14.5, 13.2)]]


def on_path(x, y, w=0.9):
    return any(_seg_dist((x * s, y * s), a, b) < w for s in (1, -1) for line in PATHS for a, b in zip(line, line[1:]))


def build_ground():
    snow = A.mat("SnowGround", (0.86, 0.89, 0.93), 0.95)
    packed = A.mat("SnowPackedGround", (0.72, 0.76, 0.81), 0.95)
    ice = A.mat("IceLake", (0.55, 0.72, 0.80), 0.15)
    coll = A.collection("Ground")
    step = 0.75
    n = int(2 * OUTER / step)
    bm = bmesh.new()
    verts = [[bm.verts.new((-OUTER + i * step, -OUTER + j * step, height(-OUTER + i * step, -OUTER + j * step)))
              for i in range(n + 1)] for j in range(n + 1)]
    for j in range(n):
        for i in range(n):
            f = bm.faces.new((verts[j][i], verts[j][i + 1], verts[j + 1][i + 1], verts[j + 1][i]))
            f.smooth = True
            cx, cy = -OUTER + (i + 0.5) * step, -OUTER + (j + 0.5) * step
            if lake_d(cx, cy) < 1.0:
                f.material_index = 2
                f.smooth = False
            elif trench_depth(cx, cy) > 0.5 or on_path(cx, cy):
                f.material_index = 1
    ob = A.obj_from_bmesh("Ground_Snow", bm, snow, coll)
    ob.data.materials.append(packed)
    ob.data.materials.append(ice)
    # cracks and a scraped rink on the ice
    r = random.Random(3)
    crack = bmesh.new()
    for _ in range(9):
        p = Vector((r.uniform(-8, 8), r.uniform(-4, 4), LAKE_Z + 0.012))
        a = r.uniform(0, 6.28)
        for _ in range(r.randint(3, 6)):
            q = p + Vector((math.cos(a), math.sin(a), 0)) * r.uniform(0.7, 1.8)
            a += r.uniform(-0.8, 0.8)
            if lake_d(q.x, q.y) > 0.93:
                break
            side = Vector((-(q - p).y, (q - p).x, 0)).normalized() * 0.025
            crack.faces.new([crack.verts.new(v) for v in (p - side, q - side, q + side, p + side)])
            p = q
    A.obj_from_bmesh("VIS_IceCracks", crack, A.mat("IceCrack", (0.84, 0.92, 0.96)), coll)
    return ob


# ───────────────────────── shape helpers ─────────────────────────
def beam(bm, a, b, w, h=None):
    a, b = Vector(a), Vector(b)
    d = b - a
    mx = Matrix.Translation((a + b) / 2) @ d.to_track_quat("Z", "Y").to_matrix().to_4x4() @ Matrix.Diagonal((w, h or w, d.length, 1.0))
    bmesh.ops.create_cube(bm, size=1.0, matrix=mx)


def cone(bm, base, r0, r1, h, segs=8):
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs, radius1=r0, radius2=r1, depth=h,
                          matrix=Matrix.Translation(Vector(base) + Vector((0, 0, h / 2))))


def blob(bm, c, radii, rnd, jitter=0.12, sub=2):
    res = bmesh.ops.create_icosphere(bm, subdivisions=sub, radius=1.0,
                                     matrix=Matrix.Translation(Vector(c)) @ Matrix.Diagonal((radii[0], radii[1], radii[2], 1.0)))
    for v in res["verts"]:
        v.co += Vector((rnd.uniform(-1, 1), rnd.uniform(-1, 1), rnd.uniform(-1, 1))) * jitter * min(radii)


class Frame:
    """Local frame at c, turned by yaw degrees; adds boxes in local coordinates."""
    def __init__(self, c, yaw, z, coll, tag):
        self.m = Matrix.Translation((c[0], c[1], z)) @ Matrix.Rotation(math.radians(yaw), 4, "Z")
        self.coll, self.tag = coll, tag

    def pt(self, x, y, z=0.0):
        return self.m @ Vector((x, y, z))

    def boxes(self, name, items, m):
        bm = bmesh.new()
        for c, s in items:
            bmesh.ops.create_cube(bm, size=1.0, matrix=self.m @ Matrix.Translation((c[0], c[1], c[2] + s[2] / 2)) @ Matrix.Diagonal((s[0], s[1], s[2], 1.0)))
        return A.obj_from_bmesh(name + self.tag, bm, m, self.coll)

    def poly(self, name, verts, faces, m):
        bm = bmesh.new()
        v = [bm.verts.new(self.m @ Vector(q)) for q in verts]
        for f in faces:
            bm.faces.new([v[k] for k in f])
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        return A.obj_from_bmesh(name + self.tag, bm, m, self.coll)


def wall_items(a, b, z, h, t, gaps):
    """Boxes of an axis-aligned wall a → b with gaps (at, width, bottom, top) measured from a."""
    out = []
    along_x = abs(b[0] - a[0]) > abs(b[1] - a[1])
    L = abs(b[0] - a[0]) if along_x else abs(b[1] - a[1])

    def seg(s0, s1, z0, z1):
        if s1 - s0 < 0.01 or z1 - z0 < 0.01:
            return
        m = (s0 + s1) / 2
        c = (a[0] + m, a[1], z + z0) if along_x else (a[0], a[1] + m, z + z0)
        out.append((c, (s1 - s0, t, z1 - z0) if along_x else (t, s1 - s0, z1 - z0)))
    s = 0.0
    for at, w, g0, g1 in sorted(gaps):
        seg(s, at - w / 2, 0, h)
        seg(at - w / 2, at + w / 2, 0, g0)
        seg(at - w / 2, at + w / 2, g1, h)
        s = at + w / 2
    seg(s, L, 0, h)
    return out


# ───────────────────────── the chalets ─────────────────────────
LIGHTS = []


def build_chalet(c, yaw, tag):
    coll = A.collection("Chalets")
    logs = A.mat("LogWallWood", (0.60, 0.43, 0.28))
    dark = A.mat("FrameWood", (0.28, 0.19, 0.13))
    floor = A.mat("FloorPlankWood", (0.62, 0.48, 0.33))
    stone = A.mat("StonePlinth", (0.46, 0.46, 0.47), 0.95)
    snow = A.mat("SnowRoof", (0.90, 0.93, 0.96), 0.95)
    crate = A.mat("WoodCrate", (0.55, 0.40, 0.24))
    W, D, T = 9.0, 7.0, 0.24
    H1, SLAB, H2, RIDGE = 2.6, 0.2, 2.9, 1.6
    up = H1 + SLAB
    g = height(*c)
    f = Frame(c, yaw, g + 0.12, coll, tag)
    x, y = W / 2 - T / 2, D / 2 - T / 2
    f.boxes("StoneFloor", [((0, 0, -0.7), (W + 0.3, D + 0.3, 0.7))], stone)
    f.boxes("StoneStep", [((-2.4, -D / 2 - 0.55, -0.6), (2.0, 1.0, 0.5)), ((2.4, D / 2 + 0.55, -0.6), (2.0, 1.0, 0.5))], stone)
    # ground floor: doors in the long walls (offset), windows elsewhere
    ground = wall_items((-x, -y), (x, -y), 0, H1, T, [(x - 2.4, 1.7, 0, 2.2), (x + 1.8, 1.4, 1.0, 1.9)])
    ground += wall_items((-x, y), (x, y), 0, H1, T, [(x + 2.4, 1.7, 0, 2.2), (x - 1.8, 1.4, 1.0, 1.9)])
    ground += wall_items((-x, -y + T / 2), (-x, y - T / 2), 0, H1, T, [(3.4, 1.4, 1.0, 1.9)])
    ground += wall_items((x, -y + T / 2), (x, y - T / 2), 0, H1, T, [(3.4, 1.4, 1.0, 1.9)])
    f.boxes("LogWallWood", ground, logs)
    # upper floor with a balcony along both long sides
    B = 2.0
    f.boxes("FloorPlankWood", [((0, 0, H1), (W, D + 2 * B, SLAB))], floor)
    upper = wall_items((-x, -y), (x, -y), up, H2, T, [(x + 1.6, 1.6, 0, 2.2), (x - 2.0, 1.3, 0.9, 1.8)])
    upper += wall_items((-x, y), (x, y), up, H2, T, [(x - 1.6, 1.6, 0, 2.2), (x + 2.0, 1.3, 0.9, 1.8)])
    upper += wall_items((-x, -y + T / 2), (-x, y - T / 2), up, H2, T, [(3.4, 1.3, 0.9, 1.7)])
    upper += wall_items((x, -y + T / 2), (x, y - T / 2), up, H2, T, [(3.4, 1.3, 0.9, 1.7)])
    f.boxes("LogWallWoodUp", upper, logs)
    # log courses and corner posts (visual)
    courses = []
    for k in range(11):
        z = 0.25 + k * 0.52
        if abs(z - H1 - 0.1) < 0.2:
            continue
        for sx in (-1, 1):
            courses.append(((sx * (W / 2 - 0.02), sx * 2.55, z), (0.12, 1.6, 0.05)))
            courses.append(((sx * (W / 2 - 0.02), -sx * 2.55, z), (0.12, 1.6, 0.05)))
    f.boxes("VIS_LogCourses", courses, dark)
    f.boxes("PostWood", [((sx * (W / 2 - 0.12), sy * (D / 2 + B - 0.12), -0.5), (0.2, 0.2, H1 + 0.5)) for sx in (-1, 1) for sy in (-1, 1)]
            + [((0, sy * (D / 2 + B - 0.12), -0.5), (0.2, 0.2, H1 + 0.5)) for sy in (-1, 1)], dark)
    # balcony railings (solid boards: cover), open where the stairs arrive
    rails = []
    for s in (-1, 1):
        rails.append(((0, s * (D / 2 + B - 0.06), up), (W, 0.1, 0.95)))
        rails.append(((-s * (W / 2 - 0.05), s * (D / 2 + B / 2), up), (0.1, B, 0.95)))
    f.boxes("RailPlankWood", rails, floor)
    f.boxes("VIS_RailCap", [((c0[0], c0[1], up + 0.95), (s0[0] + 0.08, s0[1] + 0.08, 0.06)) for c0, s0 in rails], dark)
    # stairs: a smooth ramp to walk on (32 degrees), steps to look at; south side from the west, north from the east
    run = 4.6
    for s in (-1, 1):
        x0, x1 = s * (W / 2 + run), s * W / 2
        yc, w = s * (D / 2 + B / 2), B / 2 - 0.05
        z0 = -0.12
        f.poly("COL_StairRampWood" + ("S" if s < 0 else "N"),
               [(x0, yc - w, z0), (x0, yc + w, z0), (x1, yc - w, up), (x1, yc + w, up), (x1, yc - w, z0 - 0.3), (x1, yc + w, z0 - 0.3), (x0, yc - w, z0 - 0.3), (x0, yc + w, z0 - 0.3)],
               [(0, 2, 3, 1), (0, 1, 7, 6), (2, 4, 5, 3), (6, 7, 5, 4), (0, 6, 4, 2), (1, 3, 5, 7)], floor)
        steps, n = [], 14
        for k in range(n):
            zt = z0 + (up - z0) * (k + 1) / n
            steps.append(((x0 + (x1 - x0) * (k + 0.5) / n, yc, zt - 0.09), (run / n + 0.05, 2 * w, 0.08)))
        f.boxes("VIS_StairStep" + ("S" if s < 0 else "N"), steps, floor)
        bm = bmesh.new()
        for e in (-1, 1):
            beam(bm, f.pt(x0, yc + e * w, z0 - 0.05), f.pt(x1, yc + e * w, up - 0.15), 0.08, 0.26)
        beam(bm, f.pt(x0, yc + s * w, z0 + 0.95), f.pt(x1, yc + s * w, up + 0.95), 0.07)
        for k in range(4):
            q = k / 3
            beam(bm, f.pt(x0 + (x1 - x0) * q, yc + s * w, z0 + (up - z0) * q), f.pt(x0 + (x1 - x0) * q, yc + s * w, z0 + (up - z0) * q + 0.95), 0.07)
        A.obj_from_bmesh("VIS_StairFrame" + tag, bm, dark, coll)
    # gable roof with a snow cap; the same shape again as an unseen collider
    ox, oy, ze = W / 2 + 0.7, D / 2 + 1.8, up + H2
    drop = RIDGE * 1.8 / (D / 2)      # the eaves stay 2 m above the balcony floor
    for name, m, lift, th, grow in (("MMH_RoofPlanks", dark, 0.0, 0.16, 0.0), ("MMH_RoofSnow", snow, 0.16, 0.3, -0.08), ("COL_Roof", dark, 0.0, 0.4, 0.0)):
        e, ex = oy + grow, ox + grow
        ze0 = ze - drop + lift
        zr = ze + RIDGE + lift
        for s in (-1, 1):
            v = []
            for xx in (-ex, ex):
                v += [(xx, s * e, ze0), (xx, 0, zr), (xx, 0, zr + th), (xx, s * e, ze0 + th)]
            f.poly(name, v, [(0, 1, 2, 3), (7, 6, 5, 4), (0, 4, 5, 1), (3, 2, 6, 7), (0, 3, 7, 4), (1, 5, 6, 2)], m)
    for sx in (-1, 1):
        for pre, m in (("MMH_GableWood", logs), ("COL_Gable", logs)):
            xx, x2 = sx * (W / 2 - T), sx * W / 2
            v = [(xx, -D / 2, ze), (xx, D / 2, ze), (xx, 0, ze + RIDGE), (x2, -D / 2, ze), (x2, D / 2, ze), (x2, 0, ze + RIDGE)]
            f.poly(pre, v, [(0, 1, 2), (5, 4, 3), (0, 3, 4, 1), (1, 4, 5, 2), (2, 5, 3, 0)], m)
    f.boxes("MMH_Chimney", [((-2.6, 1.3, ze + 0.6), (0.8, 0.8, 2.4))], stone)
    f.boxes("MMH_ChimneySnow", [((-2.6, 1.3, ze + 3.0), (0.9, 0.9, 0.15))], snow)
    # furniture: stove, bar, table, crates; upstairs beds and crates
    f.boxes("StoneStove", [((-3.7, 2.4, 0), (1.0, 1.1, 1.5))], stone)
    f.boxes("TableBarWood", [((1.9, -0.6, 0), (2.8, 0.7, 1.05)), ((-1.7, 0.6, 0), (1.7, 0.9, 0.78))], dark)
    f.boxes("CrateChalet", [((3.4, -2.5, 0), (1.2, 1.2, 1.0)), ((-3.5, 2.5, up), (1.1, 1.1, 0.95)), ((3.4, -2.6, up), (1.1, 1.1, 0.95))], crate)
    f.boxes("MattressBed", [((-3.1, -2.2, up), (2.0, 1.0, 0.5)), ((3.1, 2.3, up), (2.0, 1.0, 0.5))], A.mat("ClothBlanketRed", (0.60, 0.18, 0.16)))
    # a hanging bulb on each floor; the Unity builder puts a warm light at every GP_Light_n
    f.boxes("VIS_BulbCord", [((0.4, 0.2, H1 - 0.35), (0.03, 0.03, 0.35)), ((0.4, 0.2, up + 2.4), (0.03, 0.03, 1.9))], dark)
    f.boxes("VIS_Bulb", [((0.4, 0.2, H1 - 0.5), (0.16, 0.16, 0.16)), ((0.4, 0.2, up + 2.25), (0.16, 0.16, 0.16))], A.mat("PaintBulb", (1.0, 0.92, 0.70)))
    LIGHTS.extend([tuple(f.pt(0.4, 0.2, H1 - 0.6)), tuple(f.pt(0.4, 0.2, up + 2.1))])
    # woodpile against a short wall
    wp = bmesh.new()
    for k in range(4):
        for j in range(9 - k % 2):
            p0 = f.pt(W / 2 + 0.15, -1.9 + 0.3 * j + 0.15 * (k % 2), 0.05 + 0.27 * k)
            p1 = f.pt(W / 2 + 1.05, -1.9 + 0.3 * j + 0.15 * (k % 2), 0.05 + 0.27 * k)
            d = p1 - p0
            bmesh.ops.create_cone(wp, cap_ends=True, segments=7, radius1=0.15, radius2=0.15, depth=d.length,
                                  matrix=Matrix.Translation((p0 + p1) / 2) @ d.to_track_quat("Z", "Y").to_matrix().to_4x4())
    A.obj_from_bmesh("VIS_WoodpileLogs" + tag, wp, A.mat("LogWood", (0.45, 0.33, 0.21)), coll)
    f.boxes("COL_WoodpileLog", [((W / 2 + 0.6, -0.7, -0.1), (0.95, 2.75, 1.2))], A.mat("LogWood", (0.45, 0.33, 0.21)))


# ───────────────────────── camps, hills, lake, cover ─────────────────────────
def snow_wall(name, a, b, h, coll, w=0.9):
    """A rounded wall of snow blocks standing on the terrain."""
    m = A.mat("SnowBlocks", (0.82, 0.87, 0.93), 0.95)
    L = math.hypot(b[0] - a[0], b[1] - a[1])
    n = max(1, round(L / 1.1))
    bm = bmesh.new()
    yaw = math.atan2(b[1] - a[1], b[0] - a[0])
    for k in range(n):
        f = (k + 0.5) / n
        x, y = a[0] + (b[0] - a[0]) * f, a[1] + (b[1] - a[1]) * f
        z = height(x, y) - 0.25
        top = h + 0.25 - 0.07 * (k % 2)
        res = bmesh.ops.create_cube(bm, size=1.0, matrix=Matrix.Translation((x, y, z + top / 2)) @ Matrix.Rotation(yaw, 4, "Z") @ Matrix.Diagonal((L / n - 0.02, w, top, 1)))
        for v in res["verts"]:
            if v.co.z > z + top / 2:      # narrower at the top
                v.co.x += (x - v.co.x) * 0.12
                v.co.y += (y - v.co.y) * 0.12
    ob = A.obj_from_bmesh(name, bm, m, coll)
    return ob


def build_camp(s, tag):
    coll = A.collection("Camps")
    g = height(CAMP[0] * s, CAMP[1] * s)
    f = Frame((CAMP[0] * s, CAMP[1] * s), 0 if s > 0 else 180, g, coll, tag)     # local -y looks at the lake
    P = lambda x, y: ((CAMP[0] + x) * s, (CAMP[1] + y) * s)
    snow_wall("SnowWallA" + tag, P(-10.5, -5.0), P(-8.6, -6.2), 1.2, coll)
    snow_wall("SnowWallB" + tag, P(-4.4, -6.6), P(1.0, -6.6), 1.25, coll)
    snow_wall("SnowWallC" + tag, P(5.4, -6.0), P(10.0, -4.2), 1.2, coll)
    tent = A.mat("ClothTentOrange", (0.82, 0.38, 0.13))
    capm = A.mat("SnowRoof", (0.90, 0.93, 0.96), 0.95)
    for k, x in enumerate((-6.0, 0.0, 6.0)):      # dome tents at the back
        r = random.Random(k)
        bm, cp = bmesh.new(), bmesh.new()
        q = f.pt(x, 4.4)
        blob(bm, (q.x, q.y, g), (1.9, 1.7, 1.6), r, 0.0)
        blob(cp, (q.x, q.y, g + 0.28), (1.6, 1.4, 1.42), r, 0.0)
        A.obj_from_bmesh("TentCloth%s%d" % (tag, k), bm, tent, coll)
        A.obj_from_bmesh("VIS_TentSnow%s%d" % (tag, k), cp, capm, coll)
    crate = A.mat("WoodCrate", (0.55, 0.40, 0.24))
    f.boxes("CrateCamp", [((-7.6, -1.5, 0), (1.3, 1.3, 1.1)), ((7.4, -1.0, 0), (1.3, 1.3, 1.1)), ((3.0, -3.2, 0), (1.2, 1.2, 1.0)), ((-3.4, -2.4, 0), (1.3, 1.3, 1.1)), ((-3.3, -2.4, 1.1), (1.1, 1.1, 0.9))], crate)
    f.boxes("VIS_CrateSnow", [((-7.6, -1.5, 1.1), (1.34, 1.34, 0.1)), ((7.4, -1.0, 1.1), (1.34, 1.34, 0.1)), ((3.0, -3.2, 1.0), (1.24, 1.24, 0.1)), ((-3.3, -2.4, 2.0), (1.14, 1.14, 0.1))], capm)
    # the ski hut between the camp and the lake
    k = Frame((SKI_HUT[0] * s, SKI_HUT[1] * s), 0 if s > 0 else 180, height(SKI_HUT[0] * s, SKI_HUT[1] * s), coll, tag)
    hut, dark = A.mat("HutPlankWood", (0.52, 0.24, 0.17)), A.mat("FrameWood", (0.28, 0.19, 0.13))
    k.boxes("SkiHutWood", [((0, 0, -0.5), (8.6, 2.6, 3.3))], hut)
    k.boxes("VIS_SkiHutTrim", [((x, 0, -0.5), (0.18, 2.72, 3.3)) for x in (-4.25, -1.4, 1.4, 4.25)]
            + [((0, y, 1.0), (1.1, 0.06, 0.06)) for y in (-1.33, 1.33)], dark)
    k.boxes("VIS_SkiHutDoor", [((-2.8, y, 0.0), (1.0, 0.08, 2.05)) for y in (-1.31, 1.31)], dark)
    k.boxes("VIS_SkiHutRoof", [((0, 0, 2.8), (9.3, 3.5, 0.14))], dark)
    k.boxes("VIS_SkiHutSnow", [((0, 0, 2.94), (9.2, 3.4, 0.32))], capm)
    skis = {"FlagRed": (0.80, 0.18, 0.15), "PaintBulb": (1.0, 0.92, 0.70), "FlagBlue": (0.18, 0.38, 0.82), "ClothTentOrange": (0.82, 0.38, 0.13)}
    for n, (m, rgb) in enumerate(skis.items()):
        k.boxes("VIS_Skis%d" % n, [((2.2 + 0.4 * n + d, y, 0.0), (0.09, 0.04, 1.85)) for d in (-0.07, 0.07) for y in (-1.36, 1.36)], A.mat(m, rgb))
    metal = A.mat("MetalPole", (0.35, 0.36, 0.38), 0.5, 0.6)
    colour = A.mat("FlagRed", (0.80, 0.18, 0.15)) if s > 0 else A.mat("FlagBlue", (0.18, 0.38, 0.82))
    f.boxes("VIS_FlagPole", [((0, 1.6, 0), (0.1, 0.1, 6.0))], metal)
    f.boxes("VIS_Flag", [((0.8, 1.6, 4.9), (1.5, 0.04, 0.95))], colour)
    f.boxes("LampPost", [((-9.2, 1.0, 0), (0.14, 0.14, 4.6)), ((-9.2, 0.7, 4.6), (0.3, 0.7, 0.16))], metal)
    f.boxes("LampPostB", [((9.2, 1.0, 0), (0.14, 0.14, 4.6)), ((9.2, 0.7, 4.6), (0.3, 0.7, 0.16))], metal)


def build_hill(s, tag):
    """Lookout: a stone ring, open towards the camp side, with a lean-to roof."""
    coll = A.collection("Hills")
    hx, hy = HILL[0] * s, HILL[1] * s
    g = height(hx, hy)
    f = Frame((hx, hy), 0 if s > 0 else 180, g, coll, tag)
    stone = A.mat("StoneDryWall", (0.44, 0.45, 0.47), 0.95)
    wood = A.mat("FrameWood", (0.28, 0.19, 0.13))
    cap = A.mat("SnowRoof", (0.90, 0.93, 0.96), 0.95)
    walls = [((-3.0, -1.2, -0.4), (0.6, 3.6, 1.5)), ((-0.9, -3.0, -0.4), (3.4, 0.6, 1.5)), ((3.0, 0.6, -0.4), (0.6, 2.6, 1.5))]
    f.boxes("StoneDryWall", walls, stone)
    f.boxes("VIS_StoneSnow", [((c[0], c[1], 1.1), (z[0] + 0.05, z[1] + 0.05, 0.12)) for c, z in walls], cap)
    f.boxes("PostHillWood", [((x, y, -0.4), (0.18, 0.18, 2.9)) for x in (-2.0, 1.6) for y in (0.2, 2.6)], wood)
    f.boxes("MMH_HillRoof", [((-0.2, 1.4, 2.5), (4.6, 3.4, 0.12))], wood)
    f.boxes("MMH_HillRoofSnow", [((-0.2, 1.4, 2.62), (4.5, 3.3, 0.25))], cap)
    f.boxes("COL_HillRoofWood", [((-0.2, 1.4, 2.5), (4.6, 3.4, 0.35))], wood)


def build_lake(s, tag):
    coll = A.collection("Lake")
    wood = A.mat("FishHutWood", (0.36, 0.44, 0.42))
    dark = A.mat("FrameWood", (0.28, 0.19, 0.13))
    cap = A.mat("SnowRoof", (0.90, 0.93, 0.96), 0.95)
    f = Frame((-4.6 * s, 1.6 * s), 14 + (0 if s > 0 else 180), LAKE_Z, coll, tag)     # an ice-fishing hut
    f.boxes("FishHutWood", [((0, 0, 0.08), (2.1, 1.8, 2.1))], wood)
    f.boxes("VIS_HutSkids", [((0, y, 0), (2.5, 0.16, 0.12)) for y in (-0.7, 0.7)], dark)
    f.boxes("VIS_HutDoor", [((0, -0.92, 0.15), (0.8, 0.05, 1.7))], dark)
    f.boxes("VIS_HutSnow", [((0, 0, 2.18), (2.4, 2.1, 0.22))], cap)
    snow_wall("SnowWallLake" + tag, (1.8 * s, 4.0 * s), (4.6 * s, 3.2 * s), 1.15, coll)
    snow_wall("SnowWallLakeB" + tag, (-9.2 * s, -1.6 * s), (-8.6 * s, 0.8 * s), 1.15, coll)
    # a small jetty at the shore and a rowing boat frozen in
    p = (8.9 * s, 6.6 * s)
    A.box("JettyPlankWood" + tag, (p[0], p[1], LAKE_Z - 0.2), (3.6, 1.6, 0.55), dark, 38, coll)
    # snow groomer near the west shore
    gx, gy = -17.0 * s, -5.0 * s
    z = min(height(gx + dx, gy + dy) for dx in (-1.5, 0, 1.5) for dy in (-1.5, 0, 1.5))
    v = Frame((gx, gy), 25 + (0 if s > 0 else 180), z, coll, tag)
    red = A.mat("CarGroomerRed", (0.72, 0.16, 0.13), 0.5)
    blk = A.mat("TyreTrack", (0.10, 0.10, 0.11))
    v.boxes("TyreTracks", [((0, y, 0), (4.2, 0.85, 0.85)) for y in (-1.0, 1.0)], blk)
    v.boxes("CarGroomerBody", [((-0.3, 0, 0.45), (3.6, 1.5, 0.85))], red)
    v.boxes("CarGroomerCab", [((0.6, 0, 1.3), (1.7, 1.8, 1.25))], red)
    v.boxes("VIS_GroomerGlass", [((0.62, 0, 1.65), (1.74, 1.6, 0.65)), ((0.6, 0, 1.65), (1.4, 1.84, 0.65))], A.mat("GlassDark", (0.10, 0.16, 0.20), 0.1))
    v.boxes("SteelBlade", [((2.6, 0, 0.1), (0.2, 3.4, 0.95))], A.mat("SteelBlade", (0.75, 0.62, 0.15), 0.6))
    v.boxes("VIS_BladeArm", [((2.2, y, 0.4), (1.0, 0.14, 0.14)) for y in (-0.7, 0.7)], blk)


def build_trench_crates():
    """A crate where each trench starts."""
    coll = A.collection("Trench")
    for s in (1, -1):
        c = (-8.1 * s, 21.2 * s)
        A.box("CrateTrench", (c[0], c[1] , height(*c) - 0.1), (1.1, 1.1, 1.0), A.mat("WoodCrate", (0.55, 0.40, 0.24)), 20, coll, 0.03)


# ───────────────────────── spruces, rocks, logs, snow mounds ─────────────────────────
def spruce(p, rnd, trunks, needles, snow, scale=1.0):
    z = height(*p) - 0.2
    h = rnd.uniform(7.0, 11.0) * scale
    r = rnd.uniform(0.2, 0.3) * scale
    cone(trunks, (p[0], p[1], z), r, r * 0.4, h * 0.95, 7)
    base, tiers = rnd.uniform(2.0, 2.7), 4
    for t in range(tiers):
        f = t / tiers
        cz = z + base + (h - base) * f * 0.92
        cr = (2.2 - 1.55 * f) * scale * rnd.uniform(0.9, 1.1)
        ch = (h - base) / tiers * 1.5
        cone(needles, (p[0], p[1], cz), cr, 0.05, ch, 9)
        cone(snow, (p[0], p[1], cz + ch * 0.36), cr * 0.72, 0.03, ch * 0.68, 9)


def build_vegetation():
    rnd = random.Random(20261223)
    coll = A.collection("Spruces")
    trunks, needles, snow, rocks, caps, logs, mounds = (bmesh.new() for _ in range(7))
    ft, fn_, fs = bmesh.new(), bmesh.new(), bmesh.new()
    clear = [(CAMP, 12.0), (CHALET, 7.0), ((-31.0, 2.6), 4.0), ((-17.0, 11.4), 4.0), (HILL, 5.0), (PYLON, 2.5), (SKI_HUT, 6.2), (CROSSING, 5.5), ((-17.0, -5.0), 4.5)]
    clear += [(p, 2.5) for p in SPAWN_FFA + ENEMIES + list(POINTS.values())]
    placed = []

    def ok(p, d):
        if lake_d(*p) < 1.35 or trench_dist(*p) < 3.2 or on_path(p[0], p[1], 1.7):
            return False
        if any(math.hypot(p[0] * s - c[0], p[1] * s - c[1]) < r for c, r in clear for s in (1, -1)):
            return False
        return all(math.hypot(p[0] - q[0], p[1] - q[1]) >= d for q in placed)

    def scatter(count, d, fn):
        made = tries = 0
        while made < count and tries < 8000:
            tries += 1
            p = (rnd.uniform(-HALF + 1.5, HALF - 1.5), rnd.uniform(0, HALF - 1.5))
            if not ok(p, d) or 2 * math.hypot(*p) < d:
                continue
            seed = rnd.random()
            for q in (p, sym(p)):
                fn(q, random.Random(seed))
                placed.append(q)
            made += 1
    scatter(34, 4.4, lambda p, r: spruce(p, r, trunks, needles, snow))

    def rock(p, r):
        a, b, c = r.uniform(0.9, 1.5), r.uniform(0.8, 1.3), r.uniform(0.8, 1.2)
        z = height(*p)
        blob(rocks, (p[0], p[1], z + c * 0.4), (a, b, c), r, 0.2, 1)
        blob(caps, (p[0], p[1], z + c * 0.95), (a * 0.72, b * 0.72, c * 0.5), r, 0.08, 1)

    def log(p, r):
        L, rad, yaw = r.uniform(3.6, 5.2), r.uniform(0.34, 0.46), r.uniform(0, math.pi)
        d = Vector((math.cos(yaw), math.sin(yaw), 0))
        a, b = Vector((p[0], p[1], 0)) - d * L / 2, Vector((p[0], p[1], 0)) + d * L / 2
        a.z, b.z = height(a.x, a.y) + rad * 0.75, height(b.x, b.y) + rad * 0.75
        q = b - a
        bmesh.ops.create_cone(logs, cap_ends=True, segments=9, radius1=rad, radius2=rad * 0.85, depth=q.length,
                              matrix=Matrix.Translation((a + b) / 2) @ q.to_track_quat("Z", "Y").to_matrix().to_4x4())

    def mound(p, r):
        blob(mounds, (p[0], p[1], height(*p) + 0.05), (r.uniform(1.4, 2.0), r.uniform(0.9, 1.3), r.uniform(1.0, 1.25)), r, 0.05, 2)
    scatter(9, 3.6, rock)
    scatter(6, 4.0, log)
    scatter(9, 3.6, mound)

    for _ in range(380):      # forest on the slopes (scenery)
        p = (rnd.uniform(-OUTER + 1, OUTER - 1), rnd.uniform(-OUTER + 1, OUTER - 1))
        if max(abs(p[0]), abs(p[1])) > HALF + 1.5:
            spruce(p, rnd, ft, fn_, fs, rnd.uniform(1.0, 1.4))
    bark, green, white = A.mat("TreeTrunkBark", (0.27, 0.20, 0.15)), A.mat("PineLeaves", (0.12, 0.24, 0.18)), A.mat("SnowLeaves", (0.90, 0.94, 0.97), 0.95)
    A.obj_from_bmesh("TreeTrunks", trunks, bark, coll)
    A.obj_from_bmesh("MMH_SpruceNeedles", needles, green, coll)
    A.obj_from_bmesh("MMH_SpruceSnow", snow, white, coll)
    A.obj_from_bmesh("Rocks", rocks, A.mat("RockGranite", (0.42, 0.43, 0.46)), coll)
    A.obj_from_bmesh("VIS_RockSnow", caps, white, coll)
    A.obj_from_bmesh("FallenLogs", logs, A.mat("LogWood", (0.45, 0.33, 0.21)), coll)
    mo = A.obj_from_bmesh("SnowMounds", mounds, A.mat("SnowBlocks", (0.82, 0.87, 0.93), 0.95), coll)
    mo.data.shade_smooth()
    far = A.collection("Scenery")
    A.obj_from_bmesh("VIS_FarTrunks", ft, bark, far)
    A.obj_from_bmesh("MMH_FarNeedles", fn_, green, far)
    A.obj_from_bmesh("MMH_FarSnow", fs, white, far)


# ───────────────────────── cable car and mountains (visual) ─────────────────────────
def build_scenery():
    coll = A.collection("Scenery")
    steel = A.mat("SteelPylon", (0.36, 0.40, 0.44), 0.6)
    cable = A.mat("SteelCable", (0.13, 0.13, 0.14), 0.6)
    red = A.mat("CarGondolaRed", (0.74, 0.17, 0.13), 0.5)
    glass = A.mat("GlassDark", (0.10, 0.16, 0.20), 0.1)
    d = Vector((PYLON[0], PYLON[1])).normalized()
    side = Vector((-d.y, d.x))
    bm, cb = bmesh.new(), bmesh.new()
    for s in (1, -1):
        x, y = PYLON[0] * s, PYLON[1] * s
        g = height(x, y)
        A.box("SteelPylonLeg", (x, y, g - 0.4), (0.9, 0.9, 11.4), steel, math.degrees(math.atan2(d.y, d.x)), coll)
        A.box("ConcretePylonFoot", (x, y, g - 0.4), (1.7, 1.7, 0.9), A.mat("StonePlinth", (0.46, 0.46, 0.47), 0.95), math.degrees(math.atan2(d.y, d.x)), coll)
        beam(bm, (x - side.x * 2.4, y - side.y * 2.4, 11), (x + side.x * 2.4, y + side.y * 2.4, 11), 0.45)
    A.obj_from_bmesh("MMH_PylonArms", bm, steel, coll)
    ends = (Vector((d.x * 95, d.y * 95, 52)), Vector((PYLON[0], PYLON[1], 11.2)), Vector((-PYLON[0], -PYLON[1], 11.2)), Vector((-d.x * 95, -d.y * 95, 52)))
    gon, gg = bmesh.new(), bmesh.new()
    for k in (-1, 1):
        off = Vector((side.x * 2.2 * k, side.y * 2.2 * k, 0))
        for a, b in zip(ends, ends[1:]):
            prev = a + off
            sag = 0.03 * (b - a).length
            for j in range(1, 11):
                t = j / 10
                q = a.lerp(b, t) + off - Vector((0, 0, sag * 4 * t * (1 - t)))
                beam(cb, prev, q, 0.07)
                prev = q
        for a, b, t in ((ends[0], ends[1], 0.62), (ends[1], ends[2], 0.42 if k > 0 else 0.70), (ends[2], ends[3], 0.35)):
            sag = 0.03 * (b - a).length
            q = a.lerp(b, t) + off - Vector((0, 0, sag * 4 * t * (1 - t)))
            beam(cb, q, q - Vector((0, 0, 1.3)), 0.1)
            rot = Matrix.Rotation(math.atan2(d.y, d.x), 4, "Z")
            for tgt, sz, dz in ((gon, (2.6, 1.9, 1.0), -2.85), (gg, (2.5, 1.8, 0.85), -1.95), (gon, (2.7, 2.0, 0.16), -1.42)):
                bmesh.ops.create_cube(tgt, size=1.0, matrix=Matrix.Translation(q + Vector((0, 0, dz))) @ rot @ Matrix.Diagonal((*sz, 1)))
    A.obj_from_bmesh("MMH_Cables", cb, cable, coll)
    A.obj_from_bmesh("MMH_Gondolas", gon, red, coll)
    A.obj_from_bmesh("MMH_GondolaGlass", gg, glass, coll)
    # mountains around the valley: rock below, snow above
    r = random.Random(11)
    rock_bm, snow_bm = bmesh.new(), bmesh.new()
    for k in range(17):
        a = k / 17 * 2 * math.pi + r.uniform(-0.1, 0.1)
        dist = r.uniform(120, 165)
        h, rad = r.uniform(48, 95), r.uniform(42, 62)
        c = Vector((math.cos(a) * dist, math.sin(a) * dist, -6))
        rings, segs = 6, 11
        prev = None
        jit = [[r.uniform(0.80, 1.2) for _ in range(segs)] for _ in range(rings)]
        for i in range(rings + 1):
            t = i / rings
            if i < rings:
                ring = [Vector((c.x + math.cos(2 * math.pi * j / segs) * rad * (1 - t) ** 1.15 * jit[i][j],
                                c.y + math.sin(2 * math.pi * j / segs) * rad * (1 - t) ** 1.15 * jit[i][j],
                                c.z + h * t * (0.93 + 0.07 * jit[i][j]))) for j in range(segs)]
            else:
                ring = [Vector((c.x, c.y, c.z + h))] * segs
            if prev:
                for j in range(segs):
                    q = [prev[j], prev[(j + 1) % segs], ring[(j + 1) % segs], ring[j]]
                    tgt = snow_bm if t + jit[i - 1][j] * 0.35 > 0.72 else rock_bm
                    if i == rings:
                        q = q[:3]
                    tgt.faces.new([tgt.verts.new(v) for v in q])
            prev = ring
    A.obj_from_bmesh("VIS_MountainRock", rock_bm, A.mat("RockMountain", (0.38, 0.42, 0.49), 0.95), coll)
    A.obj_from_bmesh("VIS_MountainSnow", snow_bm, A.mat("SnowMountain", (0.86, 0.90, 0.95), 0.95), coll)
    A.box("VIS_ValleySnow", (0, 0, -7.0), (420, 420, 1.0), A.mat("SnowMountain", (0.86, 0.90, 0.95), 0.95), 0, coll)
    # snowman by each camp
    for s in (1, -1):
        p = (-11.5 * s, 31.5 * s)
        z = height(*p)
        sm = bmesh.new()
        for zz, rr in ((0.45, 0.55), (1.2, 0.4), (1.78, 0.28)):
            blob(sm, (p[0], p[1], z + zz), (rr, rr, rr), r, 0.0)
        A.obj_from_bmesh("SnowmanBlocks", sm, A.mat("SnowBlocks", (0.82, 0.87, 0.93), 0.95), coll)
        A.cylinder("VIS_SnowmanHat", (p[0], p[1], z + 2.0), 0.24, 0.35, A.mat("TyreTrack", (0.10, 0.10, 0.11)), 12, None, coll)


# ───────────────────────── gameplay points ─────────────────────────
SPAWN_RED = [(-4.6, 30.2), (-1.4, 28.6), (1.7, 30.4), (4.6, 29.0)]
SPAWN_FFA = [(-31.5, 21.5), (-33.5, -8.0), (15.0, 13.0), (-2.0, 13.5)]
ENEMIES = [(-21.0, 16.0), (17.5, 23.0), (-30.0, -15.0)]
POINTS = {
    "GP_RedBase": (0.0, 30.0), "GP_BlueBase": (0.0, -30.0),
    "GP_CP_A": (-24.0, 6.2), "GP_CP_B": (0.0, 0.0), "GP_CP_C": (24.0, -6.2),
    "GP_Bomb_A": (-24.4, 5.6), "GP_Bomb_B": (24.4, -5.6),
    "GP_VipStart": (4.5, -26.0), "GP_VipExtract": (-33.0, 33.0),
}


def gameplay():
    pts = dict(POINTS)
    for i, p in enumerate(SPAWN_RED):
        pts["GP_Spawn_R_%d" % i] = p
        pts["GP_Spawn_B_%d" % i] = sym(p)
    for i, p in enumerate(SPAWN_FFA):
        pts["GP_Spawn_F_%d" % (2 * i)] = p
        pts["GP_Spawn_F_%d" % (2 * i + 1)] = sym(p)
    for i, p in enumerate(ENEMIES):
        pts["GP_Enemy_%d" % (2 * i)] = p
        pts["GP_Enemy_%d" % (2 * i + 1)] = sym(p)
    # the Unity builder looks for the ground from 3 m above a point: stay under the chalets' ceiling (2.6 m)
    A.gameplay_points(pts, lambda x, y: height(x, y) - 0.7)
    for i, p in enumerate(LIGHTS):
        A.empty("GP_Light_%d" % i, p, A.collection("Gameplay"))


def main():
    out = A.args()
    fbx = out[0] if len(out) > 0 else os.path.abspath("Alpine.fbx")
    blend = out[1] if len(out) > 1 else os.path.abspath("alpine.blend")
    renders = out[2] if len(out) > 2 else None
    A.reset()
    init_flats()
    build_ground()
    for s, tag in ((1, "R"), (-1, "B")):
        build_camp(s, tag)
        build_hill(s, tag)
        build_lake(s, tag)
    build_chalet(CHALET, 0, "W")
    build_chalet(sym(CHALET), 180, "E")
    build_trench_crates()
    build_vegetation()
    build_scenery()
    gameplay()
    A.add_probes()
    A.finish(fbx, blend)
    if renders:
        A.render_views(renders, HALF, HALF, "alpine", eye_views=(
            ((2.0, 24.0, height(2, 24) + 1.7), (0.0, 0.0, 0.0)),          # from the Red camp to the lake
            ((-12.0, -3.0, height(-12, -3) + 1.7), (-24.0, 6.0, 2.5)),    # west chalet
            ((-7.5, 22.0, height(-7.5, 22) + 1.7), (-10.0, 13.0, 0.0)),   # down the trench
            ((24.0, 19.0, height(24, 19) + 1.7), (0.0, 0.0, 0.0)),        # from the lookout
            ((-52.0, -50.0, 40.0), (0.0, 0.0, 0.0)),                      # overview
            ((-24.0, 4.4, height(-24, 7) + 1.8), (-22.0, 9.0, 1.2)),      # inside the chalet
        ))


main()
