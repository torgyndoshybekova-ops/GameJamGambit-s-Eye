using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;

#if !NET5_0_OR_GREATER
namespace System.Runtime.CompilerServices
{
    [AttributeUsage(AttributeTargets.Method, Inherited = false)]
    internal sealed class ModuleInitializerAttribute : Attribute { }
}
#endif

namespace Horse.Core.Tests
{
    /// <summary>
    /// Тесты сюжетной подсистемы Gambit's Eye: StoryState, D20Roll, EndingResolver,
    /// StoryChapter/StoryRunner, MiniJson-сериализация и 4 секретных слова (Алгоритм, Аукцион, Свидетель, Алиби).
    /// Подключаются к раннеру автоматически через ModuleInitializer без правок Program.cs.
    /// </summary>
    internal static partial class Program
    {
        private static bool _storyTestsRan;

        [ModuleInitializer]
        internal static void RegisterAndRunStoryTests()
        {
            if (_storyTestsRan) return;
            _storyTestsRan = true;

            string[] cli = Environment.GetCommandLineArgs();
            string prevFilter = _filter;
            for (int i = 0; i < cli.Length; i++)
                if (cli[i] == "--filter" && i + 1 < cli.Length) _filter = cli[++i];

            RunStoryTests();
            _filter = prevFilter;
        }

        internal static void RunStoryTests()
        {
            Test("Story: 7 героев, безумие 0..100, захват Глазом и освобождение", StoryHeroesAndMadness);
            Test("Story: D20Roll — детерминизм Pcg32 и 6 диапазонов из README", StoryD20RangesAndDeterminism);
            Test("Story: D20Roll — модификаторы Алгоритма (угадано % + блефы) и пассивки 7 классов", StoryD20AlgorithmAndClassModifiers);
            Test("Story: Свидетель и Алиби — карты показаний и поиск противоречий", StoryWitnessAndAlibi);
            Test("Story: Аукцион — ставки монетами, жертва воспоминания и лоты", StoryAuctionMechanics);
            Test("Story: EndingResolver — все 4 финала по формуле", StoryEndingResolverFormula);
            Test("Story: проигрыш финальному Глазу навязывает «Идеальный бросок»", StoryEyeBossLostForcesPerfectRoll);
            Test("Story: StoryState JSON туда-обратно через MiniJson (детерминизм)", StoryStateMiniJsonRoundTrip);
            Test("Story: StoryChapter + StoryRunner — парсинг, валидация, эффекты и прохождение example_chapter.json", StoryChapterAndRunnerFlow);
            Test("Story: условия выборов (hide/disable), фолбэк веток D20 и пассивки Друида/Колдуна в раннере", StoryConditionsPassivesAndFallbacks);
        }

        // ================================================================== тесты сюжета

        private static void StoryEyeBossLostForcesPerfectRoll()
        {
            var st = new StoryState(9) { TeamUnity = 90 };
            for (int i = 0; i < 4; i++)
            {
                st.AddTestimony(new TestimonyCard { Id = "eye_card_" + i, Hero = (HeroClass)i, Title = "Карта " + i });
                st.ShareTestimony("eye_card_" + i);
            }
            st.SetFlag(StoryState.AlibiContradictionFlag, true);
            Check(EndingResolver.CanUnlockWitness(st), "до проигрыша «Свидетель» открыт");
            Check(EndingResolver.Resolve(st, EndingChoice.WitnessPact).Ending == StoryEnding.Witness, "до проигрыша финал «Свидетель»");

            st.SetFlag(EndingResolver.EyeBossLostFlag, true);
            Check(EndingResolver.IsPerfectRollForced(st), "проигрыш Глазу навязывает финал");
            Check(EndingResolver.Resolve(st, EndingChoice.WitnessPact).Ending == StoryEnding.PerfectRoll, "после проигрыша «Идеальный бросок»");
            Check(EndingResolver.Resolve(st, EndingChoice.ShatterHeart).Ending == StoryEnding.PerfectRoll, "и при любом выборе");
        }

