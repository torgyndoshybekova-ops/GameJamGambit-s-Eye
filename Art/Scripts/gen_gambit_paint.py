# Painted textures for Gambit's Eye, made from code only (no photos, no third-party art):
#   StonePaint.png  512x512 tileable hand-painted stone: brush strokes, chips, cracks, moss. Mean ~0.5,
#                   so shaders multiply albedo by 2*tex without changing the overall brightness.
#   PanelStone.png  256x256 light mottled stone for UI panels (multiplied by the panel colour), edges darkened.
# usage: python gen_gambit_paint.py <output folder>
import math, os, random, sys
from PIL import Image, ImageChops, ImageDraw, ImageFilter, ImageOps

OUT = sys.argv[1]
rnd = random.Random(1666)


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


def fbm(size, seed, octaves=((4, .45), (8, .25), (16, .15), (32, .1), (64, .05))):
    acc = Image.new('L', (size, size), 0)
    total = 0.
    for k, (cells, weight) in enumerate(octaves):
        layer = tile_noise(size, cells, seed + k * 31)
        total += weight
        acc = Image.blend(acc, layer, weight / total)
    return ImageOps.autocontrast(acc, cutoff=1)


def wrapped(draw_fn, size):
    """Calls draw_fn(dx, dy) for the 9 offsets so strokes crossing an edge reappear on the other side."""
    for dx in (-size, 0, size):
        for dy in (-size, 0, size):
            draw_fn(dx, dy)


def strokes(size, count, seed, length=(10, 40), width=(3, 9), light=(150, 255), dark=(0, 110)):
    """Short painted dabs, light and dark, on a mid-grey layer."""
    r = random.Random(seed)
    layer = Image.new('L', (size, size), 128)
    d = ImageDraw.Draw(layer)
    for _ in range(count):
        x, y = r.uniform(0, size), r.uniform(0, size)
        a = r.gauss(-.5, .5)  # most strokes lean the same way, like one painter's hand
        n = r.uniform(*length)
        w = int(r.uniform(*width))
        v = r.randint(*light) if r.random() < .55 else r.randint(*dark)
        x2, y2 = x + math.cos(a) * n, y + math.sin(a) * n
        wrapped(lambda dx, dy: d.line([(x + dx, y + dy), (x2 + dx, y2 + dy)], fill=v, width=w), size)
    return layer.filter(ImageFilter.GaussianBlur(1.2))


def cracks(size, count, seed):
    r = random.Random(seed)
    dark = Image.new('L', (size, size), 0)
    lit = Image.new('L', (size, size), 0)
    dd, dl = ImageDraw.Draw(dark), ImageDraw.Draw(lit)
    for _ in range(count):
        x, y = r.uniform(0, size), r.uniform(0, size)
        a = r.uniform(0, math.tau)
        pts = [(x, y)]
        for _ in range(r.randint(5, 14)):
            a += r.gauss(0, .55)
            x += math.cos(a) * r.uniform(5, 14)
            y += math.sin(a) * r.uniform(5, 14)
            pts.append((x, y))
            if r.random() < .15:  # a short branch
                b = a + r.choice((-1, 1)) * r.uniform(.6, 1.2)
                bx, by = x + math.cos(b) * 12, y + math.sin(b) * 12
                wrapped(lambda dx, dy: dd.line([(x + dx, y + dy), (bx + dx, by + dy)], fill=200, width=1), size)
        wrapped(lambda dx, dy: dd.line([(px + dx, py + dy) for px, py in pts], fill=255, width=2), size)
        wrapped(lambda dx, dy: dl.line([(px + dx + 1, py + dy + 1) for px, py in pts], fill=160, width=1), size)
    return dark.filter(ImageFilter.GaussianBlur(.6)), lit.filter(ImageFilter.GaussianBlur(.8))


