# Ассеты и лицензии Gambit’s Eye

Перечень отражает материалы в репозитории и происхождение, указанное в исходниках и журналах Git. Отдельного файла лицензии проекта в базовом коммите `61334d3` нет. «Лицензия не указана» означает, что по файлам проекта нельзя подтвердить отдельные условия распространения.

| Ассет | Путь и источник | Лицензия или статус |
| --- | --- | --- |
| Сценарий, игровые тексты, лоты, карты, дуэль и тексты финалов | [Сюжетные JSON](../Unity/Assets/_Project/Story) развивают [канон Gambit’s Eye](../Gambits_Eye_README_Claude.md). | Материалы проекта. Отдельная публичная лицензия не указана. |
| Восемь иллюстраций для четырёх финалов | [Art/Story](../Art/Story). По два PNG с префиксами `seventh_loop`, `free_fall`, `witness`, `perfect_roll`. Процедурная отрисовка по канону, сторонние изображения не использованы. | Материалы проекта. Отдельная публичная лицензия не указана. |
| Модели окружения Horse, рыцарь, тайлы, мимики, облака и острова | [Исходники Blender](../Art/Source), [генераторы](../Art/Scripts/README.md), [экспорты FBX](../Unity/Assets/_Project/Art/Models). | Унаследованные материалы. README указывает на процедурное создание моделей в Blender. Отдельная лицензия на модели не указана. |
| Визуалы и ролик Horse | [Концепты](../Art/Concept), `Unity/Assets/_Project/Scripts/Intro/HorseTitle.png` и `Preview~/Intro.mp4`. | Унаследованные материалы. Отдельная лицензия не указана. |
| Модели, портреты, анимация и материалы героев-костей | [DiceHeroes](../Art/DiceHeroes/README.md) и [экспорты Unity](../Unity/Assets/_Project/Art/Models/DiceHeroes). README фиксирует создание скриптов Blender с помощью Claude и оригинальные образы. | Материалы проекта. Отдельная публичная лицензия не указана. |
| Семь концептов врагов | [Art/Enemies/Concept](../Art/Enemies/Concept) и [описания](../Art/Enemies/AGENT_PROMPTS.md), коммит `f4102a4`. | Авторство исходных изображений и условия использования не указаны. |
| Четыре модели и рендеры противников Pack A | [FBX](../Unity/Assets/_Project/Art/Models/Enemies), [генератор Blender](../Art/Scripts/SM_Enemy_PackA.py), `Unity/Assets/_Project/Scripts/Enemies/PackA/Preview~/`. | Проектные модели по концептам. Отдельная лицензия не указана. |
| Музыка главного меню | `Unity/Assets/_Project/Audio/MainMenuTheme.wav` | Оригинальная запись для проекта. Синтез из нот и осцилляторов, сторонние записи и семплы не использованы. |
| Шесть звуков поля | `Unity/Assets/_Project/Scenes/DefaultTheme/{Bluff,End,Fooled,Jump,Land,Read}.wav` | Оригинальный синтез для проекта. Сторонние записи и семплы не использованы. |
| Звук вступления | `Unity/Assets/_Project/Scripts/Intro/IntroCue.wav`, добавлен коммитом `b307300`. | Источник записи и лицензия по доступным материалам не подтверждены. Файл в защищённой зоне Intro. |
| Встроенный шрифт интерфейса | `LegacyRuntime.ttf`, загружается через `Resources.GetBuiltinResource` в `RideHud` и `IntroDirector`. | Ресурс среды Unity. Отдельного файла шрифта в проекте нет. |
| Unity и официальные пакеты | [Манифест](../Unity/Packages/manifest.json) и [точные версии зависимостей](../Unity/Packages/packages-lock.json). URP 17.3.0, Input System 1.20.1, UGUI 2.0.0 и встроенные модули Unity. | У редактора действуют [условия Unity](https://unity.com/legal/terms-of-service/software). У пакетов применяются их файлы `LICENSE.md` и `Third Party Notices.md`, где они поставляются. |
| Код базовой игры Horse | [Core/Horse.Core](../Core/Horse.Core/README.md), `Unity/Assets/_Project/Scripts/` и `Unity/Assets/Plugins/Android/RideStatsExport.java`. | Код, унаследованный вместе с проектом. Отдельная публичная лицензия в проекте не указана. |

Музыка меню и звуки поля заменили записи с неподтверждённым происхождением. Воспроизводимый исходник синтеза находится в [generate_jam_audio.py](generate_jam_audio.py). Для использования звука и видеопревью вступления в материалах сдачи нужно подтверждение их происхождения. Для концептов врагов статус происхождения указан в таблице. Проверка названий врагов зафиксирована в [ENEMY_NAMES.md](ENEMY_NAMES.md).