        private static void StoryHeroesAndMadness()
        {
            Eq(7, HeroCatalog.Count, "ровно 7 героев");
            Eq(7, HeroCatalog.All.Count, "справочник 7 героев");
            foreach (HeroDefinition def in HeroCatalog.All)
            {
                Check(!string.IsNullOrEmpty(def.Id) && !string.IsNullOrEmpty(def.NameRu), "заполненный герой " + def.Class);
                Check(!string.IsNullOrEmpty(def.PassiveTitleRu) && !string.IsNullOrEmpty(def.ArcTitleRu), "пассивка и арка " + def.Id);
                Check(HeroCatalog.TryParse(def.Id, out HeroClass byId) && byId == def.Class, "парсинг по id " + def.Id);
                Check(HeroCatalog.TryParse(def.NameRu, out HeroClass byRu) && byRu == def.Class, "парсинг по рус. имени " + def.NameRu);
            }

            var st = new StoryState(42);
            Check(!st.HasChosenCaptain, "капитан ещё не выбран");
            st.SelectCaptain(HeroClass.Bard);
            Check(st.HasChosenCaptain && st.Captain == HeroClass.Bard && st.ActiveHero == HeroClass.Bard, "выбран капитан Бард");

            // Обычный герой: кламп 0..100 и захват на 100
            Eq(25, st.AddMadness(HeroClass.Bard, 25), "безумие Барда +25");
            Eq(0, st.AddMadness(HeroClass.Bard, -80), "кламп снизу в 0");
            Check(!st.IsCapturedByEye(HeroClass.Bard), "не захвачен при 0");

            Eq(100, st.AddMadness(HeroClass.Wizard, 140), "кламп сверху в 100");
            Check(st.IsCapturedByEye(HeroClass.Wizard), "при 100% Глаз захватывает героя");
            Eq(1, st.CapturedHeroCount, "1 захваченный герой");

            // Освобождение захваченного героя
            Check(st.LiberateHero(HeroClass.Wizard, 60), "освобождение вернуло true");
            Check(!st.IsCapturedByEye(HeroClass.Wizard) && st.GetMadness(HeroClass.Wizard) == 60, "после освобождения 60 и свободен");
            Eq(0, st.CapturedHeroCount, "0 захваченных");

            // Пассивка Воина «Зарубки щита»: −20% входящего безумия
            Eq(16, st.AddMadness(HeroClass.Fighter, 20), "Воин получает 16 вместо 20 (−20%)");
            Eq(20, st.AddMadness(HeroClass.Fighter, 5), "Воин получает 4 вместо 5 (минимум −1 при ≥5)");
        }

        private static void StoryD20RangesAndDeterminism()
        {
            // Проверка всех 20 граней без модификатора — строго диапазоны README: 1 / 2–5 / 6–10 / 11–16 / 17–19 / 20
            Eq(D20Band.CritFail, D20Roll.ClassifyBand(1, 0), "1 → CritFail");
            for (int r = 2; r <= 5; r++) Eq(D20Band.Fail, D20Roll.ClassifyBand(r, 0), r + " → Fail");
            for (int r = 6; r <= 10; r++) Eq(D20Band.SuccessWithCost, D20Roll.ClassifyBand(r, 0), r + " → SuccessWithCost");
            for (int r = 11; r <= 16; r++) Eq(D20Band.Success, D20Roll.ClassifyBand(r, 0), r + " → Success");
            for (int r = 17; r <= 19; r++) Eq(D20Band.HighSuccess, D20Roll.ClassifyBand(r, 0), r + " → HighSuccess");
            Eq(D20Band.CritSuccess, D20Roll.ClassifyBand(20, 0), "20 → CritSuccess");

            // Натуральная 1 всегда CritFail, натуральная 20 всегда CritSuccess даже при экстремальных модификаторах
            Eq(D20Band.CritFail, D20Roll.ClassifyBand(1, +5), "натуральная 1 при +5 → CritFail");
            Eq(D20Band.CritSuccess, D20Roll.ClassifyBand(20, -5), "натуральная 20 при −5 → CritSuccess");
            Eq(D20Band.Success, D20Roll.ClassifyBand(10, +2), "10 + 2 = 12 → Success");
            Eq(D20Band.Fail, D20Roll.ClassifyBand(6, -2), "6 − 2 = 4 → Fail");

            // Детерминизм через Pcg32 (одинаковый seed → одинаковая серия, разный seed → разная)
            var a = new StoryState(777);
            var b = new StoryState(777);
            var c = new StoryState(778);
            var seqA = new List<int>();
            var seqB = new List<int>();
            var seqC = new List<int>();
            for (int i = 0; i < 40; i++)
            {
                D20RollResult ra = D20Roll.Roll(a, HeroClass.Ranger, RollSkill.Track);
                D20RollResult rb = D20Roll.Roll(b, HeroClass.Ranger, RollSkill.Track);
                D20RollResult rc = D20Roll.Roll(c, HeroClass.Ranger, RollSkill.Track);
                Eq(i, ra.RollIndex, "счётчик бросков");
                Check(ra.NaturalRoll >= 1 && ra.NaturalRoll <= 20, "диапазон 1..20");
                seqA.Add(ra.NaturalRoll);
                seqB.Add(rb.NaturalRoll);
                seqC.Add(rc.NaturalRoll);
            }
            Check(seqA.SequenceEqual(seqB), "одинаковый seed даёт идентичную серию бросков D20");
            Check(!seqA.SequenceEqual(seqC), "разные seed дают разные серии бросков");
            Eq(40, a.RollCounter, "RollCounter продвинулся на 40");

            // Покрытие всех 6 диапазонов на 300 бросках
            var bands = new HashSet<D20Band>();
            var rng = new Pcg32(999UL, 17UL);
            for (int i = 0; i < 300; i++)
                bands.Add(D20Roll.Roll(rng, null, HeroClass.Fighter, RollSkill.General, false).Band);
            Eq(6, bands.Count, "на 300 бросках выпадают все 6 диапазонов D20");
        }

