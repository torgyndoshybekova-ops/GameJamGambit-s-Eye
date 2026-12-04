# Builds the Gambit's Eye jury deck (1920x1080 pages) and saves it as one PDF plus PNG previews.
# usage: python slides.py <scratchpad> <out.pdf> [shots folder name, default shots2]
# Colours: the game's northern palette (NordPalette.cs); type: the game's OFL fonts (Cormorant SC, Alegreya Sans).
import os, sys
from PIL import Image, ImageDraw, ImageFont, ImageFilter

S = sys.argv[1]
OUT = sys.argv[2]
SHOTS = sys.argv[3] if len(sys.argv) > 3 else 'shots2'
SUB = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..')  # Docs/Submission: poster, before/after
W, H = 1920, 1080
GOLD = (233, 224, 159)      # Whiterun straw
CRIMSON = (187, 92, 79)     # Solitude blood, lightened
TEXT = (230, 236, 236)      # Winterhold snow
DIM = (150, 150, 154)       # Winterhold frost, dimmed
EMBER = (172, 108, 56)      # Markarth ember
F = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', '..', 'Unity', 'Assets', '_Project', 'Fonts',
                 'Resources', 'GambitFonts')


def font(name, size):
    return ImageFont.truetype(os.path.join(F, name), size)


TITLE = font('CormorantSC-Bold.ttf', 76)
WORD = font('AlegreyaSans-Bold.ttf', 30)
BODY = font('AlegreyaSans-Regular.ttf', 34)
BODYB = font('AlegreyaSans-Bold.ttf', 34)
SMALL = font('AlegreyaSans-Regular.ttf', 24)


def background():
    im = Image.new('RGB', (W, H))
    d = ImageDraw.Draw(im)
    for y in range(H):
        t = y / H
        # Dawnstar night fading into soot.
        d.line([(0, y), (W, y)], fill=(int(24 - 13 * t), int(22 - 12 * t), int(29 - 17 * t)))
    return im


def load(path):
    return Image.open(path).convert('RGB')


def fit(im, w, h):
    """Cover-crop to exactly w x h."""
    r = max(w / im.width, h / im.height)
    im = im.resize((round(im.width * r), round(im.height * r)), Image.LANCZOS)
    x, y = (im.width - w) // 2, (im.height - h) // 2
    return im.crop((x, y, x + w, y + h))


def frame(page, im, box, border=GOLD):
    x, y, w, h = box
    page.paste(fit(im, w, h), (x, y))
    ImageDraw.Draw(page).rectangle([x - 3, y - 3, x + w + 2, y + h + 2], outline=border, width=3)


def wrap(d, text, fnt, width):
    lines, line = [], ''
    for word in text.split(' '):
        test = (line + ' ' + word).strip()
        if d.textlength(test, font=fnt) <= width:
            line = test
        else:
            lines.append(line)
            line = word
    if line:
        lines.append(line)
    return lines


def bullets(page, items, x, y, width, gap=18, fnt=BODY):
    d = ImageDraw.Draw(page)
    for item in items:
        bold = item.startswith('!')
        item = item.lstrip('!')
        f = BODYB if bold else fnt
        d.rectangle([x + 1, y + 17, x + 9, y + 25], fill=EMBER)
        for line in wrap(d, item, f, width - 34):
            d.text((x + 30, y), line, font=f, fill=TEXT)
            y += int(f.size * 1.32)
        y += gap
    return y


def header(page, kicker, title, number):
    d = ImageDraw.Draw(page)
    if kicker:
        d.text((90, 64), kicker, font=WORD, fill=CRIMSON)
    d.text((90, 104), title, font=TITLE, fill=GOLD)
    d.line([(90, 204), (300, 204)], fill=EMBER, width=3)
    d.text((90, H - 58), 'GAMBIT’S EYE', font=SMALL, fill=DIM)
    d.text((W - 90 - d.textlength(f'{number} / 9', font=SMALL), H - 58), f'{number} / 9', font=SMALL, fill=DIM)


def words_band(page, y, active=None, size=34):
    d = ImageDraw.Draw(page)
    f = font('CormorantSC-Bold.ttf', size + 4)
    names = ['АЛГОРИТМ', 'АУКЦИОН', 'СВИДЕТЕЛЬ', 'АЛИБИ']
    sep = '   ·   '
    total = sum(d.textlength(n, font=f) for n in names) + d.textlength(sep, font=f) * 3
    x = (W - total) / 2
    for i, n in enumerate(names):
        d.text((x, y), n, font=f, fill=GOLD if active in (None, n) else DIM)
        x += d.textlength(n, font=f)
        if i < 3:
            d.text((x, y), sep, font=f, fill=DIM)
            x += d.textlength(sep, font=f)


