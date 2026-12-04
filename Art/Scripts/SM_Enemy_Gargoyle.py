"""Gargoyle (Art/Enemies/Concept/06_Gargoyle.jpg): a horned stone sentinel crouched on all fours.

FBX: SM_Enemy_Gargoyle (empty) -> Body (stone, horns, fangs, claws), Wing_L / Wing_R (pivot in the
shoulder blade; L/R as the player sees them, so Wing_L is on Blender +X. Modelled open: GargoyleEnemy
folds them back by turning round the vertical axis, 42 degrees while it sleeps as a statue), Eyes
(the amber glow on its own: the statue switches it off and leaves stone sockets).
"""
import os
import sys
from math import cos, sin, tau

import numpy as np

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import enemy_kit as K  # noqa: E402
from enemy_kit import Field, Part, V, bezier, place  # noqa: E402

PALETTE = {
    "Stone": ("#4B576A", .85),       # blue-grey carved stone
    "Slate": ("#323B4A", .8),        # claws, wing ribs, deep cracks
    "Bone":  ("#B4BAC2", .7),        # fangs
    "Maw":   ("#1E1B24", .95),       # inside of the snarl
    "Amber": ("#FFA23A", .4, {"emit": 1.0}),
}
HEAD = place((0, .225, .520), (14, 0, 0), 1.30)      # head frame: +Y snout, +Z crown
SHOULDER = V((.120, -.055, .560))                     # Wing_L pivot (Wing_R mirrored)
HANDS = [V((s * .210, .275, .038)) for s in (1, -1)]
FEET = [V((s * .250, -.010, .026)) for s in (1, -1)]


def body():
    m = Part(smooth=False)
    f = Field()
    f.ball((0, .070, .450), (.170, .135, .150), .0, (-30, 0, 0))     # deep chest
    f.ball((0, -.020, .520), (.155, .120, .090), .05)                # hunched back
    f.limb([(0, .020, .420), (0, -.090, .310)], [.125, .115], .05)   # waist
    f.ball((0, -.110, .270), (.135, .115, .100), .04)                # hips
    f.limb([(0, .070, .500), (0, .180, .520)], [.088, .068], .03)    # neck
    for s in (1, -1):
        f.ball((s * .190, .075, .510), (.105, .100, .095), .03)      # shoulders
        f.ball((s * .075, .155, .440), (.080, .055, .075), .03)      # chest plates
        f.limb([(s * .205, .100, .470), (s * .235, .165, .270)], [.085, .068], .03)
        f.limb([(s * .235, .165, .270), (s * .215, .235, .085)], [.074, .058], .02)
        f.ball(HANDS[0 if s > 0 else 1], (.072, .072, .040), .02)    # hand on the floor
        f.ball((s * .190, -.085, .235), (.115, .130, .120), .04)     # haunch
        f.limb([(s * .140, -.120, .280), (s * .255, .040, .200)], [.080, .062], .04)
        f.limb([(s * .255, .040, .200), (s * .235, -.120, .070)], [.056, .042], .02)
        f.limb([(s * .235, -.120, .070), FEET[0 if s > 0 else 1]], [.042, .044], .02)
        f.ball(FEET[0 if s > 0 else 1], (.046, .054, .028), .02)
    f.floor()

    def keep(P):
        low = (P[:, 2] < .12).astype(float)
        return .30 + .45 * low + .2 * (P[:, 1] > .1)
    m.sculpt(f, 600, "Stone", .0085, keep, symmetry=True)
    # talons: four on each hand, three on each hind foot
    for h in HANDS:
        s = 1 if h.x > 0 else -1
        for a in (-.75, -.25, .25, .75):
            b = h + V((.048 * a, .040, .006 - .006 * abs(a)))
            m.tube([b, b + V((.012 * a, .045, .004)), b + V((.018 * a, .075, -.030))], [.0135, .009], "Slate", 4,
                   cap=False)
    for ft in FEET:
        for a in (-.6, 0, .6):
            b = ft + V((.034 * a, .038, .002))
            m.tube([b, b + V((.010 * a, .032, .002)), b + V((.014 * a, .052, -.022))], [.012, .008], "Slate", 3,
                   cap=False)
    head(m)
    return m


