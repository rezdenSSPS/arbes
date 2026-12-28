# Map "Harbor": a 76 x 54 m cargo quay, Red in the west, Blue in the east (mirrored left / right).
#
#   Three lanes between the bases:
#     north   a moored cargo ship: the deck is 1.5 m above the quay, three gangways, a walk-through bridge house
#     middle  the container yard under a gantry crane, with two hollow containers to run through
#     south   a transit shed: racks and pallets inside, two doors to the yard, one towards each base
#
# Run:  Blender -b --python build_harbor.py -- <out.fbx> <out.blend> [render_dir]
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

HALF_X, HALF_Y = 38.0, 27.0
QUAY = 16.0            # the quay edge; the ship lies north of it
DECK = 1.5             # deck height above the quay
SHIP_X = 27.0          # playable half length of the ship
L20, L40, CW, CH = 6.06, 12.19, 2.44, 2.6


def mir(p):
    return (-p[0], p[1])


def both(fn):
    """fn(sign, tag): once for the west half (sign 1), once mirrored to the east (-1)."""
    fn(1, "W")
    fn(-1, "E")


def boxes(name, items, m, coll=None):
    """Many axis boxes (center of the bottom face, size) in one mesh."""
    bm = bmesh.new()
    for c, s in items:
        mx = Matrix.Translation((c[0], c[1], c[2] + s[2] / 2)) @ Matrix.Diagonal((s[0], s[1], s[2], 1.0))
        bmesh.ops.create_cube(bm, size=1.0, matrix=mx)
    return A.obj_from_bmesh(name, bm, m, coll)


def beam(bm, a, b, w):
    """Square beam between two 3D points."""
    a, b = Vector(a), Vector(b)
    d = b - a
    mx = Matrix.Translation((a + b) / 2) @ d.to_track_quat("Z", "Y").to_matrix().to_4x4() @ Matrix.Diagonal((w, w, d.length, 1.0))
    bmesh.ops.create_cube(bm, size=1.0, matrix=mx)


# ───────────────────────── materials ─────────────────────────
def paints():
    return {
        "rust": A.mat("Container_Rust", (0.56, 0.27, 0.17), 0.7),
        "blue": A.mat("Container_Blue", (0.16, 0.34, 0.52), 0.7),
        "green": A.mat("Container_Green", (0.20, 0.42, 0.33), 0.7),
        "yellow": A.mat("Container_Yellow", (0.80, 0.60, 0.18), 0.7),
        "white": A.mat("Container_White", (0.76, 0.77, 0.74), 0.7),
        "grey": A.mat("Container_Grey", (0.40, 0.44, 0.47), 0.7),
    }


# ───────────────────────── containers ─────────────────────────
def container(tag, p, yaw, length, paint, z=0.0, hollow=False):
    """A shipping container; the box is the collider, ribs / corner posts / door bars are visual."""
    coll = A.collection("Containers")
    m = paints()[paint]
    dark = A.mat("Container_Frame", (0.20, 0.21, 0.22), 0.7)
    rot = Matrix.Translation((p[0], p[1], z)) @ Matrix.Rotation(math.radians(yaw), 4, "Z")

    def put(name, items, mat):
        ob = boxes(name, items, mat, coll)
        ob.data.transform(rot)
        return ob

    hw, hl, t = CW / 2, length / 2, 0.08
    if hollow:
        put("Container_Hollow" + tag, [((0, hw - t / 2, 0), (length, t, CH)), ((0, -hw + t / 2, 0), (length, t, CH)),
                                       ((0, 0, CH - t), (length, CW, t))], m)
        put("Container_FloorWood" + tag, [((0, 0, 0), (length, CW - 2 * t, 0.06))],
            A.mat("ContainerPlankWood", (0.42, 0.32, 0.22)))
    else:
        put("Container_Box" + tag, [((0, 0, 0), (length, CW, CH))], m)
    ribs, frame = [], []
    n = int(length / 0.42)
    for k in range(1, n):
        x = -hl + k * length / n
        for s in (-1, 1):
            ribs.append(((x, s * (hw + 0.015), 0.16), (0.16, 0.05, CH - 0.32)))
    for sx in (-1, 1):
        for sy in (-1, 1):
            frame.append(((sx * (hl - 0.05), sy * (hw - 0.03), 0), (0.14, 0.14, CH + 0.01)))
            frame.append(((0, sy * (hw - 0.01), 0 if sx < 0 else CH - 0.13), (length, 0.09, 0.14)))
        frame.append(((sx * (hl - 0.02), 0, CH - 0.13), (0.09, CW, 0.14)))
    if not hollow:   # doors at one end
        for y in (-0.75, -0.3, 0.3, 0.75):
            frame.append(((hl + 0.03, y, 0.15), (0.05, 0.05, CH - 0.3)))
        frame.append(((hl + 0.01, 0, 0.1), (0.03, 0.03, CH - 0.2)))
    put("VIS_ContainerRibs" + tag, ribs, m)
    put("VIS_ContainerFrame" + tag, frame, dark)


