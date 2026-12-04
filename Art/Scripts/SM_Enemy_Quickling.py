"""Quickling (Art/Enemies/Concept/02_Quickling.jpg): a lean hooded fey caught mid-sprint.

FBX: SM_Enemy_Quickling (empty) -> Body, Dagger_L, Dagger_R (pivot in the fist; L/R as the player
sees them), Wake (pivot on the floor centre: QuicklingEnemy stretches it backwards).
"""
import os
import sys
from math import cos, pi, sin, tau

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import enemy_kit as K  # noqa: E402
from enemy_kit import Field, Part, V, bezier, place  # noqa: E402

PALETTE = {
    "Velvet": ("#37366A", .62),
    "Pale":   ("#BAC6D6", .45),
    "Silver": ("#C9D3E0", .26, {"metal": .35}),
    "Ink":    ("#15121F", .9),
    "Wake":   ("#3FE0E4", .6, {"emit": .70, "alpha": .62}),
    "Glint":  ("#45E6E2", .4, {"emit": .80}),          # eyes, belt gem
    "Iris":   ("#FFD45A", .4, {"emit": .85}),
    "Maw":    ("#B98A97", .6),                          # inner ear
}
HAND_L, HAND_R = V((.350, -.105, .500)), V((-.200, .245, .425))   # screen left / right


def body():
    m = Part()
    skin = Field()
    # standing leg (screen left) and the knee thrown forward
    skin.limb([(.055, -.105, .40), (.112, -.045, .235), (.135, -.205, .085)], [.062, .040, .024], .03, .012)
    skin.limb([(.135, -.215, .060), (.150, -.160, .032), (.165, -.090, .016)], [.026, .027, .019], .02)
    skin.limb([(-.055, -.085, .40), (-.165, .130, .315), (-.115, -.105, .225)], [.064, .043, .023], .03, .012)
    skin.limb([(-.115, -.115, .215), (-.108, -.165, .170), (-.105, -.180, .110)], [.025, .025, .015], .02)
    # arms: one thrown back, one forward
    skin.limb([(.095, .00, .598), (.232, -.070, .592), HAND_L], [.041, .031, .026], .02, .012)
    skin.limb([(-.095, .045, .585), (-.232, .090, .470), HAND_R], [.041, .031, .026], .02, .012)
    for h, rot in ((HAND_L, (0, 35, -15)), (HAND_R, (20, 0, 40))):
        skin.ball(h, (.037, .033, .034), .015, rot)
    skin.floor()                     # the standing toe is planted flat on the cell

    def skin_role(c, n):
        return "Velvet" if c.z > .318 + .02 * sin(c.x * 90) and abs(c.x) < .16 and c.z < .5 else "Pale"
    first = m.sculpt(skin, 380, skin_role, .0085, lambda P: .35 + .3 * (P[:, 2] < .1))
    for i in range(first, len(m.verts)):          # the standing toe rests on the cell
        if m.verts[i].z < .006:
            m.verts[i] = V((m.verts[i].x, m.verts[i].y, 0.0))

    cloth = Field()
    cloth.limb([(0, -.095, .395), (0, -.055, .470), (0, .015, .590)], [.098, .078, .100], .04)
    cloth.ball((0, .030, .600), (.135, .085, .060), .04, (-20, 0, 0))
    cloth.limb([(0, .05, .62), (0, .10, .68)], [.070, .055], .03)
    m.sculpt(cloth, 120, "Velvet", .010)

    def shards(ring, tips, role="Velvet", both=True):
        """Torn cloth: one pointed flap per ring segment."""
        n = len(tips)
        for i in range(n):
            a, b = V(ring[i]), V(ring[(i + 1) % len(ring)])
            t = V(tips[i])
            q = [m.vert(a), m.vert(b), m.vert(b.lerp(t, .62)), m.vert(t), m.vert(a.lerp(t, .45))]
            m.face(q[::-1], role)
            if both:
                m.face([m.vert(m.verts[k]) for k in q], role)

    # skirt of torn points streaming back
    ring = [V((.108 * cos(a), -.085 + .112 * sin(a), .415 + .035 * sin(a))) for a in [tau * i / 9 for i in range(9)]]
    tips = []
    for i in range(9):
        a = tau * (i + .5) / 9
        back = max(0, -sin(a))
        tips.append(V((.185 * cos(a), -.115 + .150 * sin(a) - .13 * back, .270 + (.055 if i % 2 else 0) + .03 * back)))
    shards(ring, tips)
    # short torn sleeves and the mantle of the hood
    for s, c, out in ((1, V((.118, -.005, .600)), V((.95, -.28, -.05))), (-1, V((-.118, .050, .582)), V((-.85, .22, -.50)))):
        out.normalize()
        u = out.cross(V((0, 0, 1))).normalized()
        w = u.cross(out)
        r = [c + (u * cos(a) + w * sin(a)) * .052 for a in [tau * i / 6 for i in range(6)]]
        t = [c + out * (.068 + .020 * (i % 2)) + (u * cos(a) + w * sin(a)) * .064 for i, a in
             enumerate([tau * (i + .5) / 6 for i in range(6)])]
        shards(r, t if s > 0 else t, both=False)
        # silver pauldron edge
        m.ribbon([c + out * .012 + (u * cos(a) + w * sin(a)) * .0585 for a in (.35, 1.2, 1.95, 2.8)],
                 [.004, .016, .016, .004], out, "Silver")
    ring = [V((.092 * cos(a), .070 + .080 * sin(a), .668 - .022 * sin(a))) for a in [tau * i / 8 for i in range(8)]]
    tips = [V((.150 * cos(a), .055 + .135 * sin(a), .575 - .028 * (i % 2) - .02 * sin(a)))
            for i, a in enumerate([tau * (i + .5) / 8 for i in range(8)])]
    shards(ring, tips, both=False)

    # belt with a pointed buckle and gem, silver hip hems, chest line
    n = 10
    for lo, hi, role in ((0, .030, "Silver"),):
        rows = []
        for z, r in ((lo, .100), (hi, .094)):
            rows.append([V((r * cos(a) * 1.02, -.078 + .105 * sin(a) + z * .35, .412 + .033 * sin(a) + z))
                         for a in [tau * i / n for i in range(n)]])
        m.sheet(rows, role, closed=True)
    c = V((0, .040, .455))
    d = [c + V((0, .012, .034)), c + V((.040, 0, .004)), c + V((0, .006, -.038)), c + V((-.040, 0, .004))]
    m.face([m.vert(p) for p in d], "Silver")
    g = [c + (p - c) * .52 + V((0, .008, 0)) for p in d]
    m.face([m.vert(p) for p in g], "Glint")
    for s in (1, -1):
        hip = [V((s * .070, .040, .395)), V((s * .118, -.005, .355)), V((s * .158, -.080, .325)), V((s * .168, -.150, .340))]
        m.ribbon(hip, [.005, .013, .013, .003], (0, .3, 1) if s < 0 else (0, -.3, -1), "Silver")

    # bracers: dark wraps with silver rims
    for a, b in ((V((.232, -.070, .592)), HAND_L), (V((-.232, .090, .470)), HAND_R)):
        p = [a.lerp(b, t) for t in (.18, .30, .72)]
        m.tube(p, [.041, .038, .034], "Velvet", 6, cap=True)
        m.tube([a.lerp(b, .12), a.lerp(b, .26)], [.044, .045], "Silver", 6)
    head(m)
    return m


