# Как пересобрать материалы для сдачи

Нужны Python 3 с Pillow и ffmpeg. Шрифты (Cormorant SC, Alegreya Sans) скрипты берут из игры: `Unity/Assets/_Project/Fonts/Resources/GambitFonts`.

Во время записи сборка отключает клавиатуру, мышь и геймпад. Случайное нажатие не собьёт дубль. Окно можно не трогать.

> **Сохранение.** `--fresh-campaign` удаляет `gambit-campaign.json` в `%USERPROFILE%\AppData\LocalLow\Horse\Gambit's Eye`, а запись кадров меняет его. Перед записью скопируйте файлы `*.json` из этой папки, после записи верните их.

1. **Трейлер (60–90 с)** пишет сама сборка одним дублем:
   `GambitsEye.exe -screen-fullscreen 0 -screen-width 1920 -screen-height 1080 --fresh-campaign --gambit-trailer --gambit-video=DIR --gambit-ffmpeg=PATH\ffmpeg.exe -logFile DIR\run.log`.
   Порядок сцен:
   1. стартовый экран со спуском;
   2. выбор капитана;
   3. забег, где Глаз один раз «прочитал» игрока и один раз его «обманули»;
   4. Аукцион, Свидетель, Алиби;
   5. бой с Глазом: трещины, линза разбивается;
   6. финал «Свидетель» и титр.

   В `DIR` появится `trailer_raw.mp4`. В `run.log` есть строки `[GambitCapture] cue <секунды> caption <слово>`.
2. **Готовый ролик**: `python trailer.py DIR PATH\ffmpeg.exe GambitsEye_trailer.mp4`. Скрипт берёт метки из `run.log`, синтезирует музыку (`score.py`: код, без сэмплов и чужих записей) и делает затухание в начале и конце. Звук проходит через `highpass,aecho,loudnorm`.
3. **Кадры кампании** (финалы для слайдов): `GambitsEye.exe -screen-fullscreen 0 -screen-width 1920 -screen-height 1080 --gambit-shots=SHOTS`.
4. **Кадры бестиария** (семь врагов против семи героев):
   * обычный вид: `GambitsEye.exe ... --skip-intro --gambit-bestiary --gambit-shots=DIR`. Сборка запишет `b04_bestiary_revealed.png` и `layout.txt`;
   * вид «до»: те же ключи плюс `--enemies-plain`. Нужен кадр `b01_bestiary_idle.png`.
5. **Постер**: `python poster.py b04_bestiary_revealed.png layout.txt poster_7_vs_7.png`.
6. **Сравнение «до / после»**: `python beforeafter.py <папка «до»>/b01_bestiary_idle.png b04_bestiary_revealed.png enemies_before_after.png`.
7. **Слайды**: `python slides.py DIR SHOTS PATH\ffmpeg.exe GambitsEye_presentation.pdf`.
   Восемь страниц: титул, идея, четыре слова в механике, 7 против 7, бой с Глазом, четыре финала, что сделано за 48 часов, команда.
   * Стоп-кадры скрипт сам вынимает из `trailer_raw.mp4` по меткам `run.log`.
   * Финалы берутся из `SHOTS`, постер — из `Docs/Submission`.
   * Состав команды берётся из раздела «Команда» в `README.md`.