def build_containers():
    def half(s, t):
        def c(name, x, y, yaw, L, paint, z=0.0, hollow=False):
            container(name + t, (x * s, y), yaw * s, L, paint, z, hollow)
        swap = s > 0
        # wall in front of the base, two high
        c("Base1", -27.5, -1.0, 90, L40, "rust" if swap else "blue")
        c("Base2", -27.5, -1.0, 90, L40, "grey" if swap else "white", CH)
        c("Base3", -27.5, -17.4, 90, L20, "green" if swap else "yellow")
        # the yard: a hollow 40' lane, a two-high stack, single boxes
        c("Run", -17.0, -3.4, 0, L40, "yellow" if swap else "green", 0, True)
        c("Stack1", -10.6, 4.0, 0, L20, "blue" if swap else "rust")
        c("Stack2", -10.4, 4.0, 2, L20, "white" if swap else "grey", CH)
        c("Mid", -20.5, 4.6, 90, L20, "white" if swap else "green")
        c("South", -14.6, -9.4, 0, L20, "grey" if swap else "rust")
        c("Quay", -25.6, 10.8, 0, L20, "blue" if swap else "yellow")
        # on the ship's deck
        c("Deck", -20.6, 23.9, 0, L20, "green" if swap else "blue", DECK)
    both(half)
    container("Centre1", (0.0, 8.6), 0, L20, "rust")
    container("Centre2", (0.3, 8.6), 0, L20, "yellow", CH)


# ───────────────────────── ground, quay edge, water ─────────────────────────
def build_ground():
    coll = A.collection("Ground")
    asphalt = A.mat("AsphaltQuay", (0.30, 0.31, 0.32), 0.95)
    conc = A.mat("ConcreteQuay", (0.55, 0.54, 0.51), 0.9)
    yellow = A.mat("PaintYellow", (0.90, 0.70, 0.16))
    white = A.mat("PaintWhite", (0.85, 0.85, 0.82))
    metal = A.mat("MetalBollard", (0.16, 0.17, 0.18), 0.5, 0.6)
    rail = A.mat("MetalRailYellow", (0.85, 0.65, 0.12), 0.6)
    A.box("AsphaltGround", (0, (QUAY - 3 - 80) / 2, -3.0), (180, 80 + QUAY - 3, 3.0), asphalt, 0, coll)
    A.box("ConcreteApron", (0, QUAY - 1.5, -3.0), (180, 3.0, 3.0), conc, 0, coll)
    A.box("VIS_WaterSea", (0, 160, -1.35), (420, 2 * (160 - QUAY) + 0.4, 0.05), A.mat("WaterSea", (0.10, 0.24, 0.29), 0.1), 0, coll)
    A.box("VIS_ApronLine", (0, QUAY - 3.0, 0.004), (180, 0.16, 0.008), yellow, 0, coll)
    # crane rails and slot markings
    boxes("VIS_CraneRails", [((sx * 5.0, -1, 0.0), (0.12, 27.0, 0.03)) for sx in (-1, 1)], metal, coll)
    lines = []
    for sx in (-1, 1):
        for k in range(5):
            lines.append(((sx * (9.5 + 2.9 * k), -11.9, 0.003), (0.1, 1.8, 0.008)))
        lines.append(((sx * 33.0, 2.0, 0.003), (0.14, 22.0, 0.008)))
    boxes("VIS_SlotLines", lines, white, coll)
    # quay edge where there is no ship: curb, rail and an unseen wall so nobody ends up in the water
    def edge(s, t):
        x0, x1 = SHIP_X, HALF_X + 2
        cx, w = -s * (x0 + x1) / 2, x1 - x0
        A.box("ConcreteCurb" + t, (cx, QUAY - 0.2, 0), (w, 0.4, 0.3), conc, 0, coll)
        items = [((cx, QUAY - 0.2, z), (w, 0.07, 0.07)) for z in (0.7, 1.1)]
        items += [((-s * (x0 + 0.1 + k * 2.1), QUAY - 0.2, 0.3), (0.08, 0.08, 0.86)) for k in range(6)]
        boxes("VIS_QuayRail" + t, items, rail, coll)
        A.box("COL_QuayWall" + t, (cx, QUAY + 0.1, 0), (w, 0.3, 9.0), conc, 0, coll)
    both(edge)
    # bollards with the mooring lines
    ropes = bmesh.new()
    for x in (-24.0, -10.0, 10.0, 24.0):
        A.cylinder("MetalBollard", (x, QUAY - 0.7, 0), 0.24, 0.5, metal, 10, None, coll)
        A.cylinder("VIS_BollardCap", (x, QUAY - 0.7, 0.5), 0.32, 0.12, metal, 10, None, coll)
        beam(ropes, (x, QUAY - 0.7, 0.4), (x + (2.4 if x < 0 else -2.4), QUAY + 0.3, DECK + 0.3), 0.05)
    A.obj_from_bmesh("VIS_MooringRope", ropes, A.mat("ClothRope", (0.62, 0.56, 0.42)), coll)
    # tyre fenders between the quay and the hull
    for k in range(13):
        x = -25.0 + k * 4.17
        if min(abs(x), abs(abs(x) - 18.0)) < 1.4:
            continue
        me = A.cylinder("VIS_FenderTyre", (0, 0, 0), 0.5, 0.24, A.mat("TyreRubber", (0.08, 0.08, 0.09)), 12, None, coll)
        me.rotation_euler = (math.radians(90), 0, 0)
        me.location = (x, QUAY + 0.26, 0.55)


