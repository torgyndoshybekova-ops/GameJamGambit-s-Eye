using System;
using System.Collections.Generic;

namespace Horse.Core
{
    /// <summary>
    /// Профиль игрока: накопленная статистика предсказателя (Мимик помнит привычки между забегами)
    /// и пожизненные счётчики для «Досье». Сериализуется в JSON без внешних библиотек.
    ///
    /// Сессия профиль только читает (при создании). Обновление — явно, после конца забега:
    /// <code>session.OnGameOver += s => { profile.RecordRun(session); Save(profile.ToJson()); };</code>
    /// </summary>
    public sealed class PlayerProfile
    {
        /// <summary>2 — счётчики предсказателя в фиксированной точке (×MimicPredictor.CountScale). Профили версии 1 конвертируются при чтении.</summary>
        public const int CurrentVersion = 2;

        public int Version = CurrentVersion;
        public string PlayerId = string.Empty;

        public int RunsPlayed;
        public long TotalWindows;
        public long TotalMoves;
        /// <summary>Пожизненные счётчики 4 прыжков (индекс = (int)JumpDir).</summary>
        public long[] MoveCounts = new long[JumpDirs.Count];
        public long Hits;
        public long Misses;
        public long Timeouts;
        public long MimicForks;
        public long ReadCount;
        public long FooledCount;
        public int BestDistance;
        public int BestScore;
        public int BestFooledStreak;
        public PlayStyle LastStyle = PlayStyle.Rookie;

        /// <summary>
        /// Таблица n-грамм предсказателя (MimicPredictor.GlobalTableSize) на конец последнего забега, уже с
        /// внутризабеговым забыванием; одно наблюдение = MimicPredictor.CountScale. null — Мимик вас не знает.
        /// </summary>
        public int[] PredictorGlobal;
        /// <summary>Таблица по парам развилки (MimicPredictor.PairTableSize), те же единицы, или null.</summary>
        public int[] PredictorPair;

        /// <summary>Пожизненный % угаданных Мимиком.</summary>
        public int LifetimeGuessedPercent => Bits.Percent(ReadCount, ReadCount + FooledCount);

        /// <summary>Стиль по всей истории игрока.</summary>
        public PlayStyle LifetimeStyle(GameParams p = null)
        {
            var counts = new int[JumpDirs.Count];
            for (int i = 0; i < counts.Length; i++) counts[i] = (int)Math.Min(int.MaxValue, MoveCounts[i]);
            return PlayStyles.Classify(counts, (int)Math.Min(int.MaxValue, ReadCount), (int)Math.Min(int.MaxValue, FooledCount), p ?? GameParams.CreateDefault());
        }

        /// <summary>
        /// Учесть законченный забег: счётчики + обученный предсказатель.
        /// Повторный вызов для той же сессии бросает исключение.
        /// </summary>
        public void RecordRun(GameSession session)
        {
            if (session == null) throw new ArgumentNullException(nameof(session));
            if (session.State != SessionState.GameOver || session.Summary == null)
                throw new InvalidOperationException("Забег ещё не закончен");
            if (session.ProfileRecorded) throw new InvalidOperationException("Этот забег уже записан в профиль");
            session.ProfileRecorded = true;
            Accumulate(session);
        }

        /// <summary>
        /// Учесть законченный забег во втором, параллельном профиле (например, в памяти Глаза за кампанию),
        /// не помечая сессию: основной профиль игрока по-прежнему записывает её через <see cref="RecordRun"/>.
        /// </summary>
        public void Absorb(GameSession session)
        {
            if (session == null) throw new ArgumentNullException(nameof(session));
            if (session.State != SessionState.GameOver || session.Summary == null)
                throw new InvalidOperationException("Забег ещё не закончен");
            Accumulate(session);
        }

        void Accumulate(GameSession session)
        {

            RunSummary s = session.Summary;
            RunsPlayed++;
            TotalWindows += s.Windows;
            EnsureArrays();
            for (int i = 0; i < JumpDirs.Count; i++)
            {
                MoveCounts[i] += s.MoveCounts[i];
                TotalMoves += s.MoveCounts[i];
            }
            Hits += s.Hits;
            Misses += s.Misses;
            Timeouts += s.Timeouts;
            MimicForks += s.MimicForks;
            ReadCount += s.ReadCount;
            FooledCount += s.FooledCount;
            if (s.Distance > BestDistance) BestDistance = s.Distance;
            if (s.Score > BestScore) BestScore = s.Score;
            if (s.BestFooledStreak > BestFooledStreak) BestFooledStreak = s.BestFooledStreak;
            LastStyle = s.Style;
            PredictorGlobal = session.Predictor.ExportGlobal();
            PredictorPair = session.Predictor.ExportPair();
        }

