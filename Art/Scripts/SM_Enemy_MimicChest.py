"""Mimic (Art/Enemies/Concept/04_Mimic.jpg): a brass-bound walnut chest that bites.

FBX: SM_Enemy_MimicChest (empty) -> Body (the box), Lid and Fangs (pivot on the rear hinge axis,
the same point as before, so MimicChestEnemy's Euler(102 * open, 0, 0) swings them open), Throat
(maw and three eyes) and Tendril (pivot on the floor centre: the code stretches it forward).
At rest everything is closed: an ordinary reward chest; Throat sits inside the closed volume.
"""
import os
import sys
from math import cos, pi, sin, tau, radians

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import enemy_kit as K  # noqa: E402
from enemy_kit import Field, Part, V, bezier, place  # noqa: E402

PALETTE = {
    "Walnut": ("#5E3720", .62),
    "Brass":  ("#C89A3E", .32, {"metal": .85}),
    "Ink":    ("#1A100C", .9),
    "Maw":    ("#4A1228", .55),
    "Bone":   ("#EADBB4", .35),
    "Iris":   ("#FF9A2E", .3, {"emit": .80}),
    "Tongue": ("#7A3F86", .22),
    "Sucker": ("#E39A7C", .35),
}
X, FRONT, BACK, TOP = .370, .196, -.304, .269
HINGE = V((0, BACK, TOP))
CY, R = (FRONT + BACK) / 2, (FRONT - BACK) / 2         # lid barrel axis and radius


def box_strip(m, loop, z0, z1, out, role):
    """Band round the box: outer face and top lip of a closed rectangle `loop`."""
    lo = [m.vert(V((x, y, z0)) + V((sx, sy, 0)) * out) for (x, y), (sx, sy) in loop]
    hi = [m.vert(V((x, y, z1)) + V((sx, sy, 0)) * out) for (x, y), (sx, sy) in loop]
    inn = [m.vert(V((x, y, z1))) for (x, y), _ in loop]
    n = len(loop)
    for i in range(n):
        j = (i + 1) % n
        m.face((lo[i], lo[j], hi[j], hi[i]), role)
        m.face((hi[i], hi[j], inn[j], inn[i]), role)


def rivet(m, p, normal, r=.009):
    n = V(normal).normalized()
    u = n.orthogonal().normalized()
    w = n.cross(u)
    ring = [m.vert(V(p) + (u * cos(a) + w * sin(a)) * r) for a in (0, pi / 2, pi, 1.5 * pi)]
    tip = m.vert(V(p) + n * r * .9)
    for i in range(4):
        m.face((ring[i], ring[(i + 1) % 4], tip), "Brass")


def body():
    m = Part(smooth=False)
    corners = [((-X, BACK), (-1, -1)), ((X, BACK), (1, -1)), ((X, FRONT), (1, 1)), ((-X, FRONT), (-1, 1))]
    # walnut box (the top is covered by the throat or the closed lid)
    b = [m.vert((x, y, 0)) for (x, y), _ in corners]
    t = [m.vert((x, y, TOP - .02)) for (x, y), _ in corners]
    for i in range(4):
        m.face((b[i], b[(i + 1) % 4], t[(i + 1) % 4], t[i]), "Walnut")
    m.face(b[::-1], "Walnut")
    m.face(t, "Walnut")
    # plank seams
    for z in (.088, .176):
        m.face_to([(-X + .01, FRONT + .002, z - .003), (X - .01, FRONT + .002, z - .003), (X - .01, FRONT + .002, z + .003),
                   (-X + .01, FRONT + .002, z + .003)], "Ink", (0, 1, 0))
        for s in (1, -1):
            m.face_to([(s * (X + .002), BACK + .01, z - .003), (s * (X + .002), FRONT - .01, z - .003),
                       (s * (X + .002), FRONT - .01, z + .003), (s * (X + .002), BACK + .01, z + .003)], "Ink", (s, 0, 0))
    # brass: rim and foot bands, corner posts, straps, rivets, side handles
    box_strip(m, corners, TOP - .036, TOP, .010, "Brass")
    box_strip(m, corners, 0, .034, .010, "Brass")
    for (x, y), (sx, sy) in corners:
        m.box((x + sx * .002, y + sy * .002, TOP / 2), (.024, .024, TOP / 2 - .001), "Brass", open_bottom=True)
        for z in (.060, .214):
            rivet(m, (x + sx * .026, y - sy * .010, z), (sx, 0, 0))
            rivet(m, (x - sx * .010, y + sy * .026, z), (0, sy, 0))
    for x in (-.20, .20):
        m.box((x, FRONT + .006, TOP / 2), (.026, .008, TOP / 2 - .03), "Brass", open_bottom=True)
        for z in (.070, .200):
            rivet(m, (x, FRONT + .015, z), (0, 1, 0))
    for s in (1, -1):
        m.box((s * (X + .006), CY, TOP / 2), (.008, .028, TOP / 2 - .03), "Brass", open_bottom=True)
        plate = V((s * (X + .012), CY, .170))
        m.box(plate, (.004, .040, .030), "Brass")
        u = [plate + V((s * .004, -.032, .010)), plate + V((s * .040, -.032, .000)), plate + V((s * .046, .000, -.060)),
             plate + V((s * .040, .032, .000)), plate + V((s * .004, .032, .010))]
        m.tube(u, [.007] * 5, "Brass", 4, cap=False)
    return m


