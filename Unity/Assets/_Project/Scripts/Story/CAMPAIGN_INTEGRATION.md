# Сюжетная экспедиция: подключение и проверка

Отдельная стартовая сцена — `Assets/_Project/Scripts/Story/Scenes/StoryCampaign.unity`. Открыть её и нажать Play. Существующие Intro, Ride и GambitExpedition не изменяются. Сюжетный маршрут — компактная игровая адаптация README: выбор капитана → пролог → забег с GameSession → три лота Клинка → второй забег → семь личных показаний → лазарет → Сердце → дуэль Алиби → выбор финала.

`CampaignDirector` загружает катсцены аддитивно, оставляя стартовую сцену активной. Благодаря существующей проверке активной сцены в `GambitCutscene` его событие `CutsceneFinished` возвращает игрока в сюжет, без стандартного перехода в демонстрационную экспедицию. Ни Intro, ни исходные сцены катсцен для этого не редактируются.

`StoryRunScreen` — самостоятельный компактный вид доски поверх штатного GameSession, со штатными прогнозами и результатом RunSummary. Сбор меток (`summary.Hits`) даёт монеты, а `RecordRun` меняет модификатор D20 по данным Алгоритма. Купленная карта открывает прогнозы следующего забега. Медальон предотвращает один новый захват; уже захваченных героев покупка не освобождает.

## Подключение к другому игровому потоку

Можно отдельно добавить `AuctionScreen` и `AlibiScreen` на объект, вызвать `Open(AuctionScreenContext)` или `Open(AlibiScreenContext)` с общим `StoryState`, подписаться на `StateChanged` для промежуточного сохранения и `Closed(результат)` для продолжения главы. `CampaignDirector` берёт тексты из авторских `Story/auction.json`, `Story/alibi.json` и `Story/testimony.json`. Четыре открытые карты и доказанное противоречие открывают «Свидетеля». Историю ставок передавать одним экземпляром AuctionBidHistory и сохранять через StoryMechanicsJson. При внешнем росте безумия использовать AuctionRewards.AddMadness, чтобы расходовать защиту, а перед следующим забегом — ConsumeRunHint. Переход к «Свидетелю» определяется существующим EndingResolver.

## Проверки

Чистые C#-проверки механик, JSON и интеграции финала из корня репозитория:

```text
dotnet run --project Unity/Assets/_Project/Scripts/Story/Editor/Checks~/StoryChecks.csproj -c Release
```

В Unity: `Tools > Story > Check Auction and Alibi`, `Tools > Story > Check cutscene assets and skip`, `Tools > Enemies > Check Pack B`. Проверки Pack B и катсцен требуют Unity Editor и загруженные LFS-ассеты. Запуск чистого C# не проверяет импорт FBX, UI, рендер и сборку Player.

## Windows

Сначала выполнить `git lfs pull` и открыть проект в Unity 6000.3.28f1 с модулем Windows Build Support. Затем `Tools > Story > Build Windows campaign` или batchmode:

```text
Unity.exe -batchmode -quit -projectPath Unity -executeMethod Horse.Gameplay.Story.Editor.StoryWindowsBuild.BuildWindows -logFile story-build.log
```

Выход по умолчанию: `Unity/Builds/Windows/GambitsEye.exe` вместе с папкой данных и DLL. Путь можно задать переменной `GAMBIT_BUILD_PATH`. Сборка запускает три набора Unity-проверок и явно включает новую стартовую сцену и обе существующие катсцены. Build Settings и чужие сцены не переписываются.
