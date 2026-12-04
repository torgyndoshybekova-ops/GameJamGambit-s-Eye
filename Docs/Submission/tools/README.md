# Как пересобрать материалы для сдачи

Нужны Python 3 с Pillow и ffmpeg. Шрифты (Cormorant SC, Alegreya Sans) скрипты берут из игры: `Unity/Assets/_Project/Fonts/Resources/GambitFonts`.

Во время записи сборка отключает клавиатуру, мышь и геймпад. Случайное нажатие не собьёт дубль. Окно можно не трогать.

1. Трейлер пишет сама сборка: `GambitsEye.exe -screen-fullscreen 0 -screen-width 1920 -screen-height 1080 --fresh-campaign --gambit-trailer --gambit-video=DIR --gambit-ffmpeg=PATH\ffmpeg.exe -logFile trailer.log`.
   В `DIR` появится `trailer_raw.mp4`. В логе игрока есть строки `[GambitCapture] cue <секунды> caption <слово>`.
2. Музыку генерирует `python score.py score.wav <длина> "14.33 АЛГОРИТМ;42.13 АУКЦИОН;..."`. Она синтезируется кодом, без сэмплов и чужих записей.
3. Склейка: `ffmpeg -i trailer_raw.mp4 -i score.wav -c:v copy -c:a aac -b:a 192k -shortest GambitsEye_trailer.mp4`. В финальной версии видео ещё перекодировано с затуханием в начале и конце, а звук прошёл через фильтры `highpass,aecho,loudnorm`.
4. Кадры кампании: `GambitsEye.exe -screen-fullscreen 0 -screen-width 1920 -screen-height 1080 --fresh-campaign --gambit-shots=DIR`.
5. Кадры бестиария (семь врагов против семи героев):
   * обычный вид: `GambitsEye.exe ... --skip-intro --gambit-bestiary --gambit-shots=DIR`. Сборка запишет `b04_bestiary_revealed.png` и `layout.txt`;
   * вид «до»: те же ключи плюс `--enemies-plain`. Нужен кадр `b01_bestiary_idle.png`.
6. Постер: `python poster.py b04_bestiary_revealed.png layout.txt poster_7_vs_7.png`.
7. Сравнение «до / после»: `python beforeafter.py <папка «до»>/b01_bestiary_idle.png b04_bestiary_revealed.png enemies_before_after.png`.
8. Слайды: `python slides.py <папка> GambitsEye_presentation.pdf [кадры кампании, по умолчанию shots2]`. В `<папке>` скрипт ожидает:
   * `slides/src/t_*.png`: стоп-кадры трейлера (`ffmpeg -ss <секунда> -i trailer_raw.mp4 -frames:v 1 t_<секунда>.png`);
   * подпапку с кадрами кампании из шага 4.

   Постер и сравнение «до / после» скрипт берёт из `Docs/Submission`.
