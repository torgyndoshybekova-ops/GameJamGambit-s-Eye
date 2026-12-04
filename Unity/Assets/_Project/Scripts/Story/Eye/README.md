# Глаз Гамбита: EyeDirector и финальный забег

## Что делает

`EyeDirector` слушает каждый сюжетный забег (`GameSession`) и показывает над доской состояние Глаза:

| Событие забега | Что показывает Глаз | Триггер реплики |
|---|---|---|
| Начало забега | обычная реплика или реплика про безумие капитана | `run_start`, `low_madness` (≤ 20), `high_madness` (≥ 60) |
| Развилка с Мимиком, до хода | «Уверенность N%» и полоса | `confidence` |
| «ПРОЧИТАН» | торжество | `read`, каждые 3 подряд `read_streak_3` |
| «ОБМАНУЛ» | трещина | `fooled` |
| Обман при уверенности ≥ 70% (блеф) или 2-й обман подряд | злость | `bluff` |
| 2 блефа подряд или 3 обмана подряд | страх, до следующего «ПРОЧИТАН» | `bluff_streak` |
| Тот же прыжок, что и прошлый (не чаще раза в 4 хода) | насмешка | `repeat_move` |
| Конец забега | забег уходит в память Глаза | `run_end` |

Логика без Unity лежит в `EyeMind` и `EyeLens`, реплики — в `EyeLineBook`, память — в `EyeMemory`.

## Финальный забег (Глава VI)

`CampaignDirector.Eye.cs`. Перед дуэлью Алиби (узел `alibi.claim.1`) идёт финальный забег против Глаза:

- Глаз стартует со всей памятью игрока за кампанию. Каждый сюжетный забег добавляется в `gambit-eye-memory.json`
  (`PlayerProfile.Absorb`), а финальный `GameSession` импортирует её с переносом 100%.
- У линзы 5 трещин. Каждый удачный обман («ОБМАНУЛ») — трещина. Пятая разбивает линзу: забег кончается после приземления,
  ставится флаг `eye_boss.won` и открывается дуэль Алиби.
- Если забег кончился раньше (энергия, лента), Глаз побеждает: флаг `eye_boss.lost`
  (`EndingResolver.EyeBossLostFlag`), финал «Идеальный бросок».
- Выйти с уликами из финального забега нельзя. Сохранение посреди забега при загрузке начинает его заново.

## Формат `eye_lines.json` (файл Роли 5)

Куда класть: `Unity/Assets/_Project/Story/eye_lines.json`, затем `Tools > Story > Sync Campaign Content` (копия попадёт в
`Resources/Story` и в сборку). Без пересборки можно положить в `StreamingAssets/Story/eye_lines.json`.
Образец: `eye_lines.sample.json` рядом с этим файлом.

```json
{
  "schemaVersion": 1,
  "locale": "ru",
  "lines": [
    { "trigger": "read", "text": "Прочитан, {captain}. Как и в прошлый раз." },
    { "trigger": "read", "text": "У Сердца я читаю вас ещё легче.", "chapter": "chapter5" }
  ]
}
```

- `trigger` — один из: `run_start`, `confidence`, `read`, `read_streak_3`, `fooled`, `bluff`, `bluff_streak`,
  `repeat_move`, `low_madness`, `high_madness`, `run_end`, `boss_start`, `lens_crack`, `lens_shattered`, `boss_wins`.
- `text` — реплика. Подстановки: `{captain}`, `{confidence}`, `{streak}`, `{cracks}`, `{left}`, `{memory}`.
- `chapter` — необязательно: `prologue`, `chapter1`…`chapter6`. Реплики главы важнее общих.
- Реплики одного триггера идут по кругу.

Если файла нет, он битый или в нём нет какого-то триггера, берутся встроенные реплики (`EyeLineBook.Fallback`): игра
не падает. Неизвестные триггеры и пустые строки пишутся одним предупреждением в лог.

## Проверка

`Tools > Story > Check Eye Director and Campaign Walk` или batchmode
`-executeMethod Horse.Gameplay.Story.Editor.EyeDirectorChecks.Run`: настроения Глаза, `eye_lines.json` и запасные
реплики, финальный забег в обе стороны и проход кампании от выбора капитана до каждой из 4 концовок.
