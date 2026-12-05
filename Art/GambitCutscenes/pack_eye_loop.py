import sys, os
from PIL import Image
src, dst = sys.argv[1], sys.argv[2]
os.makedirs(dst, exist_ok=True)
for v in ("calm", "read", "cracked"):
    sheet = Image.new("RGBA", (2048, 2048), (0, 0, 0, 0))
    for k in range(48):
        im = Image.open(f"{src}/{v}_{k:02d}.png").convert("RGBA")
        assert im.size == (256, 256), im.size
        col, row = k % 8, k // 8
        sheet.paste(im, (col * 256, row * 256))
    sheet.save(f"{dst}/EyeLoop_{v}.png", optimize=True)
    print(v, os.path.getsize(f"{dst}/EyeLoop_{v}.png"))