# ───────────────────────── the ship ─────────────────────────
def build_ship():
    coll = A.collection("Ship")
    hull = A.mat("SteelHullBlue", (0.13, 0.21, 0.30), 0.6)
    red = A.mat("SteelHullRed", (0.50, 0.16, 0.13), 0.7)
    deck = A.mat("SteelDeckGreen", (0.25, 0.37, 0.33), 0.85)
    white = A.mat("SteelWhite", (0.84, 0.84, 0.80), 0.6)
    dark = A.mat("SteelDark", (0.22, 0.24, 0.26), 0.6)
    hatch = A.mat("SteelHatch", (0.46, 0.27, 0.18), 0.8)
    glass = A.mat("GlassBridge", (0.12, 0.20, 0.24), 0.1)
    y0, y1 = QUAY + 0.25, HALF_Y + 1.0
    ym = (y0 + y1) / 2
    # playable hull (a plain block) + bow and stern beyond the play area
    A.box("SteelDeck", (0, ym, DECK - 0.25), (2 * SHIP_X, y1 - y0, 0.25), deck, 0, coll)
    A.box("SteelHull", (0, ym, -0.7), (2 * SHIP_X, y1 - y0, DECK - 0.25 + 0.7), hull, 0, coll)
    A.box("VIS_HullWaterline", (0, ym, -1.5), (2 * SHIP_X + 0.02, y1 - y0 + 0.02, 0.8), red, 0, coll)
    bow = [(-SHIP_X, y0), (-SHIP_X, y1), (-SHIP_X - 6, y1 - 1.6), (-SHIP_X - 11, ym + 0.3), (-SHIP_X - 11, ym - 0.3), (-SHIP_X - 6, y0 + 1.6)]
    stern = [(SHIP_X, y0), (SHIP_X + 5, y0 + 1.0), (SHIP_X + 6, y0 + 3.0), (SHIP_X + 6, y1 - 3.0), (SHIP_X + 5, y1 - 1.0), (SHIP_X, y1)]
    for tag, poly in (("Bow", list(reversed(bow))), ("Stern", stern)):
        A.prism("VIS_Hull" + tag, poly, -0.7, DECK + 1.05, hull, coll)
        A.prism("VIS_HullRed" + tag, poly, -1.5, -0.7, red, coll)
    A.cylinder("VIS_BowMast", (-SHIP_X - 6, ym, DECK + 1), 0.12, 6.0, white, 8, 0.06, coll)

    # bulwark: solid 1 m plates with an opening at each gangway
    gaps = [-18.0, 0.0, 18.0]
    x = -SHIP_X
    for g in gaps + [None]:
        end = SHIP_X if g is None else g - 1.15
        A.box("SteelBulwark", ((x + end) / 2, y0 + 0.08, DECK), (end - x, 0.16, 1.0), hull, 0, coll)
        A.box("VIS_BulwarkCap", ((x + end) / 2, y0 + 0.08, DECK + 1.0), (end - x, 0.28, 0.07), white, 0, coll)
        if g is not None:
            x = g + 1.15
    A.box("SteelBulwarkN", (0, HALF_Y - 0.15, DECK), (2 * SHIP_X, 0.16, 1.0), hull, 0, coll)
    A.box("VIS_BulwarkCapN", (0, HALF_Y - 0.15, DECK + 1.0), (2 * SHIP_X, 0.28, 0.07), white, 0, coll)
    for s, t in ((-1, "W"), (1, "E")):
        A.box("SteelBulwarkEnd" + t, (s * (SHIP_X - 0.1), ym, DECK), (0.2, y1 - y0, 1.0), hull, 0, coll)
        A.box("COL_ShipEnd" + t, (s * (SHIP_X + 0.1), ym, 0), (0.3, y1 - y0 + 0.4, 9.0), hull, 0, coll)

    # gangways: a solid ramp (18 degrees) with visual hand rails
    grate = A.mat("MetalGangway", (0.45, 0.47, 0.48), 0.6)
    rail = A.mat("MetalRailYellow", (0.85, 0.65, 0.12), 0.6)
    for i, g in enumerate(gaps):
        ya, yb, w = QUAY - 4.4, y0 + 0.02, 1.05
        bm = bmesh.new()
        v = [bm.verts.new(q) for q in ((g - w, ya, 0), (g + w, ya, 0), (g + w, yb, 0), (g - w, yb, 0), (g + w, yb, DECK), (g - w, yb, DECK))]
        for f in ((0, 3, 2, 1), (0, 1, 4, 5), (2, 3, 5, 4), (1, 2, 4), (0, 5, 3)):
            bm.faces.new([v[k] for k in f])
        A.obj_from_bmesh("MetalGangway%d" % i, bm, grate, coll)
        rb = bmesh.new()
        for s in (-1, 1):
            for z in (0.55, 1.0):
                beam(rb, (g + s * w, ya, z), (g + s * w, yb, DECK + z), 0.05)
            for k in range(4):
                f = k / 3
                beam(rb, (g + s * w, ya + (yb - ya) * f, DECK * f), (g + s * w, ya + (yb - ya) * f, DECK * f + 1.0), 0.05)
        A.obj_from_bmesh("VIS_GangwayRail%d" % i, rb, rail, coll)
        treads = [((g, ya + (yb - ya) * k / 12, DECK * k / 12 - 0.01), (2 * w - 0.1, 0.06, 0.035)) for k in range(1, 12)]
        boxes("VIS_GangwayTread%d" % i, treads, dark, coll)

    # cargo hatches (waist-high cover)
    for s, t in ((-1, "W"), (1, "E")):
        A.box("SteelHatch" + t, (s * 10.6, 21.7, DECK), (7.6, 4.6, 0.95), hatch, 0, coll, 0.05)
        boxes("VIS_HatchRibs" + t, [((s * 10.6 + k * 1.25, 21.7, DECK + 0.95), (0.12, 4.5, 0.07)) for k in (-2.5, -1.5, -0.5, 0.5, 1.5, 2.5)], dark, coll)
        # winch, vents and rope coils near the ends
        A.box("SteelWinch" + t, (s * 24.8, 19.6, DECK), (1.3, 1.9, 1.0), dark, 0, coll, 0.06)
        drum = A.cylinder("VIS_WinchDrum" + t, (0, 0, 0), 0.42, 1.5, A.mat("ClothRope", (0.62, 0.56, 0.42)), 12, None, coll)
        drum.rotation_euler = (math.radians(90), 0, 0)
        drum.location = (s * 24.8, 20.35, DECK + 1.05)
        for y in (18.4, 25.6):
            A.cylinder("SteelVentPipe" + t, (s * 15.8, y, DECK), 0.3, 1.25, white, 10, None, coll)
            A.cylinder("VIS_VentCap" + t, (s * 15.8, y, DECK + 1.25), 0.48, 0.28, white, 10, 0.3, coll)

    # bridge house: the ground floor is a room (doors west and east, one south), the floors above are scenery
    X, Y0, Y1, H, T = 4.6, 19.4, 25.0, 2.7, 0.16
    def wall(a, b, gaps_):
        ax, ay = a
        L = math.hypot(b[0] - ax, b[1] - ay)
        ux, uy = (b[0] - ax) / L, (b[1] - ay) / L
        s = 0.0
        def seg(s0, s1, z, h):
            A.segment_box("SteelHouseWall", (ax + ux * s0, ay + uy * s0), (ax + ux * s1, ay + uy * s1), T, h, white, DECK + z, coll)
        for at, w, g0, g1 in gaps_:
            if at - w / 2 > s:
                seg(s, at - w / 2, 0, H)
            if g0 > 0:
                seg(at - w / 2, at + w / 2, 0, g0)
            seg(at - w / 2, at + w / 2, g1, H - g1)
            s = at + w / 2
        seg(s, L, 0, H)
    door = (1.7, 0.0, 2.2)
    win = (1.3, 1.05, 1.85)
    wall((-X, Y0), (X, Y0), [(1.7,) + win, (4.6,) + door, (7.5,) + win])
    wall((-X, Y1), (X, Y1), [(1.7,) + win, (4.6,) + win, (7.5,) + win])
    wall((-X, Y0), (-X, Y1), [(3.9,) + door])
    wall((X, Y0), (X, Y1), [(3.9,) + door])
    yc = (Y0 + Y1) / 2
    A.box("COL_HouseUpper", (0, yc, DECK + H), (2 * X, Y1 - Y0, 5.2), white, 0, coll)
    A.box("MMH_HouseCeilingSteel", (0, yc, DECK + H), (2 * X + 0.9, Y1 - Y0 + 0.9, 0.16), dark, 0, coll)
    A.box("MMH_HouseFloor2", (0, yc, DECK + H + 0.16), (2 * X - 0.8, Y1 - Y0 - 0.6, 2.3), white, 0, coll)
    A.box("MMH_HouseGlass2", (0, yc, DECK + H + 1.2), (2 * X - 0.76, Y1 - Y0 - 0.56, 0.65), glass, 0, coll)
    A.box("MMH_HouseRoof2", (0, yc, DECK + H + 2.46), (2 * X + 1.8, Y1 - Y0 - 0.1, 0.14), dark, 0, coll)
    A.box("MMH_Wheelhouse", (0, yc, DECK + H + 2.6), (2 * X - 2.6, Y1 - Y0 - 1.4, 2.0), white, 0, coll)
    A.box("MMH_WheelhouseGlass", (0, yc, DECK + H + 3.5), (2 * X - 2.54, Y1 - Y0 - 1.34, 0.75), glass, 0, coll)
    A.box("MMH_WheelhouseRoof", (0, yc, DECK + H + 4.6), (2 * X - 2.0, Y1 - Y0 - 0.8, 0.14), dark, 0, coll)
    A.box("MMH_Funnel", (2.0, yc + 0.8, DECK + H + 4.7), (1.5, 1.3, 2.3), A.mat("SteelFunnel", (0.78, 0.38, 0.12), 0.6), 0, coll)
    A.box("MMH_FunnelTop", (2.0, yc + 0.8, DECK + H + 7.0), (1.6, 1.4, 0.4), dark, 0, coll)
    A.cylinder("MMH_RadarMast", (-1.2, yc, DECK + H + 4.7), 0.09, 4.2, white, 8, 0.05, coll)
    A.box("MMH_RadarBar", (-1.2, yc, DECK + H + 7.4), (1.9, 0.16, 0.2), white, 20, coll)
    # inside: a chart table and a locker
    A.box("SteelTable", (-1.2, 23.9, DECK), (1.8, 0.9, 0.9), dark, 0, coll)
    A.box("SteelLockerCabinet", (2.9, 24.4, DECK), (1.5, 0.7, 1.9), A.mat("SteelLocker", (0.32, 0.42, 0.46), 0.6), 0, coll)


