using System;
using System.Collections.Generic;

namespace Horse.Core
{
    /// <summary>Четыре канонических финала Gambit's Eye из Gambits_Eye_README_Claude.md.</summary>
    public enum StoryEnding : byte
    {
        /// <summary>Повтор печати — «Седьмой виток».</summary>
        SeventhTurn = 0,
        /// <summary>Разбитое Сердце — «Свободное падение».</summary>
        FreeFall = 1,
        /// <summary>Новый договор — «Свидетель».</summary>
        Witness = 2,
        /// <summary>Глаз побеждает — «Идеальный бросок».</summary>
        PerfectRoll = 3,
    }

    /// <summary>Выбор игрока в Главе VI «Последний бросок».</summary>
    public enum EndingChoice : byte
    {
        None = 0,
        /// <summary>Повторить запечатывание → «Седьмой виток».</summary>
        SealAgain = 1,
        /// <summary>Разбить Сердце → «Свободное падение».</summary>
        ShatterHeart = 2,
        /// <summary>Изменить условие обряда → «Свидетель» (доступно при ≥4 картах Свидетеля и противоречии в Алиби).</summary>
        WitnessPact = 3,
    }

    /// <summary>Результат вычисления финала с полным объяснением сработавшей формулы.</summary>
    public sealed class EndingEvaluation
    {
        public StoryEnding Ending { get; internal set; }
        public EndingChoice AppliedChoice { get; internal set; }
        public string TitleRu { get; internal set; }
        public string SubtitleRu { get; internal set; }
        public string SummaryRu { get; internal set; }

        public bool WitnessUnlocked { get; internal set; }
        public bool PerfectRollForced { get; internal set; }

        public int SharedTestimonyCards { get; internal set; }
        public int TotalTestimonyCards { get; internal set; }
        public bool AlibiContradictionFound { get; internal set; }
        public int ClueCount { get; internal set; }
        public int TeamUnity { get; internal set; }
        public int AverageMadness { get; internal set; }
        public int CapturedHeroCount { get; internal set; }
        public IReadOnlyList<EndingChoice> AvailableChoices { get; internal set; }

        public override string ToString()
        {
            return Ending + " («" + TitleRu + "», WitnessUnlocked=" + WitnessUnlocked + ", ForcedPerfectRoll=" + PerfectRollForced + ")";
        }
    }

    /// <summary>
    /// Вычислитель 4 канонических финалов по формуле:
    /// 1) Карты показаний (Свидетель) ≥ 4 и найдено противоречие в Алиби → открыт «Свидетель» (Новый договор);
    /// 2) Разобщённость (TeamUnity ≤ 35) + мало улик (&lt; 3) + высокое безумие (среднее ≥ 60 или ≥ 2 захваченных) → «Идеальный бросок»;
    /// 3) Иначе выбор игрока → «Седьмой виток» (SealAgain) или «Свободное падение» (ShatterHeart).
    /// </summary>
    public static class EndingResolver
    {
        public const int MinWitnessCards = 4;
        public const int MaxUnityForPerfectRoll = 35;
        public const int MinCluesToResistPerfectRoll = 3;
        public const int MinAverageMadnessForPerfectRoll = 60;
        public const int MinCapturedHeroesForPerfectRoll = 2;

        /// <summary>
        /// Флаг StoryState: игрок проиграл финальный забег против Глаза в Главе VI (линза не разбита).
        /// Глаз побеждает, и финал всегда «Идеальный бросок», что бы ни было собрано раньше.
        /// </summary>
        public const string EyeBossLostFlag = "eye_boss.lost";

        /// <summary>Открыт ли финал «Свидетель»: ≥4 открытых карт показаний И найдено противоречие в Алиби.</summary>
        public static bool CanUnlockWitness(StoryState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            return state.SharedTestimonyCount >= MinWitnessCards && state.AlibiContradictionFound;
        }

        /// <summary>
        /// Навязывает ли Глаз трагический финал «Идеальный бросок»:
        /// разобщённость + мало улик + высокое безумие (при нераскрытом «Свидетеле»).
        /// </summary>
        public static bool IsPerfectRollForced(StoryState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (state.HasFlag(EyeBossLostFlag)) return true;
            if (CanUnlockWitness(state)) return false;

            bool disunited = state.TeamUnity <= MaxUnityForPerfectRoll;
            bool fewClues = state.Clues.Count < MinCluesToResistPerfectRoll;
            bool highMadness = state.AverageMadness >= MinAverageMadnessForPerfectRoll
                            || state.CapturedHeroCount >= MinCapturedHeroesForPerfectRoll;
            return disunited && fewClues && highMadness;
        }