def head(m):
    with m.at(place((-.015, .155, .775), (21, 0, -4), 1.06)):
        hood = Field()
        hood.ball((0, -.020, .012), (.150, .150, .158), .0)
        hood.limb([(0, -.060, .115), (0, -.135, .165)], [.070, .016], .05)          # peak
        hood.limb([(0, .055, .085), (0, .120, .118)], [.085, .040], .05)            # brow of the hood
        hood.ball((0, -.04, -.11), (.11, .10, .09), .05)
        hood.ball((0, .130, -.030), (.098, .120, .128), .015, cut=True)
        m.sculpt(hood, 190, "Velvet", .0085, lambda P: .25 + .4 * (P[:, 1] > .02), symmetry=True)
        face = Field()
        face.ball((0, .010, .002), (.082, .080, .098), 0)
        face.limb([(0, .048, -.050), (0, .070, -.100)], [.046, .020], .03)          # pointed chin
        face.limb([(0, .098, .018), (0, .122, -.030)], [.010, .014], .012)
        for s in (1, -1):
            face.ball((s * .055, .062, -.026), (.028, .026, .022), .02)
            face.limb([(s * .012, .099, .026), (s * .066, .078, .058)], [.011, .009], .010)
        m.sculpt(face, 130, "Pale", .006, lambda P: .9 * (P[:, 1] > .04), symmetry=True)
        # silver brim: pointed arch with a crest on the forehead
        arch = [(-.052, .066, -.150), (-.098, .088, -.085), (-.112, .098, .005), (-.090, .116, .078), (-.034, .134, .112),
                (0, .140, .134), (.034, .134, .112), (.090, .116, .078), (.112, .098, .005), (.098, .088, -.085),
                (.052, .066, -.150)]
        mid = V((0, .10, -.02))
        inner = [m.vert(V(p).lerp(mid, .10) + V((0, .006, 0))) for p in arch]
        grow = [1.06, 1.07, 1.07, 1.10, 1.07, 1.26, 1.07, 1.10, 1.07, 1.07, 1.06]
        outer = [m.vert(mid + (V(p) - mid) * g + V((0, -.004, 0))) for p, g in zip(arch, grow)]
        for i in range(len(arch) - 1):
            m.face((inner[i], outer[i], outer[i + 1], inner[i + 1]), "Silver")
        for s in (1, -1):
            def face_(q, role):
                m.face([m.vert(p) for p in (q if s > 0 else q[::-1])], role)
            # long ears through slits in the hood
            rt, rf, rb, tip = V((s * .132, .010, .058)), V((s * .120, .040, .000)), V((s * .120, -.040, -.002)), V((s * .268, -.085, .262))
            bulge = V((s * .222, .010, .112))
            face_([rf, bulge, rt], "Pale")
            face_([bulge, tip, rt], "Pale")
            face_([rt, tip, rb], "Pale")
            face_([rb, tip, bulge], "Pale")
            face_([rb, bulge, rf], "Pale")
            o = V((-s * .004, .010, .004))
            m.face_to([rf.lerp(rt, .30) + o, bulge.lerp(rt, .18) + o, tip.lerp(rt, .40) + o, rt.lerp(rf, .12) + o], "Maw",
                      (0, 1, .3))
            # slanted glowing eyes in dark lids
            e = V((s * .043, .0985, .016))
            r, u = V((s * .95, -.36, .30)).normalized(), V((-s * .12, .10, 1)).normalized()
            f = V((s * .30, 1, 0)).normalized()

            def almond(w, h, off, role):
                m.face_to([e - r * w * 1.05 - u * h * .35 + f * (off - .002), e - u * h + f * off,
                           e + r * w + u * h * .25 + f * (off - .006), e + u * h * .80 + f * off], role, f)
            almond(.034, .021, .004, "Ink")
            almond(.026, .0145, .007, "Glint")
            almond(.011, .011, .010, "Iris")
        # crooked smirk
        pts = [V((.040, .094, -.046)), V((.022, .106, -.060)), V((-.004, .112, -.064)), V((-.030, .102, -.054)), V((-.050, .084, -.034))]
        m.ribbon([p + V((0, .004, 0)) for p in pts], [.001, .0042, .0052, .0045, .001], (0, 0, -1), "Ink")