def shade(page, y0, y1, alpha=210):
    over = Image.new('RGBA', (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(over)
    for y in range(y0, y1):
        a = int(alpha * min(1, (y - y0) / max(1, (y1 - y0) * .35)))
        d.line([(0, y), (W, y)], fill=(10, 9, 12, a))
    return Image.alpha_composite(page.convert('RGBA'), over).convert('RGB')


src = os.path.join(S, 'slides', 'src')
shots = os.path.join(S, SHOTS)
pages = []

# 1. Title.
p = fit(load(os.path.join(src, 't_66.png')), W, H)
p = shade(p, 760, H, 235)
d = ImageDraw.Draw(p)
line = 'Семь героев-кубиков D20 спускаются к Глазу, который учится предсказывать их ходы'
d.text(((W - d.textlength(line, font=BODY)) / 2, 940), line, font=BODY, fill=TEXT)
d.text((90, H - 58), 'Unity 6 · URP · Windows', font=SMALL, fill=DIM)
d.text((W - 90 - d.textlength('1 / 9', font=SMALL), H - 58), '1 / 9', font=SMALL, fill=DIM)
pages.append(p)

# 2. The idea.
p = background()
header(p, 'ИДЕЯ', 'Глаз учится вашим ходам', 2)
frame(p, load(os.path.join(shots, '08_run_jump.png')), (800, 250, 1030, 580))
bullets(p, [
    'Семь героев-кубиков D20: Воин, Волшебник, Чародей, Колдун, Друид, Следопыт, Бард.',
    'Ход — прыжок буквой Г по ленте поля между каменными стенами. Золотые метки становятся монетами.',
    'Глаз запоминает, как вы ходите. Чем вы предсказуемее, тем он сильнее.',
    '!Девиз игры: «В этот раз бросьте иначе».',
], 90, 250, 660)
words_band(p, 880, size=30)
pages.append(p)

# 3. Algorithm.
p = background()
header(p, 'СЕКРЕТНОЕ СЛОВО 1 · ГЛАВА I, ГАЛЕРЕЯ ПРЕДСКАЗАНИЙ', 'Алгоритм', 3)
words_band(p, 915, active='АЛГОРИТМ', size=30)
frame(p, load(os.path.join(src, 't_21.png')), (800, 250, 1030, 580))
frame(p, load(os.path.join(shots, '10b_algorithm_dossier.png')), (90, 640, 420, 236), CRIMSON)
bullets(p, [
    'Глаз называет ваш следующий ход вслух: «Сломайте прогноз».',
    'Повторяетесь — его уверенность растёт.',
    'После забега — Досье Алгоритма: насколько точно Глаз вас прочитал.',
    '!Итог и блефы меняют модификатор следующих бросков D20.',
], 90, 250, 660)
pages.append(p)

# 4. Seven vs seven.
p = background()
header(p, 'ВРАГИ НА ЛЕНТЕ', '7 героев против 7 врагов', 4)
frame(p, load(os.path.join(SUB, 'poster_7_vs_7.png')), (800, 250, 1030, 580))
bullets(p, [
    'Смазень, Скокрень, Магмин, Мимик, Тенегран, Горгулья, Блуждающий огонёк.',
    'У каждого свой цвет, силуэт, ритм шага и своя смерть.',
    'Ход по клеткам — замах, перелёт, отскок. Удар — стоп-кадр и дрожь камеры.',
    '!Капитан бьёт соседа броском d20 против КД врага.',
], 90, 250, 660)
pages.append(p)

# 5. Auction.
p = background()
header(p, 'СЕКРЕТНОЕ СЛОВО 2 · ГЛАВА II, РЫНОК ПОСЛЕДНЕГО ШАНСА', 'Аукцион', 5)
words_band(p, 915, active='АУКЦИОН', size=30)
frame(p, load(os.path.join(src, 't_45.5.png')), (800, 250, 1030, 580))
bullets(p, [
    'Метки, собранные в забеге, — это монеты.',
    'Перебейте ставку соперника монетами или отдайте личное воспоминание капитана.',
    '!Лоты меняют ресурсы и открывают улики для финальной дуэли.',
], 90, 250, 660)
pages.append(p)

# 6. Witness.
p = background()
header(p, 'СЕКРЕТНОЕ СЛОВО 3 · ГЛАВА III, ЗАЛ СЕМИ ДВЕРЕЙ', 'Свидетель', 6)
words_band(p, 915, active='СВИДЕТЕЛЬ', size=30)
frame(p, load(os.path.join(src, 't_48.png')), (800, 250, 1030, 580))
bullets(p, [
    'За дверью герой видит, как Глаз делает ход.',
    'Поделиться увиденным с командой или промолчать — решает игрок.',
    'Опубликованная карта показаний уходит в общий набор для дуэли.',
    '!Четыре показания и найденное противоречие открывают финал «Свидетель».',
], 90, 250, 660)
pages.append(p)

# 7. Alibi.
p = background()
header(p, 'СЕКРЕТНОЕ СЛОВО 4 · ГЛАВА VI, ДУЭЛЬ С ГЛАЗОМ', 'Алиби', 7)
words_band(p, 915, active='АЛИБИ', size=30)
frame(p, load(os.path.join(src, 't_52.5.png')), (800, 250, 1030, 580))
bullets(p, [
    'Глаз утверждает: «Капитан один решил запечатать Сердце».',
    'Игрок сопоставляет утверждение с картами показаний и уликами.',
    'Два опровержения из трёх — победа в дуэли.',
    '!Четыре финала: Седьмой виток, Свободное падение, Свидетель, Идеальный бросок.',
], 90, 250, 660)
pages.append(p)

# 8. Descent.
p = background()
header(p, 'МЕЖДУ ГЛАВАМИ', 'Спуск к Глазу: от −40 до −666 м', 8)
chapters = ['12_chapter_Gallery', '13_chapter_Market', '14_chapter_Doors', '15_chapter_Infirmary', '16_chapter_Heart', '17_chapter_LastRoll']
cw, ch = 280, 158
for i, name in enumerate(chapters):
    x = 90 + i * (cw + 24)
    frame(p, load(os.path.join(shots, name + '.png')), (x, 250, cw, ch), GOLD if i < 5 else CRIMSON)
    ImageDraw.Draw(p).text((x, 250 + ch + 12), ['I', 'II', 'III', 'IV', 'V', 'VI'][i] + ' глава', font=SMALL, fill=DIM)
bullets(p, [
    'Между главами герои падают по шахте. Глубиномер в HUD считает метры.',
    'Каждая глава темнее и теснее: серый камень → сланец → пепел → запёкшаяся кровь.',
    'Глаз внизу растёт, моргает и следит за героем.',
    '!Один unlit-шейдер и туман, без живого света и теней: шахта рассчитана на слабое железо.',
], 90, 500, 1740)
pages.append(p)

# 9. How it was made.
p = background()
header(p, 'КАК СДЕЛАНО', 'Что внутри', 9)
frame(p, load(os.path.join(SUB, 'enemies_before_after.png')), (1240, 250, 590, 580))
bullets(p, [
    'Unity 6000.3, URP, Windows x86-64.',
    'Герои и враги — модели из скриптов Blender; стены, бордюр с меандром и балюстрады строятся кодом.',
    'Палитра — открытые палитры «skyrim» с color-hex.com: только цвета, без ассетов игры.',
    'Пролог, шесть глав, четыре финала; сюжет хранится в JSON.',
    'Автопроверки JamChecks перед каждой сборкой.',
    'Музыка трейлера собрана кодом, без чужих сэмплов.',
], 90, 250, 1080)
d = ImageDraw.Draw(p)
quote = '«В этот раз бросьте иначе»'
qf = font('CormorantSC-Bold.ttf', 60)
d.text(((W - d.textlength(quote, font=qf)) / 2, 870), quote, font=qf, fill=GOLD)
words_band(p, 950, size=28)
pages.append(p)

os.makedirs(os.path.join(S, 'slides', 'png'), exist_ok=True)
for i, page in enumerate(pages, 1):
    page.save(os.path.join(S, 'slides', 'png', f'slide_{i:02d}.png'))
pages[0].save(OUT, 'PDF', resolution=144, save_all=True, append_images=pages[1:], quality=90)
print(OUT, len(pages), 'pages')