def head(m):
    f = Field()
    f.ball((0, -.010, .025), (.104, .104, .088), .0)                    # skull
    f.ball((0, .100, -.030), (.074, .072, .052), .035)                  # muzzle
    f.ball((0, .150, -.004), (.036, .034, .026), .02)                   # nose
    f.ball((0, .080, -.092), (.080, .068, .042), .03)                   # heavy jaw
    f.limb([(-.088, .052, .052), (-.040, .090, .040), (0, .094, .024), (.040, .090, .040), (.088, .052, .052)],
           [.022, .030, .025, .030, .022], .02)                         # scowling brow
    for s in (1, -1):
        f.ball((s * .074, .056, -.012), (.044, .040, .040), .02)        # cheekbones
        f.ball((s * .044, .094, .010), .021, .008, cut=True)            # eye sockets
        f.ball((s * .016, .178, -.010), .010, .006, cut=True)           # nostrils
    mouth = [(x, .138 - 2.4 * x * x, -.064 + 1.4 * x * x) for x in (-.080, -.045, 0, .045, .080)]
    f.limb(mouth, [.008, .017, .019, .017, .008], .01, cut=True)
    with m.at(HEAD):
        m.sculpt(f, 320, lambda c, n: "Maw" if c.y > .06 and -.085 < c.z < -.045 and n.y > .1 and abs(c.x) < .08
                 and (c - V((c.x, .138 - 2.4 * c.x * c.x, -.064))).length < .03 else "Stone",
                 .0065, lambda P: .25 + .6 * (P[:, 1] > .05), symmetry=True)
        # snarl: fangs up and down, a row of small teeth between them
        for s in (1, -1):
            x = s * .058
            y, z = .138 - 2.4 * x * x, -.064 + 1.4 * x * x
            m.tube([(x, y, z + .016), (x + s * .002, y + .004, z - .026)], [.011], "Bone", 3, cap=False)
            m.tube([(s * .040, y + .014, z - .022), (s * .040, y + .018, z + .020)], [.010], "Bone", 3, cap=False)
            for x in (s * .012, s * .028):
                y = .138 - 2.4 * x * x
                m.tube([(x, y + .006, z + .012), (x, y + .008, z - .006)], [.0065], "Bone", 3, cap=False)
            # pointed ears swept back
            q = [V((s * .088, .036, .070)), V((s * .250, -.040, .118)), V((s * .094, -.020, -.016))]
            dish = [V((s * .102, .024, .050)), V((s * .212, -.028, .098)), V((s * .104, -.004, .006))]
            m.face_to(q, "Stone", V((s * .3, 1, .4)))
            m.face_to(q, "Stone", V((-s * .3, -1, -.4)))
            m.face_to([p + V((0, .004, 0)) for p in dish], "Slate", V((s * .3, 1, .4)))
            # ridged horns: out from the crown, up, the tips curling forward and in
            horn = bezier([V((s * .058, -.012, .070)), V((s * .118, -.030, .108)), V((s * .154, -.032, .165)),
                           V((s * .156, -.012, .222)), V((s * .128, .022, .262)), V((s * .092, .050, .278))], 5)
            m.tube(horn, [.044, .039, .032, .023, .013], "Stone", 5)


def eyes():
    m = Part(smooth=False)
    with m.at(HEAD):
        for s in (1, -1):
            c = V((s * .044, .110, .012))
            r = V((s, .10, .18)).normalized()
            u = V((-s * .30, 0, 1)).normalized()
            look = V((s * .25, 1, .05)).normalized()
            m.face_to([c - r * .023 - u * .005, c - r * .004 - u * .014, c + r * .023 - u * .002,
                       c + r * .016 + u * .010, c - r * .012 + u * .007], "Amber", look)
    return m


