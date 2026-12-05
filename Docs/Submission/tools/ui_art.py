# Generates the stone-and-ember UI pieces of Gambit's Eye (no external art): a 9-slice stone frame whose rim and
# centre tile seamlessly, its ember-glow layer (animated in game), a stone button with pointed ends, the D20 emblem
# and the compass star. Pure Pillow; every texture is periodic where Unity tiles it.
# usage: python ui_art.py <out dir>   (the game reads Unity/Assets/_Project/Scripts/Story/Resources/GambitUi)
import math, os, random, sys
from PIL import Image, ImageDraw, ImageFilter, ImageChops

OUT = sys.argv[1]
random.seed(7)

SIZE, BORDER = 512, 72          # frame texture and its 9-slice border (px)
PERIOD = SIZE - 2 * BORDER      # 368: the tiled middle of every edge and the centre


def periodic_noise(period, blur, seed):
    rnd = random.Random(seed)
    tile = Image.new('L', (period, period))
    tile.putdata([rnd.randint(0, 255) for _ in range(period * period)])
    big = Image.new('L', (period * 3, period * 3))
    for i in range(3):
        for j in range(3):
            big.paste(tile, (i * period, j * period))
    big = big.filter(ImageFilter.GaussianBlur(blur))
    return big.crop((period, period, 2 * period, 2 * period))


def stone_field(size, offset, period, seed):
    """Layered periodic noise in 0..1, aligned so [offset, offset+period) is one period."""
    layers = [(periodic_noise(period, 1.2, seed), .25), (periodic_noise(period, 3.5, seed + 1), .45),
              (periodic_noise(period, 9, seed + 2), .30)]
    px = [l.load() for l, _ in layers]
    out = [[0.0] * size for _ in range(size)]
    for y in range(size):
        for x in range(size):
            u, v = (x - offset) % period, (y - offset) % period
            s = 0.0
            for (l, w), p in zip(layers, px):
                s += w * p[u, v] / 255.0
            out[y][x] = s
    # stretch contrast around the middle
    return [[min(1, max(0, (s - .5) * 2.4 + .5)) for s in row] for row in out]


