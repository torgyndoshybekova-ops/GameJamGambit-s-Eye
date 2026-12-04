using Horse.Core;

namespace Horse.Gameplay
{
    /// <summary>
    /// Единый файл всех текстовых заглушек UI (версия 0.7.2).
    /// Финальные формулировки пишет капитан — достаточно отредактировать строки здесь.
    /// </summary>
    public static class GameStrings
    {
        // ---- Главное меню
        public const string GameTitle = "GAMBIT'S EYE";
        public const string MenuSubtitle = "В этот раз бросьте иначе";
        public const string BtnPlay = "Играть";
        public const string BtnEndless = "Бесконечный режим";
        public const string BtnSettings = "Настройки";
        public const string BtnQuit = "Выход";
        public const string BtnLevelMap = "Карта уровней";
        public const string BtnHeroFormat = "Герой: {0}";
        public const string MenuStarsFormat = "★ {0} / {1}";
        public const string MenuEndlessRecordFormat = "Рекорд: {0}";

        // ---- Карта уровней (Глава 1)
        public const string Chapter1Title = "ГЛАВА 1";
        public const string Chapter1Subtitle = "20 островов сна";
        public const string BtnBackToMenu = "Меню";
        public const string MapScrollHint = "Тяни вверх и вниз, чтобы прокрутить карту";
        public const string MapLevelHeaderFormat = "Уровень {0}  •  {1}";
        public const string MapGoalFormat = "Цель: дойди до ряда {0}";
        public const string MapGoalMarksFormat = "Цель: собери {0}";
        public const string MapBestScoreFormat = "Лучший счёт: {0}";
        public const string MapNotPlayedYet = "Ещё не пройден";
        public const string MapLockedHint = "Пройди предыдущий остров, чтобы открыть";
        public const string BtnStartLevel = "Играть";

        // ---- Настройки (переехали в Главное меню)
        public const string SettingsTitle = "НАСТРОЙКИ";
        public const string SettingsRowTheme = "ТЕМА";
        public const string SettingsRowTiles = "ПЛИТКИ";
        public const string SettingsRowBackground = "ФОН";
        public const string SettingsRowGraphics = "ГРАФИКА";
        public const string SettingsRowIntro = "ПОКАЗЫВАТЬ ИНТРО";
        public const string SettingsRowWidth = "ШИРИНА";
        public const string OptThemeDream = "Dream";
        public const string OptThemeDungeon = "Dungeon";
        public const string OptTileJelly = "Желе";
        public const string OptTileHoney = "Мёд";
        public const string OptBgParrish = "Пэрриш";
        public const string OptBgDungeon = "Подземелье";
        public const string OptQualityHigh = "Обычн";
        public const string OptQualityFast = "Лёгкий";
        public const string OptOn = "Вкл";
        public const string OptOff = "Выкл";
        public const string BtnClose = "Закрыть";

        // ---- Пауза в игре (иконка шестерёнки)
        public const string PauseTitle = "ПАУЗА";
        public const string PauseLevelFormat = "Уровень {0}  •  {1}";
        public const string PauseEndlessLabel = "Бесконечный режим";
        public const string BtnResume = "Продолжить";
        public const string BtnRetry = "Ещё раз";
        public const string BtnMap = "Карта";
        public const string BtnMainMenu = "В меню";
        public const string BtnFinishRun = "Завершить забег";

        // ---- Игровой HUD
        public const string HudEnergy = "ЭНЕРГИЯ";
        public const string HudScore = "СЧЁТ";
        public const string HudStreakFormat = "СЕРИЯ {0}/{1}";
        public const string HudCourageFormat = "КУРАЖ  •  СЕРИЯ {0}";
        public const string HudGoalFormat = "Дойди до ряда {1}  •  {0}/{1}";
        public const string HudGoalMarksTitleFormat = "Собери {0}";
        public const string HudGoalMarksProgressFormat = "Собрано {0} из {1}";
        public const string HudGoalMarksInlineFormat = "Собери {2}  •  {0}/{1}";
        public const string HudTutorial = "Клик или клавиши A W S D / стрелки";
        public const string HudEyeFormat = "АЛГОРИТМ ГЛАЗА {0}%";
        public const string FeedbackPredicted = "ПРОЧИТАН!";
        public const string FeedbackFooled = "ОБМАНУЛ!";
        public const string FeedbackBluff = "БЛЕФ!";

