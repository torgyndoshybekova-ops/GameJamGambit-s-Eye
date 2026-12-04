# UI textures for Gambit's Eye in a Skyrim-like menu style, made from code only (no photos, no third-party art).
# Companion of gen_gambit_paint.py.
#   UiSmoke.png  256x256 RGB: dark-smoke card: soft clouds, brighter middle, edges falling off (vignette).
#                Multiplied by the panel colour, stretched over the whole panel.
#   UiFrame.png  128x128 RGBA, 9-slice border 24: thin double line in pale silver with angular corner knots and
#                a soft inner shadow over a transparent centre. White, so the panel's border colour can tint it.
#   UiGrain.png  256x256 RGBA, tileable: very faint dust, scratches and soot over the smoke.
#   UiSheen.png  64x64 RGB: vertical sheen (lit top edge, darker bottom) for light accent fills and badges.
#   UiEmber.png  64x128 RGBA: the Eye's fire from below: ember orange rising from the bottom edge, a thin cold
#                frost line along the top. Stretched over dark panels so every card shares one warm/cold light.
# usage: python gen_gambit_ui.py <output folder>
import math, os, random, sys
from PIL import Image, ImageDraw, ImageFilter

OUT = sys.argv[1]
os.makedirs(OUT, exist_ok=True)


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


def smoke(size=256):
    clouds = tile_noise(size, 4, 11).load()
    wisps = tile_noise(size, 12, 23).load()
    img = Image.new('RGB', (size, size))
    px = img.load()
    for y in range(size):
        for x in range(size):
            u, v = x / (size - 1) * 2 - 1, y / (size - 1) * 2 - 1
            vignette = 1 - .42 * min(1, (abs(u) ** 3 + abs(v) ** 3))      # squarish falloff to the edges
            top = .04 * (1 - (y / size))                                   # a little lighter towards the top
            c = vignette + top + (clouds[x, y] - 128) / 128 * .07 + (wisps[x, y] - 128) / 128 * .03
            c = max(0., min(1., c))
            px[x, y] = (int(c * 255), int(c * 252), int(c * 246))
    return img


def frame(size=128, border=24):
    img = Image.new('RGBA', (size, size), (0, 0, 0, 0))
    px = img.load()
    for y in range(size):
        for x in range(size):
            d = min(x, y, size - 1 - x, size - 1 - y)
            if d < border:
                a = int(80 * (1 - d / border) ** 2)  # inner shadow towards the rim
                px[x, y] = (0, 0, 0, a)
    draw = ImageDraw.Draw(img)
    line = (236, 230, 214, 235)
    faint = (236, 230, 214, 110)
    o, i = 3, 7  # outer and inner line insets
    draw.rectangle((o, o, size - 1 - o, size - 1 - o), outline=line, width=1)
    draw.rectangle((i, i, size - 1 - i, size - 1 - i), outline=faint, width=1)
    # Angular corner knots: a short heavy bracket hugging the corner and a small diamond on the inner line
    for sx, sy in ((1, 1), (-1, 1), (1, -1), (-1, -1)):
        cx = o if sx > 0 else size - 1 - o
        cy = o if sy > 0 else size - 1 - o
        draw.line([(cx, cy), (cx + sx * 14, cy)], fill=line, width=3)
        draw.line([(cx, cy), (cx, cy + sy * 14)], fill=line, width=3)
        dx, dy = cx + sx * (i - o + 4), cy + sy * (i - o + 4)
        r = 3
        draw.polygon([(dx, dy - r), (dx + r, dy), (dx, dy + r), (dx - r, dy)], fill=line)
        # a cut notch so the bracket reads as a carved Nordic corner, not a plain box
        draw.line([(cx + sx * 16, cy + sy * 2), (cx + sx * 20, cy + sy * 2)], fill=faint, width=1)
        draw.line([(cx + sx * 2, cy + sy * 16), (cx + sx * 2, cy + sy * 20)], fill=faint, width=1)
    return img


def grain(size=256):
    rnd = random.Random(2412)
    fine = tile_noise(size, 64, 91).load()
    img = Image.new('RGBA', (size, size), (0, 0, 0, 0))
    px = img.load()
    for y in range(size):
        for x in range(size):
            v = fine[x, y] - 128
            px[x, y] = (232, 226, 210, int(v * .16)) if v > 0 else (0, 0, 0, int(-v * .22))
    draw = ImageDraw.Draw(img)
    for _ in range(30):  # hairline scratches, wrapped so the tile stays seamless
        x, y = rnd.uniform(0, size), rnd.uniform(0, size)
        a, length = rnd.uniform(0, math.pi), rnd.uniform(10, 30)
        pts = [(x, y), (x + math.cos(a) * length, y + math.sin(a) * length)]
        for ox in (-size, 0, size):
            for oy in (-size, 0, size):
                draw.line([(p[0] + ox, p[1] + oy) for p in pts], fill=(240, 234, 220, rnd.randint(14, 30)), width=1)
    return img


def sheen(size=64):
    img = Image.new('RGB', (size, size))
    px = img.load()
    for y in range(size):
        t = y / (size - 1)
        c = 1.0 if y == 0 else .97 - .22 * t  # lit top edge, darker towards the bottom
        for x in range(size):
            px[x, y] = (int(c * 255),) * 3
    return img


def ember(w=64, h=128):
    img = Image.new('RGBA', (w, h), (0, 0, 0, 0))
    px = img.load()
    for y in range(h):
        t = y / (h - 1)                      # 0 top, 1 bottom
        for x in range(w):
            u = x / (w - 1) * 2 - 1
            side = 1 - .35 * abs(u) ** 2      # strongest in the middle of the panel
            warm = max(0., (t - .6) / .4) ** 2 * side
            cold = max(0., 1 - t / .1) ** 2 * (1 - .5 * abs(u) ** 2)
            if warm >= cold:
                # deep red at the very bottom, orange above it
                k = max(0., (t - .9) / .1)
                r, g, b = 255, int(130 - 45 * k), int(44 - 18 * k)
                px[x, y] = (r, g, b, int(255 * min(1., warm) * .7))
            else:
                px[x, y] = (150, 200, 230, int(255 * cold * .45))
    return img


smoke().filter(ImageFilter.GaussianBlur(1)).save(os.path.join(OUT, 'UiSmoke.png'))
frame().save(os.path.join(OUT, 'UiFrame.png'))
grain().save(os.path.join(OUT, 'UiGrain.png'))
sheen().save(os.path.join(OUT, 'UiSheen.png'))
ember().filter(ImageFilter.GaussianBlur(1.5)).save(os.path.join(OUT, 'UiEmber.png'))
print('UiSmoke.png UiFrame.png UiGrain.png UiSheen.png UiEmber.png ->', OUT)
