# Packs the 32 chevron frames (128 px) into an 8x4 sheet for the depth meter.
import sys, os
from PIL import Image
src, dst = sys.argv[1], sys.argv[2]
sheet = Image.new("RGBA", (1024, 512), (0, 0, 0, 0))
for k in range(32):
    im = Image.open(f"{src}/chevron_{k:02d}.png").convert("RGBA")
    assert im.size == (128, 128), im.size
    sheet.paste(im, ((k % 8) * 128, (k // 8) * 128))
sheet.save(dst, optimize=True)
print(dst, os.path.getsize(dst))
