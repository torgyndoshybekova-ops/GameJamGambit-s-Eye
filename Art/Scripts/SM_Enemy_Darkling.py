"""Darkling (Art/Enemies/Concept/05_Darkling.jpg): a small hooded stalker of rags and shadow.

FBX: SM_Enemy_Darkling (empty) -> Body (rags, the black void in the hood, the masked jaw, pale
clawed hands with glowing veins), Eyes (the two white eyes: their own object and role, so the
death flash / hiding can switch them), Dagger (pivot in the fist, the player's right side).
"""
import os
import sys
from math import cos, pi, sin, tau

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import enemy_kit as K  # noqa: E402
from enemy_kit import Field, Part, V, bezier, place  # noqa: E402

PALETTE = {
    "Hood":   ("#4A433C", .85),      # warm grey-brown hood, cloak and scarf
    "Cloth":  ("#2F2D33", .9),       # tunic, sleeves, mask
    "Shadow": ("#0A0A0E", 1.0),      # the void, boots, trousers
    "Bone":   ("#8794A3", .5),       # pale grey skin
    "Ice":    ("#E8F4FF", .4, {"emit": 1.0}),   # eyes and veins
    "Steel":  ("#3A404C", .28, {"metal": .6}),
}
HAND = V((-.190, .175, .345))        # dagger hand (screen right)
CLAW = V((.235, .165, .330))


def ring(c, rx, ry, n, z=None, phase=0.0):
    return [V((c[0] + rx * cos(tau * i / n + phase), c[1] + ry * sin(tau * i / n + phase), c[2] if z is None else z(i)))
            for i in range(n)]


