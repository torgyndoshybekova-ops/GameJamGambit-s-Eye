# Story Subsystem (`Horse.Core` + `Horse.Gameplay.Story`)

Самостоятельные сюжетные экраны, дирижёр кампании `CampaignDirector` и ядро Gambit's Eye. Все компоненты работают независимо и подключаются Ролью 1 в `HorseGame` через события и контракт `HorseGame.StartStoryRun`.

## Подключение кампании Ролью 1 (`CampaignDirector` + `HorseGame.StartStoryRun`)

```csharp
using Horse.Core;
using Horse.Gameplay.Story;

// 1. В HorseGame добавьте метод по контракту (поддерживаются любая из 4 сигнатур):
//    public void StartStoryRun(string levelId, Action<RunSummary> onFinished)
//    public void StartStoryRun(string levelId, bool openPredictionHint, Action<RunSummary> onFinished)
//    public void StartStoryRun(string levelId, StoryState state, Action<RunSummary> onFinished)
//    public void StartStoryRun(int levelIndex, Action<RunSummary> onFinished)

// 2. Повесьте CampaignDirector на объект HorseGame (или любой объект сцены) и запустите:
var director = gameObject.AddComponent<CampaignDirector>();
// Опционально: явная привязка делегата (иначе CampaignDirector сам найдёт HorseGame.StartStoryRun)
// director.BoardRunStarter = (levelId, onDone) => StartStoryRun(levelId, onDone);
// Опционально: передать префаб DiceHero_D20 для Windows .exe
// director.StoryScreen.SetD20Prefab(diceHeroD20Prefab);

director.OnCampaignCompleted += ending =>
{
    Debug.Log($"Финал кампании: {ending.TitleRu} ({ending.Ending})");
};

director.StartCampaign();
```

### Что делает `CampaignDirector` автоматически

1. Читает `campaign.json` и главы `prologue`, `chapter1`..`chapter6` (PR #6) через `StoryCatalogLoader` (`StreamingAssets/Story` → `Assets/_Project/Story` → встроенные `Resources/Story` для Windows `.exe`).
2. Показывает выбор капитана (`HeroSelectScreen`) и проигрывает аддитивные катсцены `Cutscene_Prologue` (перед прологом) и `Cutscene_Heart` (перед главой V), ожидая `GambitCutscene.CutsceneFinished`.
3. Показывает узлы и D20-броски в `StoryNodeScreen`.
4. На `StoryNodeScreen.OnBoardRunRequested` вызывает `HorseGame.StartStoryRun` (или фолбэк `StoryRunScreen`), прогоняет `RunSummary` через `StoryState.RecordRun(summary)`, открывает «Досье Алгоритма» (`AlgorithmDossierScreen`) и возвращает игрока в следующий узел главы.
5. Узлы Аукциона (`kind: "auction"`) и Алиби (`kind: "alibi"`) перенаправляет в `AuctionScreen` и `AlibiScreen` из PR #7 (мостя выигранные лоты и теги противоречий к флагам PR #6).
6. В финале вызывает `EndingResolver.Resolve(State)` и открывает иллюстрированные слайды `EndingSlidesScreen` из `endings.slides.json` + `Art/Story/*.png` (встроены в `Resources/StoryEndings` для Windows `.exe`).

## Где лежат главы и иллюстрации

- Канонические файлы PR #6: `Unity/Assets/_Project/Story/*.json` и `Art/Story/*.png`
- Встроенные копии для Windows `.exe`: `Unity/Assets/_Project/Scripts/Story/Resources/Story/*.json` и `Resources/StoryEndings/*.png`
- Синхронизация копий: меню `Tools > Story > Sync Campaign Content`
- Переопределение на лету: `Unity/Assets/StreamingAssets/Story/<id>.json`
- Формат JSON описан в `Core/Horse.Core/Story/STORY_FORMAT.md`.

## Автопроверки

- Ядро (без UnityEngine): `bash Core/Horse.Core/Tests~/run-tests.sh --filter Story`
- Экраны и `CampaignDirector` в Unity:
  - `Tools > Story > Sync Campaign Content`
  - `Tools > Story > Check Story Screens` (или batchmode `-executeMethod Horse.Gameplay.Story.Editor.StoryScreenChecks.Run`)
  - `Tools > Story > Check Campaign Director` (`-executeMethod Horse.Gameplay.Story.Editor.StoryScreenChecks.RunCampaignDirectorChecks`)
  - `Tools > Story > Check Auction and Alibi` (`-executeMethod Horse.Gameplay.Story.Editor.StoryMechanicsChecks.Run`)
  - `Tools > Story > Check cutscene assets and skip` (`-executeMethod Horse.Gameplay.Story.Editor.StoryCutsceneChecks.Run`)