def crack_mask(size, offset, period, count, seed, width=1):
    """Thin branching cracks drawn with wrap-around so the period region tiles."""
    rnd = random.Random(seed)
    m = Image.new('L', (period, period))
    d = ImageDraw.Draw(m)
    for _ in range(count):
        x, y = rnd.uniform(0, period), rnd.uniform(0, period)
        ang = rnd.uniform(0, math.tau)
        for step in range(rnd.randint(10, 22)):
            ang += rnd.uniform(-.7, .7)
            nx, ny = x + math.cos(ang) * 4.5, y + math.sin(ang) * 4.5
            for ox in (-period, 0, period):
                for oy in (-period, 0, period):
                    d.line((x + ox, y + oy, nx + ox, ny + oy), fill=255, width=width)
            x, y = nx % period, ny % period
            if rnd.random() < .12:   # branch
                bx, by, ba = x, y, ang + rnd.choice((-1, 1)) * rnd.uniform(.6, 1.2)
                for _ in range(rnd.randint(3, 7)):
                    ba += rnd.uniform(-.5, .5)
                    nbx, nby = bx + math.cos(ba) * 4, by + math.sin(ba) * 4
                    for ox in (-period, 0, period):
                        for oy in (-period, 0, period):
                            d.line((bx + ox, by + oy, nbx + ox, nby + oy), fill=200, width=1)
                    bx, by = nbx % period, nby % period
    big = Image.new('L', (size, size))
    for i in range(-1, size // period + 2):
        for j in range(-1, size // period + 2):
            big.paste(m, (offset + i * period, offset + j * period))
    return big


def rim_distance(x, y, size, chamfer=14):
    """Distance from the outer edge, with cut corners."""
    d = min(x, y, size - 1 - x, size - 1 - y)
    for cx, cy in ((0, 0), (size - 1, 0), (0, size - 1), (size - 1, size - 1)):
        dc = (abs(x - cx) + abs(y - cy) - chamfer) / math.sqrt(2)
        d = min(d, dc)
    return d


def lerp(a, b, t):
    return tuple(a[i] + (b[i] - a[i]) * t for i in range(len(a)))


def frame():
    stone = stone_field(SIZE, BORDER, PERIOD, 11)
    cracks = crack_mask(SIZE, BORDER, PERIOD, 5, 21)
    rim_cracks = crack_mask(SIZE, BORDER, PERIOD, 9, 33, width=2)
    crack_glow = cracks.filter(ImageFilter.GaussianBlur(2.2))
    rim_glow = rim_cracks.filter(ImageFilter.GaussianBlur(2.5))
    cp, cg, rp, rg = cracks.load(), crack_glow.load(), rim_cracks.load(), rim_glow.load()

    base = Image.new('RGBA', (SIZE, SIZE))
    glow = Image.new('RGBA', (SIZE, SIZE))
    bp, gp = base.load(), glow.load()
    RIM_OUT, RIM_IN, SEAM = 6, 44, 47
    for y in range(SIZE):
        for x in range(SIZE):
            d = rim_distance(x, y, SIZE)
            s = stone[y][x]
            ember = 0.0
            if d < 0:
                bp[x, y] = (0, 0, 0, 0)
                gp[x, y] = (0, 0, 0, 0)
                continue
            if d < RIM_OUT:                              # dark chipped outer lip
                c = lerp((14, 10, 9), (40, 32, 28), s)
                a = 255 if s > .18 or d > 2 else 0      # chipped edge
            elif d < RIM_IN:                             # raised rim, bevelled
                t = (d - RIM_OUT) / (RIM_IN - RIM_OUT)
                light = 1.25 - .75 * t if t < .25 else .95 - .35 * (t - .25)
                c = lerp((34, 27, 24), (82, 68, 58), s)
                c = tuple(v * light for v in c)
                crack = rp[x, y] / 255.0
                c = lerp(c, (20, 12, 8), crack * .8)
                ember = rg[x, y] / 255.0 * .9
                a = 255
            elif d < SEAM:                               # molten seam between rim and slab
                c = (255, 170, 70)
                ember = 1.0
                a = 255
            else:                                        # slab
                c = lerp((22, 16, 14), (48, 36, 30), s)
                crack = cp[x, y] / 255.0
                c = lerp(c, (12, 7, 5), crack * .7)
                ember = cg[x, y] / 255.0 * .55
                # warmth just inside the seam
                ember = max(ember, max(0.0, 1 - (d - SEAM) / 9.0) * .45)
                a = 246
            # bake a little glow into the base so it is never dead
            e = min(1.0, ember)
            hot = lerp((255, 96, 20), (255, 200, 110), e)
            c = lerp(c, hot, e * .35)
            bp[x, y] = (int(c[0]), int(c[1]), int(c[2]), a)
            gp[x, y] = (int(hot[0]), int(hot[1]), int(hot[2]), int(255 * e * .85))
    for img in (base, glow):
        dr = ImageDraw.Draw(img)
        for cx, cy in ((25, 25), (SIZE - 26, 25), (25, SIZE - 26), (SIZE - 26, SIZE - 26)):
            if img is base:
                dr.regular_polygon((cx, cy, 9), 4, rotation=45, fill=(70, 50, 38, 255), outline=(255, 170, 80, 255))
                dr.ellipse((cx - 3, cy - 3, cx + 3, cy + 3), fill=(255, 215, 150, 255))
            else:
                dr.ellipse((cx - 8, cy - 8, cx + 8, cy + 8), fill=(255, 150, 60, 150))
    glow = glow.filter(ImageFilter.GaussianBlur(.8))
    base.save(os.path.join(OUT, 'StoneFrame.png'))
    glow.save(os.path.join(OUT, 'StoneGlow.png'))


def button():
    W, H, B = 256, 96, 44   # pointed ends live in the 44 px side borders; the middle 168 px tiles horizontally
    period = W - 2 * B
    stone = stone_field(max(W, H), B, period, 51)
    img = Image.new('RGBA', (W, H))
    p = img.load()
    mid = H / 2
    for y in range(H):
        for x in range(W):
            # hexagon: distance to the pointed outline
            dx = min(x, W - 1 - x)
            edge_x = (abs(y - mid) / mid) * 30          # 30 px point depth
            d = min(dx - edge_x, y, H - 1 - y) if dx < 40 else min(y, H - 1 - y)
            if dx < 40:
                d = min(d, (dx - edge_x) * .9)
            if d < 0:
                p[x, y] = (0, 0, 0, 0); continue
            s = stone[y % len(stone)][x % len(stone)]
            if d < 3:
                c, a = (255, 150, 60), int(255 * min(1, d / 1.2))
            elif d < 6:
                c, a = lerp((255, 190, 100), (120, 60, 20), (d - 3) / 3), 255
            elif d < 9:
                c, a = lerp((70, 58, 50), (95, 80, 70), s), 255
            else:
                c = lerp((34, 24, 20), (58, 42, 34), s)
                c = lerp(c, (120, 50, 15), max(0, 1 - (d - 9) / 10) * .35)
                a = 250
            p[x, y] = (int(c[0]), int(c[1]), int(c[2]), a)
    img.save(os.path.join(OUT, 'StoneButton.png'))


def emblem():
    S = 192
    img = Image.new('RGBA', (S, S))
    c = S / 2
    R = S * .43
    hexa = [(c + R * math.cos(math.radians(90 + 60 * k)), c + R * math.sin(math.radians(90 + 60 * k))) for k in range(6)]
    glow = Image.new('RGBA', (S, S))
    gd = ImageDraw.Draw(glow)
    gd.polygon(hexa, outline=(255, 140, 40, 255), width=8)
    glow = glow.filter(ImageFilter.GaussianBlur(7))
    img = Image.alpha_composite(img, glow)
    d = ImageDraw.Draw(img)
    d.polygon(hexa, fill=(40, 30, 26, 255))
    stone = periodic_noise(64, 2, 77).resize((S, S))
    sp = stone.load()
    pp = img.load()
    for y in range(S):
        for x in range(S):
            r, g, b, a = pp[x, y]
            if a == 255 and (r, g, b) == (40, 30, 26):
                k = sp[x, y] / 255.0
                pp[x, y] = (int(36 + 30 * k), int(27 + 24 * k), int(23 + 20 * k), 255)
    # the icosahedron's front face and its spokes
    r2 = R * .55
    tri = [(c + r2 * math.cos(math.radians(-90 + 120 * k)), c + r2 * math.sin(math.radians(-90 + 120 * k))) for k in range(3)]
    for k in range(3):
        d.line((tri[k], tri[(k + 1) % 3]), fill=(230, 150, 70, 255), width=3)
    for k, v in enumerate(hexa):
        d.line((v, min(tri, key=lambda t: (t[0] - v[0]) ** 2 + (t[1] - v[1]) ** 2)), fill=(170, 100, 50, 255), width=2)
    d.polygon(hexa, outline=(255, 185, 95, 255), width=4)
    inner = [(c + (R - 7) * math.cos(math.radians(90 + 60 * k)), c + (R - 7) * math.sin(math.radians(90 + 60 * k))) for k in range(6)]
    d.polygon(inner, outline=(120, 70, 35, 255), width=2)
    img.save(os.path.join(OUT, 'D20Emblem.png'))


def star():
    S = 128
    c = S / 2
    pts = []
    for k in range(16):
        r = S * (.46 if k % 4 == 0 else .2 if k % 2 == 0 else .14)
        a = math.radians(-90 + 22.5 * k)
        pts.append((c + r * math.cos(a), c + r * math.sin(a)))
    glow = Image.new('RGBA', (S, S))
    ImageDraw.Draw(glow).polygon(pts, fill=(255, 130, 30, 255))
    glow = glow.filter(ImageFilter.GaussianBlur(8))
    img = Image.alpha_composite(Image.new('RGBA', (S, S)), glow)
    d = ImageDraw.Draw(img)
    d.ellipse((c - S * .3, c - S * .3, c + S * .3, c + S * .3), outline=(150, 85, 40, 255), width=3)
    d.polygon(pts, fill=(255, 196, 110, 255), outline=(255, 235, 180, 255))
    d.ellipse((c - 5, c - 5, c + 5, c + 5), fill=(255, 250, 225, 255))
    img.save(os.path.join(OUT, 'StarOrnament.png'))


def shadow():
    S = 128
    img = Image.new('RGBA', (S, S // 2))
    ImageDraw.Draw(img).ellipse((10, 10, S - 10, S // 2 - 10), fill=(0, 0, 0, 200))
    img.filter(ImageFilter.GaussianBlur(8)).save(os.path.join(OUT, 'SoftShadow.png'))


os.makedirs(OUT, exist_ok=True)
frame(); button(); emblem(); star(); shadow()
print('ok', OUT)
