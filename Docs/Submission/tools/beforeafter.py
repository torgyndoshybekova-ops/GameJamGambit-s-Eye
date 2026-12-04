# Enemy before/after sheet. usage: python beforeafter.py <plain b01_bestiary_idle.png> <b04_bestiary_revealed.png> <out.png>
import sys
from PIL import Image, ImageDraw, ImageFont
import os
FONTS = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', '..', 'Unity', 'Assets', '_Project', 'Fonts',
                     'Resources', 'GambitFonts')


def gfont(name, size):
    return ImageFont.truetype(os.path.join(FONTS, name), size)


before, after, out = sys.argv[1:4]
B = Image.open(before).convert('RGB'); A = Image.open(after).convert('RGB')
W, H = 1920, 1080
# Crop both to the enemy band, keep the heroes for scale.
box = (160, 150, 1760, 900)
b = B.crop(box); a = A.crop(box)
w, h = b.size
sheet = Image.new('RGB', (w, h * 2 + 150), (14, 13, 18))
sheet.paste(b, (0, 110)); sheet.paste(a, (0, h + 150))
d = ImageDraw.Draw(sheet)
bold = gfont('CormorantSC-Bold.ttf', 54)
reg = gfont('AlegreyaSans-Regular.ttf', 30)
d.text((30, 26), 'Семь врагов одним кадром — до и после', font=bold, fill=(233, 224, 159))
d.text((30, 118), 'ДО: без свечения, сливаются с полом, смерть = SetActive(false)', font=reg, fill=(230, 236, 236), stroke_width=3, stroke_fill=(0, 0, 0))
d.text((30, h + 158), 'ПОСЛЕ (Мимик раскрыт, Горгулья проснулась): свой цвет, знак и контур у каждого', font=reg, fill=(230, 236, 236), stroke_width=3, stroke_fill=(0, 0, 0))
sheet.save(out)
print(out, sheet.size)