# ───────────────────────── gantry crane ─────────────────────────
def build_crane():
    coll = A.collection("Crane")
    m = A.mat("SteelCraneOrange", (0.84, 0.36, 0.10), 0.6)
    dark = A.mat("SteelDark", (0.22, 0.24, 0.26), 0.6)
    top = 13.0
    legs = [(-5.0, 11.6), (5.0, 11.6), (-5.0, -11.0), (5.0, -11.0)]
    for i, (x, y) in enumerate(legs):
        A.box("SteelCraneFoot%d" % i, (x, y, 0), (0.9, 2.0, 0.9), dark, 0, coll, 0.05)
        A.box("SteelCraneLeg%d" % i, (x, y, 0.9), (0.6, 0.6, top - 0.9), m, 0, coll)
    bm = bmesh.new()
    for y in (11.6, -11.0):
        beam(bm, (-5, y, 9.5), (5, y, 9.5), 0.45)
        beam(bm, (-5, y, 9.5), (0, y, top), 0.25)
        beam(bm, (5, y, 9.5), (0, y, top), 0.25)
        beam(bm, (-5.3, y, top), (5.3, y, top), 0.6)
    for x in (-1.6, 1.6):
        beam(bm, (x, -15, top + 0.5), (x, 30, top + 0.5), 0.7)
        beam(bm, (x, 11.6, top + 5.2), (x, 29, top + 0.8), 0.14)
        beam(bm, (x, 11.6, top + 5.2), (x, -13, top + 0.8), 0.14)
        beam(bm, (x, 11.6, top), (x, 11.6, top + 5.2), 0.4)
    for k in range(12):
        beam(bm, (-1.6, -14 + 4 * k, top + 0.5), (1.6, -14 + 4 * k, top + 0.5), 0.25)
    A.obj_from_bmesh("MMH_CraneSteel", bm, m, coll)
    # trolley with a hanging container
    A.box("MMH_CraneTrolley", (0, 1.5, top + 0.9), (3.8, 2.4, 1.1), dark, 0, coll)
    A.box("MMH_CraneCab", (0, 4.2, top - 2.1), (1.6, 1.8, 2.1), A.mat("SteelWhite", (0.84, 0.84, 0.80), 0.6), 0, coll)
    w = bmesh.new()
    for x in (-1.0, 1.0):
        for y in (0.9, 2.1):
            beam(w, (x, y, top + 0.9), (x, y, 9.3), 0.05)
    A.obj_from_bmesh("MMH_CraneWires", w, dark, coll)
    A.box("MMH_CraneSpreader", (0, 1.5, 9.1), (L20, 2.2, 0.25), A.mat("PaintYellow", (0.90, 0.70, 0.16)), 0, coll)
    A.box("MMH_HungContainer", (0, 1.5, 6.5), (L20, CW, CH), paints()["blue"], 0, coll)