        private static void StoryD20AlgorithmAndClassModifiers()
        {
            // Получаем настоящий RunSummary от GameSession (проверяем прямую связку с Horse.Core)
            var session = new GameSession(21);
            Play(session, FoolBot(3), maxSeconds: 180);
            RunSummary fooledRun = session.Summary;
            Check(fooledRun.BluffCount >= 1 && fooledRun.GuessedPercent == 0, "забег с блефами и 0% угаданных");

            var st = new StoryState(10);
            st.RecordRun(fooledRun, applyStoryFallout: false);
            Check(st.LastRun.HasRun && st.LastRun.BluffCount == fooledRun.BluffCount && st.LastRun.GuessedPercent == 0, "AlgorithmSnapshot из RunSummary");

            // 0% угаданных (+2) + блефы (≥1 → +1..+3) + Чародей (+1 за блефы +2 за Chaos) → ограничено +5
            D20RollModifierBreakdown sorcMods = D20Roll.ComputeModifiers(st, HeroClass.Sorcerer, RollSkill.Chaos);
            Eq(2, sorcMods.AlgorithmGuessedDelta, "0% угаданных → +2");
            Check(sorcMods.AlgorithmBluffBonus >= 1, "блефы дают бонус Алгоритма");
            Eq(3, sorcMods.ClassBonus, "Чародей: +2 Chaos + 1 за блефы");
            Eq(5, sorcMods.TotalModifier, "итоговый модификатор ограничен +5");

            // Высокий % угаданных (78% → −2, без блефов)
            var readSession = new GameSession(21);
            Play(readSession, ReadBot(2), maxSeconds: 120);
            st.RecordRun(readSession.Summary, applyStoryFallout: false);
            Eq(100, st.LastRun.GuessedPercent, "100% угаданных");

            D20RollModifierBreakdown fighterMods = D20Roll.ComputeModifiers(st, HeroClass.Fighter, RollSkill.General);
            Eq(-3, fighterMods.AlgorithmGuessedDelta, "100% угаданных → −3");
            Eq(0, fighterMods.AlgorithmBluffBonus, "0 блефов → 0");
            Eq(-3, fighterMods.TotalModifier, "Воин без навыка получает −3 от Алгоритма");

            // Волшебник ослабляет штраф Алгоритма на +1 и получает +2 к Analysis
            D20RollModifierBreakdown wizMods = D20Roll.ComputeModifiers(st, HeroClass.Wizard, RollSkill.Analysis);
            Eq(-3, wizMods.AlgorithmGuessedDelta, "штраф Алгоритма −3");
            Eq(3, wizMods.ClassBonus, "Волшебник: +2 Analysis + 1 поправка формулы");
            Eq(0, wizMods.TotalModifier, "Волшебник компенсирует −3 на анализе");

            // Колдун при безумии ≥ 50 получает +2 на проверках Eye; при захвате на 100 — штраф −2
            st.SetMadness(HeroClass.Warlock, 55);
            D20RollModifierBreakdown warlockMid = D20Roll.ComputeModifiers(st, HeroClass.Warlock, RollSkill.Eye, useAlgorithmModifier: false);
            Eq(2, warlockMid.ClassBonus, "Колдун при безумии 55: +2 против Глаза");
            Eq(0, warlockMid.MadnessPenalty, "при 55 нет штрафа безумия");

            st.SetMadness(HeroClass.Warlock, 100);
            D20RollModifierBreakdown warlockCap = D20Roll.ComputeModifiers(st, HeroClass.Warlock, RollSkill.Eye, useAlgorithmModifier: false);
            Eq(-2, warlockCap.MadnessPenalty, "захваченный герой получает штраф −2");
        }