        // ---- Враги на доске: имена из Story/enemy-names.ru.json и Docs/ENEMY_NAMES.md, у каждой реплики — кто бьёт
        public const string EnemyBoggleName = "Смазень";
        public const string EnemyQuicklingName = "Скокрень";
        public const string EnemyDarklingName = "Тенегран";
        public const string EnemyMagminName = "Магмин";
        public const string EnemyMimicName = "Мимик";
        public const string EnemyGargoyleName = "Горгулья";
        public const string EnemyWispName = "Блуждающий огонёк";
        public const string EnemySlip = EnemyBoggleName + ": масло, вы поскользнулись";
        public const string EnemyGlue = EnemyBoggleName + ": клей, следующий ход дороже";
        public const string EnemyGrab = EnemyMimicName + ": захват!";
        public const string EnemyBurn = EnemyMagminName + ": вы горите!";
        public const string EnemyDagger = EnemyQuicklingName + ": вихрь кинжалов";
        public const string EnemyDarklingDagger = EnemyDarklingName + ": кинжал на свету";
        public const string EnemyLavaBlast = EnemyMagminName + ": взрыв лавы";
        public const string EnemyPseudopod = EnemyMimicName + ": удар псевдоподией";
        public const string EnemyAcidBite = EnemyMimicName + ": кислотный укус";
        public const string EnemyAmbush = EnemyDarklingName + ": удар из тени";
        public const string EnemyDeathFlash = EnemyDarklingName + ": вспышка ослепила прогноз";
        public const string EnemyStoneBite = EnemyGargoyleName + ": статуя ожила и укусила";
        public const string EnemyClaws = EnemyGargoyleName + ": удар когтями";
        public const string EnemyShock = EnemyWispName + ": удар молнией";
        public const string EnemyLifeDrain = EnemyWispName + " вытянул энергию";
        public const string EnemyStatusHeld = "Удержан";
        public const string EnemyStatusGlueFormat = "Клей: −{0} за ход";
        public const string EnemyStatusBurnFormat = "Горение, ходов: {0}";

        // ---- Экран «Уровень пройден»
        public const string LevelCompleteTitle = "УРОВЕНЬ ПРОЙДЕН";
        public const string NewRecordBadge = "НОВЫЙ РЕКОРД!";
        public const string NextStarScoreFormat = "Следующая ★: {0} очков";
        public const string NextStarScoreAndBluffsFormat = "Следующая ★: {0} очков и {1} блеф.";
        public const string AllStarsEarned = "Все звёзды собраны!";
        public const string BtnNext = "Дальше";

        // ---- Экран «Не вышло»
        public const string LevelFailedTitle = "НЕ ВЫШЛО";
        public const string FailProgressFormat = "Пройдено {0} из {1} рядов";
        public const string FailProgressMarksFormat = "Собрано {0} из {1}";
        public const string FailReasonEnergy = "Закончилась энергия";
        public const string FailReasonSwept = "Доска ушла вперёд";
        public const string FailReasonQuit = "Попытка прервана";
        public const string FailReasonGeneric = "Попробуй ещё раз";

        // ---- Досье (краткое на «Не вышло» и полное в бесконечном режиме)
        public const string DossierTitle = "ДОСЬЕ";
        public const string MetricScore = "СЧЁТ";
        public const string MetricGuessed = "УГАДАНО";
        public const string MetricBluffs = "БЛЕФЫ";
        public const string MetricDash = "—";
        public const string StyleFormat = "СТИЛЬ  •  {0}";
        public const string TotalScoreFormat = "СЧЁТ  {0}";
        public const string EndlessRestartHint = "Коснитесь, чтобы начать снова";
        public const string BtnExport = "Экспорт";
        public const string StatsSaveError = "Статистику пока не удалось записать";
        public const string StatsExportError = "Не удалось экспортировать статистику";
        public const string StatsJsonCopied = "JSON скопирован";

        // ---- Склонение и форматирование целей уровня (Horse.Core 0.6.1: ReachRow / CollectMarks)
        public static string FormatMarksCount(int count)
        {
            int mod100 = count % 100;
            int mod10 = count % 10;
            if (mod100 >= 11 && mod100 <= 14) return $"{count} меток";
            if (mod10 == 1) return $"{count} метку";
            if (mod10 >= 2 && mod10 <= 4) return $"{count} метки";
            return $"{count} меток";
        }

        public static string FormatMapGoal(LevelGoalType type, int target) =>
            type == LevelGoalType.CollectMarks
                ? string.Format(MapGoalMarksFormat, FormatMarksCount(target))
                : string.Format(MapGoalFormat, target);

        public static string FormatHudGoalTitle(LevelGoalType type, int target) =>
            type == LevelGoalType.CollectMarks
                ? string.Format(HudGoalMarksTitleFormat, FormatMarksCount(target))
                : $"Дойди до ряда {target}";

        public static string FormatHudGoalInline(LevelGoalType type, int progress, int target) =>
            type == LevelGoalType.CollectMarks
                ? string.Format(HudGoalMarksInlineFormat, progress, target, FormatMarksCount(target))
                : string.Format(HudGoalFormat, progress, target);

        public static string FormatFailProgress(LevelGoalType type, int progress, int target) =>
            type == LevelGoalType.CollectMarks
                ? string.Format(FailProgressMarksFormat, progress, FormatMarksCount(target))
                : string.Format(FailProgressFormat, progress, target);
    }
}
