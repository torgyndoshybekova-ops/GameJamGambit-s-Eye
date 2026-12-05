# Builds the Gambit's Eye jury deck (1920x1080 pages) as one PDF plus PNG previews.
# usage: python slides.py <trailer capture dir> <campaign shots dir> <ffmpeg.exe> <out.pdf>
#   trailer capture dir: trailer_raw.mp4 and run.log from `--gambit-trailer --gambit-video=DIR`
#   campaign shots dir:  the TGA stills from `--gambit-shots=DIR` (endings 18_..21_)
# The team slide reads the "## Команда" section of the README, so the deck follows it.
# Colours: the game's northern palette (NordPalette.cs); type: the game's OFL fonts (Cormorant SC, Alegreya Sans).
import os, re, subprocess, sys
from PIL import Image, ImageDraw, ImageFont

TRAILER, SHOTS, FFMPEG, OUT = sys.argv[1:5]
HERE = os.path.dirname(os.path.abspath(__file__))
SUB = os.path.join(HERE, '..')  # Docs/Submission: the 7 vs 7 poster
ROOT = os.path.join(HERE, '..', '..', '..')
W, H = 1920, 1080
GOLD = (233, 224, 159)      # Whiterun straw
CRIMSON = (187, 92, 79)     # Solitude blood, lightened
TEXT = (230, 236, 236)      # Winterhold snow
DIM = (150, 150, 154)       # Winterhold frost, dimmed
EMBER = (172, 108, 56)      # Markarth ember
MINT = (125, 200, 170)
F = os.path.join(ROOT, 'Unity', 'Assets', '_Project', 'Fonts', 'Resources', 'GambitFonts')


def font(name, size):
    return ImageFont.truetype(os.path.join(F, name), size)


TITLE = font('CormorantSC-Bold.ttf', 76)
WORD = font('AlegreyaSans-Bold.ttf', 30)
BODY = font('AlegreyaSans-Regular.ttf', 34)
BODYB = font('AlegreyaSans-Bold.ttf', 34)
SMALL = font('AlegreyaSans-Regular.ttf', 24)
CARD = font('CormorantSC-Bold.ttf', 44)
CARDLINE = font('AlegreyaSans-Regular.ttf', 27)
PAGES = 8

# ---------------------------------------------------------------- stills from the trailer, by its cues

log = open(os.path.join(TRAILER, 'run.log'), encoding='utf-8', errors='replace').read()
cue = {m.group(2).strip(): float(m.group(1).replace(',', '.'))
       for m in re.finditer(r'\[GambitCapture\] cue (\d+[.,]\d+) (?:caption|title) (.+)', log)}
stills = os.path.join(TRAILER, 'stills')
os.makedirs(stills, exist_ok=True)


def still(name, offset):
    """A frame of the raw trailer, `offset` seconds after the cue `name` (captions have faded by then or not yet)."""
    t = max(0.0, cue[name] + offset)
    path = os.path.join(stills, f'{name}_{offset:+.1f}.png'.replace(' ', '_'))
    if not os.path.exists(path):
        subprocess.run([FFMPEG, '-y', '-loglevel', 'error', '-ss', f'{t:.2f}', '-i', os.path.join(TRAILER, 'trailer_raw.mp4'),
                        '-frames:v', '1', path], check=True)
    return Image.open(path).convert('RGB')


def shot(name):
    for ext in ('.png', '.tga'):
        path = os.path.join(SHOTS, name + ext)
        if os.path.exists(path):
            return Image.open(path).convert('RGB')
    raise FileNotFoundError(name)


# ---------------------------------------------------------------- drawing helpers

def background():
    im = Image.new('RGB', (W, H))
    d = ImageDraw.Draw(im)
    for y in range(H):
        t = y / H
        d.line([(0, y), (W, y)], fill=(int(24 - 13 * t), int(22 - 12 * t), int(29 - 17 * t)))
    return im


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


def footer(page, number):
    d = ImageDraw.Draw(page)
    d.text((90, H - 58), 'GAMBIT’S EYE', font=SMALL, fill=DIM)
    d.text((W - 90 - d.textlength(f'{number} / {PAGES}', font=SMALL), H - 58), f'{number} / {PAGES}', font=SMALL, fill=DIM)


def header(page, kicker, title, number):
    d = ImageDraw.Draw(page)
    if kicker:
        d.text((90, 64), kicker, font=WORD, fill=CRIMSON)
    d.text((90, 104), title, font=TITLE, fill=GOLD)
    d.line([(90, 204), (300, 204)], fill=EMBER, width=3)
    footer(page, number)


