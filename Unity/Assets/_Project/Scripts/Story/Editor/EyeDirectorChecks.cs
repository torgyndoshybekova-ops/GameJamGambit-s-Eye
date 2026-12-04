using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Horse.Core;
using Horse.Gameplay.Gambit;
using Horse.Gameplay.Story.Eye;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Horse.Gameplay.Story.Editor
{
    /// <summary>
    /// Проверки Глаза и сквозной проход кампании (batchmode: -executeMethod Horse.Gameplay.Story.Editor.EyeDirectorChecks.Run).
    /// 1) EyeMind / EyeLens / EyeLineBook: настроения, триггеры, eye_lines.json и запасные реплики без падений.
    /// 2) Финальный забег Главы VI: победа → дуэль Алиби, провал → «Идеальный бросок».
    /// 3) Автопроход: меню кампании → капитан → пролог → главы I–VI → концовка, по-настоящему, без прыжков по главам,
    ///    для каждой из 4 концовок. Любой экран, на котором проход застрял, — обрыв (ОБРЫВ в отчёте).
    /// </summary>
    public static class EyeDirectorChecks
    {
        const int MaxSteps = 4000;

        [MenuItem("Tools/Story/Check Eye Director and Campaign Walk")]
        public static void Run()
        {
            CheckMind();
            CheckLens();
            CheckLineBook();
            CheckDirectorOnRealSession();
            CheckWorldEye();
            CheckCampaignReactions();
            CheckFinalEyeRun(win: true);
            CheckFinalEyeRun(win: false);

            var report = new StringBuilder();
            var failures = new List<string>();
            foreach (StoryEnding target in new[] { StoryEnding.SeventhTurn, StoryEnding.FreeFall, StoryEnding.Witness, StoryEnding.PerfectRoll })
            {
                WalkResult walk = Walk(target);
                report.Append(walk.Report);
                if (!walk.Completed) failures.Add(target + ": " + walk.Break);
                else if (walk.Ending != target) failures.Add(target + ": дошли до " + walk.Ending);
            }
            Debug.Log("Campaign walk report:\n" + report);
            Require(failures.Count == 0, "Campaign walk broke: " + string.Join(" | ", failures));
            Debug.Log("EyeDirectorChecks PASSED: EyeMind, EyeLens, eye_lines.json fallback, final Eye run (win → Alibi, loss → Perfect Roll), campaign walk to all 4 endings.");
        }

        // ------------------------------------------------------------------ EyeMind / EyeLens / EyeLineBook

        static void CheckMind()
        {
            var mind = new EyeMind(70);
            Require(mind.BeginRun(5, boss: false).Trigger == EyeTrigger.LowMadness, "низкое безумие капитана → low_madness");
            Require(new EyeMind().BeginRun(80, false).Trigger == EyeTrigger.HighMadness, "высокое безумие → high_madness");
            Require(new EyeMind().BeginRun(40, true).Trigger == EyeTrigger.BossStart, "финальный забег → boss_start");

            EyeBeat before = mind.OnWindow(isMimic: true, confidencePercent: 80, predictionShown: false);
            Require(before.Mood == EyeMood.Confident && before.Confidence == 80 && before.Trigger == EyeTrigger.Confidence,
                "80% triggers the confident line: " + before);
            Require(mind.OnWindow(true, 55, false).Trigger == EyeTrigger.Unsure, "55% triggers fork.unsure");
            Require(mind.OnWindow(true, 56, false).Trigger == null, "56% is above the unsure limit");
            Require(mind.OnWindow(false, 0, false).Trigger == null, "No fork means no confidence line");

            EyeBeat read = mind.OnMove(MoveOutcome.Read, JumpDir.LongLeft);
            Require(read.Mood == EyeMood.Triumphant && read.Trigger == EyeTrigger.Read, "прочитал → торжество: " + read);
            mind.OnWindow(true, 50, false);
            mind.OnMove(MoveOutcome.Read, JumpDir.WideLeft);
            mind.OnWindow(true, 50, false);
            EyeBeat third = mind.OnMove(MoveOutcome.Read, JumpDir.LongRight);
            Require(third.Trigger == EyeTrigger.ReadStreak && mind.ReadStreak == 3, "3 угадывания подряд → read_streak_3: " + third);

            mind.OnWindow(true, 40, false);
            EyeBeat crack = mind.OnMove(MoveOutcome.Fooled, JumpDir.WideRight);
            Require(crack.Mood == EyeMood.Cracked && crack.Trigger == EyeTrigger.Fooled, "обманули → трещина: " + crack);

            var bluffer = new EyeMind(70);
            bluffer.BeginRun(40, false);
            bluffer.OnWindow(true, 85, false);
            EyeBeat angry = bluffer.OnMove(MoveOutcome.Fooled, JumpDir.LongLeft);
            Require(angry.Mood == EyeMood.Angry && angry.Trigger == EyeTrigger.Bluff, "блеф при уверенности 85% → злость: " + angry);
            bluffer.OnWindow(true, 90, false);
            EyeBeat afraid = bluffer.OnMove(MoveOutcome.Fooled, JumpDir.LongRight);
            Require(afraid.Mood == EyeMood.Afraid && afraid.Trigger == EyeTrigger.Bluff, "two bluffs provoke fear without a three-move line");
            bluffer.OnWindow(true, 90, false);
            Require(bluffer.OnMove(MoveOutcome.Fooled, JumpDir.LongLeft).Trigger == EyeTrigger.BluffStreak,
                "three tricks trigger fooled.streak3");
            bluffer.OnWindow(true, 60, false);
            Require(bluffer.Mood == EyeMood.Afraid, "страх держится до следующего «прочитал»");
            bluffer.OnMove(MoveOutcome.Read, JumpDir.LongRight);
            Require(bluffer.Mood == EyeMood.Triumphant, "прочитал снимает страх");

            var open = new EyeMind(70);
            open.BeginRun(40, false);
            open.OnWindow(true, 95, predictionShown: true);
            Require(open.OnMove(MoveOutcome.Fooled, JumpDir.LongLeft).Trigger == EyeTrigger.Fooled,
                "при открытом прогнозе (карта Аукциона) обман не считается блефом");

            var repeat = new EyeMind();
            repeat.BeginRun(40, false);
            repeat.OnMove(MoveOutcome.Hit, JumpDir.WideLeft);
            Require(repeat.OnMove(MoveOutcome.Hit, JumpDir.WideLeft).Trigger == EyeTrigger.RepeatMove, "повтор хода → repeat_move");
            Require(repeat.OnMove(MoveOutcome.Hit, JumpDir.WideLeft).Trigger == null, "повтор не комментируется каждый ход");
            Require(repeat.OnMove(MoveOutcome.Rejected, JumpDir.LongLeft).Trigger == null, "отклонённый ход не меняет Глаз");
        }

        static void CheckLens()
        {
            var lens = new EyeLens();
            Require(!lens.Register(MoveOutcome.Read) && !lens.Register(MoveOutcome.Hit), "трещину даёт только обман");
            for (int i = 0; i < EyeLens.MaxCracks - 1; i++) lens.Register(MoveOutcome.Fooled);
            Require(!lens.IsShattered && lens.Remaining == 1, "после 4 обманов линза держится");
            Require(lens.Register(MoveOutcome.Fooled) && lens.IsShattered, "5-й обман разбивает линзу");
            Require(!lens.Register(MoveOutcome.Fooled) && lens.Cracks == EyeLens.MaxCracks, "больше 5 трещин не бывает");
        }

        static void CheckLineBook()
        {
            var values = new Dictionary<string, string> { ["captain"] = "Бард", ["confidence"] = "77", ["cracks"] = "2", ["left"] = "3", ["memory"] = "120", ["streak"] = "3" };

            foreach (string json in new[] { null, "", "{ это не JSON", "{\"schemaVersion\":1}", "[1,2,3]" })
            {
                EyeLineBook book = null;
                try { book = EyeLineBook.FromJson(json); }
                catch (Exception ex) { Require(false, "битый eye_lines.json не должен ронять игру: " + ex.Message); }
                foreach (string trigger in EyeTrigger.All)
                    Require(!string.IsNullOrEmpty(book.Next(trigger, "chapter1", values)), "запасная реплика для " + trigger + " при json=" + (json ?? "null"));
            }

            const string partial = @"{
  ""schemaVersion"": 1, ""locale"": ""ru"",
  ""lines"": [
    { ""trigger"": ""read"", ""text"": ""Файл: прочитан, {captain}."" },
    { ""trigger"": ""read"", ""text"": ""Файл: глава VI."", ""chapter"": ""chapter6"" },
    { ""trigger"": ""confidence"", ""text"": ""Файл: {confidence}%"" },
    { ""trigger"": ""shout"", ""text"": ""неизвестный триггер"" },
    { ""trigger"": ""fooled"", ""text"": """" }
  ]
}";
            EyeLineBook authored = EyeLineBook.FromJson(partial, "test");
            Require(authored.AuthoredCount == 3, "из файла взято 3 реплики, взято: " + authored.AuthoredCount);
            Require(authored.Problems.Count == 2, "неизвестный триггер и пустой текст попали в Problems: " + string.Join("; ", authored.Problems));
            Require(authored.Next(EyeTrigger.Read, "chapter2", values) == "Файл: прочитан, Бард.", "реплика из файла с подстановкой капитана");
            Require(authored.Next(EyeTrigger.Read, "chapter6", values) == "Файл: глава VI.", "реплика главы важнее общей");
            Require(authored.Next(EyeTrigger.Confidence, null, values) == "Файл: 77%", "уверенность из файла");
            string fallbackFooled = authored.Next(EyeTrigger.Fooled, null, values);
            Require(!authored.IsAuthored(EyeTrigger.Fooled) && !string.IsNullOrEmpty(fallbackFooled), "нет в файле → запасная реплика");

            EyeLineBook fallback = EyeLineBook.FromJson(null);
            string a = fallback.Next(EyeTrigger.Read), b = fallback.Next(EyeTrigger.Read);
            Require(a != b, "реплики одного триггера идут по кругу, без повтора подряд");
            Require(fallback.Next(EyeTrigger.LensCrack, null, values).IndexOf('{') < 0, "подстановки заполнены");
            Require(EyeLineBook.Load() != null, "загрузка из стандартных мест не падает");
        }

        static void CheckDirectorOnRealSession()
        {
            var host = new GameObject("EyeDirectorCheck") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                var eye = host.AddComponent<EyeDirector>();
                eye.Configure(persistMemory: false);
                int beats = 0, confidence = 0, reads = 0, fooled = 0;
                eye.Beat += (beat, line) =>
                {
                    beats++;
                    if (beat.Mood == EyeMood.Confident && beat.Confidence > 0) confidence++;
                    if (beat.Mood == EyeMood.Triumphant) reads++;
                    if (beat.Mood is EyeMood.Cracked or EyeMood.Angry or EyeMood.Afraid) fooled++;
                };
                var state = new StoryState(5);
                state.SelectCaptain(HeroClass.Bard);
                var session = new GameSession(4242);
                eye.Attach(session, state, "chapter1");
                Require(eye.IsAttached && eye.IsOverlayVisible && !string.IsNullOrEmpty(eye.CurrentLine), "Глаз виден с первой репликой");
                session.Start();
                PlayMarks(session, new System.Random(7), 600);
                if (session.IsRunning) session.Quit();
                Require(!eye.IsAttached, "после конца забега Глаз отписался");
                Require(confidence > 0 && reads + fooled > 0, $"Глаз реагировал на развилки: уверенность {confidence}, прочитал {reads}, обманули {fooled}");
                Require(eye.Memory.Runs == 1 && eye.Memory.Moves > 0, "забег попал в память Глаза за кампанию");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        static void CheckWorldEye()
        {
            var shader = Resources.Load<Shader>("GambitEye/EyeLens");
            Require(shader && !ShaderUtil.ShaderHasError(shader), "The board eye has its URP Shader Graph");
            var host = new GameObject("EyeWorldCheck") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                var camera = host.AddComponent<Camera>();
                GambitEyeView eye = GambitEyeView.Create(host.transform, camera, cell => new Vector3(cell.Col, 0f, cell.Row));
                Require(eye != null && !eye.gameObject.activeSelf, "The board owns the eye and shows it when the run starts");
                eye.Begin();
                var renderers = eye.GetComponentsInChildren<MeshRenderer>(true);
                var iris = renderers.Single(r => r.name == "Iris");
                Require(iris.enabled && iris.sharedMaterial.shader == shader, "The iris is a world-space mesh");
                Require(renderers.Count(r => r.name.StartsWith("Heart ring ", StringComparison.Ordinal)) == 7,
                    "Exactly seven metal rings");
                Require(eye.GetComponentsInChildren<ParticleSystem>().Length == 2, "Fire and sparks use two particle systems");
                eye.SetConfidence(.88f);
                eye.LookAt(new Cell(4, 2));
                eye.React(EyeReaction.Read);
                eye.React(EyeReaction.Fooled);
                eye.Crack(4);
                eye.Shatter();
                Require(!iris.enabled && !eye.FinishedBreaking && renderers.Any(r =>
                    r.name.StartsWith("Fragment ", StringComparison.Ordinal) && r.gameObject.activeSelf),
                    "Shatter replaces the iris with flying fragments before the scene can close");
                eye.End();
                eye.Begin();
                Require(iris.enabled && eye.FinishedBreaking && renderers.All(r =>
                    !r.name.StartsWith("Fragment ", StringComparison.Ordinal) || !r.gameObject.activeSelf),
                    "Retry resets the lens and fragments");
                eye.End();
                Require(!eye.gameObject.activeSelf, "Ending the run hides the board eye");

                // Проверка связки EyeDirector → GambitEyeView и минимального UI (субтитр снизу ≤ 2 строк + 5 точек трещин в боссе, без карточки и полосы уверенности)
                var director = host.AddComponent<EyeDirector>();
                director.Configure(persistMemory: false);
                var state = new StoryState(17);
                state.SelectCaptain(HeroClass.Fighter);

                // 1) Обычный забег: 5 точек скрыты, карточки и полосы уверенности нет, субтитр снизу ≤ 2 строк
                eye.Begin();
                var normalRun = new GameSession(101);
                director.Attach(normalRun, state, "chapter1", boss: false, worldEye: eye);
                normalRun.Start();
                Canvas subCanvas = host.GetComponentsInChildren<Canvas>(true).Single(c => c.name == "Eye subtitles");
                Require(subCanvas.GetComponentsInChildren<Transform>(true).All(t =>
                    t.name != "Eye card" && t.name != "Confidence" && t.name != "Confidence track" &&
                    t.name != "Confidence fill" && t.name != "Mood" && t.name != "Lens"),
                    "В UI EyeDirector не должно оставаться карточки, заголовка настроения и полосы уверенности");
                UnityEngine.UI.Text subText = subCanvas.GetComponentsInChildren<UnityEngine.UI.Text>(true).Single(t => t.name == "Line");
                Require(subText.rectTransform.anchorMax.y <= 0.25f, "Субтитр Глаза должен располагаться снизу");
                string clamped = EyeDirector.FormatSubtitle(new string('А', 30) + " " + new string('Б', 40) + " " + new string('В', 40) + " " + new string('Г', 40));
                Require(clamped.Split('\n').Length <= 2 && clamped.EndsWith("…", StringComparison.Ordinal),
                    "Длинный субтитр должен укладываться в ≤ 2 строки: " + clamped);
                // Отрисованные строки, а не только символы: 16:9 (870 ед.), портрет 1080×1920 (490 ед.) и узкое окно (300 ед.).
                string longLine = "Капитан, вы снова прыгнули влево, как в прошлой главе, и в позапрошлой тоже: я помню каждый ваш шаг, каждую улику и каждый блеф.";
                foreach (float width in new[] { 870f, 490f, 300f })
                {
                    string fitted = EyeDirector.FitSubtitle(subText, longLine, width);
                    int lines = EyeDirector.RenderedLines(subText, fitted, width);
                    Require(lines >= 1 && lines <= 2,
                        "Субтитр шириной " + width + " рисуется в " + lines + " строк(и): " + fitted.Replace("\n", " ⏎ "));
                    if (width < 500f)
                        Require(EyeDirector.RenderedLines(subText, EyeDirector.FormatSubtitle(longLine), width) > 2,
                            "Без подгонки по ширине " + width + " длинный субтитр дал бы > 2 строк — проверка должна это ловить");
                }
                Transform dotsRoot = subCanvas.transform.Find("BossCrackDots");
                Require(dotsRoot != null && !dotsRoot.gameObject.activeSelf, "Точки трещин скрыты вне финального боя");
                Require(dotsRoot.childCount == EyeLens.MaxCracks, "Ровно 5 точек трещин");
                normalRun.Quit();
                eye.End();

                // 2) Финальный бой: 5 точек трещин видимы и загораются по мере обманов; 5-й обман разбивает 3D-линзу через Shatter()
                eye.Begin();
                var bossRun = new GameSession(202, new PlayerProfile(), GameParams.CreateDefault());
                director.Attach(bossRun, state, "chapter6", boss: true, worldEye: eye);
                bossRun.Start();
                Require(dotsRoot.gameObject.activeSelf, "В боссе 5 точек трещин видны");
                var dotImgs = dotsRoot.GetComponentsInChildren<UnityEngine.UI.Image>(true);
                Require(dotImgs.Length == EyeLens.MaxCracks, "В BossCrackDots должно быть 5 Image-точек");
                PlayMarks(bossRun, new System.Random(11), 1500, () => director.Lens.IsShattered);
                Require(director.Lens.IsShattered, "В боссе 5 обманов разбивают линзу");
                Require(!iris.enabled && !eye.FinishedBreaking, "EyeDirector вызвал Shatter() на 3D-глазе");
                foreach (var dot in dotImgs)
                    Require(dot.color == StoryUiStyle.PrimaryAccent, "После 5 трещин все 5 точек горят активным цветом");
                if (bossRun.IsRunning) bossRun.Quit();
                Require(!dotsRoot.gameObject.activeSelf, "После финального забега точки трещин скрыты (реплика может ещё висеть)");
                eye.End();
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
            Debug.Log("GambitEyeView + EyeDirector: 3D Eye API, bottom <=2-line subtitle, 5 boss crack dots, no card/confidence bar passed.");
        }

        static void CheckCampaignReactions()
        {
            var host = new GameObject("EyeReactionsCheck") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                CampaignDirector director = NewDirector(host);
                var state = new StoryState(2026) { Coins = 20 };
                state.SelectCaptain(HeroClass.Bard);
                director.StartCampaign(state, forceRestart: true);
                var eye = director.EyeView;
                var heard = new List<string>();
                eye.Beat += (beat, line) => { if (!string.IsNullOrEmpty(line)) heard.Add(beat.Trigger); };

                var run = new GameSession(2026, parameters: new GameParams { StartEnergy = 24 });
                eye.Attach(run, state, "chapter1");
                run.Start();
                Require(heard.Contains(EyeTrigger.LowEnergy), "energy below 25% speaks");
                run.SpendEnergy(1);
                Require(heard.Contains(EyeTrigger.EnemyHit), "enemy energy damage speaks");
                Require(heard.Count(t => t == EyeTrigger.LowEnergy) == 1, "low energy line does not repeat at every hit");
                run.Quit();

                director.OpenChapter("chapter2", "auction.lot.1");
                director.AuctionView.SubmitBid();
                Require(eye.CurrentTrigger == EyeTrigger.AuctionPredicted, "matching a bid triggers auction.predicted");
                director.AuctionView.NextLot();
                Canvas auction = host.GetComponentsInChildren<Canvas>(true).Single(c => c.name == "AuctionCanvas");
                auction.GetComponentInChildren<InputField>().text = (director.AuctionView.CurrentRound.Prediction.Amount + 1).ToString();
                director.AuctionView.SubmitBid();
                Require(eye.CurrentTrigger == EyeTrigger.AuctionLostToPlayer, "winning a lot triggers auction.lost_to_player");
                while (director.AuctionView.IsOpen) director.AuctionView.NextLot();

                director.OpenChapter("chapter4", "chapter4.archive");
                state.SetMadness(state.Captain, 99);
                state.SetFlag(AuctionRewards.ProtectionFlag);
                director.StoryScreen.SelectChoiceById("save");
                Require(!heard.Contains(EyeTrigger.HeroCaptured), "a ward prevents a false capture announcement");
                director.OpenChapter("chapter4", "chapter4.archive");
                director.StoryScreen.SelectChoiceById("save");
                Require(heard.Count(t => t == EyeTrigger.HeroCaptured) == 1 && !eye.CurrentLine.Contains("{hero}"),
                    "real capture speaks once and names the captured hero");

                state.SetFlag(CampaignDirector.FinalEyeWonFlag);
                state.AddTestimony(new TestimonyCard { Id = "wrong", Title = "Wrong", ContradictsTag = "other" });
                state.AddTestimony(new TestimonyCard { Id = "correct", Title = "Right", ContradictsTag = "first_descent" });
                director.OpenChapter("chapter6", "alibi.claim.1");
                director.AlibiView.Answer("missing");
                Require(!heard.Contains(EyeTrigger.AlibiWrong), "unavailable cards do not trigger alibi.wrong");
                director.AlibiView.Answer("wrong");
                Require(eye.CurrentTrigger == EyeTrigger.AlibiWrong, "wrong card triggers alibi.wrong");
                director.AlibiView.Answer("correct");
                Require(eye.CurrentTrigger == EyeTrigger.AlibiContradiction, "proved contradiction speaks");
                director.AlibiView.Answer("correct");
                Require(heard.Count(t => t == EyeTrigger.AlibiContradiction) == 1, "a solved claim does not emit twice");
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }

        // ------------------------------------------------------------------ Финальный забег Главы VI

        static void CheckFinalEyeRun(bool win)
        {
            var host = new GameObject("FinalEyeCheck") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                CampaignDirector director = NewDirector(host);
                StoryState state = new StoryState(2026);
                state.SelectCaptain(HeroClass.Wizard);
                director.StartCampaign(state, forceRestart: true);

                bool? finished = null;
                director.OnFinalEyeRunFinished += won => finished = won;
                director.OpenChapter("chapter6");
                for (int i = 0; i < 8 && !director.IsFinalEyeRunActive; i++) director.StoryScreen.AdvanceLineOrContinue();

                Require(director.IsFinalEyeRunActive, "Глава VI: после вступления начинается финальный забег против Глаза");
                Require(!director.AlibiView.IsOpen, "дуэль Алиби ждёт разбитой линзы");
                StoryRunScreen run = director.BoardRunView;
                Require(run.IsFinalRun && run.Session != null && run.Session.IsRunning, "финальный забег идёт на доске");
                Require(director.EyeView.IsAttached && director.EyeView.IsBoss, "Глаз подключён к финальному забегу");

                if (win)
                {
                    run.Session.SpendEnergy(run.Session.Energy);
                    Require(finished == false && !director.AlibiView.IsOpen && !director.EndingView.IsVisible,
                        "Defeat waits for a decision");
                    StoryScreenChecks.Click(host, "EyeDefeat", "Повторить бой");
                    Require(director.IsFinalEyeRunActive && run.Session.IsRunning, "Retry starts a fresh run");

                    var cracks = new List<int>();
                    int shatters = 0;
                    director.EyeView.Beat += (beat, _) =>
                    {
                        if (beat.Trigger == EyeTrigger.LensCrack) cracks.Add(director.EyeView.Lens.Cracks);
                        if (beat.Trigger == EyeTrigger.LensShattered) shatters++;
                    };
                    PlayMarks(run.Session, new System.Random(11), 1500, () => director.EyeView.Lens.IsShattered);
                    Require(cracks.SequenceEqual(new[] { 1, 2, 3, 4 }) && shatters == 1,
                        "Five foiled forecasts break the lens: " + director.EyeView.Lens.Cracks);
                    Require(run.IsEndRequested, "разбитая линза завершает забег после приземления");
                    run.EndRun(immediate: true);
                    Require(finished == true, "финальный забег выигран");
                    Require(director.AlibiView.IsOpen && director.AlibiView.Duel != null, "линза разбита → дуэль Алиби");
                    Require(director.State.HasFlag(CampaignDirector.FinalEyeWonFlag), "флаг победы над Глазом сохранён");
                    director.AlibiView.Close();
                    Require(director.StoryScreen.CurrentView != null && director.StoryScreen.CurrentView.Node.Id == "chapter6.decision",
                        "после Алиби — решение Главы VI");
                }
                else
                {
                    run.EndRun(immediate: true);
                    Require(finished == false, "финальный забег проигран");
                    Require(!director.State.HasFlag(EndingResolver.EyeBossLostFlag) && !director.EndingView.IsVisible,
                        "defeat has no permanent effect before accepting");
                    StoryScreenChecks.Click(host, "EyeDefeat", "Принять");
                    Require(director.State.HasFlag(EndingResolver.EyeBossLostFlag), "флаг проигрыша сохранён после принятия");
                    if (!director.EndingView.IsVisible) director.StoryScreen.AdvanceLineOrContinue();
                    if (!director.EndingView.IsVisible) director.StoryScreen.AdvanceLineOrContinue();
                    Require(director.EndingView.IsVisible && director.EndingView.CurrentEvaluation.Ending == StoryEnding.PerfectRoll,
                        "провал → финал «Идеальный бросок»");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        // ------------------------------------------------------------------ Сквозной проход кампании

        sealed class WalkResult
        {
            public bool Completed;
            public StoryEnding Ending;
            public string Break = string.Empty;
            public string Report = string.Empty;
        }

        /// <summary>Проходит кампанию как игрок: только кнопки экранов, без OpenChapter. Выбор подстроен под цель-концовку.</summary>
        static WalkResult Walk(StoryEnding target)
        {
            var result = new WalkResult();
            var log = new StringBuilder("=== Проход к финалу " + target + "\n");
            var host = new GameObject("CampaignWalk") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                CampaignDirector director = NewDirector(host);
                var cutscenes = new List<string>();
                director.CutsceneLauncher = chapter => { cutscenes.Add(chapter.ToString()); return false; };
                Action<RunSummary> pendingRun = null;
                string pendingLevel = null;
                director.BoardRunStarter = (level, done) => { pendingLevel = level; pendingRun = done; };
                EndingEvaluation completed = null;
                director.OnCampaignCompleted += ev => completed = ev;

                var visited = new HashSet<string>();
                var seen = new Dictionary<string, int>();
                string lastChapter = string.Empty, lastSignature = string.Empty;
                int idle = 0;
                var random = new System.Random(3);

                director.StartCampaign(new StoryState(31) { Coins = 12 }, forceRestart: true);

                for (int step = 0; step < MaxSteps && completed == null; step++)
                {
                    string where = Describe(director);
                    if (where == lastSignature) idle++;
                    else { idle = 0; lastSignature = where; }
                    if (idle > 6)
                    {
                        result.Break = "ОБРЫВ на " + where;
                        break;
                    }

                    if (director.CurrentChapter != null && director.CurrentChapter.ChapterId != lastChapter)
                    {
                        lastChapter = director.CurrentChapter.ChapterId;
                        log.Append("  глава ").Append(lastChapter).Append('\n');
                    }

                    if (director.EndingView.IsVisible) { director.EndingView.NextOrFinish(); continue; }
                    if (director.HeroSelect.IsVisible)
                    {
                        director.HeroSelect.SelectHero(HeroClass.Bard);
                        director.HeroSelect.ConfirmSelection();
                        log.Append("  капитан выбран\n");
                        continue;
                    }
                    if (pendingRun != null)
                    {
                        Action<RunSummary> done = pendingRun;
                        pendingRun = null;
                        log.Append("  забег ").Append(pendingLevel).Append('\n');
                        done(PlayedSummary(random.Next()));
                        continue;
                    }
                    if (director.IsFinalEyeRunActive)
                    {
                        StoryRunScreen run = director.BoardRunView;
                        if (target != StoryEnding.PerfectRoll)
                            PlayMarks(run.Session, random, 1500, () => director.EyeView.Lens.IsShattered);
                        log.Append("  финальный Глаз: трещин ").Append(director.EyeView.Lens.Cracks).Append('\n');
                        run.EndRun(immediate: true);
                        continue;
                    }
                    var activeCanvases = host.GetComponentsInChildren<Canvas>();
                    if (activeCanvases.Any(c => c.name == "EyeDefeat"))
                    {
                        StoryScreenChecks.Click(host, "EyeDefeat", target == StoryEnding.PerfectRoll ? "Принять" : "Повторить бой");
                        continue;
                    }
                    if (director.DossierScreen.IsVisible) { director.DossierScreen.Continue(); continue; }
                    if (director.AuctionView.IsOpen)
                    {
                        if (director.AuctionView.CurrentRound != null && !director.AuctionView.CurrentRound.IsResolved)
                            director.AuctionView.SubmitBid();
                        director.AuctionView.NextLot();
                        continue;
                    }
                    if (director.AlibiView.IsOpen)
                    {
                        AnswerAlibi(director, target == StoryEnding.Witness);
                        log.Append("  Алиби: противоречие ").Append(director.State.AlibiContradictionFound).Append('\n');
                        director.AlibiView.Close();
                        continue;
                    }
                    if (director.TrialPanels != null && director.TrialPanels.IsOpen)
                    {
                        if (director.State.CurrentChapterId == "chapter3")
                        {
                            for (int h = 0; h < EndingResolver.MinWitnessCards; h++)
                            {
                                director.TrialPanels.SelectTestimony(h);
                                director.TrialPanels.PublishTestimony();
                            }
                            log.Append("  зал свидетелей: открыто ").Append(director.State.SharedTestimonyCount).Append('\n');
                            director.TrialPanels.Close();
                        }
                        else
                        {
                            for (int r = 0; r < 10 && !director.TrialPanels.CanClose; r++)
                                director.TrialPanels.RollIntention(true);
                            log.Append("  обряд семи намерений завершён\n");
                            director.TrialPanels.Close();
                        }
                        continue;
                    }

                    StoryNodeScreen screen = director.StoryScreen;
                    if (screen.IsRollOverlayOpen) { screen.SkipRollAndContinue(); continue; }
                    if (!screen.IsVisible || screen.CurrentView == null)
                    {
                        // Ни одного экрана: если и дальше ничего не откроется, это обрыв.
                        idle++;
                        continue;
                    }

                    StoryNodeView view = screen.CurrentView;
                    visited.Add(view.Node.Id);
                    var choices = view.Choices;
                    if (choices.Count == 0)
                    {
                        screen.AdvanceLineOrContinue();
                        continue;
                    }
                    // Сначала дочитываем реплики.
                    if (view.Lines != null && view.Lines.Count > 1 && !LinesDone(screen))
                    {
                        screen.AdvanceLineOrContinue();
                        continue;
                    }
                    seen.TryGetValue(view.Node.Id, out int times);
                    seen[view.Node.Id] = times + 1;
                    string choice = PickChoice(view, visited, target, times);
                    if (choice == null)
                    {
                        result.Break = "ОБРЫВ: нет доступного выбора в " + view.Node.Id;
                        break;
                    }
                    screen.SelectChoiceById(choice);
                }

                if (completed != null)
                {
                    result.Completed = true;
                    result.Ending = completed.Ending;
                    log.Append("  финал ").Append(completed.Ending).Append(", катсцены: ").Append(string.Join(",", cutscenes)).Append('\n');
                    Require(!director.IsRunning, "после финальных слайдов кампания завершена");
                }
                else if (string.IsNullOrEmpty(result.Break))
                {
                    result.Break = "ОБРЫВ: финал не достигнут за " + MaxSteps + " шагов, последний экран " + Describe(director);
                }
                if (!result.Completed) log.Append("  ").Append(result.Break).Append('\n');
            }
            catch (Exception ex)
            {
                result.Completed = false;
                result.Break = "исключение: " + ex;
                log.Append("  ").Append(result.Break).Append('\n');
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
            result.Report = log.ToString();
            return result;
        }

        static bool LinesDone(StoryNodeScreen screen)
        {
            var field = typeof(StoryNodeScreen).GetField("_lineIndex", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (field == null || screen.CurrentView?.Lines == null) return true;
            return (int)field.GetValue(screen) + 1 >= screen.CurrentView.Lines.Count;
        }

        /// <summary>Выбор игрока: сначала ветки к ещё не виденным узлам; в Главе VI — решение под нужный финал.</summary>
        static string PickChoice(StoryNodeView view, HashSet<string> visited, StoryEnding target, int times)
        {
            string node = view.Node.Id;
            if (node == "chapter6.decision")
            {
                string wanted = target switch
                {
                    StoryEnding.SeventhTurn => "seal",
                    StoryEnding.FreeFall => "break",
                    StoryEnding.Witness => "rewrite",
                    _ => "seal",
                };
                foreach (EvaluatedStoryChoice c in view.Choices)
                    if (c.IsEnabled && c.IsVisible && c.Choice.Id == wanted) return wanted;
            }

            // Свидетелю нужна сплочённая команда: выбираем «вместе» и «поделиться», где можно.
            if (target == StoryEnding.Witness)
                foreach (string friendly in new[] { "together", "share", "anchor", "save", "refuse", "first" })
                    foreach (EvaluatedStoryChoice c in view.Choices)
                        if (c.IsEnabled && c.IsVisible && c.Choice.Id == friendly && (c.Choice.NextNodeId == null || !visited.Contains(c.Choice.NextNodeId)))
                            return friendly;

            EvaluatedStoryChoice fallback = null;
            foreach (EvaluatedStoryChoice c in view.Choices)
            {
                if (!c.IsEnabled || !c.IsVisible) continue;
                fallback ??= c;
                string next = c.Choice.NextNodeId;
                if (string.IsNullOrEmpty(next) || !visited.Contains(next)) return c.Choice.Id;
            }
            // Всё уже видели: сначала ветка, которая ведёт дальше по главе, иначе по кругу (другая дверь в зале).
            var open = new List<EvaluatedStoryChoice>();
            foreach (EvaluatedStoryChoice c in view.Choices)
                if (c.IsEnabled && c.IsVisible) open.Add(c);
            if (open.Count == 0) return null;
            return open[(times + open.Count - 1) % open.Count].Choice.Id;
        }

        static void AnswerAlibi(CampaignDirector director, bool tryHard)
        {
            AlibiDuel duel = director.AlibiView.Duel;
            if (duel == null || !tryHard) return;
            for (int claim = 0; claim < duel.Claims.Count; claim++)
            {
                if (duel.IsAnswered(claim)) continue;
                foreach (TestimonyCard card in director.State.TestimonyCards)
                {
                    if (!card.SharedWithParty) continue;
                    if (duel.Answer(claim, card.Id) == AlibiAnswer.Contradiction) break;
                    if (duel.Mistakes >= 2) return; // третья ошибка давит на команду
                }
            }
        }

        static string Describe(CampaignDirector d)
        {
            if (d.EndingView.IsVisible) return "финальные слайды " + d.EndingView.CurrentSlideIndex;
            if (d.HeroSelect.IsVisible) return "выбор капитана";
            if (d.IsFinalEyeRunActive) return "финальный забег";
            if (d.DossierScreen.IsVisible) return "досье";
            if (d.AuctionView.IsOpen) return "аукцион";
            if (d.AlibiView.IsOpen) return "алиби";
            if (d.TrialPanels != null && d.TrialPanels.IsOpen) return "панель " + d.State.CurrentNodeId;
            if (d.IsAwaitingBoardRun) return "ожидание забега";
            if (d.IsAwaitingCutscene) return "ожидание катсцены";
            StoryNodeScreen s = d.StoryScreen;
            if (s.IsVisible && s.CurrentView != null)
            {
                var field = typeof(StoryNodeScreen).GetField("_lineIndex", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                return "узел " + s.CurrentView.Node.Id + (s.IsRollOverlayOpen ? " (бросок)" : "") + " строка " + field?.GetValue(s) +
                       " монеты " + d.State.Coins + " улик " + d.State.Clues.Count;
            }
            return "пустой экран (глава " + d.State.CurrentChapterId + ", узел " + d.State.CurrentNodeId + ")";
        }

        // ------------------------------------------------------------------ Помощники

        static CampaignDirector NewDirector(GameObject host)
        {
            var director = host.AddComponent<CampaignDirector>();
            director.PersistToDisk = false;
            director.PlayCutscenes = true;
            director.ShowDossierAfterRun = true;
            director.AutoStartOnPlay = false;
            director.EnsureInitialized();
            return director;
        }

        /// <summary>Играет, прыгая на метки (случайно на развилках), пока забег идёт и until() не стал true.</summary>
        static void PlayMarks(GameSession session, System.Random random, int maxMoves, Func<bool> until = null)
        {
            for (int i = 0; i < maxMoves * 8 && session.IsRunning; i++)
            {
                if (until != null && until()) return;
                if (session.CanMove)
                {
                    var legal = session.GetLegalMoves();
                    var marks = new List<LegalMove>();
                    foreach (LegalMove move in legal) if (move.HasMark) marks.Add(move);
                    var pool = marks.Count > 0 ? marks : new List<LegalMove>(legal);
                    if (pool.Count > 0)
                    {
                        int choice = session.OpenPrediction.HasValue ? pool.FindIndex(m => m.Dir != session.OpenPrediction) : -1;
                        session.TryMove(pool[choice >= 0 ? choice : random.Next(pool.Count)].Dir);
                    }
                }
                if (until != null && until()) return;
                if (session.IsRunning) session.Tick(.12f);
            }
        }

        static RunSummary PlayedSummary(int seed)
        {
            RunSummary captured = null;
            var session = new GameSession(seed);
            session.OnGameOver += s => captured = s;
            session.Start();
            PlayMarks(session, new System.Random(seed), 40);
            if (session.IsRunning) session.Quit();
            return captured;
        }

        static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("EyeDirectorChecks FAILED: " + message);
        }
    }
}