# ───────────────────────── transit shed ─────────────────────────
def build_shed():
    coll = A.collection("Shed")
    wall_m = A.mat("SteelShedWall", (0.40, 0.48, 0.52), 0.7)
    base_m = A.mat("ConcretePlinth", (0.56, 0.55, 0.52), 0.9)
    frame = A.mat("SteelShedFrame", (0.27, 0.30, 0.33), 0.6)
    floor = A.mat("ConcreteShedFloor", (0.47, 0.47, 0.45), 0.8)
    roof = A.mat("SteelShedRoof", (0.33, 0.37, 0.40), 0.6)
    sign = A.mat("PaintYellow", (0.90, 0.70, 0.16))
    X, Y0, Y1, H, T = 16.0, -26.4, -13.4, 5.2, 0.25
    A.box("ConcreteShedFloor", (0, (Y0 + Y1) / 2, -0.2), (2 * X, Y1 - Y0, 0.215), floor, 0, coll)

    def wall(a, b, doors):
        ax, ay = a
        L = math.hypot(b[0] - ax, b[1] - ay)
        ux, uy = (b[0] - ax) / L, (b[1] - ay) / L
        def seg(s0, s1, z, h, m, name, t):
            A.segment_box(name, (ax + ux * s0, ay + uy * s0), (ax + ux * s1, ay + uy * s1), t, h, m, z, coll)
        s = 0.0
        for at, w in list(doors) + [(None, 0)]:
            e = L if at is None else at - w / 2
            seg(s, e, 0, 1.0, base_m, "ConcretePlinth", T + 0.08)
            seg(s, e, 1.0, H - 1.0, wall_m, "SteelShedWall", T)
            if at is not None:
                seg(at - w / 2, at + w / 2, 3.3, H - 3.3, wall_m, "SteelShedWall", T)
                seg(at - w / 2 - 0.12, at + w / 2 + 0.12, 3.18, 0.14, sign, "VIS_DoorFrame", T + 0.1)
                s = at + w / 2
        # cladding ribs
        ribs = bmesh.new()
        k = 0.5
        while k < L:
            if not any(abs(k - d) < w / 2 + 0.05 for d, w in doors):
                q = (ax + ux * k, ay + uy * k)
                mx = Matrix.Translation((q[0], q[1], 1.0 + (H - 1) / 2)) @ Matrix.Diagonal((T + 0.06 if ux == 0 else 0.1, 0.1 if ux == 0 else T + 0.06, H - 1.0, 1))
                bmesh.ops.create_cube(ribs, size=1.0, matrix=mx)
            k += 0.5
        A.obj_from_bmesh("VIS_ShedRibs", ribs, wall_m, coll)
    wall((-X, Y1), (X, Y1), [(X - 9.0, 3.4), (X + 9.0, 3.4)])
    wall((-X, Y0), (X, Y0), [])
    wall((-X, Y0), (-X, Y1), [(5.4, 3.2)])
    wall((X, Y0), (X, Y1), [(5.4, 3.2)])
    # roof: panels with open skylight strips so the inside is lit; one unseen slab above all of it
    n, strip = 5, 1.1
    pw = (2 * X + 1.0 - strip * (n - 1)) / n
    for k in range(n):
        x = -X - 0.5 + pw / 2 + k * (pw + strip)
        A.box("MMH_ShedRoof%d" % k, (x, (Y0 + Y1) / 2, H), (pw, Y1 - Y0 + 0.9, 0.18), roof, 0, coll)
    trusses = bmesh.new()
    for k in range(7):
        x = -X + 0.4 + k * (2 * X - 0.8) / 6
        beam(trusses, (x, Y0, H - 0.15), (x, Y1, H - 0.15), 0.18)
        beam(trusses, (x, Y0, H - 0.75), (x, Y1, H - 0.75), 0.1)
        for j in range(6):
            ya = Y0 + (Y1 - Y0) * j / 6
            beam(trusses, (x, ya, H - 0.75 if j % 2 else H - 0.15), (x, ya + (Y1 - Y0) / 6, H - 0.15 if j % 2 else H - 0.75), 0.07)
    A.obj_from_bmesh("MMH_ShedTrusses", trusses, frame, coll)
    A.box("COL_ShedRoof", (0, (Y0 + Y1) / 2, H), (2 * X + 1, Y1 - Y0 + 0.9, 0.2), roof, 0, coll)

    crate = A.mat("WoodCrate", (0.55, 0.40, 0.24))
    pallet = A.mat("PalletWood", (0.60, 0.47, 0.30))
    shrink = A.mat("ShrinkWrap", (0.70, 0.74, 0.76), 0.4)
    card = A.mat("CardboardBox", (0.64, 0.49, 0.32))
    def half(s, t):
        # racks along the back wall and in the middle: posts + shelves + loads
        for i, (x, y, L) in enumerate(((-9.5, -25.6, 8.0), (-7.4, -19.2, 5.0))):
            posts = [((x * s + dx * L / 2, y + dy * 0.5, 0), (0.1, 0.1, 3.4)) for dx in (-1, 0, 1) for dy in (-1, 1)]
            boxes("SteelRackPosts%s%d" % (t, i), posts, A.mat("SteelRackBlue", (0.15, 0.30, 0.52), 0.6), coll)
            shelves = [((x * s, y, z), (L, 1.1, 0.1)) for z in (0.1, 1.55, 3.0)]
            boxes("SteelRackShelf%s%d" % (t, i), shelves, A.mat("SteelRackOrange", (0.82, 0.38, 0.10), 0.6), coll)
            r = random.Random(40 + i)
            a, b = [], []
            for z in (0.2, 1.65):
                k = -L / 2 + 0.75
                while k < L / 2 - 0.5:
                    h = r.uniform(0.7, 1.15)
                    (a if r.random() < 0.5 else b).append(((x * s + k * s, y, z), (1.1, 0.95, h)))
                    k += 1.3
            boxes("CardboardLoad%s%d" % (t, i), a or [((x * s, y, 3.1), (1, 0.9, 0.8))], card, coll)
            boxes("ShrinkLoad%s%d" % (t, i), b or [((x * s, y, 3.1), (1, 0.9, 0.8))], shrink, coll)
        # loose pallets and crates
        A.box("CrateShed" + t, (-12.6 * s, -17.0, 0), (1.5, 1.5, 1.2), crate, 12 * s, coll, 0.03)
        A.box("CrateShedTop" + t, (-12.5 * s, -17.1, 1.2), (1.2, 1.2, 1.0), crate, -8 * s, coll, 0.03)
        A.box("PalletStackWood" + t, (-3.6 * s, -15.6, 0), (1.3, 1.1, 1.1), pallet, 5 * s, coll)
        A.box("ShrinkPallet" + t, (-4.2 * s, -22.4, 0), (1.3, 1.3, 1.35), shrink, -6 * s, coll, 0.06)
    both(half)
    for x in (-5.35, 5.35):
        for y in (-22.3, -17.0):
            A.box("SteelColumnPole", (x * 2, y, 0), (0.3, 0.3, H - 0.8), frame, 0, coll)