        private static void StoryWitnessAndAlibi()
        {
            var st = new StoryState(55, HeroClass.Bard);
            int startUnity = st.TeamUnity;

            // Скрытая карта показаний не идёт в SharedTestimonyCount и не даёт бонус сплочённости
            st.AddTestimony(new TestimonyCard
            {
                Id = "wit_warlock_pact",
                Hero = HeroClass.Warlock,
                Title = "Договор без подписи",
                Claim = "Покровитель — отделившаяся часть Глаза.",
                AlibiTag = "patron_is_eye",
                ContradictsTag = "external_demon",
                SharedWithParty = false,
            });
            Eq(1, st.TestimonyCards.Count, "1 карта всего");
            Eq(0, st.SharedTestimonyCount, "0 открытых карт");
            Eq(startUnity, st.TeamUnity, "скрытая карта не повышает сплочённость");

            // Открытие карты команде (с капитаном-Бардом → +5 сплочённости)
            Check(st.ShareTestimony("wit_warlock_pact"), "карта открыта");
            Eq(1, st.SharedTestimonyCount, "1 открытая карта");
            Eq(startUnity + 5, st.TeamUnity, "Бард даёт +5 сплочённости за открытое свидетельство");

            // Алиби Глаза + противоречащая улика
            st.RecordAlibi(new AlibiRecord
            {
                Id = "alibi_eye_solo",
                Claim = "Капитан запер Сердце в одиночку без согласия остальных.",
                AlibiTag = "captain_acted_alone",
            });
            st.AddClue(new StoryClue
            {
                Id = "clue_seven_notches",
                Title = "Семь зарубок на щите",
                AlibiTag = "seven_notches",
                ContradictsTag = "captain_acted_alone",
            });
            Check(!st.AlibiContradictionFound, "пока сопоставление не проведено, противоречие не зафиксировано");

            Check(st.CompareAlibi("alibi_eye_solo", "clue_seven_notches", "Семь зарубок опровергают вину одного капитана"), "найдено противоречие");
            Check(st.AlibiContradictionFound, "AlibiContradictionFound == true");
            Eq(1, st.Contradictions.Count, "1 зафиксированное противоречие");
            Check(!st.CompareAlibi("alibi_eye_solo", "clue_seven_notches"), "повторная проверка той же пары не дублирует запись");
        }

        private static void StoryAuctionMechanics()
        {
            var st = new StoryState(88, HeroClass.Fighter);
            Eq(5, st.Coins, "стартовые 5 монет");
            st.AddClue(new StoryClue { Id = "memory_oath", Title = "Клятва у ворот" });

            // Нельзя купить лот дороже баланса
            Check(!st.WinAuctionLot("lot_expensive", "Корона", 10), "не хватает монет");
            Eq(5, st.Coins, "баланс не изменился");

            // Покупка за монеты
            Check(st.WinAuctionLot("lot_map", "Карта без стен", 3), "лот куплен за 3 монеты");
            Eq(2, st.Coins, "осталось 2 монеты");
            Check(st.HasWonLot("lot_map") && st.AuctionsResolved == 1, "лот записан");

            // Покупка за воспоминание + безумие
            Check(st.WinAuctionLot("lot_amulet", "Амулет против Глаза", 0, "memory_oath", 15, HeroClass.Warlock), "лот куплен за воспоминание");
            Check(!st.HasClue("memory_oath"), "воспоминание-улика отдано Клинку");
            Check(st.HasFlag("sacrificed_memory_oath"), "флаг жертвы памяти выставлен");
            Eq(1, st.MemoriesSacrificed, "счётчик отданных воспоминаний");
            Eq(15, st.GetMadness(HeroClass.Warlock), "безумие Колдуна +15");
            Eq(2, st.WonLots.Count, "2 выигранных лота");
        }

