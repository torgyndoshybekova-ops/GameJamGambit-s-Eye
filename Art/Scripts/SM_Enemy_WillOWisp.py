"""Will-o'-Wisp (Art/Enemies/Concept/07_WillOWisp.jpg): a ghost-lit orb hovering over the cell.

FBX: SM_Enemy_WillOWisp (empty, pivot on the floor; nothing stands under the orb) -> Core (golden
heart), Shell (mint skin and the swirls inside it), Face (ghost skull), Wisps (smoke tendrils), Arcs
(electric arcs and sparks). Every child pivots in the orb's centre, ORB above the floor.

Horse/Ride Surface is opaque, so the shell is drawn from the inside: its faces look inward, the
near half is culled and the far half glows behind the core and the skull. The swirls on its
surface stand in for the near half.
"""
import os
import random
import sys
from math import asin, cos, pi, sin, tau

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import enemy_kit as K  # noqa: E402
from enemy_kit import Field, Part, V, bezier, place  # noqa: E402

PALETTE = {
    "Mint":   ("#8FE6D0", .5, {"emit": .60}),    # the shell, seen from inside
    "Swirl":  ("#C9FFF0", .5, {"emit": .85}),    # pale streaks in and on the shell
    "Gold":   ("#FFC864", .4, {"emit": 1.0}),
    "Ghost":  ("#BDF3E4", .5, {"emit": .55}),
    "Hollow": ("#3E9A92", .7, {"emit": .30}),    # skull sockets and mouth
    "Smoke":  ("#7CCFBE", .6, {"emit": .45}),
    "Spark":  ("#DDF1FF", .4, {"emit": 1.0}),
}
ORB = V((0, 0, .550))
R = .230


def sph(az, el, r=R):
    return V((r * cos(el) * cos(az), r * cos(el) * sin(az), r * sin(el)))


def surface_ribbon(m, pts, widths, role, double=False):
    """Strip lying on the orb (its width runs across the path, tangent to the sphere)."""
    side = []
    for i, p in enumerate(pts):
        t = pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]
        side.append(t.cross(p).normalized())
    m.ribbon(pts, widths, side, role, double)


def shell():
    m = Part()
    n, rings = 16, 9
    rows = []
    for k in range(1, rings):           # no top cap: from 51 degrees up it is always on the culled side
        el = -pi / 2 + pi * k / rings
        rows.append([sph(tau * j / n + .2 * k, el, R * (1 + .035 * sin(3 * tau * j / n + k))) for j in range(n)])
    bottom = V((0, 0, -R))
    for A, B in zip(rows, rows[1:]):
        for j in range(n):
            k = (j + 1) % n
            m.face_to([A[j], A[k], B[k], B[j]], "Mint", -(A[j] + B[k]))
    for j in range(n):
        m.face_to([rows[0][j], rows[0][(j + 1) % n], bottom], "Mint", -(rows[0][j] + bottom))
    rng = random.Random(7)
    # swirls on the skin, both sides (they also show through the open front)
    for k in range(6):
        az, el, d = tau * k / 6 + rng.uniform(-.3, .3), rng.uniform(-.6, .7), rng.choice((1, -1))
        pts = [sph(az + d * 1.5 * t, el + .35 * sin(pi * t * 1.4 + k), R * 1.01) for t in [i / 8 for i in range(9)]]
        surface_ribbon(m, pts, [0, .010, .016, .018, .016, .013, .010, .006, 0], "Swirl", double=True)
    # curls of smoke inside, in front of and round the core
    for k in range(2):
        az0 = tau * k / 2 + .6
        pts = []
        for i in range(9):
            t = i / 8
            r = .165 - .05 * t
            pts.append(sph(az0 + 2.4 * t, .55 * sin(pi * t + k) - .15, r))
        surface_ribbon(m, pts, [0, .008, .012, .013, .012, .010, .008, .004, 0], "Swirl", double=True)
    return m


def core():
    m = Part()
    m.orb((.030, -.020, -.010), .108, "Gold", 10, 4)
    return m