# ───────────────────────── yard cover, lamps, bases ─────────────────────────
def jersey(name, a, b, coll):
    m = A.mat("ConcreteBarrier", (0.66, 0.65, 0.61), 0.9)
    A.segment_box(name, a, b, 0.62, 0.3, m, 0, coll)
    A.segment_box(name, a, b, 0.32, 1.05, m, 0, coll)


def build_yard():
    coll = A.collection("Yard")
    crate = A.mat("WoodCrate", (0.55, 0.40, 0.24))
    pallet = A.mat("PalletWood", (0.60, 0.47, 0.30))
    drum_m = A.mat("DrumBlue", (0.15, 0.32, 0.55), 0.5)
    reel = A.mat("WoodReel", (0.62, 0.47, 0.29))
    bags = A.mat("SandBags", (0.62, 0.55, 0.40), 0.95)
    lamp = A.mat("MetalLampPole", (0.35, 0.37, 0.38), 0.5, 0.6)

    def half(s, t):
        jersey("ConcreteBarrier" + t, (-4.6 * s, 1.6), (-1.4 * s, 2.6), coll)
        jersey("ConcreteBarrierB" + t, (-4.4 * s, -4.4), (-2.0 * s, -5.6), coll)
        jersey("ConcreteBarrierC" + t, (-31.6 * s, 8.4), (-31.6 * s, 11.6), coll)
        A.box("CrateYard" + t, (-14.2 * s, 9.8, 0), (1.5, 1.5, 1.2), crate, 14 * s, coll, 0.03)
        A.box("CrateYardB" + t, (-15.9 * s, 10.1, 0), (1.3, 1.3, 1.0), crate, -5 * s, coll, 0.03)
        A.box("CrateYardC" + t, (-15.0 * s, 9.9, 1.2), (1.1, 1.1, 0.9), crate, 4 * s, coll, 0.03)
        A.box("PalletYardWood" + t, (-24.2 * s, -9.6, 0), (1.3, 1.1, 1.15), pallet, 10 * s, coll)
        A.box("PalletYardWoodB" + t, (-7.0 * s, -1.2, 0), (1.2, 1.2, 1.05), pallet, -12 * s, coll)
        # drums
        for k, (dx, dy) in enumerate(((0, 0), (0.66, 0.1), (0.3, 0.62))):
            A.cylinder("DrumBlue%s%d" % (t, k), ((-22.8 + dx) * s, 0.4 + dy - 1.2, 0), 0.3, 0.9, drum_m, 12, None, coll)
        # cable reel (on its side: a round table high enough to hide behind)
        A.cylinder("WoodReel" + t, (-9.0 * s, 13.4, 0), 0.95, 0.12, reel, 16, None, coll)
        A.cylinder("WoodReelCore" + t, (-9.0 * s, 13.4, 0.12), 0.6, 0.86, A.mat("TyreRubber", (0.08, 0.08, 0.09)), 14, None, coll)
        A.cylinder("WoodReelTop" + t, (-9.0 * s, 13.4, 0.98), 0.95, 0.12, reel, 16, None, coll)
        # base: sandbags around the flag stand and a site office
        A.segment_box("SandBagWall" + t, (-30.6 * s, -9.0), (-30.6 * s, -12.0), 0.7, 1.1, bags, 0, coll, 0.1)
        A.segment_box("SandBagWallB" + t, (-34.8 * s, 5.4), (-32.2 * s, 5.4), 0.7, 1.1, bags, 0, coll, 0.1)
        colour = A.mat("PaintRed", (0.78, 0.22, 0.18)) if s > 0 else A.mat("PaintBlue", (0.20, 0.42, 0.80))
        A.box("VIS_BaseStripe" + t, (-29.4 * s, 0.0, 0.003), (0.3, 30.0, 0.01), colour, 0, coll)
        off = A.mat("SteelOffice", (0.72, 0.72, 0.66), 0.7)
        A.box("SteelSiteOffice" + t, (-34.6 * s, -19.6, 0.15), (5.6, 2.6, 2.6), off, 0, coll)
        A.box("VIS_OfficeStripe" + t, (-34.6 * s, -19.6, 2.2), (5.66, 2.66, 0.35), colour, 0, coll)
        A.box("VIS_OfficeGlass" + t, (-35.3 * s, -18.29, 1.15), (1.5, 0.05, 0.85), A.mat("GlassBridge", (0.12, 0.20, 0.24), 0.1), 0, coll)
        A.box("VIS_OfficeDoor" + t, (-33.0 * s, -18.29, 0.15), (0.95, 0.05, 2.05), A.mat("SteelDark", (0.22, 0.24, 0.26), 0.6), 0, coll)
        # lamp posts (lit at night)
        for k, (x, y) in enumerate(((-30.2, 14.2), (-24.6, -12.2), (-7.0, -11.9), (-13.2, 14.6))):
            bm = bmesh.new()
            beam(bm, (x * s, y, 0), (x * s, y, 6.2), 0.16)
            beam(bm, (x * s, y, 6.1), (x * s, y - 0.9, 6.2), 0.1)
            mx = Matrix.Translation((x * s, y - 1.1, 6.15)) @ Matrix.Diagonal((0.35, 0.8, 0.14, 1))
            bmesh.ops.create_cube(bm, size=1.0, matrix=mx)
            A.obj_from_bmesh("LampPost%s%d" % (t, k), bm, lamp, coll)
    both(half)


