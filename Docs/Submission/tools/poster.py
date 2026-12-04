# 7 vs 7 poster over a bestiary frame. usage: python poster.py <b04_bestiary_revealed.png> <layout.txt> <out.png>
import sys
from PIL import Image, ImageDraw, ImageFont, ImageFilter
import os
FONTS = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', '..', 'Unity', 'Assets', '_Project', 'Fonts',
                     'Resources', 'GambitFonts')


def gfont(name, size):
    return ImageFont.truetype(os.path.join(FONTS, name), size)


src, layout, out = sys.argv[1:4]
im = Image.open(src).convert('RGB')
W, H = im.size
d = ImageDraw.Draw(im, 'RGBA')
# Gradients top and bottom for the type.
for y in range(260):
    d.line([(0, y), (W, y)], fill=(10, 9, 12, int(235 * (1 - y / 260) ** 1.3)))
for y in range(H - 170, H):
    d.line([(0, y), (W, y)], fill=(10, 9, 12, int(235 * ((y - (H - 170)) / 170) ** 1.3)))
title = gfont('CormorantSC-Bold.ttf', 104)
sub = gfont('AlegreyaSans-Regular.ttf', 36)
name = gfont('AlegreyaSans-Bold.ttf', 29)
small = gfont('AlegreyaSans-Regular.ttf', 25)
gold = (233, 224, 159)  # Whiterun straw (NordPalette)
def center(text, y, font, fill, stroke=4):
    w = d.textlength(text, font=font)
    d.text(((W - w) / 2, y), text, font=font, fill=fill, stroke_width=stroke, stroke_fill=(0, 0, 0))
center('7 ГЕРОЕВ ПРОТИВ 7 ВРАГОВ', 30, title, gold, 5)
center('GAMBIT’S EYE  ·  Глаз предсказывает ваш ход. В этот раз бросьте иначе.', 140, sub, (230, 236, 236))
glow = {'Смазень': (155, 92, 255), 'Скокрень': (47, 216, 255), 'Магмин': (255, 90, 30), 'Мимик': (255, 196, 58),
        'Тенегран': (232, 238, 255), 'Горгулья': (200, 255, 42), 'Блуждающий огонёк': (125, 255, 192)}
for line in open(layout, encoding='utf-8'):
    kind, label, x, y = line.rstrip('\n').split('\t')
    x, y = float(x), float(y)
    if kind == 'enemy':
        text = label if label != 'Блуждающий огонёк' else 'Блуждающий\nогонёк'
        font = name
        lines = text.split('\n')
        for i, t in enumerate(lines):
            w = d.textlength(t, font=font)
            d.text((x - w / 2, y - 40 + i * 30 - (len(lines) - 1) * 30), t, font=font, fill=glow[label], stroke_width=4, stroke_fill=(0, 0, 0))
    else:
        w = d.textlength(label, font=small)
        d.text((x - w / 2, y - 150), label, font=small, fill=(230, 236, 236), stroke_width=4, stroke_fill=(0, 0, 0))
center('Алгоритм  ·  Аукцион  ·  Свидетель  ·  Алиби', H - 70, sub, gold)
im.save(out)
print(out)