def shade(page, y0, y1, alpha=210):
    over = Image.new('RGBA', (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(over)
    for y in range(y0, y1):
        a = int(alpha * min(1, (y - y0) / max(1, (y1 - y0) * .35)))
        d.line([(0, y), (W, y)], fill=(10, 9, 12, a))
    return Image.alpha_composite(page.convert('RGBA'), over).convert('RGB')


def card(page, im, box, word, line, colour=GOLD):
    """A framed still with its word and one line under it."""
    x, y, w, h = box
    frame(page, im, (x, y, w, h), colour)
    d = ImageDraw.Draw(page)
    d.text((x, y + h + 14), word, font=CARD, fill=colour)
    ty = y + h + 66
    for l in wrap(d, line, CARDLINE, w):
        d.text((x, ty), l, font=CARDLINE, fill=TEXT)
        ty += 34


def grid(page, items):
    """Four framed stills in a 2 x 2 grid, each with its word and line to the right."""
    w, h = 560, 315
    d = ImageDraw.Draw(page)
    for i, (im, word, line, colour) in enumerate(items):
        x, y = 90 + (i % 2) * 900, 250 + (i // 2) * 370
        frame(page, im, (x, y, w, h), colour)
        ty = y + 6
        for l in wrap(d, word, CARD, 300):
            d.text((x + 590, ty), l, font=CARD, fill=colour)
            ty += 50
        ty += 14
        for l in wrap(d, line, CARDLINE, 290):
            d.text((x + 590, ty), l, font=CARDLINE, fill=TEXT)
            ty += 36


def team():
    """Team name and members from the README's "## Команда" section."""
    text = open(os.path.join(ROOT, 'README.md'), encoding='utf-8').read()
    m = re.search(r'^## Команда\s*\n(.*?)(?=^## )', text, re.S | re.M)
    body = m.group(1) if m else ''
    name = re.search(r'\*\*(.+?)\*\*', body)
    members = [l[2:].strip() for l in body.splitlines() if l.startswith('- ')]
    return (name.group(1) if name else ''), members


pages = []

# 1. Title: the trailer's end card.
p = fit(still('GAMBIT’S EYE', 1.6), W, H)
p = shade(p, 820, H, 235)
d = ImageDraw.Draw(p)
line = 'Глаз учится на ваших ходах. В этот раз бросьте иначе.'
d.text(((W - d.textlength(line, font=BODY)) / 2, 960), line, font=BODY, fill=TEXT)
d.text((90, H - 58), 'Unity 6 · URP · Windows', font=SMALL, fill=DIM)
d.text((W - 90 - d.textlength(f'1 / {PAGES}', font=SMALL), H - 58), f'1 / {PAGES}', font=SMALL, fill=DIM)
pages.append(p)

# 2. The idea: the Eye learns from the player.
p = background()
header(p, 'ИДЕЯ', 'Глаз учится на игроке', 2)
frame(p, still('ПРОЧИТАЛ', -.9), (800, 250, 1030, 580))
bullets(p, [
    'Семь героев-кубиков D20 спускаются по шахте к Глазу.',
    'Ход — прыжок буквой Г. Глаз запоминает, куда вы прыгаете, и предсказывает следующий ход.',
    'Прочитал — Глаз сильнее. Обманули — он ошибся, а в финальном бою по линзе идёт трещина.',
    '!Чем вы предсказуемее, тем он сильнее. Девиз: «В этот раз бросьте иначе».',
], 90, 250, 660)
pages.append(p)

# 3. The four secret words, each one a mechanic.
p = background()
header(p, 'ЧЕТЫРЕ СЕКРЕТНЫХ СЛОВА', 'Каждое слово — механика', 3)
grid(p, [
    (still('ОБМАНУЛИ', .3), 'Алгоритм', 'Глаз предсказывает прыжок. Блефы и угаданные ходы меняют броски D20.', GOLD),
    (still('АУКЦИОН', 3.0), 'Аукцион', 'Метки из забега — монеты. Ставка или воспоминание капитана за лот.', GOLD),
    (still('СВИДЕТЕЛЬ', 3.2), 'Свидетель', 'Поделиться увиденным или промолчать. Четыре карты открывают финал.', GOLD),
    (still('АЛИБИ', 3.0), 'Алиби', 'Опровергните утверждения Глаза картами показаний и уликами.', GOLD),
])
pages.append(p)

# 4. Seven heroes against seven enemies.
p = background()
header(p, 'ГЕРОИ И ВРАГИ', '7 героев против 7 врагов', 4)
frame(p, Image.open(os.path.join(SUB, 'poster_7_vs_7.png')).convert('RGB'), (800, 250, 1030, 580))
bullets(p, [
    'Воин, Бард, Волшебник, Друид, Колдун, Следопыт, Чародей — у каждого своя кость от d4 до d20 и своё умение.',
    'Смазень, Скокрень, Магмин, Мимик, Тенегран, Горгулья, Блуждающий огонёк.',
    'У каждого врага свой цвет, ритм шага и своя смерть.',
    '!Капитан бьёт соседа броском d20 против КД врага.',
], 90, 250, 660)
pages.append(p)

# 5. The fight with the Eye.
p = background()
header(p, 'ГЛАВА VI · ПОСЛЕДНИЙ БРОСОК', 'Бой с Глазом', 5)
frame(p, still('БОЙ С ГЛАЗОМ', 4.0), (90, 250, 860, 484))
frame(p, still('ЛИНЗА РАЗБИТА', .8), (970, 250, 860, 484), CRIMSON)
bullets(p, [
    'Финальный забег: Глаз помнит все ваши ходы за кампанию.',
    '!Пять удачных обманов — пять трещин, и линза разбивается. Дальше — дуэль Алиби.',
    'Линза выдержала — Глаз побеждает: финал «Идеальный бросок».',
], 90, 770, 1740, gap=8)
pages.append(p)

# 6. Four endings.
p = background()
header(p, 'ЧЕМ ЗАКОНЧИТСЯ ЭКСПЕДИЦИЯ', '4 финала', 6)
endings = [('18_ending_Witness_b', 'Свидетель', 'Победа: Глаз больше не решает за вас', MINT),
           ('19_ending_FreeFall_b', 'Свободное падение', 'Победа дорогой ценой: линза разбита', GOLD),
           ('20_ending_SeventhTurn_c', 'Седьмой виток', 'Поражение: петля замкнулась снова', (170, 140, 220)),
           ('21_ending_PerfectRoll_c', 'Идеальный бросок', 'Поражение: Глаз победил', CRIMSON)]
grid(p, [(shot(name), word, text, colour) for name, word, text, colour in endings])
d = ImageDraw.Draw(p)
d.text((90, 960), 'Каждый финал — анимация самого Глаза и два иллюстрированных слайда. Исход решают броски, показания, Алиби и бой.',
       font=SMALL, fill=DIM)
pages.append(p)

# 7. What was made in 48 hours.
p = background()
header(p, 'ДЖЕМ', 'Что сделано за 48 часов', 7)
y = bullets(p, [
    'Сюжет Gambit’s Eye: пролог, шесть глав и четыре финала; сюжет хранится в JSON.',
    'Семь героев-костей и семь врагов: модели из скриптов Blender, анимация и смерти.',
    'Аукцион, Свидетель, Алиби и бой с Глазом; Алгоритм ведёт Глаз по всей кампании.',
    'Огненный Глаз, шахта спуска от −40 до −666 м, катсцена «Сердце Глаза».',
    'Музыка меню, звуки поля и трека трейлера синтезированы кодом, без чужих сэмплов.',
    'Сборка для Windows, автопроверки JamChecks перед каждой сборкой.',
], 90, 250, 1100, gap=12)
d = ImageDraw.Draw(p)
d.text((90, y + 20), 'До джема: базовая игра Horse — прыжки по клеткам, предсказатель ходов, меню.', font=BODY, fill=DIM)
frame(p, still('АЛГОРИТМ', 1.2), (1260, 250, 570, 321))
frame(p, still('7 ГЕРОЕВ-КУБИКОВ D20', 2.6), (1260, 610, 570, 321))
pages.append(p)

# 8. The team.
p = background()
name, members = team()
header(p, 'КОМАНДА', name or 'Команда', 8)
bullets(p, members or ['Состав команды — в README.md'], 90, 260, 900, gap=10)
d = ImageDraw.Draw(p)
quote = '«В этот раз бросьте иначе»'
qf = font('CormorantSC-Bold.ttf', 60)
d.text(((W - d.textlength(quote, font=qf)) / 2, 830), quote, font=qf, fill=GOLD)
f = font('CormorantSC-Bold.ttf', 34)
band = 'АЛГОРИТМ   ·   АУКЦИОН   ·   СВИДЕТЕЛЬ   ·   АЛИБИ'
d.text(((W - d.textlength(band, font=f)) / 2, 920), band, font=f, fill=GOLD)
frame(p, still('ЧЕТЫРЕ ФИНАЛА', 4.0), (1100, 260, 730, 410))
pages.append(p)

assert len(pages) == PAGES
os.makedirs(os.path.join(TRAILER, 'slides'), exist_ok=True)
for i, page in enumerate(pages, 1):
    page.save(os.path.join(TRAILER, 'slides', f'slide_{i:02d}.png'))
pages[0].save(OUT, 'PDF', resolution=144, save_all=True, append_images=pages[1:], quality=90)
print(OUT, len(pages), 'pages')