# ───────────────────────── surroundings (visual) ─────────────────────────
def build_surroundings():
    coll = A.collection("Surroundings")
    fence = A.mat("MetalFence", (0.42, 0.45, 0.46), 0.6, 0.5)
    fb = bmesh.new()
    pts = [(-HALF_X - 0.3, QUAY), (-HALF_X - 0.3, -HALF_Y - 0.3), (HALF_X + 0.3, -HALF_Y - 0.3), (HALF_X + 0.3, QUAY)]
    for a, b in zip(pts, pts[1:]):
        a, b = Vector(a), Vector(b)
        n = int((b - a).length / 2.5)
        for k in range(n + 1):
            p = a + (b - a) * k / n
            beam(fb, (p.x, p.y, 0), (p.x, p.y, 2.5), 0.08)
        for z in (0.15, 0.55, 0.95, 1.35, 1.75, 2.15, 2.45):
            beam(fb, (a.x, a.y, z), (b.x, b.y, z), 0.03)
    A.obj_from_bmesh("VIS_FenceMetal", fb, fence, coll)
    # container stacks behind the fence
    r = random.Random(7)
    keys = ["rust", "blue", "green", "yellow", "white", "grey"]
    by = {k: [] for k in keys}
    for x in [k * 7.0 for k in range(-9, 10)]:
        for row in range(2):
            for z in range(r.randint(1, 4)):
                by[r.choice(keys)].append(((x, -33.5 - row * 3.2, z * CH), (L20, CW, CH - 0.03)))
    for s in (-1, 1):
        for row in range(3):
            for k in range(3):
                for z in range(r.randint(1, 3)):
                    by[r.choice(keys)].append(((s * (43.0 + row * 3.0), -22 + k * 7.0, z * CH), (CW, L20, CH - 0.03)))
    for k, items in by.items():
        boxes("VIS_FarStacks_" + k, items, paints()[k], coll)
    # harbour halls and two far cranes
    hall = A.mat("SteelFarHall", (0.46, 0.50, 0.53), 0.8)
    hall2 = A.mat("BrickFarHall", (0.50, 0.30, 0.24), 0.9)
    for x, y, w, d, h, m in ((-58, -2, 14, 26, 11, hall2), (62, -6, 16, 30, 13, hall), (-30, -52, 34, 14, 12, hall),
                             (20, -54, 40, 14, 15, hall2), (64, -44, 20, 16, 10, hall), (-66, -40, 22, 20, 14, hall)):
        A.box("VIS_FarHall", (x, y, 0), (w, d, h), m, 0, coll)
        A.box("VIS_FarHallRoof", (x, y, h), (w + 0.8, d + 0.8, 0.5), A.mat("SteelShedFrame", (0.27, 0.30, 0.33), 0.6), 0, coll)
    bm = bmesh.new()
    for x in (-62, 58):
        for dx in (-5, 5):
            for y in (13.5, -1):
                beam(bm, (x + dx, y, 0), (x + dx, y, 22), 0.9)
        for dx in (-5, 5):
            beam(bm, (x + dx, -8, 22), (x + dx, 40, 22), 1.0)
            beam(bm, (x + dx, 13.5, 22), (x + dx, 13.5, 32), 0.7)
            beam(bm, (x + dx, 13.5, 32), (x + dx, 38, 22.5), 0.25)
        beam(bm, (x - 5, 13.5, 32), (x + 5, 13.5, 32), 0.7)
        beam(bm, (x - 5, 13.5, 14), (x + 5, 13.5, 14), 0.7)
    A.obj_from_bmesh("VIS_FarCranes", bm, A.mat("SteelFarCrane", (0.24, 0.38, 0.52), 0.7), coll)
    # breakwater with a lighthouse, buoys
    rocks = bmesh.new()
    for k in range(60):
        x = -90 + k * 3.1
        if 5 < x < 30:
            continue       # the harbour mouth
        mx = Matrix.Translation((x, 92 + r.uniform(-1.5, 1.5), -1.0)) @ Matrix.Diagonal((r.uniform(2, 3.2), r.uniform(2, 3), r.uniform(1.4, 2.6), 1))
        bmesh.ops.create_icosphere(rocks, subdivisions=1, radius=1.0, matrix=mx)
    A.obj_from_bmesh("VIS_Breakwater", rocks, A.mat("RockGranite", (0.42, 0.42, 0.41)), coll)
    w = A.mat("SteelWhite", (0.84, 0.84, 0.80), 0.6)
    red = A.mat("PaintRed", (0.78, 0.22, 0.18))
    for k in range(5):
        A.cylinder("VIS_Lighthouse", (3, 92, k * 2.6), 1.9 - k * 0.2, 2.6, red if k % 2 else w, 14, 1.7 - k * 0.2, coll)
    A.cylinder("VIS_LighthouseTop", (3, 92, 13.0), 0.8, 1.6, A.mat("GlassBridge", (0.12, 0.20, 0.24), 0.1), 10, 0.8, coll)
    A.cylinder("VIS_LighthouseCap", (3, 92, 14.6), 1.1, 1.0, red, 10, 0.05, coll)
    for x, y in ((-20, 48), (14, 56), (36, 44)):
        A.cylinder("VIS_Buoy", (x, y, -1.5), 0.8, 1.2, red, 10, 0.6, coll)
        A.cylinder("VIS_BuoyTop", (x, y, -0.3), 0.3, 1.5, red, 8, 0.1, coll)


