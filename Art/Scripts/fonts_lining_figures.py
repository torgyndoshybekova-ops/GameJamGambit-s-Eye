# Unity's legacy Text cannot switch OpenType features on, and Alegreya Sans / Cormorant SC draw old-style digits by
# default ("D10" reads as "D1o"). This maps the digit code points to the fonts' own lining figures (zero.lf ...),
# the same glyphs the 'lnum' feature selects. Allowed by the SIL OFL 1.1 (no Reserved Font Name in either font).
# usage: python fonts_lining_figures.py <font.ttf> [...]   (needs: pip install fonttools)
import sys
from fontTools.ttLib import TTFont

NAMES = ['zero', 'one', 'two', 'three', 'four', 'five', 'six', 'seven', 'eight', 'nine']
for path in sys.argv[1:]:
    font = TTFont(path)
    glyphs = set(font.getGlyphOrder())
    changed = 0
    for table in font['cmap'].tables:
        if not table.isUnicode():
            continue
        for digit, name in enumerate(NAMES):
            code = 0x30 + digit
            if code in table.cmap and name + '.lf' in glyphs:
                table.cmap[code] = name + '.lf'
                changed += 1
    if 'DSIG' in font:
        del font['DSIG']  # the signature no longer matches the edited font
    font.save(path)
    print(path, 'digits remapped:', changed)
