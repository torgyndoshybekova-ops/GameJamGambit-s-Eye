using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Horse.Core.Tests
{
    internal delegate JumpDir? Bot(GameSession s);

    /// <summary>
    /// Самодостаточный раннер тестов (без NuGet): Horse.Core.Tests [--report] [--filter substring]
    /// </summary>
    internal static partial class Program
    {
        private static int _passed, _failed;
        private static string _filter;

        private static int Main(string[] args)
        {
            for (int i = 0; i < args.Length; i++)
                if (args[i] == "--filter" && i + 1 < args.Length) _filter = args[++i];

            Test("Генератор: из любой клетки есть метка на следующий прыжок", GeneratorGuarantee);
            Test("Директор волн: спокойно → Мимик → передышка, длины блоков, окна короче", WaveDirectorCycle);
            Test("Ходы: только вперёд буквой Г, край ленты, один ход за окно", LegalMoves);
            Test("Энергия: попадание, промах, таймаут, ограничение 0..100", EnergyRules);
            Test("Темп: ход закрывает окно, следующее — после прыжка; таймаут — сразу", EarlyMoveTiming);
            Test("Темп: дистанция не зависит от скорости реакции", TempoNeutralEnergy);
            Test("Обучающий Мимик: 2 открытых прогноза, 6 мягких «ПРОЧИТАН»", TutorialMimic);
            foreach (int columns in new[] { 3, 5, 7 })
            {
                Test($"Глава {columns}: детерминизм по seed", () => GeneratorDeterminism(columns));
                Test($"Глава {columns}: геометрия, маски и достижимость", () => ChapterWidth(columns));
                Test($"Глава {columns}: развилка Мимика и прогноз до хода", () => MimicCommitBeforeInput(columns));
            }
            Test("Глава 5: контрольная лента версии 0.4.1", FiveColumnBaseline);
            Test("Мимик: ПРОЧИТАН = −8 − расход окна", ReadOutcome);
            Test("Мимик: ОБМАНУЛ по серии 6/10/14, очки × серия, блеф, кураж на 4-м", FooledOutcome);
            Test("Мимик: публичная уверенность окна без направления", PublicConfidence);
            Test("Пощада: 9–10 из 10 угадано и средняя уверенность ≥ 65%", MercyRule);
            Test("Расход окна: 4, с 6-го цикла волн 6", LateWindowCost);
            Test("Мягкий старт: ряды 0–39 расход 2 и промах −2, переход к 4 за ряды 40–60", SoftStartCurve);
            Test("Мягкий старт и новичок не меняют генерацию ленты", SoftStartKeepsTrack);
            Test("Новичок: первые 3 забега профиля «ПРОЧИТАН» −4, дальше −8", NewbieRuns);
            Test("Новичок: runsPlayed из профиля или параметром, повтор воспроизводит", NewbieRunsInput);
            Test("Кураж: окна в интервале не списывают расход", CourageWindows);
            Test("Кураж: длительность 4–5 с", CourageDurationRange);
            Test("Предсказатель: стартовые веса (правша, длинный прыжок)", PredictorPriors);
            Test("Предсказатель: учится привычке на развилке", PredictorLearnsHabit);
            Test("Предсказатель: n-граммы ловят чередование", PredictorLearnsAlternation);
            Test("Предсказатель: учится на ходах с выбором, вынужденные не учат", PredictorForcedMoves);
            Test("Предсказатель: парная статистика смешивается с глобальной по весу", PredictorPairWeight);
            Test("Баланс: «прикорм → слом» живёт дольше случайного", CalmBaitBeatsRandom);
            Test("Лента: без ходов коня накрывает (Swept)", SweptWhenIdle);
            Test("Лента: большой dt эквивалентен мелким шагам", BigTickEquivalent);
            Test("Энергия 0 → Exhausted", ExhaustedWhenMissing);
            Test("Сессия: детерминизм всех событий", SessionDeterminism);
            Test("Повтор по InputLog воспроизводит итог", ReplayReproduces);
            Test("Профиль: JSON туда-обратно, перенос предсказателя", ProfileRoundTrip);
            Test("Сводка «Досье»: проценты и стиль", SummaryAndStyle);
            Test("Фазз: 300 забегов случайным ботом, инварианты", FuzzInvariants);
            Test("Уровень: JSON туда-обратно, умолчания, ошибки", LevelJson);
            Test("Уровень: механики → параметры (энергия, Мимик, Око и Блеф, кураж)", LevelMechanicsMapping);
            Test("Уровень: цель → OnLevelComplete, звёзды, неудача, бесконечный режим", LevelCompletion);
            Test("Уровень: CollectMarks, прогресс в WindowInfo/MoveResult, лента при медлительности", LevelGoalCollectMarks);
            Test("Уровень: лента не зависит от ввода, повтор воспроизводит", LevelTrackAndReplay);
            Test("Прогресс: уровни, звёзды, рекорды, JSON отдельно от профиля", ProgressRecords);
            Test("Глава 1: 20 уровней по плану, проходимы, длины", Chapter1Plan);
            Test("Глава 1: бот «хитрец» (короткие влево-вправо мимо меток) не проходит ни один уровень", CheaterBotFailsAllChapter1);
            Test("Глава 1: бот-новичок проходит уровни 1–10 за 1–2 попытки", NewbieBotPasses1To10);

            if (_filter == null || "report".Contains(_filter)) BalanceReport();

            Console.WriteLine();
            Console.WriteLine(_passed + " passed, " + _failed + " failed");
            return _failed == 0 ? 0 : 1;
        }

        // ================================================================== тесты

        private static void GeneratorGuarantee()
        {
            // Правила v0.3: Calm — с метки 1 цель или свободная развилка (2), развилок ≈ CalmForkPercent;
            // Mimic — с внутренней метки ровно 2, с метки у края 1 или 2; доля «влево/вправо» ≈ MimicCrossForkPercent.
            var p = GameParams.CreateDefault();
            long calmMarks = 0, calmOk = 0, calmForks = 0, inner = 0, innerExact = 0, edge = 0, edgeOk = 0, rows = 0;
            long cross = 0, same = 0;
            for (int seed = 1; seed <= 300; seed++)
            {
                var gen = new TrackGenerator(seed, p, new WaveDirector(seed, p));
                for (int y = 0; y < 1500; y++)
                {
                    RowData row = gen.GetRow(y);
                    rows++;
                    for (int c = 0; c < p.Columns; c++)
                    {
                        int t = gen.CountMarkTargets(c, y);
                        Check(t >= 1, "seed " + seed + " клетка (" + c + "," + y + ") без достижимой метки");
                        if (!row.HasMark(c)) continue;
                        if (row.Phase == WavePhase.Calm)
                        {
                            calmMarks++;
                            if (t == 1 || t == 2) calmOk++;
                            if (t == 2) calmForks++;
                        }
                        else if (row.Phase == WavePhase.Mimic)
                        {
                            bool isEdge = c == 0 || c == p.Columns - 1;
                            if (isEdge) { edge++; if (t == 1 || t == 2) edgeOk++; }
                            else { inner++; if (t == 2) innerExact++; }
                        }
                    }
                }
                cross += gen.MimicCrossForks;
                same += gen.MimicSameSideForks;
            }
            int calmOkPct = Pct(calmOk, calmMarks), calmForkPct = Pct(calmForks, calmMarks);
            int innerPct = Pct(innerExact, inner), edgePct = Pct(edgeOk, edge), crossPct = Pct(cross, cross + same);
            Info(rows + " рядов; Calm: 1–2 цели " + calmOkPct + "%, свободных развилок " + calmForkPct + "%; Mimic: внутренние метки ровно 2 — "
                 + innerPct + "%, у края 1–2 — " + edgePct + "%; «влево/вправо» " + crossPct + "%");
            Check(innerPct >= 95, "в фазе Мимика внутренних меток без развилки слишком много: " + innerPct + "%");
            Check(edgePct >= 95, "метки у края в фазе Мимика: " + edgePct + "%");
            Check(calmOkPct >= 95, "в спокойной фазе метки с 1–2 целями: " + calmOkPct + "%");
            Check(Math.Abs(calmForkPct - p.CalmForkPercent) <= 5, "доля свободных развилок в спокойной фазе " + calmForkPct + "%, цель " + p.CalmForkPercent);
            Check(Math.Abs(crossPct - p.MimicCrossForkPercent) <= 5, "доля развилок «влево/вправо» " + crossPct + "%, цель " + p.MimicCrossForkPercent);
        }

        private static void ChapterWidth(int columns)
        {
            var p = new GameParams { Columns = columns };
            for (int seed = 1; seed <= 8; seed++)
            {
                var gen = new TrackGenerator(seed, p, new WaveDirector(seed, p));
                for (int y = 0; y < 256; y++)
                {
                    RowData row = gen.GetRow(y);
                    Eq(columns, row.Columns, "ширина ряда");
                    Eq(0, row.MarkMask >> columns, "метка за границей поля");
                    for (int c = 0; c < columns; c++)
                    {
                        int targets = 0;
                        foreach (JumpDir dir in JumpDirs.All)
                        {
                            Cell to = dir.Apply(new Cell(c, y));
                            if (to.Col >= 0 && to.Col < columns && gen.GetRow(to.Row).HasMark(to.Col))
                                targets++;
                        }
                        Check(targets > 0, $"seed {seed}, клетка ({c},{y}) без продолжения");
                        Eq(targets, gen.CountMarkTargets(c, y), "число достижимых меток");
                    }
                }
            }
        }

        private static void FiveColumnBaseline()
        {
            Eq(5, GameParams.CreateDefault().Columns, "ширина по умолчанию");
            // Seed 42, первые три фазы в v0.4.1.
            const string masks = "0,20,6,12,6,12,6,12,6,12,6,12,6,6,22,20,13,12,30,6,15,12,30,19,14,28,22,7,9,14,8,26,";
            Eq(masks, Masks(42, GameParams.CreateDefault(), 32), "стандартная лента");
        }

        private static void GeneratorDeterminism(int columns)
        {
            var p = new GameParams { Columns = columns };
            string a = Masks(42, p, 400), b = Masks(42, p, 400), c = Masks(43, p, 400);
            Check(a == b, "одинаковый seed дал разную ленту");
            Check(a != c, "разные seed дали одинаковую ленту");
        }

        private static string Masks(int seed, GameParams p, int n)
        {
            var gen = new TrackGenerator(seed, p, new WaveDirector(seed, p));
            var sb = new StringBuilder();
            for (int y = 0; y < n; y++) sb.Append(gen.GetRow(y).MarkMask).Append(',');
            return sb.ToString();
        }

        private static void WaveDirectorCycle()
        {
            var p = GameParams.CreateDefault();
            var d = new WaveDirector(5, p);
            Eq(WavePhase.Calm, d.GetBlock(0).Phase, "блок 0");
            Eq(WavePhase.Calm, d.GetBlock(1).Phase, "блок 1 (разминка 2 блока)");
            Eq(WavePhase.Mimic, d.GetBlock(2).Phase, "блок 2");
            Eq(WavePhase.Breather, d.GetBlock(3).Phase, "блок 3");
            Eq(WavePhase.Calm, d.GetBlock(4).Phase, "блок 4 — новый цикл");
            Eq(1, d.GetBlock(4).Cycle, "цикл 1");
            var order = new List<WavePhase>();
            for (int b = 0; b < 200; b++)
            {
                WavePhase ph = d.GetBlock(b).Phase;
                if (order.Count == 0 || order[order.Count - 1] != ph) order.Add(ph);
            }
            for (int i = 1; i < order.Count; i++)
            {
                WavePhase prev = order[i - 1], cur = order[i];
                bool ok = (prev == WavePhase.Calm && cur == WavePhase.Mimic) || (prev == WavePhase.Mimic && cur == WavePhase.Breather) || (prev == WavePhase.Breather && cur == WavePhase.Calm);
                Check(ok, "порядок фаз нарушен: " + prev + " → " + cur);
            }
            // длины блоков по фазам, ряды идут без дыр, GetBlockForRow попадает в свой блок
            for (int b = 0; b < 200; b++)
            {
                BlockPlan bp = d.GetBlock(b);
                int want = bp.Phase == WavePhase.Calm ? p.CalmBlockRows : bp.Phase == WavePhase.Breather ? p.BreatherBlockRows : p.BlockRows;
                Eq(want, bp.Rows, "длина блока " + bp);
                if (b > 0) Eq(d.GetBlock(b - 1).EndRow, bp.StartRow, "блоки встык");
                if (bp.Phase == WavePhase.Mimic) Eq(1, bp.PhaseBlocks, "фаза Мимика — один блок (MimicBlocksMax = 1)");
                for (int r = bp.StartRow; r < bp.EndRow; r++) Eq(b, d.GetBlockForRow(r).Block, "ряд " + r);
            }
            Check(d.GetWindowMs(0) > d.GetWindowMs(p.BlockRows * 150), "окна должны укорачиваться");
            Check(d.GetWindowMs(p.BlockRows * 150) >= p.MinWindowMs, "не короче минимума");
        }

        private static void LegalMoves()
        {
            var s = new GameSession(11);
            s.Start();
            IReadOnlyList<LegalMove> moves = s.GetLegalMoves();
            Eq(4, moves.Count, "из центра 4 хода");
            foreach (LegalMove m in moves) Check(m.Target.Row > 0, "ход назад/вбок");
            MoveResult r = s.TryMove(JumpDir.WideLeft);
            Check(r.Landed, "ход принят");
            Eq(new Cell(0, 1), r.To, "(−2,+1) из (2,0)");
            Eq(MoveReject.AlreadyMoved, s.TryMove(JumpDir.LongRight).Reject, "второй ход в окне");
            Eq(0, s.GetLegalMoves().Count, "после хода список пуст");
            s.Tick(1.0f);
            moves = s.GetLegalMoves();
            Eq(2, moves.Count, "с края 2 хода");
            Check(moves.All(m => m.Dir == JumpDir.LongRight || m.Dir == JumpDir.WideRight), "с левого края только вправо");
            Eq(MoveReject.OffBoard, s.TryMove(JumpDir.WideLeft).Reject, "за край");
            Eq(MoveReject.InvalidDirection, s.TryMove((JumpDir)7).Reject, "мусорное значение");
            Check(s.TryMove(JumpDir.LongRight).Landed, "легальный ход с края");
            Eq(new Cell(1, 3), s.Horse, "(+1,+2)");
        }

        private static void EnergyRules()
        {
            var p = GameParams.CreateDefault();
            p.MimicBlocksStart = 0;
            p.MimicBlocksMax = 0;
            bool done = false;
            for (int seed = 1; seed < 500 && !done; seed++)
            {
                var probe = new GameSession(seed, null, p);
                probe.Start();
                LegalMove[] mv = probe.GetLegalMoves().ToArray();
                if (!mv.Any(m => m.HasMark) || !mv.Any(m => !m.HasMark)) continue;
                JumpDir markDir = mv.First(m => m.HasMark).Dir, emptyDir = mv.First(m => !m.HasMark).Dir;

                // обычные значения (мягкий старт выключен)
                var hard = p.Clone(); hard.SoftStartRows = 0; hard.SoftStartBlendRows = 0;
                var s = new GameSession(seed, null, hard); s.Start();
                MoveResult hit = s.TryMove(markDir);
                Eq(MoveOutcome.Hit, hit.Outcome, "попадание");
                Check(hit.Hit && hit.Landed && !hit.Predicted && !hit.Fooled, "флаги попадания");
                Eq(60 + 6 - 4, hit.Energy, "попадание +6, расход 4");

                s = new GameSession(seed, null, hard); s.Start();
                MoveResult miss = s.TryMove(emptyDir);
                Eq(MoveOutcome.Miss, miss.Outcome, "промах");
                Eq(60 - 4 - 4, miss.Energy, "промах −4, расход 4");

                s = new GameSession(seed, null, hard); s.Start();
                MoveResult timeout = default;
                s.OnMoved += m => timeout = m;
                s.Tick(1.0f);
                Eq(MoveOutcome.Timeout, timeout.Outcome, "таймаут");
                Check(!timeout.Landed, "таймаут — не прыжок");
                Eq(60 - 4 - 4, s.Energy, "таймаут −4, расход 4");
                Eq(0, s.Horse.Row, "конь стоит");

                // по умолчанию ряд 0 — мягкий старт: расход 2, промах −2, таймаут как обычно (−4)
                s = new GameSession(seed, null, p); s.Start();
                Check(s.CurrentWindow.SoftStart && s.CurrentWindow.WindowCost == 2 && s.CurrentWindow.MissPenalty == 2, "окно мягкого старта");
                Eq(60 + 6 - 2, s.TryMove(markDir).Energy, "мягкий старт: попадание +6, расход 2");
                s = new GameSession(seed, null, p); s.Start();
                Eq(60 - 2 - 2, s.TryMove(emptyDir).Energy, "мягкий старт: промах −2, расход 2");
                s = new GameSession(seed, null, p); s.Start();
                s.Tick(1.0f);
                Eq(60 - 4 - 2, s.Energy, "мягкий старт: таймаут −4, расход 2");

                var p99 = p.Clone(); p99.StartEnergy = 99;
                s = new GameSession(seed, null, p99); s.Start();
                MoveResult capped = s.TryMove(markDir);
                Eq(100, capped.Energy, "не выше 100");
                Eq(1, capped.EnergyDelta, "фактическая дельта");
                done = true;
            }
            Check(done, "не нашли seed со стартовой меткой и пустой клеткой");
        }

        private static void MimicCommitBeforeInput(int columns)
        {
            var s = new GameSession(7, parameters: new GameParams { Columns = columns });
            Eq(new Cell(columns / 2, 0), s.Horse, "старт в центре главы");
            int mimicWindows = 0, resolved = 0;
            JumpDir? sealedAtOpen = null;
            s.OnWindowStarted += w =>
            {
                sealedAtOpen = null;
                var moves = s.GetLegalMoves();
                var expected = JumpDirs.All.Where(dir =>
                {
                    int col = dir.Apply(w.From).Col;
                    return col >= 0 && col < columns;
                });
                Check(expected.SequenceEqual(moves.Select(m => m.Dir)), "легальные ходы окна");
                if (!w.IsMimic) return;
                var marks = moves.Where(m => m.HasMark).Select(m => m.Dir);
                Check(marks.SequenceEqual(new[] { w.ForkA, w.ForkB }), "две достижимые цели Мимика");
                mimicWindows++;
                MimicJournalEntry e = s.Journal.Last;
                Check(e != null && e.WindowIndex == w.Index, "прогноз должен быть в журнале уже при открытии окна");
                Check(!e.IsResolved && e.Prediction == null && e.ConfidencePercent == -1, "прогноз скрыт до хода");
                Check(e.CandidateA == w.ForkA && e.CandidateB == w.ForkB, "кандидаты = развилка");
                Check(s.InputLog.Count == 0 || s.InputLog[s.InputLog.Count - 1].WindowIndex < w.Index, "ввода в этом окне ещё не было");
                sealedAtOpen = e.SealedPrediction;
                Check(marks.Contains(e.SealedPrediction), "прогноз ведёт на доступную метку");
            };
            s.OnMoved += m =>
            {
                if (!m.WasMimic) return;
                MimicJournalEntry e = s.Journal.Last;
                Check(e.IsResolved, "запись разрешена после хода");
                Eq(sealedAtOpen, e.Prediction, "прогноз не изменился после ввода");
                if (m.Outcome == MoveOutcome.Read) Check(m.Predicted && m.Dir == e.Prediction, "ПРОЧИТАН = прыгнул на прогноз");
                if (m.Outcome == MoveOutcome.Fooled) Check(m.Fooled && m.Hit && m.Dir != e.Prediction, "ОБМАНУЛ = другая метка");
                resolved++;
            };
            Play(s, MarkBot(1));
            Info("окон с Мимиком: " + mimicWindows + ", дистанция " + s.Summary.Distance);
            Check(mimicWindows >= 5, "слишком мало развилок с Мимиком: " + mimicWindows);
            Eq(mimicWindows, s.Journal.Count, "каждое окно с Мимиком — ровно одна запись журнала");
            Check(resolved <= mimicWindows, "разрешённых записей не больше, чем окон");
        }

        private static void ReadOutcome()
        {
            var s = new GameSession(21);
            int reads = 0;
            s.OnMoved += m =>
            {
                if (!m.WasMimic) return;
                Eq(MoveOutcome.Read, m.Outcome, "бот всегда прыгает на прогноз");
                WindowInfo w = s.CurrentWindow;
                int cost = w.WindowCost;
                Eq(ExpectedCost(GameParams.CreateDefault(), w), cost, "расход окна");
                Eq(8, w.ReadPenalty, "без профиля — обычный «ПРОЧИТАН»");
                if (m.Energy > 0) Eq(-8 - cost, m.EnergyDelta, "ПРОЧИТАН −8 и расход окна");
                reads++;
            };
            Play(s, ReadBot(2));
            Check(reads > 0, "не было развилок с Мимиком");
            Eq(100, s.Summary.GuessedPercent, "Мимик угадал всё");
            Eq(0, s.Summary.CourageCount, "без ОБМАНУЛ нет куража");
        }

        private static void FooledOutcome()
        {
            var s = new GameSession(21);
            int fooled = 0, triggers = 0, bluffs = 0, run = 0;
            long fooledScore = 0;
            s.OnMoved += m =>
            {
                if (m.CourageTriggered) triggers++;
                if (!m.WasMimic) { if (m.Outcome == MoveOutcome.Miss || m.Outcome == MoveOutcome.Timeout) run = 0; return; }
                Eq(MoveOutcome.Fooled, m.Outcome, "бот всегда обманывает");
                fooled++;
                run++;
                Eq(run, m.FooledStreak, "длина серии в MoveResult");
                int confidence = s.Journal.Last.ConfidencePercent;
                Eq(confidence >= 70, m.IsBluff, "блеф ⇔ уверенность ≥ 70 (была " + confidence + ")");
                if (m.IsBluff) bluffs++;
                int gain = run == 1 ? 6 : run == 2 ? 10 : 14;
                int expected = gain + (m.IsBluff ? 8 : 0) - s.CurrentWindow.WindowCost;
                if (m.Energy < 100) Eq(expected, m.EnergyDelta, "ОБМАНУЛ №" + run + " подряд" + (m.IsBluff ? " (блеф)" : ""));
                fooledScore += 25L * run * (m.IsBluff ? 2 : 1);
                if (fooled == 3) Check(!m.CourageTriggered, "3 ОБМАНУЛ ещё не кураж");
                if (fooled == 4) Check(m.CourageTriggered, "4 ОБМАНУЛ подряд включают кураж");
            };
            Play(s, FoolBot(3), maxSeconds: 240);
            Check(fooled >= 4, "мало развилок: " + fooled);
            Check(bluffs >= 1 && bluffs < fooled, "нужны и блефы, и обычные ОБМАНУЛ: " + bluffs + " из " + fooled);
            RunSummary r = s.Summary;
            Eq(0, r.GuessedPercent, "Мимик не угадал ничего");
            Check(r.CourageCount == triggers && triggers >= 1, "кураж учтён в сводке");
            Check(r.BestFooledStreak >= 4, "лучшая серия");
            Eq(bluffs, r.BluffCount, "блефы в «Досье»");
            Eq(r.Distance * 10 + (r.Hits - r.ReadCount) * 5 + fooledScore, (long)r.Score, "очки: ряды + попадания + ОБМАНУЛ × серия × блеф");
        }

        private static void PublicConfidence()
        {
            var s = new GameSession(5);
            int mimic = 0, plain = 0, pendingConfidence = 0;
            s.OnWindowStarted += w =>
            {
                Eq(w.MimicConfidencePercent, s.MimicConfidencePercent, "свойство сессии = поле окна");
                if (w.IsMimic)
                {
                    mimic++;
                    Check(w.MimicConfidencePercent >= 50 && w.MimicConfidencePercent <= 100, "уверенность 50..100");
                    MimicJournalEntry e = s.Journal.Last;
                    Check(e.Prediction == null && e.ConfidencePercent == -1, "направление и запись журнала скрыты до хода");
                    pendingConfidence = w.MimicConfidencePercent;
                }
                else
                {
                    plain++;
                    Eq(0, w.MimicConfidencePercent, "без прогноза уверенность 0");
                }
            };
            s.OnMoved += m =>
            {
                if (m.WasMimic) Eq(pendingConfidence, s.Journal.Last.ConfidencePercent, "после хода журнал раскрывает ту же уверенность");
            };
            Play(s, MarkBot(5), maxSeconds: 240);
            Check(mimic >= 5 && plain >= 5, "окна с Мимиком и без: " + mimic + "/" + plain);
        }

        private static void MercyRule()
        {
            var p = GameParams.CreateDefault();
            // блок 2 — фаза Мимика первого цикла (блоки 0–1 — разминка по CalmBlockRows рядов)
            int mimicRow = new WaveDirector(1, p).GetBlock(2).StartRow, mimicEnd = new WaveDirector(1, p).GetBlock(2).EndRow;
            Eq(2 * p.CalmBlockRows, mimicRow, "Мимик начинается после разминки");
            Eq(mimicRow + p.BlockRows, mimicEnd, "фаза Мимика — один блок BlockRows рядов");
            WaveDirector Fresh() { var d = new WaveDirector(1, p); Eq(WavePhase.Mimic, d.GetPhase(mimicRow), "ряд Мимика"); return d; }
            bool Feed(WaveDirector d, int reads, int fooled, int confidence)
            {
                bool any = false;
                for (int i = 0; i < fooled; i++) any |= d.RecordMimicVerdict(false, confidence, mimicRow);
                for (int i = 0; i < reads; i++) any |= d.RecordMimicVerdict(true, confidence, mimicRow);
                return any;
            }
            Check(Feed(Fresh(), 10, 0, 65), "10 из 10 при уверенности 65% → пощада");
            Check(Feed(Fresh(), 9, 1, 70), "9 из 10 при уверенности 70% → пощада");
            Check(!Feed(Fresh(), 8, 2, 90), "8 из 10 — не пощада");
            Check(!Feed(Fresh(), 10, 0, 64), "уверенность 64% < 65% — не пощада");
            WaveDirector d1 = Fresh();
            Check(Feed(d1, 10, 0, 80), "пощада");
            Check(d1.IsMercyActive(mimicRow) && d1.IsMercyActive(mimicEnd - 1) && !d1.IsMercyActive(mimicEnd), "пощада до конца фазы Мимика");
            Eq(1, d1.MercyCount, "счётчик пощады");
            Eq(0, d1.RecentForks, "окно наблюдения начинается заново");

            // в живой сессии: бот всегда «прочитан» → Мимик отступает. Энергию не тратим, чтобы бот дожил
            // до 10 развилок (фаза Мимика — один блок, это 2+ фазы).
            var live = GameParams.CreateDefault();
            live.ReadPenalty = 0; live.WindowCost = 0; live.WindowCostIncrease = 0;
            var s = new GameSession(21, null, live);
            int mercyEvents = 0, mercyWindows = 0;
            s.OnMercy += row => mercyEvents++;
            s.OnWindowStarted += w => { if (w.MercyActive) { mercyWindows++; Check(!w.IsMimic, "под пощадой прогнозов нет"); } };
            Play(s, ReadBot(4), maxSeconds: 400);
            Check(mercyEvents >= 1 && mercyEvents == s.Summary.MercyCount, "пощада сработала и учтена: " + mercyEvents);
            Check(mercyWindows >= 1, "были окна под пощадой");
        }

        private static void LateWindowCost()
        {
            var s = new GameSession(12);
            int early = 0, late = 0;
            s.OnWindowStarted += w =>
            {
                Eq(ExpectedCost(GameParams.CreateDefault(), w), w.WindowCost, "окно #" + w.Index + " цикл " + w.Cycle);
                if (!w.CourageActive && w.From.Row >= 60) { if (w.Cycle >= 5) late++; else early++; }
            };
            s.OnMoved += m =>
            {
                if (m.Outcome == MoveOutcome.Hit && m.Energy > 0 && m.Energy < 100)
                    Eq(6 - s.CurrentWindow.WindowCost, m.EnergyDelta, "попадание − расход окна");
            };
            Play(s, FoolBot(12), maxSeconds: 600);
            Check(early > 0 && late > 0, "дошли до 6-го цикла: ранних окон " + early + ", поздних " + late);
        }

        private static void SoftStartCurve()
        {
            var p = GameParams.CreateDefault();
            Eq(40, p.SoftStartRows, "SoftStartRows");
            Eq(20, p.SoftStartBlendRows, "SoftStartBlendRows");
            var expect = new (int row, int cost)[] { (0, 2), (39, 2), (40, 2), (44, 2), (45, 3), (50, 3), (54, 3), (55, 4), (59, 4), (60, 4), (500, 4) };
            foreach (var (row, cost) in expect)
            {
                Eq(cost, p.SoftStartValue(row, p.SoftStartWindowCost, p.WindowCost), "расход окна на ряду " + row);
                Eq(cost, p.SoftStartValue(row, p.SoftStartMissPenalty, p.MissPenalty), "штраф промаха на ряду " + row);
            }
            // монотонно и без скачков больше 1 на шаг; в обратную сторону (soft > normal) — симметрично
            for (int row = 0; row < 80; row++)
            {
                int a = p.SoftStartValue(row, 2, 10), b = p.SoftStartValue(row + 1, 2, 10);
                Check(b >= a && b - a <= 1, "плавный рост на ряду " + row);
                Eq(12 - a, p.SoftStartValue(row, 10, 2), "симметрия на ряду " + row);
            }
            var off = p.Clone(); off.SoftStartRows = 0; off.SoftStartBlendRows = 0;
            Eq(4, off.SoftStartValue(0, 2, 4), "выключено — обычное значение");
            var jump = p.Clone(); jump.SoftStartBlendRows = 0;
            Eq(2, jump.SoftStartValue(39, 2, 4), "без перехода: до SoftStartRows мягко");
            Eq(4, jump.SoftStartValue(40, 2, 4), "без перехода: со SoftStartRows обычное");
            // мягкий старт только смягчает: «бесплатная» экономика (WindowCost = MissPenalty = 0) остаётся бесплатной
            var free = p.Clone(); free.WindowCost = 0; free.MissPenalty = 0; free.WindowCostIncrease = 0;
            for (int row = 0; row < 80; row++) Check(free.WindowCostAt(row) == 0 && free.MissPenaltyAt(row) == 0, "бесплатная экономика на ряду " + row);
            var mild = p.Clone(); mild.WindowCost = 1;
            Eq(1, mild.WindowCostAt(0), "WindowCost ниже мягкого — берётся он");
            var bad = p.Clone(); bad.SoftStartWindowCost = -1;
            Throws<ArgumentException>(() => bad.Validate(), "отрицательный расход мягкого старта");
            bad = p.Clone(); bad.NewbieRuns = -1;
            Throws<ArgumentException>(() => bad.Validate(), "отрицательный NewbieRuns");

            // живой забег: каждое окно и каждый промах — по кривой (бот промахивается каждым 3-м ходом)
            for (int seed = 1; seed <= 20; seed++)
            {
                var s = new GameSession(seed);
                int misses = 0, softWindows = 0;
                s.OnWindowStarted += w =>
                {
                    int miss = p.MissPenaltyAt(w.From.Row);
                    Eq(ExpectedCost(p, w), w.WindowCost, "seed " + seed + " окно #" + w.Index + " ряд " + w.From.Row);
                    Eq(miss, w.MissPenalty, "штраф промаха окна на ряду " + w.From.Row);
                    Eq(w.From.Row < p.SoftStartRows + p.SoftStartBlendRows - 5, w.SoftStart, "флаг мягкого старта на ряду " + w.From.Row);
                    if (w.SoftStart) softWindows++;
                };
                s.OnMoved += m =>
                {
                    if (m.Outcome != MoveOutcome.Miss || m.Energy == 0 || m.Energy == 100) return;
                    Eq(-s.CurrentWindow.MissPenalty - s.CurrentWindow.WindowCost, m.EnergyDelta, "промах на ряду " + m.From.Row);
                    misses++;
                };
                Play(s, SloppyBot(seed, 3), maxSeconds: 120);
                Check(misses > 3 && softWindows > 10, "seed " + seed + ": промахов " + misses + ", окон мягкого старта " + softWindows);
            }
        }

        private static void SoftStartKeepsTrack()
        {
            // мягкий старт и забеги новичка меняют только экономику: лента — та же функция от seed
            var hard = GameParams.CreateDefault();
            hard.SoftStartRows = 0; hard.SoftStartBlendRows = 0; hard.NewbieRuns = 0;
            foreach (int seed in new[] { 1, 21, 77, 1000 })
            {
                string a = RowsTrace(new GameSession(seed, new PlayerProfile(), null, runsPlayed: 0), seed);
                string b = RowsTrace(new GameSession(seed, null, hard), seed);
                string c = RowsTrace(new GameSession(seed, new PlayerProfile { RunsPlayed = 10, MimicForks = 100 }), seed);
                Check(a.Length > 500, "трасса рядов пуста");
                int n = Math.Min(a.Length, Math.Min(b.Length, c.Length));
                Check(n > 500 && a.Substring(0, n) == b.Substring(0, n) && a.Substring(0, n) == c.Substring(0, n), "seed " + seed + ": лента зависит от экономики");
            }
        }

        /// <summary>Ряды, отданные в OnRowSpawned, пока бот берёт метки (длина забега разная — сравниваем общий префикс).</summary>
        private static string RowsTrace(GameSession s, int seed)
        {
            var sb = new StringBuilder();
            s.OnRowSpawned += r => sb.Append(r.Index).Append(':').Append(r.MarkMask).Append(';');
            Play(s, MarkBot(seed, 70), maxSeconds: 60);
            return sb.ToString();
        }

        private static void NewbieRuns()
        {
            var p = GameParams.CreateDefault();
            Eq(3, p.NewbieRuns, "NewbieRuns");
            Eq(4, p.NewbieReadPenalty, "NewbieReadPenalty");
            // профиль прошёл обучение (MimicForks ≥ 6) — видна только поблажка новичка
            for (int runs = 0; runs <= 4; runs++)
            {
                var s = new GameSession(21, new PlayerProfile { RunsPlayed = runs, MimicForks = 100 });
                bool newbie = runs < 3;
                Eq(newbie, s.IsNewbieRun, "забег #" + (runs + 1));
                Eq(runs, s.RunsPlayedBefore, "сыграно до забега");
                int reads = 0;
                s.OnWindowStarted += w => { if (w.IsMimic) Eq(newbie ? 4 : 8, w.ReadPenalty, "штраф «ПРОЧИТАН» в окне"); };
                s.OnMoved += m =>
                {
                    if (m.Outcome != MoveOutcome.Read || m.Energy == 0) return;
                    Eq(-(newbie ? 4 : 8) - s.CurrentWindow.WindowCost, m.EnergyDelta, "забег #" + (runs + 1) + ": «ПРОЧИТАН»");
                    reads++;
                };
                Play(s, ReadBot(4), maxSeconds: 300);
                Check(reads >= 5, "мало «ПРОЧИТАН»: " + reads);
            }

            // новый профиль: обучение (6 мягких развилок) + забег новичка — «ПРОЧИТАН» −4 на всех развилках
            var fresh = new GameSession(21, new PlayerProfile());
            int freshReads = 0;
            fresh.OnMoved += m =>
            {
                if (m.Outcome != MoveOutcome.Read || m.Energy == 0) return;
                Eq(-4 - fresh.CurrentWindow.WindowCost, m.EnergyDelta, "новый профиль, развилка " + fresh.Journal.Count);
                freshReads++;
            };
            Play(fresh, ReadBot(4), maxSeconds: 300);
            Check(freshReads > p.TutorialSoftReadForks, "развилок больше, чем обучающих: " + freshReads);

            // обучающий штраф ниже штрафа новичка — берётся меньший
            var gentle = p.Clone(); gentle.TutorialReadPenaltyPercent = 25;
            var g = new GameSession(21, new PlayerProfile(), gentle);
            g.OnMoved += m =>
            {
                if (m.Outcome != MoveOutcome.Read || m.Energy == 0) return;
                Eq(-(g.Journal.Count <= 6 ? 2 : 4) - g.CurrentWindow.WindowCost, m.EnergyDelta, "меньший из штрафов, развилка " + g.Journal.Count);
            };
            Play(g, ReadBot(4), maxSeconds: 300);

            // штраф новичка не бывает больше обычного
            var odd = p.Clone(); odd.NewbieReadPenalty = 20;
            var o = new GameSession(21, new PlayerProfile { MimicForks = 100 }, odd);
            o.OnWindowStarted += w => { if (w.IsMimic) Eq(8, w.ReadPenalty, "не больше ReadPenalty"); };
            Play(o, ReadBot(4), maxSeconds: 120);

            // поблажка заметно продлевает забег новичка, который часто «прочитан»
            int Dist(int runs) { var x = new GameSession(21, new PlayerProfile { RunsPlayed = runs, MimicForks = 100 }); Play(x, ReadBot(4)); return x.Summary.Distance; }
            int d0 = Dist(0), d3 = Dist(3);
            Info("«всегда прочитан»: забег новичка " + d0 + " рядов, 4-й забег " + d3);
            Check(d0 > d3, "забег новичка должен быть длиннее");
        }

        private static void NewbieRunsInput()
        {
            Check(!new GameSession(1).IsNewbieRun && new GameSession(1).RunsPlayedBefore == -1, "без профиля и runsPlayed — не новичок");
            Check(new GameSession(1, null, null, runsPlayed: 0).IsNewbieRun, "runsPlayed без профиля");
            Check(new GameSession(1, new PlayerProfile()).IsNewbieRun, "новый профиль — новичок");
            Check(!new GameSession(1, new PlayerProfile { RunsPlayed = 3 }).IsNewbieRun, "4-й забег — не новичок");
            Check(!new GameSession(1, new PlayerProfile(), null, runsPlayed: 7).IsNewbieRun, "явный runsPlayed важнее профиля");
            Check(new GameSession(1, new PlayerProfile { RunsPlayed = 50 }, null, runsPlayed: 2).IsNewbieRun, "явный runsPlayed важнее профиля (2)");
            var off = GameParams.CreateDefault(); off.NewbieRuns = 0;
            Check(!new GameSession(1, new PlayerProfile(), off).IsNewbieRun, "NewbieRuns = 0 — выключено");

            // счётчик живёт в профиле вызывающей стороны: RecordRun → следующий забег уже на 1 дальше
            var profile = new PlayerProfile();
            for (int i = 0; i < 4; i++)
            {
                var s = new GameSession(100 + i, profile);
                Eq(i, s.RunsPlayedBefore, "забег " + (i + 1));
                Eq(i < 3, s.IsNewbieRun, "забег " + (i + 1) + " новичок");
                Play(s, MarkBot(i, 70), maxSeconds: 60);
                profile.RecordRun(s);
            }

            // повтор с теми же входными данными совпадает; с другим runsPlayed — расходится (экономика другая)
            var v = new GameSession(21, null, null, runsPlayed: 1);
            Play(v, ReadBot(4), maxSeconds: 300);
            Eq(v.Summary.ToJson(false), GameSession.Replay(21, v.InputLog, v.ClockMicros, null, null, runsPlayed: 1).ToJson(false), "повтор забега новичка");
            bool diverged;
            try { diverged = v.Summary.ToJson(false) != GameSession.Replay(21, v.InputLog, v.ClockMicros, null, null, runsPlayed: 5).ToJson(false); }
            catch (InvalidOperationException) { diverged = true; }   // без поблажки забег кончился раньше ввода
            Check(diverged, "runsPlayed влияет на итог");
        }

        private static void CourageWindows()
        {
            var p = GameParams.CreateDefault();
            p.CourageMinMs = p.CourageMaxMs = 4500;
            var s = new GameSession(33, null, p);
            long start = long.MaxValue, end = long.MinValue;
            int checkedWindows = 0, waivedWindows = 0, onEvents = 0, offEvents = 0;
            bool windowFlag = false;
            s.OnCourageChanged += on => { if (on) onEvents++; else offEvents++; };
            s.OnWindowStarted += w =>
            {
                bool expected = w.OpenMicros >= start && w.OpenMicros < end;
                Eq(expected, w.CourageActive, "окно #" + w.Index + " кураж");
                Eq(expected, s.IsCourageActive, "IsCourageActive");
                windowFlag = w.CourageActive;
                checkedWindows++;
                if (expected) waivedWindows++;
            };
            s.OnMoved += m =>
            {
                Eq(windowFlag, m.CostWaived, "расход списан/не списан по флагу окна");
                if (!m.CourageTriggered) return;
                long st = s.ClockMicros + p.JumpDurationMs * 1000L;   // кураж — со следующего окна, после приземления
                if (start <= st && st < end) end = Math.Max(end, st + 4_500_000);
                else { start = st; end = st + 4_500_000; }
            };
            Play(s, FoolBot(4), maxSeconds: 300);
            Check(p.CourageStreak == 4, "кураж — 4 ОБМАНУЛ подряд");
            Info("окон: " + checkedWindows + ", из них под куражом: " + waivedWindows + ", включений: " + onEvents);
            Check(waivedWindows >= 4, "кураж должен покрыть несколько окон");
            Check(onEvents >= 1 && offEvents >= 1, "события OnCourageChanged");
        }

        private static void CourageDurationRange()
        {
            var p = GameParams.CreateDefault();
            for (int seed = 1; seed <= 20; seed++)
            {
                var s = new GameSession(seed, null, p);
                long trigger = -1, firstOff = -1;
                bool retrigger = false;
                s.OnMoved += m => { if (m.CourageTriggered) { if (trigger < 0) trigger = s.CurrentWindow.DeadlineMicros; else if (firstOff < 0) retrigger = true; } };
                s.OnWindowStarted += w => { if (trigger >= 0 && firstOff < 0 && w.OpenMicros > trigger && !w.CourageActive) firstOff = w.OpenMicros; };
                Play(s, FoolBot(seed), maxSeconds: 200);
                if (trigger < 0 || firstOff < 0 || retrigger) continue;
                long span = firstOff - trigger;
                int maxWindowUs = (p.BaseWindowMs + p.MimicExtraMs) * 1000;
                Check(span >= 4_000_000 && span <= 5_000_000 + maxWindowUs, "seed " + seed + ": кураж длился " + span / 1000 + " мс");
            }
        }

        private static void PredictorPriors()
        {
            var pr = new MimicPredictor(GameParams.CreateDefault());
            Eq(JumpDir.LongRight, pr.Predict(JumpDir.LongLeft, JumpDir.LongRight), "правша");
            Eq(JumpDir.WideRight, pr.Predict(JumpDir.WideLeft, JumpDir.WideRight), "правша (широкие)");
            Eq(JumpDir.LongRight, pr.Predict(JumpDir.WideRight, JumpDir.LongRight), "любит длинный");
            Eq(JumpDir.LongLeft, pr.Predict(JumpDir.WideLeft, JumpDir.LongLeft), "любит длинный (слева)");
            pr.Predict(JumpDir.LongLeft, JumpDir.LongRight, out int conf);
            Check(conf > 50 && conf < 70, "стартовая уверенность умеренная: " + conf);
        }

        private static void PredictorLearnsHabit()
        {
            var pr = new MimicPredictor(GameParams.CreateDefault());
            for (int i = 0; i < 6; i++)
            {
                pr.Observe(JumpDir.LongRight, 1, false, default, default);   // вынужденный ход между развилками
                pr.Observe(JumpDir.WideLeft, 2, true, JumpDir.WideLeft, JumpDir.LongRight);
            }
            Eq(JumpDir.WideLeft, pr.Predict(JumpDir.WideLeft, JumpDir.LongRight), "привычка WideLeft на этой развилке");
        }

        private static void PredictorForcedMoves()
        {
            var p = GameParams.CreateDefault();
            var fresh = new MimicPredictor(p);
            var forced = new MimicPredictor(p);
            var chosen = new MimicPredictor(p);
            for (int i = 0; i < 10; i++)
            {
                forced.Observe(JumpDir.WideLeft, 1, false, default, default);
                chosen.Observe(JumpDir.WideLeft, 2, false, default, default);   // свободный выбор в спокойной фазе
            }
            long[] a = new long[4], b = new long[4], c = new long[4];
            fresh.ComputeDistribution(JumpDir.WideLeft, JumpDir.LongRight, a);
            forced.ComputeDistribution(JumpDir.WideLeft, JumpDir.LongRight, b);
            chosen.ComputeDistribution(JumpDir.WideLeft, JumpDir.LongRight, c);
            Check(a.SequenceEqual(b), "вынужденные ходы не меняют статистику");
            Eq(JumpDir.LongRight, fresh.Predict(JumpDir.WideLeft, JumpDir.LongRight), "без данных — стартовые веса");
            Eq(JumpDir.WideLeft, chosen.Predict(JumpDir.WideLeft, JumpDir.LongRight), "выбор в спокойной фазе учит Мимика");
        }

        private static void PredictorPairWeight()
        {
            // P = (100·Pg + W·Pp) / (100 + W): проверяем по крайним весам 0 (только глобальная) и 10000 (почти только пара)
            MimicPredictor Make(int w)
            {
                var p = GameParams.CreateDefault();
                p.PairWeightPercent = w;
                var pr = new MimicPredictor(p);
                for (int i = 0; i < 8; i++)
                {
                    pr.Observe(JumpDir.LongRight, 2, false, default, default);                       // глобально — вправо
                    pr.Observe(JumpDir.LongLeft, 2, true, JumpDir.LongLeft, JumpDir.LongRight);      // на этой паре — влево
                }
                return pr;
            }
            long[] g = new long[4], pp = new long[4], d = new long[4], d2 = new long[4];
            Make(0).ComputeDistribution(JumpDir.LongLeft, JumpDir.LongRight, g);
            Make(10000).ComputeDistribution(JumpDir.LongLeft, JumpDir.LongRight, pp);
            Make(100).ComputeDistribution(JumpDir.LongLeft, JumpDir.LongRight, d);
            Make(200).ComputeDistribution(JumpDir.LongLeft, JumpDir.LongRight, d2);
            for (int i = 0; i < 4; i++)
            {
                // pp — смесь при весе 10000; восстанавливаем чистую парную оценку Pp = (10100·pp − 100·g) / 10000
                long pure = (10100 * pp[i] - 100 * g[i]) / 10000;
                Check(Math.Abs(d[i] - (g[i] + pure) / 2) <= 2, "вес 100: поровну, направление " + (JumpDir)i);
                Check(Math.Abs(d2[i] - (g[i] + 2 * pure) / 3) <= 2, "вес 200: пара вдвое весомее, направление " + (JumpDir)i);
            }
            Check(pp[(int)JumpDir.LongLeft] > pp[(int)JumpDir.LongRight] && g[(int)JumpDir.LongLeft] < pp[(int)JumpDir.LongLeft], "пара тянет влево, глобальная — вправо");
        }

        private static void CalmBaitBeatsRandom()
        {
            var bait = new List<int>();
            var coin = new List<int>();
            long baitRead = 0, baitFooled = 0, baitBluffs = 0;
            for (int seed = 1; seed <= 40; seed++)
            {
                var a = new GameSession(seed);
                Play(a, CalmBaitBot(seed), maxSeconds: 600);
                bait.Add(a.Summary.Distance);
                baitRead += a.Summary.ReadCount; baitFooled += a.Summary.FooledCount; baitBluffs += a.Summary.BluffCount;
                var b = new GameSession(seed);
                Play(b, MarkBot(seed, 50), maxSeconds: 600);
                coin.Add(b.Summary.Distance);
            }
            bait.Sort(); coin.Sort();
            int mb = bait[bait.Count / 2], mc = coin[coin.Count / 2];
            Info("медиана: прикорм → слом " + mb + " рядов (Мимик угадал " + Pct(baitRead, baitRead + baitFooled) + "%, блефов " + baitBluffs / 40 + " за забег), монетка " + mc + " рядов");
            Check(mb > mc, "прикорм → слом должен жить дольше случайного: " + mb + " vs " + mc);
        }

        private static void PredictorLearnsAlternation()
        {
            var pr = new MimicPredictor(GameParams.CreateDefault());
            JumpDir a = JumpDir.LongLeft, b = JumpDir.LongRight;
            int correct = 0, total = 0;
            for (int i = 0; i < 60; i++)
            {
                JumpDir actual = i % 2 == 0 ? a : b;
                if (i >= 20) { total++; if (pr.Predict(a, b) == actual) correct++; }
                pr.Observe(actual, true, a, b);
            }
            Info("чередование L/R: угадано " + correct + "/" + total);
            Check(correct * 100 / total >= 90, "n-граммы должны ловить чередование");
        }

        private static void SweptWhenIdle()
        {
            var s = new GameSession(3);
            s.Start();
            while (s.IsRunning && s.ClockSeconds < 60) s.Tick(0.05f);
            Eq(GameOverReason.Swept, s.Summary.Reason, "причина");
            Eq(3, s.Summary.Timeouts, "StartLead=2 → накрыло на 3-м пропуске");
            Eq(60 - 3 * (4 + 2), s.Summary.FinalEnergy, "энергия: таймаут −4 и расход мягкого старта 2");
        }

        private static void BigTickEquivalent()
        {
            var a = new GameSession(3); a.Start();
            while (a.IsRunning) a.Tick(0.01f);
            var b = new GameSession(3); b.Start();
            b.Tick(1000f);
            Eq(a.Summary.ToJson(false), b.Summary.ToJson(false), "итог одинаков");
        }

        private static void ExhaustedWhenMissing()
        {
            var s = new GameSession(9);
            Play(s, MissBot(5));
            Eq(GameOverReason.Exhausted, s.Summary.Reason, "причина");
            Eq(0, s.Summary.FinalEnergy, "энергия 0");
        }

        private static void SessionDeterminism()
        {
            string a = Trace(1234, MarkBot(9)), b = Trace(1234, MarkBot(9)), c = Trace(1235, MarkBot(9));
            Check(a.Length > 1000, "трасса пуста");
            Check(a == b, "одинаковый seed и ввод → разные события");
            Check(a != c, "разные seed → одинаковые события");
            string f1 = Trace(77, FoolBot(1)), f2 = Trace(77, FoolBot(1));
            Check(f1 == f2, "детерминизм с куражом");
        }

        private static void ReplayReproduces()
        {
            foreach (int seed in new[] { 5, 17, 99 })
            {
                foreach (Bot bot in new[] { MarkBot(seed), FoolBot(seed), RandomBot(seed) })
                {
                    var s = new GameSession(seed);
                    Play(s, bot, maxSeconds: 120);
                    RunSummary replay = GameSession.Replay(seed, s.InputLog, s.ClockMicros);
                    Eq(s.Summary.ToJson(false), replay.ToJson(false), "seed " + seed);
                }
                // разная реакция на каждом ходу (время хода меняет, когда откроются следующие окна) + профиль
                var rng = new Pcg32((ulong)seed, 3);
                var profile = new PlayerProfile();
                var v = new GameSession(seed, profile);
                Bot mark = MarkBot(seed);
                v.Start();
                long wait = 0;
                int lastWindow = -1;
                while (v.IsRunning && v.ClockSeconds < 120)
                {
                    if (v.WindowIndex != lastWindow) { lastWindow = v.WindowIndex; wait = (100 + rng.NextInt(800)) * 1000L; }
                    if (v.CanMove && v.ClockMicros - v.CurrentWindow.OpenMicros >= wait) v.TryMove(mark(v).Value);
                    v.TickMicros(7_919);
                }
                if (v.IsRunning) v.Quit();
                Check(v.Summary.Timeouts > 0, "были и таймауты");
                RunSummary r2 = GameSession.Replay(seed, v.InputLog, v.ClockMicros, new PlayerProfile());
                Eq(v.Summary.ToJson(false), r2.ToJson(false), "повтор с переменной реакцией, seed " + seed);
            }
        }

        private static void EarlyMoveTiming()
        {
            var p = GameParams.CreateDefault();
            var s = new GameSession(14);
            long expectedOpen = 0;
            int windows = 0, afterJump = 0, afterTimeout = 0;
            float lastTape = float.MinValue;
            s.OnWindowStarted += w =>
            {
                Eq(expectedOpen, w.OpenMicros, "окно #" + w.Index + " открылось вовремя");
                if (w.Index == 0) Eq(800_000L, w.DeadlineMicros - w.OpenMicros, "стартовый максимум на решение 800 мс");
                windows++;
            };
            s.OnMoved += m =>
            {
                if (m.Landed) { expectedOpen = s.ClockMicros + p.JumpDurationMs * 1000L; afterJump++; Check(s.IsJumping && !s.CanMove, "после хода — прыжок"); }
                else { expectedOpen = s.CurrentWindow.DeadlineMicros; afterTimeout++; }
            };
            var rng = new Pcg32(14, 1);
            Bot mark = MarkBot(14);
            s.Start();
            int skipWindow = -1;
            while (s.IsRunning && s.ClockSeconds < 60)
            {
                if (s.CanMove && s.WindowIndex != skipWindow && s.ClockMicros - s.CurrentWindow.OpenMicros >= 120_000)
                {
                    if (rng.NextInt(12) == 0) skipWindow = s.WindowIndex;   // иногда ждём таймаута
                    else s.TryMove(mark(s).Value);
                }
                float tape = s.TapePosition;
                Check(tape >= lastTape - 1e-4f, "лента не едет назад: " + lastTape + " → " + tape);
                Check(tape - lastTape < 0.6f || lastTape == float.MinValue, "лента без скачков: " + lastTape + " → " + tape);
                lastTape = tape;
                s.TickMicros(16_667);
            }
            Info("окон " + windows + ": после прыжка " + afterJump + ", после таймаута " + afterTimeout);
            Check(afterJump > 20 && afterTimeout > 2, "оба случая проверены");
        }

        private static void TempoNeutralEnergy()
        {
            // Расход привязан к шагу ленты (одно окно = один ряд ленты), а не ко времени: быстрый игрок
            // проходит столько же рядов, просто быстрее.
            var fast = new List<int>();
            var slow = new List<int>();
            for (int seed = 1; seed <= 40; seed++)
            {
                var a = new GameSession(seed); Play(a, MarkBot(seed, 50), reactionMs: 150); fast.Add(a.Summary.Distance);
                var b = new GameSession(seed); Play(b, MarkBot(seed, 50), reactionMs: 450); slow.Add(b.Summary.Distance);
            }
            // межквартильное среднее: медиана 40 забегов может попасть в «дыру» распределения и прыгнуть на 10%+
            int mf = InterquartileMean(fast), ms = InterquartileMean(slow);
            Info("межквартильное среднее рядов: реакция 150 мс — " + mf + ", 450 мс — " + ms);
            Check(Math.Abs(mf - ms) * 100 <= 5 * Math.Max(mf, ms), "дистанция не должна зависеть от темпа больше чем на 5%");
        }

        private static void TutorialMimic()
        {
            int openSeen = 0, sealedSeen = 0, softReads = 0, hardReads = 0;
            // runsPlayed = NewbieRuns: обучение по развилкам без поблажек забегов новичка (их проверяет NewbieRuns)
            var s = new GameSession(21, new PlayerProfile(), null, runsPlayed: GameParams.CreateDefault().NewbieRuns);
            s.OnWindowStarted += w =>
            {
                if (!w.IsMimic) { Check(!w.IsOpenPrediction, "без Мимика прогноз не открыт"); return; }
                int n = s.Journal.Count;   // номер развилки в забеге (1..)
                MimicJournalEntry e = s.Journal.Last;
                if (n <= 2)
                {
                    Check(w.IsOpenPrediction && w.OpenPrediction == e.SealedPrediction, "развилка " + n + ": прогноз открыт до хода");
                    Check(e.IsOpen && e.Prediction == e.SealedPrediction && s.OpenPrediction == e.SealedPrediction, "журнал и сессия отдают открытый прогноз");
                    openSeen++;
                }
                else
                {
                    Check(!w.IsOpenPrediction && s.OpenPrediction == null && e.Prediction == null, "развилка " + n + ": запечатан");
                    sealedSeen++;
                }
            };
            s.OnMoved += m =>
            {
                if (m.Outcome != MoveOutcome.Read || m.Energy == 0) return;
                int n = s.Journal.Count;
                int cost = s.CurrentWindow.WindowCost;
                if (n <= 6) { Eq(-4 - cost, m.EnergyDelta, "развилка " + n + ": мягкий «ПРОЧИТАН»"); softReads++; }
                else { Eq(-8 - cost, m.EnergyDelta, "развилка " + n + ": обычный «ПРОЧИТАН»"); hardReads++; }
                Check(!m.IsBluff, "на «ПРОЧИТАН» блефа нет");
            };
            Play(s, ReadBot(4), maxSeconds: 300);
            Check(openSeen == 2 && sealedSeen >= 1 && softReads >= 5 && hardReads >= 1, "открытых " + openSeen + ", запечатанных " + sealedSeen + ", мягких " + softReads + ", обычных " + hardReads);

            // открытый прогноз: обойти его — «ОБМАНУЛ», но без бонуса блефа
            var f = new GameSession(21, new PlayerProfile());
            f.OnMoved += m => { if (m.WasMimic && f.Journal.Last.IsOpen) { Eq(MoveOutcome.Fooled, m.Outcome, "обошёл открытый прогноз"); Check(!m.IsBluff, "открытый прогноз — не блеф"); } };
            Play(f, FoolBot(4), maxSeconds: 60);

            // обучение считается по жизни профиля: у профиля с 1 развилкой открыт ещё 1 прогноз; с 6+ — ничего
            Eq(1, CountOpen(new PlayerProfile { MimicForks = 1 }), "профиль с 1 развилкой — ещё 1 открытая");
            Eq(0, CountOpen(new PlayerProfile { MimicForks = 6 }), "опытный профиль — без обучения");
            Eq(0, CountOpen(null), "без профиля (сервер/боты) — без обучения");
        }

        /// <summary>Ожидаемый расход окна: мягкий старт по ряду, +2 с 6-го цикла, 0 под куражом.</summary>
        private static int ExpectedCost(GameParams p, WindowInfo w)
        {
            if (w.CourageActive) return 0;
            return p.WindowCostAt(w.From.Row) + (w.Cycle >= p.WindowCostIncreaseFromCycle ? p.WindowCostIncrease : 0);
        }

        private static int InterquartileMean(List<int> values)
        {
            var v = values.OrderBy(x => x).ToList();
            int from = v.Count / 4, to = v.Count - v.Count / 4;
            long sum = 0;
            for (int i = from; i < to; i++) sum += v[i];
            return (int)(sum / Math.Max(1, to - from));
        }

        private static int CountOpen(PlayerProfile profile)
        {
            var s = new GameSession(21, profile);
            int open = 0;
            s.OnWindowStarted += w => { if (w.IsOpenPrediction) open++; };
            Play(s, MarkBot(4), maxSeconds: 120);
            return open;
        }

        private static void ProfileRoundTrip()
        {
            var profile = new PlayerProfile { PlayerId = "игрок \"№1\"\n\t\\ ok" };
            var s = new GameSession(50, profile);
            Play(s, MarkBot(50, 85));
            profile.RecordRun(s);
            Throws<InvalidOperationException>(() => profile.RecordRun(s), "повторная запись");

            // Вторая память (Глаз за кампанию) учит тот же забег, не мешая основному профилю.
            var eyeMemory = new PlayerProfile();
            eyeMemory.Absorb(s);
            Eq(1, eyeMemory.RunsPlayed, "память Глаза: забегов");
            Eq(profile.TotalMoves, eyeMemory.TotalMoves, "память Глаза: ходов столько же");
            Check(eyeMemory.PredictorGlobal != null && eyeMemory.PredictorGlobal.SequenceEqual(profile.PredictorGlobal),
                "память Глаза: та же статистика предсказателя");
            Throws<InvalidOperationException>(() => eyeMemory.Absorb(new GameSession(51)), "память Глаза: только законченный забег");
            string json = profile.ToJson();
            PlayerProfile back = PlayerProfile.FromJson(json);
            Eq(json, back.ToJson(), "JSON туда-обратно");
            Eq(profile.PlayerId, back.PlayerId, "строка с экранированием");
            Eq(1, back.RunsPlayed, "забегов");
            Check(back.PredictorGlobal != null && back.PredictorGlobal.Sum() > 0, "статистика предсказателя сохранена");

            // Перенос: обученный профиль меняет распределение предсказателя.
            var fresh = new GameSession(1);
            var learned = new GameSession(1, back);
            long[] pf = new long[4], pl = new long[4];
            fresh.DebugPredictorDistribution(JumpDir.LongLeft, JumpDir.LongRight, pf);
            learned.DebugPredictorDistribution(JumpDir.LongLeft, JumpDir.LongRight, pl);
            Check(!pf.SequenceEqual(pl), "профиль должен влиять на Мимика");

            // Сессия не меняет профиль сама.
            string before = back.ToJson();
            Play(learned, MarkBot(2));
            Eq(before, back.ToJson(), "профиль меняется только через RecordRun");

            Throws<FormatException>(() => PlayerProfile.FromJson("{\"version\": 99}"), "версия из будущего");
            Throws<FormatException>(() => PlayerProfile.FromJson("[1,2"), "битый JSON");
            PlayerProfile empty = PlayerProfile.FromJson("{}");
            Eq(0, empty.RunsPlayed, "пустой профиль");
        }

        private static void SummaryAndStyle()
        {
            var p = GameParams.CreateDefault();
            Eq(PlayStyle.RightHanded, PlayStyles.Classify(new[] { 0, 0, 10, 10 }, 0, 0, p), "правша");
            Eq(PlayStyle.Sprinter, PlayStyles.Classify(new[] { 0, 10, 10, 0 }, 0, 0, p), "спринтер");
            Eq(PlayStyle.Zigzag, PlayStyles.Classify(new[] { 10, 0, 0, 10 }, 0, 0, p), "зигзаг");
            Eq(PlayStyle.LeftHanded, PlayStyles.Classify(new[] { 9, 9, 2, 2 }, 0, 0, p), "левша");
            Eq(PlayStyle.Chaotic, PlayStyles.Classify(new[] { 5, 5, 5, 5 }, 0, 0, p), "хаос");
            Eq(PlayStyle.Balanced, PlayStyles.Classify(new[] { 4, 4, 6, 4 }, 0, 0, p), "универсал");
            Eq(PlayStyle.Rookie, PlayStyles.Classify(new[] { 1, 1, 1, 1 }, 0, 0, p), "новичок");
            Eq(PlayStyle.Trickster, PlayStyles.Classify(new[] { 5, 5, 5, 5 }, 1, 5, p), "обманщик");
            Eq(PlayStyle.OpenBook, PlayStyles.Classify(new[] { 5, 5, 5, 5 }, 5, 1, p), "открытая книга");

            var s = new GameSession(8);
            Play(s, MarkBot(8));
            RunSummary r = s.Summary;
            Eq(r.MovesTotal, r.Hits + r.Misses, "ходы = попадания + промахи");
            Check(Math.Abs(r.MovePercents.Sum() - 100) <= 2, "проценты прыжков ≈ 100");
            Eq(r.MimicForks, s.Journal.Count, "развилки с Мимиком = записи журнала");
            Eq(r.MimicForks, r.ReadCount + r.FooledCount + r.MimicMissed + (s.Journal.Count(e => e.Verdict == MimicVerdict.Abandoned)), "исходы развилок");
            Check(r.GuessedPercent >= 0 && r.GuessedPercent <= 100, "процент угаданных");
            Check(!string.IsNullOrEmpty(r.StyleTitle), "подпись стиля");
            Check(r.ToJson().Contains("\"guessedPercent\"") && r.ToJson().Contains("\"bluffCount\""), "JSON сводки");
        }

        private static void FuzzInvariants()
        {
            for (int seed = 1; seed <= 300; seed++)
            {
                var s = new GameSession(seed);
                int lastRow = 0;
                s.OnMoved += m =>
                {
                    Check(m.Energy >= 0 && m.Energy <= 100, "энергия вне 0..100");
                    if (m.Landed)
                    {
                        Check(m.To.Row > m.From.Row, "ход не вперёд");
                        Check(m.To.Col >= 0 && m.To.Col < s.Columns, "конь вне ленты");
                        int dc = m.To.Col - m.From.Col, dr = m.To.Row - m.From.Row;
                        Check((Math.Abs(dc) == 1 && dr == 2) || (Math.Abs(dc) == 2 && dr == 1), "не буква Г");
                    }
                };
                Play(s, RandomBot(seed), maxSeconds: 300, perFrame: x =>
                {
                    Check(x.Horse.Row >= lastRow, "конь поехал назад");
                    lastRow = x.Horse.Row;
                    if (x.IsRunning) Check(x.Lead >= 0, "лента накрыла живого коня");
                });
                Check(s.State == SessionState.GameOver && s.Summary != null, "забег не закончился");
            }
        }

        // ================================================================== баланс (информативно)

        private static void BalanceReport()
        {
            Console.WriteLine();
            Console.WriteLine("— Баланс (информативно; бот всегда берёт метки, реакция 250 мс, до 15 мин) —");
            foreach (var (name, make) in new (string, Func<int, Bot>)[]
            {
                ("честная монетка на развилке ", seed => MarkBot(seed, 50)),
                ("правша 80% на развилке     ", seed => MarkBot(seed, 80)),
                ("прикорм → слом (уверен≥70) ", seed => CalmBaitBot(seed)),
                ("всегда обманывает (оракул) ", seed => FoolBot(seed)),
            })
            {
                var dist = new List<int>();
                var dur = new List<long>();
                long read = 0, fooled = 0, mimic = 0, mimicPhaseWindows = 0;
                for (int seed = 1; seed <= 100; seed++)
                {
                    var s = new GameSession(seed);
                    s.OnWindowStarted += w => { if (w.Phase == WavePhase.Mimic) mimicPhaseWindows++; };
                    Play(s, make(seed));
                    dist.Add(s.Summary.Distance);
                    dur.Add(s.Summary.DurationMs);
                    read += s.Summary.ReadCount;
                    fooled += s.Summary.FooledCount;
                    mimic += s.Summary.MimicForks;
                }
                dist.Sort();
                dur.Sort();
                Console.WriteLine("  " + name + ": медиана " + dist[dist.Count / 2] + " рядов / " + dur[dur.Count / 2] / 1000 + " с, " +
                                  "Мимик угадал " + Pct(read, read + fooled) + "%, окон-развилок в фазе Мимика " + Pct(mimic, mimicPhaseWindows) + "%");
            }
        }

        // ================================================================== боты и прогон

        private static RunSummary Play(GameSession s, Bot bot, int reactionMs = 250, float step = 1f / 60f, float maxSeconds = 900f, Action<GameSession> perFrame = null)
        {
            if (s.State == SessionState.NotStarted) s.Start();
            long reaction = reactionMs * 1000L;
            while (s.IsRunning && s.ClockSeconds < maxSeconds)
            {
                if (s.CanMove && s.ClockMicros - s.CurrentWindow.OpenMicros >= reaction)
                {
                    JumpDir? d = bot(s);
                    if (d.HasValue)
                    {
                        MoveResult r = s.TryMove(d.Value);
                        if (!r.Landed) throw new Exception("ход бота отклонён: " + r);
                    }
                }
                perFrame?.Invoke(s);
                s.Tick(step);
            }
            if (s.IsRunning) s.Quit();
            return s.Summary;
        }

        /// <summary>Всегда берёт метку; на развилке «лево/право» уходит вправо с вероятностью rightBias%.</summary>
        private static Bot MarkBot(int seed, int rightBias = 50)
        {
            var rng = new Pcg32((ulong)seed, 77);
            return s =>
            {
                IReadOnlyList<LegalMove> moves = s.GetLegalMoves();
                var marks = moves.Where(m => m.HasMark).ToList();
                if (marks.Count == 0) return moves[rng.NextInt(moves.Count)].Dir;
                if (marks.Count == 1) return marks[0].Dir;
                var right = marks.Where(m => m.Dir.IsRight()).ToList();
                var left = marks.Where(m => !m.Dir.IsRight()).ToList();
                if (right.Count > 0 && left.Count > 0)
                {
                    List<LegalMove> pool = rng.NextInt(100) < rightBias ? right : left;
                    return pool[rng.NextInt(pool.Count)].Dir;
                }
                return marks[rng.NextInt(marks.Count)].Dir;
            };
        }

        /// <summary>Подглядывает прогноз (internal) и прыгает на него.</summary>
        private static Bot ReadBot(int seed)
        {
            Bot fallback = MarkBot(seed);
            return s => s.CurrentWindow.IsMimic ? s.Journal.Last.SealedPrediction : fallback(s);
        }

        /// <summary>Подглядывает прогноз (internal) и прыгает на другую метку.</summary>
        private static Bot FoolBot(int seed)
        {
            Bot fallback = MarkBot(seed);
            return s =>
            {
                WindowInfo w = s.CurrentWindow;
                if (!w.IsMimic) return fallback(s);
                JumpDir pred = s.Journal.Last.SealedPrediction;
                return pred == w.ForkA ? w.ForkB : w.ForkA;
            };
        }

        /// <summary>
        /// «Прикорм → слом»: вне Мимика (в т.ч. на свободных развилках спокойной фазы) берёт правые/длинные метки;
        /// в окне Мимика смотрит только на публичную уверенность: если Мимик уверен (≥ 70%), ломает привычку
        /// (влево/широкий), иначе продолжает прикармливать. Прогноз не подглядывает.
        /// </summary>
        private static Bot CalmBaitBot(int seed)
        {
            Bot fallback = MarkBot(seed);
            return s =>
            {
                bool bait = !s.CurrentWindow.IsMimic || s.MimicConfidencePercent < 70;
                LegalMove? best = null;
                int bestScore = int.MinValue;
                foreach (LegalMove m in s.GetLegalMoves())
                {
                    if (!m.HasMark) continue;
                    int sc = (m.Dir.IsRight() == bait ? 2 : 0) + (m.Dir.IsLong() == bait ? 1 : 0);
                    if (sc > bestScore) { bestScore = sc; best = m; }
                }
                return best.HasValue ? best.Value.Dir : fallback(s);
            };
        }

        /// <summary>Как MarkBot, но каждым everyNth ходом (если можно) прыгает мимо метки.</summary>
        private static Bot SloppyBot(int seed, int everyNth)
        {
            Bot mark = MarkBot(seed);
            int n = 0;
            return s =>
            {
                var empty = s.GetLegalMoves().Where(m => !m.HasMark).ToList();
                if (++n % everyNth == 0 && empty.Count > 0) return empty[0].Dir;
                return mark(s);
            };
        }

        private static Bot MissBot(int seed)
        {
            var rng = new Pcg32((ulong)seed, 5);
            return s =>
            {
                var moves = s.GetLegalMoves();
                var empty = moves.Where(m => !m.HasMark).ToList();
                var pool = empty.Count > 0 ? empty : moves.ToList();
                return pool[rng.NextInt(pool.Count)].Dir;
            };
        }

        /// <summary>Случайный легальный ход; иногда пропускает окно.</summary>
        private static Bot RandomBot(int seed)
        {
            var rng = new Pcg32((ulong)seed, 9);
            int skippedWindow = -1;
            return s =>
            {
                if (s.WindowIndex == skippedWindow) return null;
                if (rng.NextInt(100) < 8) { skippedWindow = s.WindowIndex; return null; }
                var moves = s.GetLegalMoves();
                return moves[rng.NextInt(moves.Count)].Dir;
            };
        }

        private static string Trace(int seed, Bot bot)
        {
            var sb = new StringBuilder();
            var s = new GameSession(seed);
            s.OnRowSpawned += r => sb.Append('R').Append(r.Index).Append(':').Append(r.MarkMask).Append(';');
            s.OnWindowStarted += w => sb.Append('W').Append(w.ToString()).Append(w.CourageActive ? "+C" : "").Append(';');
            s.OnMoved += m => sb.Append('M').Append(m.ToString()).Append(';');
            s.OnCourageChanged += c => sb.Append("C").Append(c).Append(';');
            s.OnGameOver += g => sb.Append('G').Append(g.ToJson(false));
            Play(s, bot);
            foreach (MimicJournalEntry e in s.Journal) sb.Append('J').Append(e).Append(';');
            return sb.ToString();
        }

        // ================================================================== мини-фреймворк

        private static void Test(string name, Action body)
        {
            if (_filter != null && name.IndexOf(_filter, StringComparison.OrdinalIgnoreCase) < 0) return;
            try
            {
                body();
                _passed++;
                Console.WriteLine("PASS  " + name);
            }
            catch (Exception e)
            {
                _failed++;
                Console.WriteLine("FAIL  " + name + "\n      " + e.Message + "\n" + e.StackTrace);
            }
        }

        private static void Info(string msg) => Console.WriteLine("      · " + msg);

        private static void Check(bool ok, string msg)
        {
            if (!ok) throw new Exception(msg);
        }

        private static void Eq<T>(T expected, T actual, string msg)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new Exception(msg + ": ожидалось " + expected + ", получено " + actual);
        }

        private static void Throws<TEx>(Action a, string msg) where TEx : Exception
        {
            try { a(); }
            catch (TEx) { return; }
            throw new Exception(msg + ": ожидалось исключение " + typeof(TEx).Name);
        }

        private static int Pct(long part, long total) => total <= 0 ? 0 : (int)(part * 100 / total);
    }
}
