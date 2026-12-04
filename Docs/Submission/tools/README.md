# Как пересобрать материалы для сдачи

Нужны Python 3 с Pillow и ffmpeg.

1. Кадры трейлера пишет сама сборка: `GambitsEye.exe -screen-fullscreen 0 -screen-width 1920 -screen-height 1080 --fresh-campaign --gambit-trailer --gambit-video=DIR --gambit-ffmpeg=PATH\ffmpeg.exe -logFile trailer.log`.
   В `DIR` появится `trailer_raw.mp4`. В логе игрока есть строки `[GambitCapture] cue <секунды> caption <слово>`.
2. Музыку генерирует `python score.py score.wav <длина> "14.33 АЛГОРИТМ;42.13 АУКЦИОН;..."`. Она синтезируется кодом, без сэмплов и чужих записей.
3. Склейка: `ffmpeg -i trailer_raw.mp4 -i score.wav -c:v copy -c:a aac -b:a 192k -shortest GambitsEye_trailer.mp4`. В финальной версии видео ещё перекодировано с затуханием в начале и конце, а звук прошёл через фильтры `highpass,aecho,loudnorm`.
4. Слайды: `python slides.py <папка с кадрами> GambitsEye_presentation.pdf`. Скрипт ожидает в папке:
   * `slides/src/t_*.png`: стоп-кадры трейлера;
   * `shots2/*.png`: кадры кампании (`--gambit-shots=DIR`).
   Постер и сравнение «до / после» скрипт берёт из этой же папки `Docs/Submission`.
