"""Warm sandstone paint for the descent shaft, made from the project's own stone textures.

StonePaint (hand-painted stone) gives the surface, BasaltGrain adds its grain and chips, FissureMask draws a few
dark cracks. The result is toned to warm brown sandstone with mean ~0.5, because DescentUnlit multiplies the
albedo by paint * 2. Run from the repo root: python Art/Scripts/gen_warm_stone.py
"""
from PIL import Image, ImageChops, ImageEnhance, ImageOps

ROOT = "Unity/Assets/_Project/Scripts/Descent/Resources/"
SIZE = 512

paint = Image.open(ROOT + "GambitPaint/StonePaint.png").convert("L").resize((SIZE, SIZE))
grain = Image.open(ROOT + "Basalt/BasaltGrain.png").convert("L").resize((SIZE, SIZE))
cracks = Image.open(ROOT + "Basalt/FissureMask.png").convert("L").resize((SIZE, SIZE))

# Surface: painted stone with the basalt grain multiplied in, contrast lifted so the blocks read in the fog.
soft_grain = Image.blend(ImageOps.autocontrast(grain, cutoff=2), Image.new("L", (SIZE, SIZE), 255), .6)
base = ImageChops.multiply(paint, soft_grain)
base = ImageOps.autocontrast(base, cutoff=1)
base = ImageEnhance.Contrast(base).enhance(.9)
# Cracks: darken along the fissure mask.
base = ImageChops.subtract(base, cracks.point(lambda v: int(v * .3)))

# Mean to 0.5 so the shader's paint * 2 keeps the wall's brightness on average.
mean = sum(i * c for i, c in enumerate(base.histogram())) / (SIZE * SIZE)
base = base.point(lambda v: max(0, min(255, int(v * 128 / max(mean, 1)))))

# Warm sandstone tone: dark umber in the shadows, ochre in the lights.
warm = ImageOps.colorize(base, black=(38, 22, 12), white=(255, 226, 180), mid=(150, 112, 78))
warm.save(ROOT + "GambitPaint/StonePaintWarm.png", optimize=True)
print("mean", round(mean, 1), "->", ROOT + "GambitPaint/StonePaintWarm.png")
