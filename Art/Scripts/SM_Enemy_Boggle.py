"""Boggle (Art/Enemies/Concept/01_Boggle.jpg): an oily goblin crouching over its puddle.

FBX: SM_Enemy_Boggle (empty) -> Body, Pool (flat, pivot on the floor centre), Portal (pivot at
the swirl's centre; BoggleEnemy spins it round its own axis, normal tilted 0.65 rad up).
"""
import os
import sys
from math import cos, pi, sin, tau

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import enemy_kit as K  # noqa: E402
from enemy_kit import Field, Part, V, place  # noqa: E402

PALETTE = {
    "Slate": ("#5D6A76", .22),                  # oiled slate skin
    "Maw":   ("#A4586A", .45),                  # inner ear
    "Iris":  ("#FFB52C", .25, {"emit": .75}),
    "Ink":   ("#100C18", .95),
    "Bone":  ("#E9DDBD", .4),
    "Oil":   ("#0B0A10", .06),
    "Glue":  ("#A9641C", .08),
    "Wake":  ("#35D8F2", .6, {"emit": .95}),
    "Rift":  ("#6A3DF0", .6, {"emit": .95}),
}
PORTAL = V((.35, -.12, .60))


def body():
    m = Part()
    f = Field()
    # hunched back, ribs, round belly, hips
    f.limb([(0, -.215, .395), (0, -.235, .50), (0, -.16, .625), (0, -.02, .665)], [.083, .092, .112, .068], .05)
    f.ball((0, -.095, .555), (.112, .115, .095), .05, (-25, 0, 0))
    f.ball((0, -.085, .425), (.112, .130, .102), .030)
    f.ball((0, .046, .415), .009, .008, cut=True)
    f.limb([(0, -.03, .655), (0, .07, .70)], [.058, .05], .03)
    for s in (1, -1):
        for i in range(3):
            f.limb([(s * .03, .005 - i * .012, .575 - i * .038), (s * .112, -.07 - i * .01, .60 - i * .04)],
                   [.011, .009], .012)
        f.ball((s * .135, -.035, .635), (.052, .055, .05), .03)
        # long arm down to the puddle
        f.limb([(s * .140, -.03, .63), (s * .232, .065, .40)], [.044, .029], .03)
        f.limb([(s * .232, .065, .40), (s * .205, .255, .115)], [.034, .031], .018)
        f.ball((s * .20, .285, .085), (.044, .05, .036), .02, (-40, 0, 0))
        f.ball((s * .07, -.22, .39), (.07, .08, .075), .04)
    for i in range(5):
        t = i / 4
        f.ball((0, -.312 + .05 * t + .10 * t * t, .47 + .21 * t - .02 * t * t), .020, .02)
    # concept: one knee wide and forward, the other leg under the body
    for s, knee, ankle in ((1, (.185, -.02, .265), (.168, -.185, .07)), (-1, (-.235, .0, .285), (-.195, -.17, .07))):
        f.limb([(s * .075, -.215, .385), knee], [.064, .042], .035)
        f.limb([knee, ankle], [.040, .028], .018)
        f.limb([ankle, (ankle[0] + s * .012, ankle[1] + .11, .030)], [.032, .030], .02)

    def keep(P):
        import numpy as np
        hands = np.exp(-((P[:, 2] - .07) / .07) ** 2) * (P[:, 1] > .18)
        return .30 + .5 * hands + .25 * (P[:, 2] < .5) * (np.abs(P[:, 0]) > .13)
    m.sculpt(f, 630, "Slate", .009, keep)
    for s in (1, -1):
        for i, (a, l) in enumerate(((-.55, .085), (.0, .10), (.5, .09))):
            x, y = s * .20, .30
            d = V((s * sin(a), cos(a), 0))
            m.tube([V((x, y, .085)) + d * .022, V((x, y, .072)) + d * l * .72, V((x, y, .010)) + d * l],
                   [.0185, .017], "Slate", 4, cap=False)
        m.tube([(s * .172, .27, .075), (s * .135, .30, .05), (s * .135, .325, .012)], [.018, .015], "Slate", 4, cap=False)
    for s, x, y in ((1, .180, -.075), (-1, -.207, -.06)):
        for a in (-.42, .02, .45):
            m.tube([(x + a * .05, y - .01, .030), (x + a * .10, y + .058 - abs(a) * .03, .020)], [.021, .015], "Slate", 4, cap=True)
    head(m)
    return m