def lid():
    """Barrel lid round the hinge: walnut staves, brass end arches, front edge and lock."""
    m = Part(smooth=False)
    n = 8

    def arc(r, k):
        a = pi * k / n
        return CY + r * cos(a), TOP + .92 * r * sin(a)
    xs = (-X + .040, X - .040)
    rows = [[m.vert((x, *arc(R, k))) for k in range(n + 1)] for x in xs]
    for k in range(n):
        q = [m.verts[i] for i in (rows[0][k], rows[1][k], rows[1][k + 1], rows[0][k + 1])]
        mid = sum(q, V()) / 4
        m.face_to(q, "Walnut", mid - V((mid.x, CY, TOP)))
    for s in (1, -1):
        x0, x1 = (xs[1], X + .006) if s > 0 else (xs[0], -X - .006)
        inner = [m.vert((x0, *arc(R + .008, k))) for k in range(n + 1)]
        outer = [m.vert((x1, *arc(R + .010, k))) for k in range(n + 1)]
        foot = [m.vert((x1, *arc(R - .045, k))) for k in range(n + 1)]
        for k in range(n):
            for q in ((inner[k], inner[k + 1], outer[k + 1], outer[k]), (outer[k], outer[k + 1], foot[k + 1], foot[k])):
                A, B, C = (m.verts[i] for i in q[:3])
                mid = sum((m.verts[i] for i in q), V()) / 4
                m.face(q if (B - A).cross(C - A).dot(mid - V((0, CY, TOP))) > 0 else q[::-1], "Brass")
        # the walnut cheek inside the arch
        c = m.vert((x1, CY, TOP))
        for k in range(n):
            m.face_to([m.verts[foot[k]], m.verts[foot[k + 1]], m.verts[c]], "Walnut", (s, 0, 0))
        for k in (2, 4, 6):
            y, z = arc(R + .012, k)
            rivet(m, (x1 - s * .020, y, z), (0, cos(pi * k / n), sin(pi * k / n)))
    # stave seams
    for k in (2, 4, 6):
        a = pi * k / n
        y, z = arc(R + .002, k)
        d = V((0, -sin(a), .92 * cos(a))).normalized() * .004
        m.face_to([V((xs[0], y, z)) - d, V((xs[1], y, z)) - d, V((xs[1], y, z)) + d, V((xs[0], y, z)) + d], "Ink",
                  (0, cos(a), sin(a)))
    # inside of the lid (seen when it gapes)
    m.face_to([(xs[0], BACK + .01, TOP), (xs[1], BACK + .01, TOP), (xs[1], FRONT - .01, TOP), (xs[0], FRONT - .01, TOP)],
              "Walnut", (0, 0, -1))
    # brass front edge and the lock plate with its keyhole
    m.box((0, FRONT + .004, TOP + .022), (X + .006, .010, .022), "Brass")
    lock = V((0, FRONT + .016, TOP + .018))
    m.box(lock, (.052, .008, .058), "Brass")
    k = lock + V((0, .0085, .008))
    m.face_to([k + V((-.010, 0, .014)), k + V((.010, 0, .014)), k + V((.012, 0, .000)), k + V((.006, 0, -.008)),
               k + V((.009, 0, -.034)), k + V((-.009, 0, -.034)), k + V((-.006, 0, -.008)), k + V((-.012, 0, 0))],
              "Ink", (0, 1, 0))
    return m


def fangs():
    """Upper teeth on a gum ridge under the lid's front and side edges."""
    m = Part(smooth=False)
    gum = [V((-X + .05, BACK + .06, TOP - .004)), V((-X + .05, FRONT - .05, TOP - .004)), V((0, FRONT - .025, TOP - .004)),
           V((X - .05, FRONT - .05, TOP - .004)), V((X - .05, BACK + .06, TOP - .004))]
    m.ribbon(bezier(gum, 10), [.022] * 11, (0, 0, 1), "Maw")
    # the palate: flesh under the whole lid
    m.face_to([(-X + .04, BACK + .02, TOP - .006), (X - .04, BACK + .02, TOP - .006), (X - .04, FRONT - .03, TOP - .006),
               (-X + .04, FRONT - .03, TOP - .006)], "Maw", (0, 0, -1))
    teeth = [(x, FRONT - .035, h) for x, h in ((-.28, .085), (-.215, .060), (-.150, .095), (-.085, .060), (-.028, .070),
                                                 (.028, .070), (.085, .060), (.150, .095), (.215, .060), (.28, .085))]
    teeth += [(s * (X - .055), y, h) for s in (1, -1) for y, h in ((.08, .070), (-.03, .060), (-.14, .050))]
    for x, y, h in teeth:
        h *= 1.3
        m.tube([(x, y, TOP - .006), (x, y + .004, TOP - .006 - h * .5), (x * .985, y + .010, TOP - .006 - h)],
               [.019 + h * .07, .013 + h * .05], "Bone", 5, cap=False)
    return m