        public PlayerProfile Clone() => FromJson(ToJson(false));

        // ------------------------------------------------------------------ JSON

        public string ToJson(bool pretty = true)
        {
            EnsureArrays();
            var w = new JsonWriter(pretty);
            w.BeginObject()
                .Field("version", Version)
                .Field("playerId", PlayerId ?? string.Empty)
                .Field("runsPlayed", RunsPlayed)
                .Name("stats").BeginObject()
                    .Field("totalWindows", TotalWindows)
                    .Field("totalMoves", TotalMoves)
                    .Field("moveCounts", MoveCounts)
                    .Field("hits", Hits)
                    .Field("misses", Misses)
                    .Field("timeouts", Timeouts)
                    .Field("mimicForks", MimicForks)
                    .Field("read", ReadCount)
                    .Field("fooled", FooledCount)
                    .Field("bestDistance", BestDistance)
                    .Field("bestScore", BestScore)
                    .Field("bestFooledStreak", BestFooledStreak)
                    .Field("lastStyle", LastStyle.ToString())
                .EndObject();
            if (PredictorGlobal != null && PredictorPair != null)
            {
                w.Name("predictor").BeginObject()
                    .Field("contexts", MimicPredictor.Contexts)
                    .Field("global", PredictorGlobal)
                    .Field("pair", PredictorPair)
                .EndObject();
            }
            w.EndObject();
            return w.ToString();
        }

        /// <summary>Разбор профиля. Неизвестные поля игнорируются, отсутствующие — по умолчанию.</summary>
        public static PlayerProfile FromJson(string json)
        {
            if (!(JsonReader.Parse(json) is Dictionary<string, object> root))
                throw new FormatException("Профиль: ожидался JSON-объект");
            int version = JsonReader.Int(root, "version", 0);
            if (version > CurrentVersion) throw new FormatException("Профиль версии " + version + " новее поддерживаемой " + CurrentVersion);

            var p = new PlayerProfile
            {
                Version = CurrentVersion,
                PlayerId = JsonReader.Str(root, "playerId"),
                RunsPlayed = JsonReader.Int(root, "runsPlayed"),
            };
            Dictionary<string, object> st = JsonReader.Obj(root, "stats");
            p.TotalWindows = JsonReader.Long(st, "totalWindows");
            p.TotalMoves = JsonReader.Long(st, "totalMoves");
            long[] mc = JsonReader.LongArray(st, "moveCounts");
            if (mc != null && mc.Length == JumpDirs.Count) p.MoveCounts = mc;
            p.Hits = JsonReader.Long(st, "hits");
            p.Misses = JsonReader.Long(st, "misses");
            p.Timeouts = JsonReader.Long(st, "timeouts");
            p.MimicForks = JsonReader.Long(st, "mimicForks");
            p.ReadCount = JsonReader.Long(st, "read");
            p.FooledCount = JsonReader.Long(st, "fooled");
            p.BestDistance = JsonReader.Int(st, "bestDistance");
            p.BestScore = JsonReader.Int(st, "bestScore");
            p.BestFooledStreak = JsonReader.Int(st, "bestFooledStreak");
            if (Enum.TryParse(JsonReader.Str(st, "lastStyle", "Rookie"), out PlayStyle style)) p.LastStyle = style;

            Dictionary<string, object> pr = JsonReader.Obj(root, "predictor");
            if (pr != null && JsonReader.Int(pr, "contexts") == MimicPredictor.Contexts)
            {
                int[] g = JsonReader.IntArray(pr, "global");
                int[] pa = JsonReader.IntArray(pr, "pair");
                if (g != null && g.Length == MimicPredictor.GlobalTableSize && pa != null && pa.Length == MimicPredictor.PairTableSize)
                {
                    if (version < 2)
                    {
                        // v1 хранил целые наблюдения без фиксированной точки
                        UpscaleV1(g);
                        UpscaleV1(pa);
                    }
                    p.PredictorGlobal = g;
                    p.PredictorPair = pa;
                }
            }
            return p;
        }

        private static void UpscaleV1(int[] counts)
        {
            const long max = int.MaxValue / 2;
            for (int i = 0; i < counts.Length; i++)
            {
                long v = (long)counts[i] * MimicPredictor.CountScale;
                counts[i] = v < 0 ? 0 : (int)Math.Min(v, max);
            }
        }

        private void EnsureArrays()
        {
            if (MoveCounts == null || MoveCounts.Length != JumpDirs.Count) MoveCounts = new long[JumpDirs.Count];
        }
    }
}