# ───────────────────────── gameplay points ─────────────────────────
def gameplay():
    red = [(-35.5, -10.5), (-35.5, -4.5), (-35.5, 2.0), (-35.0, 8.8)]
    ffa = [(-20.5, -23.5), (-16.5, 0.6), (-21.5, 13.4), (-14.0, 25.6)]
    enemies = [(-9.0, -22.5), (-12.0, 7.4), (-15.0, 18.0)]
    pts = {"GP_RedBase": (-33.5, -1.5), "GP_BlueBase": (33.5, -1.5),
           "GP_CP_A": (0.0, -20.0), "GP_CP_B": (0.0, -1.6), "GP_CP_C": (0.0, 22.0),
           "GP_Bomb_A": (0.0, -19.0), "GP_Bomb_B": (0.0, 21.6),
           "GP_VipStart": (33.0, -14.5), "GP_VipExtract": (-34.0, 13.0)}
    for i, p in enumerate(red):
        pts["GP_Spawn_R_%d" % i] = p
        pts["GP_Spawn_B_%d" % i] = mir(p)
    for i, p in enumerate(ffa):
        pts["GP_Spawn_F_%d" % (2 * i)] = p
        pts["GP_Spawn_F_%d" % (2 * i + 1)] = mir(p)
    for i, p in enumerate(enemies):
        pts["GP_Enemy_%d" % (2 * i)] = p
        pts["GP_Enemy_%d" % (2 * i + 1)] = mir(p)
    # the Unity builder looks for the ground from 3 m above a point: stay under the bridge house ceiling (2.7 m)
    A.gameplay_points(pts, lambda x, y: (DECK if y > QUAY + 0.3 else 0.0) - 0.6)
    # warm lights inside: the bridge house and the shed
    for i, p in enumerate(((0.0, 22.2, DECK + 2.3), (-10.7, -19.6, 4.0), (0.0, -19.6, 4.0), (10.7, -19.6, 4.0))):
        A.empty("GP_Light_%d" % i, p, A.collection("Gameplay"))


def main():
    out = A.args()
    fbx = out[0] if len(out) > 0 else os.path.abspath("Harbor.fbx")
    blend = out[1] if len(out) > 1 else os.path.abspath("harbor.blend")
    renders = out[2] if len(out) > 2 else None
    A.reset()
    build_ground()
    build_ship()
    build_crane()
    build_containers()
    build_shed()
    build_yard()
    build_surroundings()
    gameplay()
    A.add_probes()
    A.finish(fbx, blend)
    if renders:
        A.render_views(renders, HALF_X, HALF_Y, "harbor", eye_views=(
            ((-34.0, 13.5, 1.7), (0.0, 14.0, 2.0)),        # along the quay from the Red base
            ((-24.0, 18.0, DECK + 1.7), (0.0, 20.0, 2.2)),  # on deck
            ((-7.0, -6.0, 1.7), (3.0, 6.0, 2.5)),           # centre of the yard
            ((-14.5, -21.0, 1.7), (6.0, -19.0, 1.4)),       # inside the shed
            ((-40.0, -34.0, 30.0), (0.0, 2.0, 0.0)),        # overview
        ))


main()