        private static void StoryEndingResolverFormula()
        {
            // 1. «Свидетель» требует ≥4 открытых карт И противоречие в Алиби
            var wit = new StoryState(1);
            for (int i = 0; i < 4; i++)
            {
                wit.AddTestimony(new TestimonyCard
                {
                    Id = "wit_" + i,
                    Hero = (HeroClass)i,
                    Title = "Карта " + i,
                    SharedWithParty = true,
                });
            }
            Check(!EndingResolver.CanUnlockWitness(wit), "4 карты без противоречия в Алиби ещё НЕ открывают Свидетеля");
            Eq(StoryEnding.SeventhTurn, EndingResolver.Resolve(wit, EndingChoice.WitnessPact).Ending, "без Алиби выбор WitnessPact не срабатывает");

            // Скрытая 4-я карта + Алиби → всё ещё недостаточно (нужно ≥4 открытых!)
            wit.RecordAlibi(new AlibiRecord { Id = "alibi_1", AlibiTag = "solo" });
            wit.AddClue(new StoryClue { Id = "clue_1", ContradictsTag = "solo" });
            wit.AutoDetectAlibiContradictions();
            Check(wit.AlibiContradictionFound, "авто-проверка нашла противоречие в Алиби");
            Check(EndingResolver.CanUnlockWitness(wit), "4 открытых карты + Алиби → Свидетель открыт");

            EndingEvaluation evalWit = EndingResolver.Resolve(wit, EndingChoice.WitnessPact);
            Eq(StoryEnding.Witness, evalWit.Ending, "финал «Свидетель»");
            Eq("Свидетель", evalWit.TitleRu, "каноническое название «Свидетель»");
            Eq(3, evalWit.AvailableChoices.Count, "доступны все 3 выбора в Главе VI");

            // 2. «Идеальный бросок»: разобщённость (≤35) + мало улик (<3) + высокое безумие (среднее ≥60 или ≥2 захваченных)
            var tragic = new StoryState(2);
            tragic.TeamUnity = 25;
            for (int h = 0; h < HeroCatalog.Count; h++) tragic.SetMadness((HeroClass)h, 65);
            Check(EndingResolver.IsPerfectRollForced(tragic), "разобщённость + 0 улик + безумие 65 → Идеальный бросок");
            EndingEvaluation evalTragic = EndingResolver.Resolve(tragic, EndingChoice.ShatterHeart);
            Eq(StoryEnding.PerfectRoll, evalTragic.Ending, "Глаз перехватывает выбор → «Идеальный бросок»");
            Eq("Идеальный бросок", evalTragic.TitleRu, "каноническое название «Идеальный бросок»");

            // Альтернативное условие высокого безумия: 2 захваченных героя на 100%
            var twoCaptured = new StoryState(3) { TeamUnity = 30 };
            twoCaptured.SetMadness(HeroClass.Fighter, 100);
            twoCaptured.SetMadness(HeroClass.Bard, 100);
            Check(EndingResolver.IsPerfectRollForced(twoCaptured), "2 захваченных + разобщённость + мало улик → Идеальный бросок");

            // Если улик ≥ 3 — Идеальный бросок НЕ навязывается!
            tragic.AddClue(new StoryClue { Id = "c1" });
            tragic.AddClue(new StoryClue { Id = "c2" });
            tragic.AddClue(new StoryClue { Id = "c3" });
            Check(!EndingResolver.IsPerfectRollForced(tragic), "3 улики спасают от принудительного Идеального броска");

            // 3. Иначе выбор игрока → «Седьмой виток» / «Свободное падение»
            EndingEvaluation seal = EndingResolver.Resolve(tragic, EndingChoice.SealAgain);
            Eq(StoryEnding.SeventhTurn, seal.Ending, "SealAgain → «Седьмой виток»");
            Eq("Седьмой виток", seal.TitleRu, "название «Седьмой виток»");

            EndingEvaluation fall = EndingResolver.Resolve(tragic, EndingChoice.ShatterHeart);
            Eq(StoryEnding.FreeFall, fall.Ending, "ShatterHeart → «Свободное падение»");
            Eq("Свободное падение", fall.TitleRu, "название «Свободное падение»");
        }

