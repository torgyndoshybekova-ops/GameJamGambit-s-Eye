# UI textures for Gambit's Eye, made from code only (no photos, no third-party art). Companion of gen_gambit_paint.py.
#   UiFrame.png  128x128 RGBA, 9-slice border 22: bronze bevelled rim, corner studs and an inner shadow over a
#                transparent centre. Laid over dark panels and buttons so they read as carved, framed slabs.
#   UiGrain.png  256x256 RGBA, tileable: faint light scratches, chips and dark pits. Tiled over dark panels.
#   UiPlate.png  128x128 RGB, 9-slice border 24: light brushed metal with a raised bevel, an engraved inner line
#                and corner rivets. Multiplied by the colour of gold / ice / violet buttons, bars and badges.
# usage: python gen_gambit_ui.py <output folder>
import math, os, random, sys
from PIL import Image, ImageDraw, ImageFilter

OUT = sys.argv[1]
os.makedirs(OUT, exist_ok=True)

BRONZE_LIGHT = (232, 196, 120)
BRONZE_MID = (168, 124, 62)
BRONZE_DARK = (74, 50, 24)


def lerp(a, b, t):
    return tuple(int(round(a[i] + (b[i] - a[i]) * t)) for i in range(len(a)))


def tile_noise(size, cells, seed):
    """Seamless smooth value noise: a random grid tiled 3x3, upscaled, centre crop."""
    r = random.Random(seed)
    grid = Image.new('L', (cells, cells))
    grid.putdata([r.randint(0, 255) for _ in range(cells * cells)])
    big = Image.new('L', (cells * 3, cells * 3))
    for i in range(3):
        for j in range(3):
            big.paste(grid, (i * cells, j * cells))
    big = big.resize((size * 3, size * 3), Image.BICUBIC)
    return big.crop((size, size, size * 2, size * 2))


def frame(size=128, border=22):
    img = Image.new('RGBA', (size, size), (0, 0, 0, 0))
    px = img.load()
    rim = 6  # outer bevel width
    for y in range(size):
        for x in range(size):
            d = min(x, y, size - 1 - x, size - 1 - y)  # distance to the nearest edge
            if d == 0:
                px[x, y] = (12, 8, 4, 235)  # dark outer line
            elif d <= rim:
                # Lit from the top left: top/left faces bright, bottom/right faces dark
                lit = (x == d or y == d) and not (size - 1 - x == d or size - 1 - y == d)
                t = (d - 1) / (rim - 1)
                ridge = 1 - abs(t - .45) * 1.6  # brightest a little inside the rim
                base = lerp(BRONZE_MID, BRONZE_LIGHT, max(0, ridge)) if lit else lerp(BRONZE_DARK, BRONZE_MID, max(0, ridge) * .7)
                px[x, y] = base + (255,)
            elif d == rim + 1:
                px[x, y] = (20, 13, 6, 200)  # dark inner line
            elif d < border + 6:
                # Inner shadow fading into the slab
                a = int(120 * (1 - (d - rim - 2) / (border + 4 - rim)) ** 2)
                px[x, y] = (0, 0, 0, max(0, a))
    draw = ImageDraw.Draw(img)
    # Corner studs: small bronze diamonds sitting on the rim
    for cx, cy in ((10, 10), (size - 11, 10), (10, size - 11), (size - 11, size - 11)):
        r = 5
        draw.polygon([(cx, cy - r), (cx + r, cy), (cx, cy + r), (cx - r, cy)], fill=BRONZE_DARK + (255,))
        r = 3
        draw.polygon([(cx, cy - r), (cx + r, cy), (cx, cy + r), (cx - r, cy)], fill=BRONZE_LIGHT + (255,))
        img.putpixel((cx - 1, cy - 1), (255, 240, 200, 255))
    return img


def grain(size=256):
    rnd = random.Random(2412)
    mottle = tile_noise(size, 8, 77)
    fine = tile_noise(size, 64, 91)
    img = Image.new('RGBA', (size, size), (0, 0, 0, 0))
    px = img.load()
    m, f = mottle.load(), fine.load()
    for y in range(size):
        for x in range(size):
            v = (m[x, y] - 128) * .3 + (f[x, y] - 128) * .7  # -128..128, mostly fine grain
            if v > 0:
                px[x, y] = (236, 222, 196, int(min(255, v * .26)))   # pale dust on the high spots
            else:
                px[x, y] = (0, 0, 0, int(min(255, -v * .34)))       # soot in the low spots
    draw = ImageDraw.Draw(img)

    def wrapped_line(points, fill, width):
        for dx in (-size, 0, size):
            for dy in (-size, 0, size):
                draw.line([(x + dx, y + dy) for x, y in points], fill=fill, width=width)

    for _ in range(46):  # scratches
        x, y = rnd.uniform(0, size), rnd.uniform(0, size)
        a, length = rnd.uniform(0, math.pi), rnd.uniform(8, 34)
        pts = [(x, y)]
        for _ in range(3):
            a += rnd.uniform(-.25, .25)
            x, y = x + math.cos(a) * length / 3, y + math.sin(a) * length / 3
            pts.append((x, y))
        wrapped_line(pts, (240, 230, 210, rnd.randint(22, 48)), 1)
    for _ in range(140):  # pits
        x, y = rnd.randrange(size), rnd.randrange(size)
        r = rnd.choice((1, 1, 1, 2))
        for dx in (-size, 0, size):
            for dy in (-size, 0, size):
                draw.ellipse((x + dx - r, y + dy - r, x + dx + r, y + dy + r), fill=(0, 0, 0, rnd.randint(50, 110)))
    return img


def plate(size=128, border=24):
    rnd = random.Random(515)
    img = Image.new('RGB', (size, size))
    px = img.load()
    streak = [rnd.uniform(-1, 1) for _ in range(size)]
    streak = [sum(streak[(y + k) % size] for k in range(-2, 3)) / 5 for y in range(size)]  # soft horizontal brushing
    for y in range(size):
        for x in range(size):
            d = min(x, y, size - 1 - x, size - 1 - y)
            v = .86 + streak[y] * .05 + rnd.uniform(-.025, .025)
            if d == 0:
                v = .28
            elif d <= 4:
                lit = (x == d or y == d) and not (size - 1 - x == d or size - 1 - y == d)
                v = 1.0 if lit else .52
            elif d == 9:
                v = .58  # engraved line
            elif d == 10:
                v = 1.0  # its lit lower lip
            v = max(0., min(1., v))
            c = int(v * 255)
            px[x, y] = (c, int(c * .985), int(c * .955))
    draw = ImageDraw.Draw(img)
    for cx, cy in ((15, 15), (size - 16, 15), (15, size - 16), (size - 16, size - 16)):
        draw.ellipse((cx - 3, cy - 3, cx + 3, cy + 3), fill=(120, 116, 110))
        draw.ellipse((cx - 2, cy - 2, cx + 1, cy + 1), fill=(255, 252, 244))
    return img.filter(ImageFilter.SMOOTH)


frame().save(os.path.join(OUT, 'UiFrame.png'))
grain().save(os.path.join(OUT, 'UiGrain.png'))
plate().save(os.path.join(OUT, 'UiPlate.png'))
print('UiFrame.png UiGrain.png UiPlate.png ->', OUT)