def head(m):
    f = Field()
    f.ball((0, -.008, .035), (.146, .158, .140), .0)
    f.ball((0, .062, -.070), (.104, .098, .070), .05)              # jaw
    f.ball((0, .125, -.122), (.046, .036, .028), .03)              # chin
    for s in (1, -1):
        f.limb([(s * .018, .166, .040), (s * .080, .146, .082), (s * .130, .090, .070)], [.020, .022, .013], .016)
        f.ball((s * .092, .104, -.038), (.044, .046, .034), .022)   # cheekbone
        f.ball((s * .066, .150, .022), .041, .010, cut=True)        # socket
    f.limb([(0, .150, .040), (0, .214, -.010), (0, .248, -.050), (0, .238, -.076)], [.021, .030, .023, .010], .016)
    for s in (1, -1):
        f.ball((s * .024, .186, -.032), .017, .012)                 # nostrils
    m_y = lambda x: .163 - 5.2 * x * x                              # the grin's curve
    m_z = lambda x: -.094 + 5.6 * x * x
    f.limb([(x, m_y(x) + .004, m_z(x)) for x in (-.098, -.06, 0, .06, .098)], [.006, .015, .018, .015, .006], .008,
           cut=True)
    with m.at(place((0, .150, .735), (19, 0, 0), 1.10)):
        m.sculpt(f, 380, "Slate", .0075, lambda P: .25 + .6 * (P[:, 1] > .08), symmetry=True)
        for s in (1, -1):
            def face(q, role):
                m.face(q if s < 0 else q[::-1], role)
            # big leaf-shaped ear: pink dish in front, slate back
            rim = [m.vert(p) for p in ((s * .128, .016, .062), (s * .175, -.004, .118), (s * .255, -.040, .152),
                                       (s * .345, -.090, .172), (s * .265, -.055, .060), (s * .195, -.020, .002),
                                       (s * .132, .010, -.030))]
            rear = m.vert((s * .195, -.085, .066))
            for i in range(6):
                face((rim[i], rim[i + 1], rear), "Slate")
            c = V((s * .185, -.038, .060))
            inn = [m.vert(m.verts[i].lerp(c, .24) + V((0, .002, 0))) for i in rim]
            mid = m.vert(c)
            for i in range(6):
                face((rim[i + 1], rim[i], inn[i], inn[i + 1]), "Slate")
                face((inn[i + 1], inn[i], mid), "Maw")
            # glowing eye with a vertical slit
            e = V((s * .066, .140, .019))
            look = V((s * .20, 1, .10)).normalized()
            m.dome(e, .0385, "Iris", 9, 2, look, .52)
            p = e + look * .0415
            r = V((1, -s * .20, 0)).normalized()
            up = look.cross(r) * (1 if look.cross(r).z > 0 else -1)
            q = [m.vert(p + up * .029 - look * .0095), m.vert(p + r * .0085), m.vert(p - up * .029 - look * .0095),
                 m.vert(p - r * .0085)]
            m.face((q[0], q[1], q[3]), "Ink")
            m.face((q[1], q[2], q[3]), "Ink")
        # grin: a dark gap and two rows of small sharp teeth
        n = 12
        P, hgt = [], []
        for i in range(n + 1):
            t = 2 * i / n - 1
            x = .094 * t
            P.append(V((x, m_y(x) + .0015, m_z(x))))
            hgt.append(.0205 * (1 - t ** 4) + .001)
        up = V((0, 0, 1))
        for i in range(0, n, 2):
            m.face([m.vert(P[i + 2] - up * hgt[i + 2]), m.vert(P[i] - up * hgt[i]), m.vert(P[i] + up * hgt[i]),
                    m.vert(P[i + 2] + up * hgt[i + 2])], "Ink")
        o = V((0, .004, 0))
        for i in range(n):
            mid, h = (P[i] + P[i + 1]) / 2 + o * 2, (hgt[i] + hgt[i + 1]) / 2
            m.face([m.vert(P[i] + up * hgt[i] + o), m.vert(P[i + 1] + up * hgt[i + 1] + o), m.vert(mid - up * h * .35)], "Bone")
            if 0 < i < n - 1:
                m.face([m.vert(P[i + 1] - up * hgt[i + 1] + o), m.vert(P[i] - up * hgt[i] + o), m.vert(mid + up * h * .30)], "Bone")


