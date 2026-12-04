# UI frame for Gambit's Eye menus, made from code only (no photos, no third-party art).
# Companion of gen_gambit_paint.py.
#   UiFrame.png  32x32 RGBA, 9-slice border 8: one thin pale line one pixel in from the edge over a transparent
#                centre. White, so the panel's border colour can tint it. Only the outer panel of a window uses it;
#                everything else in the UI is flat colour (no gradients, glows, grain or nested boxes).
# usage: python gen_gambit_ui.py <output folder>
import os, sys
from PIL import Image, ImageDraw

OUT = sys.argv[1]
os.makedirs(OUT, exist_ok=True)


def frame(size=32):
    img = Image.new('RGBA', (size, size), (0, 0, 0, 0))
    ImageDraw.Draw(img).rectangle((1, 1, size - 2, size - 2), outline=(236, 230, 214, 255), width=1)
    return img


frame().save(os.path.join(OUT, 'UiFrame.png'))
print('UiFrame.png ->', OUT)