def pits(size, count, seed):
    r = random.Random(seed)
    layer = Image.new('L', (size, size), 0)
    d = ImageDraw.Draw(layer)
    for _ in range(count):
        x, y = r.uniform(0, size), r.uniform(0, size)
        s = r.uniform(.8, 3.2)
        v = r.randint(120, 255)
        wrapped(lambda dx, dy: d.ellipse([x + dx - s, y + dy - s, x + dx + s, y + dy + s], fill=v), size)
    return layer.filter(ImageFilter.GaussianBlur(.7))


def colorize(gray, stops):
    """Gradient map: list of (value 0..255, (r, g, b))."""
    lut = []
    for c in range(3):
        for v in range(256):
            for (v0, c0), (v1, c1) in zip(stops, stops[1:]):
                if v0 <= v <= v1:
                    t = (v - v0) / max(1, v1 - v0)
                    lut.append(int(c0[c] + (c1[c] - c0[c]) * t))
                    break
    return Image.merge('RGB', [gray] * 3).point(lut)


def stone(size=512):
    base = fbm(size, 11, ((3, .5), (6, .25), (12, .15), (24, .07), (48, .03)))
    paint = strokes(size, 700, 21, length=(18, 60), width=(7, 18), light=(150, 220), dark=(40, 110))
    fine = strokes(size, 500, 23, length=(6, 16), width=(2, 4), light=(150, 210), dark=(50, 105))
    tone = Image.blend(base, paint, .42)
    tone = Image.blend(tone, fine, .14).filter(ImageFilter.GaussianBlur(.6))
    tone = ImageOps.autocontrast(tone, cutoff=.5)
    color = colorize(tone, [(0, (70, 76, 84)), (100, (104, 108, 112)), (180, (136, 134, 128)), (255, (168, 160, 146))])
    # Moss and damp in the low spots, as on old dungeon stone.
    moss_mask = ImageOps.autocontrast(fbm(size, 41, ((3, .6), (6, .3), (12, .1))))
    moss_mask = moss_mask.point(lambda v: max(0, (v - 178) * 3)).filter(ImageFilter.GaussianBlur(2))
    moss = Image.new('RGB', (size, size), (78, 92, 52))
    color = Image.composite(Image.blend(color, moss, .32), color, moss_mask)
    # Pits and cracks: dark ink with a light lip, like painted detail.
    p = pits(size, 160, 31)
    color = ImageChops.subtract(color, Image.merge('RGB', [p.point(lambda v: v * .18)] * 3))
    dark, lit = cracks(size, 9, 51)
    color = ImageChops.subtract(color, Image.merge('RGB', [dark.filter(ImageFilter.GaussianBlur(.6)).point(lambda v: v * .38)] * 3))
    color = ImageChops.add(color, Image.merge('RGB', [lit.point(lambda v: v * .25)] * 3))
    # Normalise to mean 0.5 per channel so 2*tex keeps the material colour.
    stat = [sum(i * n for i, n in enumerate(color.getchannel(c).histogram())) / (size * size) for c in range(3)]
    mean = sum(stat) / 3
    color = color.point(lambda v: min(255, int(v * 127.5 / mean)))
    return color


def panel(size=256):
    base = fbm(size, 61, ((4, .5), (8, .3), (16, .2)))
    paint = strokes(size, 900, 71, length=(8, 26), width=(2, 6))
    tone = Image.blend(base, paint, .5)
    tone = tone.point(lambda v: int(200 + v * 55 / 255))  # light: the panel colour shows through
    # Darker rim so slices read as chiselled slabs.
    edge = Image.new('L', (size, size), 0)
    ImageDraw.Draw(edge).rectangle([10, 10, size - 11, size - 11], fill=255)
    edge = edge.filter(ImageFilter.GaussianBlur(9))
    tone = ImageChops.multiply(tone, edge.point(lambda v: int(150 + v * 105 / 255)))
    img = Image.merge('RGB', [tone] * 3)
    ImageDraw.Draw(img).line([(14, 6), (size - 15, 6)], fill=(255, 255, 255), width=1)  # top bevel catch-light
    return img


os.makedirs(OUT, exist_ok=True)
stone().save(os.path.join(OUT, 'StonePaint.png'))
panel().save(os.path.join(OUT, 'PanelStone.png'))
print('written to', OUT)
