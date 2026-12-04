"""Magmin (Art/Enemies/Concept/03_Magmin.jpg): a squat magma elemental of basalt plates.

FBX: SM_Enemy_Magmin (empty) -> Body (plates M_Coal over glowing seams M_Lava, eyes M_Flare),
Flame_1..Flame_6 (pivot at the base of each tongue of fire), Embers (floor cracks, pivot on the
floor centre: MagminEnemy scales them out to telegraph the blast), Burst (death blast, hidden).
"""
import os
import sys
from math import cos, pi, sin, tau

import numpy as np

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import enemy_kit as K  # noqa: E402
from enemy_kit import Field, Part, V, place  # noqa: E402

PALETTE = {
    "Lava":  ("#FF8420", .5, {"emit": .80}),
    "Coal":  ("#2C2A33", .55),
    "Flare": ("#FFC33A", .5, {"emit": 1.0}),
}
EYES = [V((s * .090, .214, .655)) for s in (1, -1)]
MOUTH = V((0, .246, .515))
# flame tongues: base, size, lean (concept: two on the crown, both shoulders, both fists)
FLAMES = [(V((-.120, .03, .735)), .21, -.30), (V((.110, .08, .730)), .20, .25), (V((-.305, .01, .655)), .18, -.40),
          (V((.300, .05, .640)), .16, .45), (V((-.395, .10, .400)), .17, -.35), (V((.400, .11, .395)), .17, .40)]


def clay():
    f = Field()
    f.ball((0, .0, .505), (.265, .245, .245), .0)                    # head and chest in one boulder
    f.ball((0, .02, .300), (.190, .170, .130), .07)                  # belly
    f.ball((0, .150, .705), (.170, .085, .056), .03)                 # heavy brow
    f.ball((0, .150, .460), (.180, .110, .095), .04)                 # jaw
    for s in (1, -1):
        f.ball((s * .235, -.01, .610), (.115, .120, .105), .05)      # shoulders
        f.limb([(s * .260, .0, .560), (s * .355, .045, .400)], [.090, .090], .04)
        f.limb([(s * .355, .045, .400), (s * .370, .140, .300)], [.098, .104], .03)
        f.ball((s * .375, .175, .270), (.098, .100, .090), .03)      # fist
        f.limb([(s * .115, .0, .270), (s * .150, .030, .110)], [.105, .095], .05)
        f.ball((s * .150, .070, .055), (.110, .135, .060), .04)      # foot
        f.ball(EYES[0 if s > 0 else 1] + V((0, .022, 0)), (.050, .040, .030), .02, (0, 0, -s * 15), cut=True)
    f.ball(MOUTH + V((0, .036, 0)), (.122, .060, .044), .02, cut=True)
    f.floor()
    return f


def body():
    m = Part(smooth=False)
    f = clay()

    def bare(P):
        eye = np.min([np.linalg.norm((P - np.array(e)) / [.046, .06, .030], axis=-1) for e in EYES], 0) < 1
        mouth = np.linalg.norm((P - np.array(MOUTH)) / [.105, .08, .036], axis=-1) < 1
        return eye | mouth

    def role(c):
        return "Flare" if min((c - e).length for e in EYES) < .055 else None

    def keep(P):
        return .35 + .5 * (P[:, 1] > .1) * (P[:, 2] > .33)
    m.plates(f, 118, bare=bare, bare_role=role, keep=keep, seed=3, inset=(.035, .075), lift=(.008, .020))
    for s, e in zip((1, -1), EYES):
        # angry slanted eyes, burning under the brow
        c = e + V((0, .014, 0))
        q = [V((s * .052, -.008, .014)), V((-s * .036, .004, .030)), V((-s * .046, .002, -.008)), V((s * .012, -.002, -.022))]
        m.face_to([c + p for p in q], "Lava", (0, 1, .3))
        m.face_to([c + p * .55 + V((-s * .004, .004, .002)) for p in q], "Flare", (0, 1, .3))
    # the grin's molten glow
    pts = [MOUTH + V((x, .030 - 2.6 * x * x, .010 + 1.6 * x * x + (-.026 if k % 2 else .018))) for k, x in
           enumerate((-.105, -.085, -.050, -.030, 0, .030, .050, .085, .105))]
    top = pts[0::2]
    low = [pts[0]] + pts[1::2] + [pts[-1]]
    m.face_to(top + low[::-1][1:-1], "Lava", (0, 1, 0))
    # stone teeth in the glowing grin
    for i in range(-3, 4):
        x = i * .030
        t = MOUTH + V((x, .040 - 2.6 * x * x, .026 + 1.6 * x * x))
        m.tube([t, t + V((0, .004, -.030 + abs(i) * .003))], [.012], "Coal", 3, cap=False)
    for i in (-2, -1, 1, 2):
        x = i * .038
        t = MOUTH + V((x, .036 - 2.6 * x * x, -.014 + 1.6 * x * x))
        m.tube([t, t + V((0, .004, .024))], [.011], "Coal", 3, cap=False)
    # black claws: four on each fist, three on each foot
    for s in (1, -1):
        for i, a in enumerate((-.75, -.25, .25, .75)):
            r = V((s * .375, .175, .270)) + V((s * .02 + .06 * a * s, .085, -.045 + .03 * abs(a)))
            m.tube([r, r + V((.012 * a * s, .040, -.055))], [.017], "Coal", 4, cap=False)
        for a in (-.6, 0, .6):
            r = V((s * .150 + .07 * a, .175, .030))
            m.tube([r, r + V((.02 * a, .055, -.025))], [.020], "Coal", 4, cap=False)
    return m