        private static void StoryStateMiniJsonRoundTrip()
        {
            var s = new StoryState(2026, HeroClass.Sorcerer);
            s.SelectCaptain(HeroClass.Sorcerer);
            s.CurrentChapterId = "example_chapter";
            s.CurrentNodeId = "market_auction_medallion";
            s.SetMadness(HeroClass.Fighter, 35);
            s.SetMadness(HeroClass.Warlock, 100);
            s.SetArcStage(HeroClass.Sorcerer, 2);
            s.TeamUnity = 64;
            s.EyeAlert = 42;
            s.SetFlag("market_exposed", true);
            s.AddClue(new StoryClue { Id = "c_z", Title = "Улика Z", Description = "Описание", AlibiTag = "t1", ContradictsTag = "t0" });
            s.AddClue(new StoryClue { Id = "c_a", Title = "Улика A" });
            s.AddTestimony(new TestimonyCard { Id = "w_1", Hero = HeroClass.Bard, Title = "Песня", Claim = "Код", SharedWithParty = true });
            s.RecordAlibi(new AlibiRecord { Id = "a_1", Claim = "Алиби", AlibiTag = "t0" });
            s.AutoDetectAlibiContradictions();
            s.WinAuctionLot("lot_1", "Медальон", 2);
            s.RecordAlgorithmSnapshot(new AlgorithmSnapshot
            {
                HasRun = true,
                LevelId = "1-05",
                Distance = 48,
                Score = 920,
                ReadCount = 7,
                FooledCount = 3,
                GuessedPercent = 68,
                BluffCount = 2,
                BestFooledStreak = 2,
                Style = PlayStyle.RightHanded,
            }, applyStoryFallout: false);
            D20Roll.Roll(s, HeroClass.Sorcerer, RollSkill.Chaos);
            D20Roll.Roll(s, HeroClass.Sorcerer, RollSkill.Chaos);

            string json = s.ToJson(pretty: true);
            StoryState back = StoryState.FromJson(json);
            Eq(json, back.ToJson(pretty: true), "StoryState JSON 100% детерминирован туда-обратно");
            Eq(HeroClass.Sorcerer, back.Captain, "капитан сохранился");
            Eq(35, back.GetMadness(HeroClass.Fighter), "безумие Воина сохранилось");
            Check(back.IsCapturedByEye(HeroClass.Warlock), "захват Колдуна сохранился");
            Eq(68, back.LastRun.GuessedPercent, "процент Алгоритма сохранился");
            Eq(2, back.RollCounter, "RollCounter сохранился");
            Check(back.AlibiContradictionFound, "противоречие Алиби сохранилось");

            // Следующий бросок после загрузки JSON совпадает с броском на оригинале!
            D20RollResult rOrig = D20Roll.Roll(s, HeroClass.Sorcerer, RollSkill.Chaos);
            D20RollResult rBack = D20Roll.Roll(back, HeroClass.Sorcerer, RollSkill.Chaos);
            Eq(rOrig.NaturalRoll, rBack.NaturalRoll, "бросок после загрузки JSON идентичен оригиналу");
            Eq(rOrig.ClampedTotal, rBack.ClampedTotal, "итог броска идентичен");

            Throws<FormatException>(() => StoryState.FromJson("[]"), "не JSON-объект");
            Throws<FormatException>(() => StoryState.FromJson("{\"version\": 99}"), "версия из будущего");
        }

        private static void StoryChapterAndRunnerFlow()
        {
            // Проверяем парсинг реального файла example_chapter.json из репозитория
            string repoExample = FindExampleChapterPath();
            Check(repoExample != null && File.Exists(repoExample), "example_chapter.json должен существовать в репозитории");
            string rawJson = File.ReadAllText(repoExample);
            StoryChapter ch = StoryChapter.FromJson(rawJson);
            Eq("example_chapter", ch.ChapterId, "chapterId");
            Eq(3, ch.Nodes.Count, "3 узла в example_chapter");

            // Round-trip сериализация StoryChapter через MiniJson
            string reSerialized = ch.ToJson(false);
            StoryChapter chBack = StoryChapter.FromJson(reSerialized);
            Eq(reSerialized, chBack.ToJson(false), "StoryChapter JSON туда-обратно");

            // Запуск через StoryRunner: проверка подстановки {captain} и портрета Captain
            var st = new StoryState(1234, HeroClass.Wizard);
            st.SelectCaptain(HeroClass.Wizard);
            st.RecordAlgorithmSnapshot(new AlgorithmSnapshot { HasRun = true, GuessedPercent = 68, BluffCount = 3, Style = PlayStyle.Trickster }, false);

            var runner = new StoryRunner(ch, st);
            StoryNodeView v1 = runner.StartOrResume();
            Eq("market_arrival", v1.Node.Id, "стартовый узел");
            Check(v1.Lines[1].Text.Contains("Волшебник"), "токен {captain} подставил имя выбранного капитана");
            Check(st.HasClue("clue_upward_tracks"), "onEnter выдал улику");
            Eq(2, v1.Choices.Count, "2 выбора в первом узле");
            Check(v1.Choices[1].HasRoll && v1.Choices[1].RollPreview != null, "предпросмотр модификатора D20 доступен до броска");

            // Делаем бросок проверки Алиби
            StoryChoiceResolution res1 = runner.Choose("check_alibi_now");
            Check(res1.Roll != null, "выполнен бросок D20");
            Eq("market_auction_medallion", res1.NextNodeId, "переход на Аукцион");

            // Входим в узел Аукциона
            StoryNodeView v2 = runner.EnterNode(res1.NextNodeId);
            Eq(StoryNodeKind.Auction, v2.Node.Kind, "узел вида Auction");
            Check(v2.Auction != null && v2.Auction.LotId == "lot_captain_medallion", "карточка лота Аукциона загружена");
            Eq(3, v2.Choices.Count, "3 выбора на Аукционе");

            // Покупаем медальон монетами
            StoryChoiceResolution res2 = runner.Choose("bid_coins");
            Check(st.HasWonLot("lot_captain_medallion"), "медальон выигран на Аукционе");
            Eq(2, st.Coins, "списано 3 монеты из 5");
            Check(st.HasTestimony("wit_bard_song"), "получена карта Свидетеля Барда");
            Eq("market_nightfall", res2.NextNodeId, "переход к узлу забега");
            Eq("1-05", res2.RequestedRunLevelId, "запрошен уровень доски 1-05");

            // Входим в узел забега и проверяем портрет Captain → Wizard
            StoryNodeView v3 = runner.EnterNode(res2.NextNodeId);
            Check(v3.TriggersBoardRun && v3.Node.RunLevelId == "1-05", "узел запускает забег 1-05");
            Eq("Wizard", v3.Lines[1].PortraitId, "портрет Captain разрешился в Wizard");
            StoryChoiceResolution res3 = runner.ContinueLinear();
            Check(res3.ChapterCompleted && res3.RequestedRunLevelId == "1-05", "глава завершается с передачей уровня");

            // Проверка валидации битого JSON
            Throws<ArgumentException>(() => StoryChapter.FromJson("{\"chapterId\":\"bad\",\"entryNodeId\":\"missing\",\"nodes\":[{\"id\":\"a\"}]}"), "битый entryNodeId");
            Throws<ArgumentException>(() => StoryChapter.FromJson("{\"chapterId\":\"bad\",\"entryNodeId\":\"a\",\"nodes\":[{\"id\":\"a\",\"nextNodeId\":\"ghost\"}]}"), "битый nextNodeId");
            Throws<FormatException>(() => StoryChapter.FromJson("{\"chapterId\":\"bad\",\"entryNodeId\":\"a\",\"nodes\":[{\"id\":\"a\",\"kind\":\"unknown\"}]}"), "неизвестный kind");
        }