def body():
    m = Part()

    def shards(top, tips, role, both=True):
        for i in range(len(tips)):
            a, b, t = V(top[i]), V(top[(i + 1) % len(top)]), V(tips[i])
            q = [a, b, b.lerp(t, .55), t, a.lerp(t, .5)]
            n = (b - a).cross(t - a)
            mid = (a + b + t) / 3
            out = V((mid.x, mid.y + .02, 0))
            m.face_to(q, role, out if out.length > 1e-4 else n)
            if both:
                m.face_to(q, role, -out if out.length > 1e-4 else -n)

    # legs: dark trousers and soft boots
    legs = Field()
    for s in (1, -1):
        legs.limb([(s * .065, -.01, .36), (s * .090, .02, .20), (s * .085, .00, .10)], [.050, .042, .040], .03, .02)
        legs.limb([(s * .085, .00, .13), (s * .088, .02, .04), (s * .092, .105, .028)], [.046, .044, .034], .02)
    legs.floor()
    m.sculpt(legs, 120, lambda c, n: "Shadow", .01)
    # long tunic with a sash
    tun = Field()
    tun.limb([(0, -.005, .565), (0, .0, .43), (0, .005, .22)], [.112, .118, .158], .05)
    tun.ball((0, .0, .405), (.128, .110, .045), .02)
    tun.floor(.17)
    m.sculpt(tun, 150, lambda c, n: "Hood" if abs(c.z - .405) < .03 else "Cloth", .01)
    hem = ring((0, .005, 0), .156, .150, 10, lambda i: .180)
    tips = [V((.20 * cos(a), .005 + .19 * sin(a), .085 + .045 * (i % 2) + .03 * (i % 3 == 0)))
            for i, a in enumerate([tau * (i + .5) / 10 for i in range(10)])]
    shards(hem, tips, "Cloth")
    # cloak hanging off the shoulders, torn at the bottom
    cols = 7
    grid = []
    for r, (z, depth, half) in enumerate(((.565, -.050, .150), (.420, -.115, .185), (.250, -.155, .205), (.110, -.170, .215))):
        row = []
        for c in range(cols):
            t = c / (cols - 1)
            a = pi * (.05 + .90 * t)
            x = -half * cos(a)
            y = depth + .085 * sin(a) * (1 - r / 4) - .03 * sin(a)
            zz = z - (.035 * (c % 2) + .02 * ((c * 7) % 3)) * (r == 3)
            row.append(V((x, y - .07 * sin(a) * (r > 0), zz)))
        grid.append(row)
    m.sheet(grid, "Hood", thick=.008)
    # ragged ends of the cloak (both sides)
    bottom = grid[-1]
    tips = [(bottom[i] + bottom[i + 1]) / 2 + V((0, -.02, -.06 - .03 * (i % 2))) for i in range(cols - 1)]
    for i, t in enumerate(tips):
        q = [bottom[i], bottom[i + 1], t]
        m.face_to(q, "Hood", V((0, -1, 0)))
        m.face_to(q, "Hood", V((0, 1, 0)))
    # layered scarf round the neck, ending in torn flaps on the chest
    sc = Field()
    for z, rx, ry, k in ((.585, .125, .115, 0), (.535, .150, .140, 1)):
        for i in range(7):
            a = tau * i / 7 + .3 * k
            sc.ball((rx * cos(a), .005 + ry * sin(a) + .02 * sin(a), z - .03 * sin(a) * k), (.06, .06, .035), .03)
    sc.ball((0, .10, .515), (.12, .05, .06), .03)
    m.sculpt(sc, 170, "Hood", .01)
    flap = [V((-.10, .115, .520)), V((-.03, .145, .500)), V((.05, .140, .505)), V((.11, .110, .525))]
    shards(flap, [V((-.075, .150, .420)), V((.005, .165, .395)), V((.085, .140, .425))], "Hood")
    # sleeves and pale forearms with claws
    for s, elbow, wrist in ((1, V((.215, .030, .420)), CLAW + V((-.008, -.030, .030))), (-1, V((-.215, .050, .425)), HAND)):
        sl = Field()
        sl.limb([(s * .120, -.005, .555), elbow, elbow.lerp(wrist, .35)], [.050, .045, .058], .03, .015)
        m.sculpt(sl, 70, "Cloth", .01)
        end = elbow.lerp(wrist, .35)
        d = (wrist - elbow).normalized()
        u = d.orthogonal().normalized()
        w = d.cross(u)
        cuff = [end + (u * cos(a) + w * sin(a)) * .056 for a in [tau * i / 5 for i in range(5)]]
        shards(cuff, [end + d * (.035 + .02 * (i % 2)) + (u * cos(a) + w * sin(a)) * .066
                      for i, a in enumerate([tau * (i + .5) / 5 for i in range(5)])], "Cloth", both=False)
        sk = Field()
        sk.limb([elbow.lerp(wrist, .3), wrist], [.030, .026], .02)
        if s > 0:
            sk.ball(CLAW, (.034, .030, .036), .02)
        else:
            sk.ball(HAND, (.036, .032, .033), .02)
        m.sculpt(sk, 60, "Bone", .007)
        # glowing veins up the forearm
        a, b = elbow.lerp(wrist, .45), wrist
        side = d.cross(V((0, 1, 0))).normalized() if s > 0 else d.cross(V((1, 0, 0))).normalized()
        out = side.cross(d).normalized()
        if out.dot(V((0, 1, .4))) < 0:
            out = -out
        vein = [a.lerp(b, t) + out * .028 + side * .010 * sin(t * 9) for t in (0, .3, .6, .9)]
        m.ribbon(vein, [.0015, .0040, .0040, .001], side, "Ice", double=True)
        m.ribbon([a.lerp(b, .4) + out * .028, a.lerp(b, .7) + out * .027 + side * .018,
                  a.lerp(b, .95) + out * .025 + side * .026], [.0035, .003, .0008], side, "Ice", double=True)
    # hooked claws of the free hand (screen left)
    for i, a in enumerate((-.9, -.3, .3, .9)):
        base = CLAW + V((.010 + .012 * a, .024, -.006 - .010 * abs(a)))
        m.tube([base, base + V((.008 * a, .016, -.030)), base + V((.010 * a, .006, -.060)), base + V((.010 * a, -.010, -.072))],
               [.010, .008, .005], "Bone", 4, cap=False)
    m.tube([CLAW + V((-.026, .02, .0)), CLAW + V((-.034, .045, -.025)), CLAW + V((-.026, .040, -.045))], [.010, .006], "Bone", 4,
           cap=False)
    # fingers round the dagger grip
    for i in range(3):
        p = HAND + V((-.012 + i * .002, .020, .016 - i * .016))
        m.tube([p, p + V((.025, .006, 0))], [.010], "Bone", 4)
    head(m)
    return m