def dagger(hand, aim, edge):
    """Curved, notched fey knife; aim: blade direction, edge: where the curve bends to."""
    m = Part(smooth=False)
    aim, edge = V(aim).normalized(), V(edge)
    edge = (edge - aim * edge.dot(aim)).normalized()
    side = aim.cross(edge)
    with m.flat(False):
        m.tube([hand - aim * .088, hand - aim * .070, hand + aim * .050], [.011, .017, .013], "Ink", 5)
        m.tube([hand - aim * .104, hand - aim * .080], [.010, .019], "Silver", 4)
    g = hand + aim * .055
    m.tube([g - edge * .048 + aim * .020, g, g + edge * .048 + aim * .016], [.006, .014, .006], "Silver", 4)
    rows = []
    for t, bend, w in ((0, 0, .020), (.22, -.006, .019), (.30, -.004, .027), (.62, .016, .024), (1, .066, 0)):
        p = g + aim * (.215 * t) + edge * bend
        if w:
            rows.append([p - edge * w, p + side * .0075, p + edge * w, p - side * .0075])
        else:
            rows.append([p] * 4)
    m.sheet(rows, "Silver", closed=True)
    return m


def wake():
    """Four curling ribbons of wind torn off the back and the arms."""
    m = Part()
    for pts, w, side in (
            ([(.10, -.10, .52), (.22, -.22, .47), (.30, -.34, .50), (.40, -.42, .60), (.47, -.48, .62)], .036, (.2, -.1, 1)),
            ([(.06, -.14, .42), (.17, -.28, .35), (.28, -.37, .36), (.38, -.43, .44), (.45, -.49, .43)], .046, (.25, -.2, 1)),
            ([(-.08, -.10, .56), (-.19, -.24, .53), (-.26, -.35, .58), (-.36, -.43, .68), (-.43, -.49, .70)], .034, (-.2, -.1, 1)),
            ([(-.05, -.16, .38), (-.17, -.30, .30), (-.28, -.38, .33), (-.38, -.45, .40), (-.46, -.49, .37)], .038, (-.25, -.2, 1))):
        n = 6
        m.ribbon(bezier(pts, n), [w * sin(pi * min(1, (i + .6) / (n + .6)) ** .8) if 0 < i < n else 0 for i in range(n + 1)],
                 side, "Wake", double=True)
    return m


def main():
    root = K.start("SM_Enemy_Quickling", PALETTE)
    dl = dagger(HAND_L, (.28, -.05, 1), (-.9, .05, .3))
    dr = dagger(HAND_R, (-.55, .62, -.55), (-.45, .30, .85))
    objs = [body().build("Body", root, order=("Velvet", "Pale", "Silver", "Ink", "Glint")),
            dl.build("Dagger_L", root, HAND_L), dr.build("Dagger_R", root, HAND_R),
            wake().build("Wake", root, order=("Wake",))]
    K.finish(root, objs, [dict(look=(0, 0, .42)), dict(yaw=33, elev=18, look=(0, 0, .47), dist=2.4)],
             ao={"Body": dict(distance=.09, strength=1.1), "Wake": dict(ground_z=None, floor=.9), "Dagger_L": dict(floor=.7), "Dagger_R": dict(floor=.7)})


if __name__ == "__main__":
    main()