def flame(size, lean):
    """Flat tongue of fire with a curling tip, both faces, turned toward the game camera."""
    m = Part(smooth=False)
    out = [(0, 0), (.26, .06), (.34, .24), (.24, .44), (.30, .64), (.16, .86), (.24, 1.0), (.04, .86), (.02, .66),
           (-.12, .56), (-.20, .70), (-.28, .46), (-.20, .28), (-.30, .12)]
    core = [(0, .04), (.16, .12), (.17, .30), (.07, .46), (-.09, .38), (-.14, .18)]
    face = V((0, .63, .78))                       # the 51-degree camera looks back along this
    up = V((0, -.78, .63))
    right = up.cross(face)

    def pt(x, y, dz):
        y2 = y
        x2 = x + lean * y * y * .8
        return (right * x2 + up * y2) * size + face * dz
    for poly, role, dz in ((out, "Lava", 0), (core, "Flare", .004)):
        for side in (1, -1):
            q = [pt(x, y, dz * side) for x, y in poly]
            c = sum(q, V()) / len(q)
            ids = [m.vert(p) for p in q]
            ci = m.vert(c)
            for i in range(len(ids)):
                tri = [ids[i], ids[(i + 1) % len(ids)], ci]
                A, B, C = (m.verts[k] for k in tri)
                m.face(tri if (B - A).cross(C - A).dot(face * side) > 0 else tri[::-1], role)
    return m


def embers():
    m = Part(smooth=False)
    for k in range(7):
        a = tau * k / 7 + .3
        pts = []
        for j, d in enumerate((.20, .29, .37, .45)):
            b = a + .16 * sin(j * 2.1 + k)
            pts.append(V((d * cos(b), d * sin(b), .003)))
        side = [V((-sin(a), cos(a), 0))] * 4
        m.ribbon(pts, [.014, .010, .007, 0], side, "Lava")
    return m


def burst():
    m = Part(smooth=False)
    peak = m.vert((0, 0, .15))
    skirt = [m.vert((.40 * w * cos(a), .40 * w * sin(a), .015)) for a, w in
             zip([tau * i / 12 for i in range(12)], [1, .72, .92, .66, .88, .70] * 2)]
    for i in range(12):
        m.face((skirt[i], skirt[(i + 1) % 12], peak), "Lava")
    for k in range(8):
        a = tau * k / 8
        m.tube([(.18 * cos(a), .18 * sin(a), .02), (.40 * cos(a), .40 * sin(a), .20)], [.034], "Flare", 4)
    return m


def main():
    root = K.start("SM_Enemy_Magmin", PALETTE)
    objs = [body().build("Body", root, order=("Lava", "Coal", "Flare"))]
    for i, (base, size, lean) in enumerate(FLAMES):
        fl = flame(size, lean)
        for j in range(len(fl.verts)):
            fl.verts[j] = fl.verts[j] + base
        objs.append(fl.build("Flame_%d" % (i + 1), root, base, order=("Lava", "Flare")))
    objs.append(embers().build("Embers", root, order=("Lava",)))
    bu = burst().build("Burst", root, order=("Lava", "Flare"))
    objs.append(bu)
    ao = {o.name: dict(floor=.85, ground_z=None) for o in objs if o.name != "Body"}

    def pose(active):
        bu.hide_render = active
    K.finish(root, objs, [dict(look=(0, 0, .40)), dict(yaw=30, elev=24, look=(0, 0, .40), dist=2.5)], ao=ao, pose=pose)


if __name__ == "__main__":
    main()