        private static void StoryConditionsPassivesAndFallbacks()
        {
            // Фолбэк диапазонов D20, когда сценарист указал только fail/cost/success
            var partial = new StoryChoice { Id = "p" };
            partial.Outcomes[D20Band.Fail] = new StoryRollOutcome { Text = "F" };
            partial.Outcomes[D20Band.SuccessWithCost] = new StoryRollOutcome { Text = "C" };
            partial.Outcomes[D20Band.Success] = new StoryRollOutcome { Text = "S" };
            Eq("F", partial.ResolveOutcome(D20Band.CritFail).Text, "critFail → fail");
            Eq("S", partial.ResolveOutcome(D20Band.HighSuccess).Text, "high → success");
            Eq("S", partial.ResolveOutcome(D20Band.CritSuccess).Text, "crit → success");

            // Глава с условиями hide/disable и финальным узлом kind="ending"
            const string chapterJson = @"{
              ""formatVersion"": 1,
              ""chapterId"": ""test_ch6"",
              ""title"": ""Глава VI"",
              ""entryNodeId"": ""final_choice"",
              ""nodes"": [
                {
                  ""id"": ""final_choice"",
                  ""kind"": ""ending"",
                  ""title"": ""Последний бросок"",
                  ""text"": ""Глаз ждёт выбора."",
                  ""choices"": [
                    {
                      ""id"": ""witness_pact"",
                      ""text"": ""Изменить условие обряда"",
                      ""conditions"": {
                        ""minTestimonyCards"": 4,
                        ""requireAlibiContradiction"": true,
                        ""lockedBehavior"": ""disable"",
                        ""lockedReason"": ""Нужны 4 карты Свидетеля и противоречие в Алиби""
                      },
                      ""effects"": [ { ""type"": ""endingChoice"", ""choice"": ""WitnessPact"" } ]
                    },
                    {
                      ""id"": ""secret_bluff_option"",
                      ""text"": ""Скрытый блеф"",
                      ""conditions"": {
                        ""minLastRunBluffs"": 3,
                        ""lockedBehavior"": ""hide""
                      },
                      ""effects"": [ { ""type"": ""endingChoice"", ""choice"": ""ShatterHeart"" } ]
                    },
                    {
                      ""id"": ""seal_again"",
                      ""text"": ""Повторить печать"",
                      ""effects"": [ { ""type"": ""endingChoice"", ""choice"": ""SealAgain"" } ]
                    }
                  ]
                }
              ]
            }";