        /// <summary>Возвращает доступные игроку варианты выбора в финальной сцене Главы VI.</summary>
        public static IReadOnlyList<EndingChoice> GetAvailableChoices(StoryState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (IsPerfectRollForced(state))
                return new[] { EndingChoice.SealAgain };

            if (CanUnlockWitness(state))
                return new[] { EndingChoice.SealAgain, EndingChoice.ShatterHeart, EndingChoice.WitnessPact };

            return new[] { EndingChoice.SealAgain, EndingChoice.ShatterHeart };
        }

        /// <summary>Вычисляет итоговый финал кампании по состоянию StoryState и выбору игрока.</summary>
        public static EndingEvaluation Resolve(StoryState state, EndingChoice? explicitChoice = null)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));

            bool witnessUnlocked = CanUnlockWitness(state);
            bool forcedPerfectRoll = IsPerfectRollForced(state);
            EndingChoice choice = explicitChoice ?? state.PlayerEndingChoice;

            StoryEnding ending;
            EndingChoice appliedChoice = choice;

            if (forcedPerfectRoll)
            {
                ending = StoryEnding.PerfectRoll;
                appliedChoice = EndingChoice.SealAgain;
            }
            else if (choice == EndingChoice.WitnessPact && witnessUnlocked)
            {
                ending = StoryEnding.Witness;
            }
            else if (choice == EndingChoice.ShatterHeart)
            {
                ending = StoryEnding.FreeFall;
            }
            else if (choice == EndingChoice.SealAgain)
            {
                ending = StoryEnding.SeventhTurn;
            }
            else
            {
                // Выбор ещё не зафиксирован: если открыт «Свидетель», по умолчанию ведём к нему, иначе «Седьмой виток»
                if (witnessUnlocked)
                {
                    ending = StoryEnding.Witness;
                    appliedChoice = EndingChoice.WitnessPact;
                }
                else
                {
                    ending = StoryEnding.SeventhTurn;
                    appliedChoice = EndingChoice.SealAgain;
                }
            }

            GetCanonTexts(ending, out string title, out string subtitle, out string summary);

            return new EndingEvaluation
            {
                Ending = ending,
                AppliedChoice = appliedChoice,
                TitleRu = title,
                SubtitleRu = subtitle,
                SummaryRu = summary,
                WitnessUnlocked = witnessUnlocked,
                PerfectRollForced = forcedPerfectRoll,
                SharedTestimonyCards = state.SharedTestimonyCount,
                TotalTestimonyCards = state.TestimonyCards.Count,
                AlibiContradictionFound = state.AlibiContradictionFound,
                ClueCount = state.Clues.Count,
                TeamUnity = state.TeamUnity,
                AverageMadness = state.AverageMadness,
                CapturedHeroCount = state.CapturedHeroCount,
                AvailableChoices = GetAvailableChoices(state),
            };
        }

        public static void GetCanonTexts(StoryEnding ending, out string titleRu, out string subtitleRu, out string summaryRu)
        {
            switch (ending)
            {
                case StoryEnding.SeventhTurn:
                    titleRu = "Седьмой виток";
                    subtitleRu = "Повтор печати";
                    summaryRu = "Команда вновь запирает Глаз. Герои просыпаются у ворот с памятью о петле, но цикл готов повториться — и признание капитана становится первым отличием от прошлого.";
                    break;
                case StoryEnding.FreeFall:
                    titleRu = "Свободное падение";
                    subtitleRu = "Разбитое Сердце";
                    summaryRu = "Петля рушится, сознания погибших освобождаются, но наружу вырывается неизвестная сила. Горько-свободный исход, открывающий новую дорогу.";
                    break;
                case StoryEnding.Witness:
                    titleRu = "Свидетель";
                    subtitleRu = "Новый договор";
                    summaryRu = "Семеро сопоставили показания и вскрыли противоречие в алиби Глаза. Условие обряда переписано: отныне Глаз не управляет выбором и не удерживает петлю — он лишь наблюдает.";
                    break;
                case StoryEnding.PerfectRoll:
                    titleRu = "Идеальный бросок";
                    subtitleRu = "Глаз побеждает";
                    summaryRu = "Разобщённая команда, утраченные улики и нарастающее безумие сыграли по расчёту Глаза. Он заставляет капитана вновь повторить старый выбор — как трагический итог решений, а не случайности.";
                    break;
                default:
                    titleRu = ending.ToString();
                    subtitleRu = string.Empty;
                    summaryRu = string.Empty;
                    break;
            }
        }
    }
}