def pool():
    """Black oil under the hands that thickens into amber glue on one side."""
    m = Part()

    def blob(outline, inset, top, role, centre):
        rim = [m.vert((x, y, 0)) for x, y in outline]
        c = V((*centre, 0))
        shelf = [m.vert(V((x, y, 0)).lerp(c, inset) + V((0, 0, top))) for x, y in outline]
        mid = m.vert(c + V((0, 0, top * .75)))
        n = len(rim)
        for i in range(n):
            j = (i + 1) % n
            m.face((rim[i], rim[j], shelf[j], shelf[i]), role)
            m.face((shelf[i], shelf[j], mid), role)
    oil = [(.335, .225), (.300, .300), (.315, .365), (.245, .400), (.160, .365), (.080, .385), (.0, .360), (-.090, .370),
           (-.200, .335), (-.290, .315), (-.315, .235), (-.255, .165), (-.150, .180), (-.060, .120), (.060, .135),
           (.150, .095), (.255, .130)]
    glue = [(.030, .345), (.020, .415), (-.050, .445), (-.110, .490), (-.200, .478), (-.250, .430), (-.350, .435),
            (-.395, .370), (-.350, .300), (-.270, .290), (-.170, .270), (-.060, .280)]
    blob(oil, .13, .012, "Oil", (.02, .255))
    blob(glue, .16, .018, "Glue", (-.16, .375))
    blob([(.40 + .032 * cos(tau * i / 6), .33 + .026 * sin(tau * i / 6)) for i in range(6)], .3, .010, "Oil", (.40, .33))
    return m


def portal():
    """Vortex of eight bent blades round a dark eye."""
    m = Part()
    with m.at(place(rot=(37.24, 0, 0))):
        for k in range(8):
            a0, w = tau * k / 8, tau / 8
            rows = []
            for r0, turn, f0, f1 in ((.044, 0, 0, 1.0), (.074, .62, .0, 1.0), (.104, 1.15, .06, .78), (.138, 1.75, .45, .45)):
                row = []
                for e in ((f0, f1) if f1 > f0 else (f0,)):
                    a = a0 + turn + w * e
                    row.append(m.vert((r0 * cos(a), .16 * r0 - .016 + .006 * (e > .5), 1.12 * r0 * sin(a))))
                rows.append(row)
            for j, (A, B) in enumerate(zip(rows, rows[1:])):      # turquoise heart, violet fringe
                m.face(A + B[::-1], "Wake" if j == 0 or (j == 1 and k % 2 == 0) else "Rift")
        ring = [m.vert((.050 * cos(tau * i / 8), -.016, .056 * sin(tau * i / 8))) for i in range(8)]
        m.face(ring[::-1], "Ink")
    return m


def main():
    root = K.start("SM_Enemy_Boggle", PALETTE)
    p = portal()
    for i in range(len(p.verts)):
        p.verts[i] = p.verts[i] + PORTAL
    objs = [body().build("Body", root, order=("Slate", "Maw", "Iris", "Ink", "Bone")),
            pool().build("Pool", root, order=("Oil",)),
            p.build("Portal", root, PORTAL, order=("Wake", "Rift"))]
    K.finish(root, objs, [dict(), dict(yaw=33, elev=22, look=(.03, 0, .41), dist=2.4)],
             ao={"Portal": dict(floor=.9), "Pool": dict(ground_z=None, floor=.8)})


if __name__ == "__main__":
    main()