def throat():
    m = Part()
    f = Field()
    f.ball((0, -.170, .262), (.300, .120, .110), 0)
    f.ball((0, .00, .228), (.330, .200, .040), .05)
    f.ball((0, .02, .300), (.20, .10, .05), .03, cut=True)
    with m.flat(False):
        m.sculpt(f, 150, "Maw", .012)
    # lower teeth up from the box's front and side rims
    teeth = [(x, FRONT - .028, h) for x, h in ((-.27, .075), (-.19, .055), (-.12, .085), (-.04, .055), (.04, .060),
                                                 (.12, .085), (.19, .055), (.27, .075))]
    teeth += [(s * (X - .045), y, h) for s in (1, -1) for y, h in ((.06, .060), (-.05, .050))]
    with m.flat():
        for x, y, h in teeth:
            h *= 1.3
            m.tube([(x, y, TOP - .015), (x, y - .003, TOP + h * .5), (x * .985, y - .010, TOP + h)],
                   [.018 + h * .07, .012 + h * .05], "Bone", 5, cap=False)
    # three amber eyes deep in the maw
    for x, z in ((-.100, .315), (0, .345), (.100, .315)):
        e = V((x, -.070, z))
        look = V((x * .8, 1, .25)).normalized()
        m.dome(e, (.036, .036, .036), "Iris", 8, 2, look, .55)
        p = e + look * .037
        up = V((0, -.25, 1)).normalized()
        r = look.cross(up).normalized()
        q = [p + up * .026 - look * .006, p + r * .008, p - up * .026 - look * .006, p - r * .008]
        m.face_to([q[0], q[1], q[3]], "Ink", look)
        m.face_to([q[1], q[2], q[3]], "Ink", look)
    return m


def tendril():
    """Long sticky tongue lolling over the front rim, curling up on the floor, suckers at the tip."""
    m = Part()
    spine = bezier([(.06, -.02, .250), (.08, .12, .300), (.10, .235, .292), (.12, .300, .170), (.15, .330, .060),
                    (.20, .345, .018), (.285, .320, .028), (.320, .250, .060), (.290, .205, .095)], 13)
    radii = []
    for i in range(len(spine) - 1):
        t = i / (len(spine) - 1)
        r = .062 * (1 - t) ** .8 + .016 * t
        radii.append((r * 1.25, r * .80))
    m.tube(spine, radii, "Tongue", 7, ref=(0, 0, 1))
    for i in (8, 10, 11, 12):
        a, b = spine[i], spine[i + 1]
        c = (a + b) / 2
        d = (b - a).normalized()
        n = d.cross(V((0, 0, 1))).cross(d).normalized()
        if n.z > 0:
            n = -n
        if i >= 11:
            n = (n + (V((.29, .25, .08)) - c).normalized() * 1.2).normalized()
        r = radii[i][1] * .85
        u = d * r
        w = d.cross(n).normalized() * r
        ring = [c + n * radii[i][1] * .92 + u * cos(k * tau / 5) + w * sin(k * tau / 5) for k in range(5)]
        m.face_to(ring, "Sucker", n)
    return m


def main():
    root = K.start("SM_Enemy_MimicChest", PALETTE)
    lid_o = lid().build("Lid", root, HINGE, order=("Brass", "Ink", "Walnut"))
    fangs_o = fangs().build("Fangs", root, HINGE, order=("Maw", "Bone"))
    throat_o = throat().build("Throat", root, order=("Maw", "Bone", "Iris", "Ink"))
    tongue_o = tendril().build("Tendril", root, order=("Tongue",))
    objs = [body().build("Body", root, order=("Walnut", "Brass", "Ink")), lid_o, fangs_o, throat_o, tongue_o]

    def opened(deg, show=True):
        def apply():
            lid_o.rotation_euler.x = fangs_o.rotation_euler.x = radians(deg)
            for o in (fangs_o, throat_o, tongue_o):
                o.hide_render = not show
        return apply

    def pose(active):
        opened(0)()
    K.finish(root, objs, [dict(before=opened(94), look=(0, .02, .30)),
                          dict(before=opened(52), yaw=35, elev=27, look=(.02, .03, .29), dist=2.35),
                          dict(before=opened(0, False), yaw=35, elev=35, look=(0, 0, .22), dist=2.3, res=(600, 900))],
             ao={"Lid": dict(ground_z=None), "Fangs": dict(ground_z=None, floor=.6), "Throat": dict(floor=.45, distance=.10),
                 "Tendril": dict(floor=.5)}, pose=pose)


if __name__ == "__main__":
    main()