def head(m):
    hood = Field()
    hood.ball((0, .060, .685), (.158, .160, .152), 0)
    hood.limb([(0, .00, .770), (0, -.080, .815), (0, -.130, .800)], [.090, .040, .012], .06)   # drooping point
    hood.ball((0, .010, .600), (.190, .140, .065), .05)                     # falls on the shoulders
    hood.ball((0, .200, .650), (.098, .110, .120), .02, cut=True)           # the opening
    hood.limb([(0, .200, .700), (0, .190, .790)], [.050, .010], .02, cut=True)   # its peaked top
    m.sculpt(hood, 240, "Hood", .009, lambda P: .3 + .5 * (P[:, 1] > .1), symmetry=True)
    void = Field()
    void.ball((0, .070, .655), (.112, .108, .118), 0)
    m.sculpt(void, 40, "Shadow", .012, shade=False)
    # mask over the jaw
    mask = Field()
    mask.ball((0, .118, .605), (.092, .080, .048), 0)
    mask.ball((0, .17, .660), (.12, .06, .040), .01, cut=True)
    m.sculpt(mask, 60, "Cloth", .008)


def eyes():
    m = Part(smooth=False)
    for s in (1, -1):
        c = V((s * .042, .182, .680))
        r = V((s, -.10, .34)).normalized()
        u = V((s * .30, .05, 1)).normalized()
        f = V((s * .25, 1, .15)).normalized()
        m.face_to([c - r * .032 + u * .002, c - u * .013, c + r * .028 - u * .004, c + r * .006 + u * .011], "Ice", f)
    return m


def dagger():
    m = Part(smooth=False)
    h = HAND
    m.tube([h + V((.035, 0, .005)), h + V((.010, 0, .0)), h + V((-.030, 0, -.004))], [.011, .012, .015], "Shadow", 5)
    m.tube([h + V((-.032, -.022, -.004)), h + V((-.032, .0, -.004)), h + V((-.032, .022, -.004))], [.006, .014, .006], "Steel", 4)
    spine = bezier([h + V((-.035, 0, -.004)), h + V((-.11, .012, -.030)), h + V((-.19, .020, -.042)),
                    h + V((-.255, .018, -.020)), h + V((-.300, .010, .028))], 6)
    rows = []
    for i, p in enumerate(spine):
        t = i / (len(spine) - 1)
        w = .032 * (1 - t) ** .6 + .001
        rows.append([p + V((0, 0, w)), p + V((0, .006 * (1 - t), 0)), p + V((0, 0, -w * .5)), p + V((0, -.006 * (1 - t), 0))])
    m.sheet(rows, "Steel", closed=True)
    return m


def main():
    root = K.start("SM_Enemy_Darkling", PALETTE)
    objs = [body().build("Body", root, order=("Hood", "Cloth", "Shadow", "Bone", "Ice")),
            eyes().build("Eyes", root, order=("Ice",)),
            dagger().build("Dagger", root, HAND, order=("Shadow", "Steel"))]
    K.finish(root, objs, [dict(look=(0, 0, .43)), dict(yaw=-22, elev=20, look=(0, 0, .44), dist=2.4)],
             ao={"Eyes": dict(floor=1.0), "Body": dict(distance=.10)})


if __name__ == "__main__":
    main()