def face():
    """Ghost skull looking out of the orb (front, a little to the left and up)."""
    m = Part()
    f = Field()
    f.ball((0, -.005, .018), (.050, .044, .052), 0)                  # cranium
    f.ball((0, .018, -.022), (.040, .030, .030), .02)                # cheeks
    for s in (1, -1):
        f.ball((s * .026, .022, -.010), (.016, .014, .014), .01)     # cheekbones
    f.ball((0, .014, -.058), (.026, .022, .016), .02)                # jaw
    f.ball((0, .036, -.042), (.016, .014, .013), .006, cut=True)     # gaping mouth
    for s in (1, -1):
        f.ball((s * .020, .040, .002), (.014, .014, .015), .006, cut=True)   # sockets
    f.ball((0, .046, -.020), (.006, .010, .008), .004, cut=True)     # nose

    def role(c, n):
        deep = (abs(c.x) < .034 and -.006 < c.z < .016 and c.y < .046) or (abs(c.x) < .016 and -.055 < c.z < -.030)
        return "Hollow" if deep and n.y > -.2 else "Ghost"
    with m.at(place((-.060, .098, .040), (22, 0, -16), 1.65)):
        m.sculpt(f, 220, role, .0035, lambda P: .4 + .5 * (P[:, 1] > .01), symmetry=True)
    return m


def wisps():
    """Tendrils of smoke peeling off the orb, swirling up round it and curling at the tips."""
    m = Part()
    for az, el, turn, lift, size in ((.40, .55, 1.3, .75, 1.1), (1.90, .20, -1.1, .55, .9),
                                     (3.60, .40, 1.2, .85, 1.2), (5.10, -.45, -1.0, .40, .8)):
        pts = []
        for i in range(13):
            t = i / 12
            c = max(0.0, (t - .62) / .38)
            a = az + turn * (t + .5 * c)
            e = min(1.45, el + lift * t - .5 * c * c)
            pts.append(sph(a, e, R * (1.03 + .42 * size * t - .16 * c)))
        w = [.046 * size * sin(pi * min(1.0, (i + .5) / 13)) ** .8 * (1 - .4 * i / 12) for i in range(12)] + [0]
        w[0] = .006
        surface_ribbon(m, pts, w, "Smoke", double=True)
    return m


def arcs():
    """Jagged electric arcs crawling over the shell, and a few sparks round it."""
    m = Part(smooth=False)
    rng = random.Random(11)
    for k in range(6):
        az, el = tau * k / 6 + rng.uniform(-.4, .4), rng.uniform(-.7, .6)
        daz, de = rng.choice((1, -1)) * rng.uniform(.10, .16), rng.uniform(-.10, .10)
        pts = []
        for i in range(7):
            pts.append(sph(az + daz * i + rng.uniform(-.05, .05), el + de * i + rng.uniform(-.09, .09),
                           R * rng.uniform(1.03, 1.16)))
        surface_ribbon(m, pts, [.004, .009, .010, .0095, .009, .006, 0], "Spark", double=True)
        j = rng.randint(2, 4)       # one fork
        b = [pts[j], pts[j].lerp(pts[j + 1], .5) * 1.06 + V((0, 0, .02)), pts[j + 1] * 1.12 + V((0, 0, .03))]
        surface_ribbon(m, b, [.007, .005, 0], "Spark", double=True)
    for k in range(9):
        p = sph(tau * k / 9 + rng.uniform(-.2, .2), asin(rng.uniform(-.7, .8)), R * rng.uniform(1.25, 1.5))
        n = p.normalized()
        u = n.orthogonal().normalized()
        w = n.cross(u)
        q = [p + u * .013, p + w * .007, p - u * .013, p - w * .007]
        m.face_to(q, "Spark", n)
        m.face_to(q, "Spark", -n)
    return m


def main():
    root = K.start("SM_Enemy_WillOWisp", PALETTE)
    objs = []
    for name, part, order, outward in (("Core", core(), ("Gold",), True), ("Shell", shell(), ("Mint", "Swirl"), False),
                                       ("Face", face(), ("Ghost", "Hollow"), True),
                                       ("Wisps", wisps(), ("Smoke",), True), ("Arcs", arcs(), ("Spark",), True)):
        for i in range(len(part.verts)):
            part.verts[i] = part.verts[i] + ORB
        part.normals = {i: n for i, n in part.normals.items()}
        objs.append(part.build(name, root, ORB, order=order, outward=outward))
    K.finish(root, objs, [dict(look=(0, 0, .45)), dict(yaw=-15, elev=18, look=(0, 0, .47), dist=2.45)],
             ao={"Core": dict(floor=.9, ground_z=None), "Shell": dict(floor=.8, distance=.12, ground_z=None),
                 "Face": dict(floor=.55, distance=.05, ground_z=None), "Wisps": dict(floor=.85, ground_z=None),
                 "Arcs": dict(floor=1.0, ground_z=None)})


if __name__ == "__main__":
    main()