            StoryChapter ch = StoryChapter.FromJson(chapterJson);
            var st = new StoryState(99, HeroClass.Druid);
            var runner = new StoryRunner(ch, st);
            StoryNodeView viewLocked = runner.StartOrResume();
            Eq(2, viewLocked.Choices.Count, "скрытый выбор (hide) не показан, заблокированный (disable) виден");
            Check(!viewLocked.Choices[0].IsEnabled, "WitnessPact заблокирован без 4 карт и Алиби");
            Eq("Нужны 4 карты Свидетеля и противоречие в Алиби", viewLocked.Choices[0].LockedReason, "причина блокировки");
            Throws<InvalidOperationException>(() => runner.Choose("witness_pact"), "нельзя выбрать заблокированный вариант");

            // Разблокируем Свидетеля и скрытый блеф
            for (int i = 0; i < 4; i++)
                st.AddTestimony(new TestimonyCard { Id = "t_" + i, Hero = (HeroClass)i, SharedWithParty = true });
            st.RecordAlibi(new AlibiRecord { Id = "al", AlibiTag = "x" });
            st.AddClue(new StoryClue { Id = "cl", ContradictsTag = "x" });
            st.AutoDetectAlibiContradictions();
            st.RecordAlgorithmSnapshot(new AlgorithmSnapshot { HasRun = true, BluffCount = 4, GuessedPercent = 20 }, false);

            StoryNodeView viewOpen = runner.GetCurrentView();
            Eq(3, viewOpen.Choices.Count, "все 3 выбора видны после выполнения условий");
            Check(viewOpen.Choices[0].IsEnabled, "WitnessPact разблокирован");
            StoryChoiceResolution res = runner.Choose("witness_pact");
            Check(res.ResolvedEnding != null && res.ResolvedEnding.Ending == StoryEnding.Witness, "выбор WitnessPact даёт финал «Свидетель»");

            // Проверяем пассивку Друида (SuccessWithCost снижает рост безумия на 3) на подобранном seed
            const string druidJson = @"{
              ""chapterId"": ""druid_test"",
              ""title"": ""Друид"",
              ""entryNodeId"": ""n1"",
              ""nodes"": [{
                ""id"": ""n1"",
                ""hero"": ""Druid"",
                ""text"": ""Корни"",
                ""choices"": [{
                  ""id"": ""calm"",
                  ""text"": ""Успокоить"",
                  ""roll"": { ""hero"": ""Druid"", ""skill"": ""General"", ""useAlgorithmModifier"": false },
                  ""outcomes"": {
                    ""cost"": { ""text"": ""Цена"", ""effects"": [{ ""type"": ""madness"", ""hero"": ""Druid"", ""delta"": 8 }] }
                  }
                }]
              }]
            }";
            StoryChapter dCh = StoryChapter.FromJson(druidJson);
            bool testedDruidCost = false;
            for (int seed = 1; seed <= 200 && !testedDruidCost; seed++)
            {
                var probe = new StoryState(seed, HeroClass.Druid);
                var dr = new StoryRunner(dCh, probe);
                dr.StartOrResume();
                StoryChoiceResolution r = dr.Choose("calm");
                if (r.Roll.Band == D20Band.SuccessWithCost)
                {
                    Eq(5, probe.GetMadness(HeroClass.Druid), "Друид: при Успехе с ценой безумие 8 − 3 = 5");
                    testedDruidCost = true;
                }
            }
            Check(testedDruidCost, "нашли seed с диапазоном SuccessWithCost для проверки пассивки Друида");
        }

        private static string FindExampleChapterPath()
        {
            string dir = AppContext.BaseDirectory;
            for (int depth = 0; depth < 8 && !string.IsNullOrEmpty(dir); depth++)
            {
                string candidate = Path.Combine(dir, "Unity", "Assets", "_Project", "Scripts", "Story", "Resources", "Story", "example_chapter.json");
                if (File.Exists(candidate)) return candidate;
                dir = Path.GetDirectoryName(dir);
            }
            string cwd = Directory.GetCurrentDirectory();
            for (int depth = 0; depth < 6 && !string.IsNullOrEmpty(cwd); depth++)
            {
                string candidate = Path.Combine(cwd, "Unity", "Assets", "_Project", "Scripts", "Story", "Resources", "Story", "example_chapter.json");
                if (File.Exists(candidate)) return candidate;
                cwd = Path.GetDirectoryName(cwd);
            }
            return null;
        }
    }
}