def wing(s):
    """Open stone bat wing, built round its pivot (0,0,0); s = +1 for Wing_L, -1 for Wing_R."""
    m = Part(smooth=False)

    def P(x, y, z):
        return V((s * x, y, z))
    elbow, wrist = P(.100, -.060, .170), P(.200, -.100, .360)
    tips = [P(.370, -.160, .330), P(.372, -.185, .100), P(.300, -.185, -.110), P(.170, -.150, -.210)]
    root = P(.040, -.070, -.150)
    hook = [wrist, wrist + P(.000, .020, .085), wrist + P(-.020, .075, .105), wrist + P(-.030, .118, .062)]
    # membrane: one panel between each pair of fingers, scalloped trailing edge, two faces
    edge = [wrist] + tips + [root]
    scal = [a.lerp(b, .5).lerp(wrist, .10) + V((0, -.012, 0)) for a, b in zip(edge[1:], edge[2:])]
    front = V((s * .25, 1, .15))
    panels = [[wrist, tips[0], P(.300, -.140, .390)]]
    for i in range(len(tips)):
        a, b, c = tips[i], scal[i], (tips + [root])[i + 1]
        panels += [[wrist, a, b], [wrist, b, c]]
    panels += [[wrist, root, P(0, 0, 0), elbow]]
    for q in panels:
        m.face_to(q, "Slate", front)
        m.face_to([p + V((0, -.010, 0)) for p in q], "Stone", -front)
    # the arm along the leading edge, a hooked thumb claw, finger ribs
    m.tube([P(0, -.005, 0), elbow, wrist + P(0, 0, .010)], [.046, .036, .030], "Stone", 5)
    m.tube(hook, [.030, .022, .012], "Stone", 4, cap=False)
    m.tube([wrist, P(.300, -.140, .390), tips[0]], [.026, .016], "Stone", 4, cap=False)
    for t in tips[1:]:
        mid = wrist.lerp(t, .5) + V((0, .010, 0))
        m.tube([wrist, mid, t], [.022, .013], "Stone", 4, cap=False)
    return m


def main():
    root = K.start("SM_Enemy_Gargoyle", PALETTE)
    objs = [body().build("Body", root, order=("Stone", "Slate", "Bone", "Maw"))]
    for name, s in (("Wing_L", 1), ("Wing_R", -1)):
        w = wing(s)
        pivot = V((s * SHOULDER.x, SHOULDER.y, SHOULDER.z))
        for i in range(len(w.verts)):
            w.verts[i] = w.verts[i] + pivot
        objs.append(w.build(name, root, pivot, order=("Stone", "Slate")))
    objs.append(eyes().build("Eyes", root, HEAD.translation, order=("Amber",)))
    wl, wr, ey = objs[1], objs[2], objs[3]

    def fold(glow):
        """GargoyleEnemy.ResetUnit: wings turned back 42 degrees round the vertical, eyes out."""
        def apply():
            wl.rotation_euler.z, wr.rotation_euler.z = np.radians(-42), np.radians(42)
            ey.hide_render = not glow
        return apply

    def pose(active):   # back to the open pose before the .blend is saved
        if not active:
            wl.rotation_euler.z = wr.rotation_euler.z = 0
            ey.hide_render = False
    # awake (game camera) | folded, as the concept shows it | asleep as a statue (game camera)
    K.finish(root, objs, [dict(look=(0, 0, .45)),
                          dict(yaw=-35, elev=20, look=(0, 0, .47), dist=2.55, before=fold(True)),
                          dict(look=(0, 0, .45), before=fold(False))],
             ao={"Eyes": dict(floor=1.0), "Wing_L": dict(ground_z=None, floor=.5),
                 "Wing_R": dict(ground_z=None, floor=.5)}, pose=pose)


if __name__ == "__main__":
    main()
