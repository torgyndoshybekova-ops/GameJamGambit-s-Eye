using System;
using System.Collections.Generic;

namespace Horse.Core
{
    /// <summary>Улика, найденная партией (может участвовать в проверке Алиби).</summary>
    public sealed class StoryClue
    {
        public string Id = string.Empty;
        public string Title = string.Empty;
        public string Description = string.Empty;
        /// <summary>Фактический тег улики для сопоставления Алиби (например "tracks_upward").</summary>
        public string AlibiTag = string.Empty;
        /// <summary>Тег версии Алиби, которую эта улика опровергает (например "first_visit_today").</summary>
        public string ContradictsTag = string.Empty;
        public string ChapterId = string.Empty;

        public StoryClue Clone() => (StoryClue)MemberwiseClone();
    }

    /// <summary>Карта показаний (механика «Свидетель»): фрагмент памяти одного из 7 героев.</summary>
    public sealed class TestimonyCard
    {
        public string Id = string.Empty;
        public HeroClass Hero = HeroClass.Fighter;
        public string Title = string.Empty;
        public string Claim = string.Empty;
        /// <summary>Тег показания для проверки Алиби.</summary>
        public string AlibiTag = string.Empty;
        /// <summary>Какой тег Алиби опровергает это показание.</summary>
        public string ContradictsTag = string.Empty;
        /// <summary>Открыто ли показание всей команде (true — идёт в зачёт финала «Свидетель»).</summary>
        public bool SharedWithParty = true;

        public TestimonyCard Clone() => (TestimonyCard)MemberwiseClone();
    }

    /// <summary>Записанная версия событий (Алиби Глаза, капитана или NPC), которую можно опровергнуть.</summary>
    public sealed class AlibiRecord
    {
        public string Id = string.Empty;
        public string Claim = string.Empty;
        public string AlibiTag = string.Empty;

        public AlibiRecord Clone() => (AlibiRecord)MemberwiseClone();
    }

    /// <summary>Доказанное противоречие в Алиби (связка двух несовместимых записей).</summary>
    public sealed class AlibiContradiction
    {
        public string IdA = string.Empty;
        public string IdB = string.Empty;
        public string Explanation = string.Empty;

        public AlibiContradiction Clone() => (AlibiContradiction)MemberwiseClone();
    }

    /// <summary>Лот, выигранный командой на Аукционе Клинка.</summary>
    public sealed class AuctionLotRecord
    {
        public string LotId = string.Empty;
        public string Title = string.Empty;
        public int CoinsSpent;
        public string SacrificedMemoryId = string.Empty;

        public AuctionLotRecord Clone() => (AuctionLotRecord)MemberwiseClone();
    }

    /// <summary>
    /// Снимок последнего забега для механики «Алгоритм» и экрана «Досье Алгоритма».
    /// Заполняется из RunSummary через StoryState.RecordRun(RunSummary).
    /// </summary>
    public sealed class AlgorithmSnapshot
    {
        public bool HasRun;
        public string LevelId = string.Empty;
        public int Distance;
        public int Score;
        public int ReadCount;
        public int FooledCount;
        /// <summary>% угаданных Глазом в последнем забеге (0..100).</summary>
        public int GuessedPercent;
        /// <summary>Сколько раз игрок блефовал против высокой уверенности Глаза.</summary>
        public int BluffCount;
        public int BestFooledStreak;
        public int CourageCount;
        public int AvgConfidencePercent;
        public PlayStyle Style = PlayStyle.Rookie;

        public string StyleTitleRu => PlayStyles.TitleRu(Style);
        public string StyleDescriptionRu => PlayStyles.DescriptionRu(Style);

        public AlgorithmSnapshot Clone() => (AlgorithmSnapshot)MemberwiseClone();

        public static AlgorithmSnapshot FromRunSummary(RunSummary summary)
        {
            if (summary == null) throw new ArgumentNullException(nameof(summary));
            return new AlgorithmSnapshot
            {
                HasRun = true,
                LevelId = summary.LevelId ?? string.Empty,
                Distance = summary.Distance,
                Score = summary.Score,
                ReadCount = summary.ReadCount,
                FooledCount = summary.FooledCount,
                GuessedPercent = Bits.Clamp(summary.GuessedPercent, 0, 100),
                BluffCount = Math.Max(0, summary.BluffCount),
                BestFooledStreak = Math.Max(0, summary.BestFooledStreak),
                CourageCount = Math.Max(0, summary.CourageCount),
                AvgConfidencePercent = Bits.Clamp(summary.AvgConfidencePercent, 0, 100),
                Style = summary.Style,
            };
        }
    }

    /// <summary>
    /// Полное сюжетное состояние кампании Gambit's Eye (чистый C#, без UnityEngine).
    /// Хранит безумие 0–100 всех 7 героев, улики, карты показаний (Свидетель), алиби и противоречия (Алиби),
    /// монеты и лоты (Аукцион), данные последнего забега (Алгоритм), флаги и выбранного капитана.
    /// Детерминированно сериализуется в JSON через MiniJson.
    /// </summary>
    public sealed class StoryState
    {
        public const int CurrentVersion = 1;
        public const int MaxMadness = 100;
        public const int DefaultCoins = 5;
        public const int DefaultUnity = 50;
        public const string AlibiContradictionFlag = "alibi_contradiction_found";

        private const ulong StoryRngStreamKey = 0x570A1D20B01E77A1UL;

        public int Version = CurrentVersion;
        public int Seed = 1337;
        /// <summary>Счётчик детерминированных бросков D20 — сохраняется в JSON для точного воспроизведения.</summary>
        public int RollCounter;

        public HeroClass Captain = HeroClass.Fighter;
        public bool HasChosenCaptain;
        public HeroClass ActiveHero = HeroClass.Fighter;

        private readonly int[] _madness = new int[HeroCatalog.Count];
        private readonly bool[] _captured = new bool[HeroCatalog.Count];
        private readonly int[] _arcStage = new int[HeroCatalog.Count];

        public int Coins = DefaultCoins;
        /// <summary>Сплочённость команды 0..100 (низкая → разобщённость, высокий риск «Идеального броска»).</summary>
        public int TeamUnity = DefaultUnity;
        /// <summary>Общий уровень тревоги подземелья / давления Глаза 0..100.</summary>
        public int EyeAlert;

        public string CurrentChapterId = string.Empty;
        public string CurrentNodeId = string.Empty;
        public EndingChoice PlayerEndingChoice = EndingChoice.None;

        public AlgorithmSnapshot LastRun = new AlgorithmSnapshot();
        public int TotalRunsRecorded;
        public int TotalBluffs;
        public int TotalReads;
        public int TotalFooled;
        public int MemoriesSacrificed;
        public int AuctionsResolved;

        private readonly List<StoryClue> _clues = new List<StoryClue>();
        private readonly List<TestimonyCard> _testimonyCards = new List<TestimonyCard>();
        private readonly List<AlibiRecord> _alibis = new List<AlibiRecord>();
        private readonly List<AlibiContradiction> _contradictions = new List<AlibiContradiction>();
        private readonly List<AuctionLotRecord> _wonLots = new List<AuctionLotRecord>();
        private readonly SortedDictionary<string, bool> _flags = new SortedDictionary<string, bool>(StringComparer.Ordinal);

        public StoryState() { }

        public StoryState(int seed, HeroClass captain = HeroClass.Fighter)
        {
            Seed = seed;
            Captain = captain;
            ActiveHero = captain;
        }

        public IReadOnlyList<StoryClue> Clues => _clues;
        public IReadOnlyList<TestimonyCard> TestimonyCards => _testimonyCards;
        public IReadOnlyList<AlibiRecord> Alibis => _alibis;
        public IReadOnlyList<AlibiContradiction> Contradictions => _contradictions;
        public IReadOnlyList<AuctionLotRecord> WonLots => _wonLots;
        public IReadOnlyDictionary<string, bool> Flags => _flags;

        /// <summary>Количество карт показаний «Свидетель», открытых всей команде.</summary>
        public int SharedTestimonyCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _testimonyCards.Count; i++)
                    if (_testimonyCards[i].SharedWithParty) count++;
                return count;
            }
        }

        /// <summary>Найдено ли противоречие в Алиби Глаза.</summary>
        public bool AlibiContradictionFound => _contradictions.Count > 0 || HasFlag(AlibiContradictionFlag);

        /// <summary>Среднее безумие по всем 7 героям (0..100).</summary>
        public int AverageMadness
        {
            get
            {
                int sum = 0;
                for (int i = 0; i < _madness.Length; i++) sum += _madness[i];
                return sum / _madness.Length;
            }
        }

        /// <summary>Максимальное безумие среди всех 7 героев (0..100).</summary>
        public int MaxHeroMadness
        {
            get
            {
                int max = 0;
                for (int i = 0; i < _madness.Length; i++)
                    if (_madness[i] > max) max = _madness[i];
                return max;
            }
        }

        /// <summary>Сколько героев сейчас временно захвачено Глазом (безумие 100%).</summary>
        public int CapturedHeroCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _captured.Length; i++)
                    if (_captured[i]) count++;
                return count;
            }
        }

        // ------------------------------------------------------------------ Выбор капитана и герои

        public void SelectCaptain(HeroClass captain)
        {
            ValidateHero(captain);
            Captain = captain;
            ActiveHero = captain;
            HasChosenCaptain = true;
        }

        public int GetMadness(HeroClass hero)
        {
            ValidateHero(hero);
            return _madness[(int)hero];
        }

        public bool IsCapturedByEye(HeroClass hero)
        {
            ValidateHero(hero);
            return _captured[(int)hero];
        }

        public int GetArcStage(HeroClass hero)
        {
            ValidateHero(hero);
            return _arcStage[(int)hero];
        }

        public void SetArcStage(HeroClass hero, int stage)
        {
            ValidateHero(hero);
            int clamped = Math.Max(0, stage);
            if (clamped > _arcStage[(int)hero]) _arcStage[(int)hero] = clamped;
        }

        public void SetMadness(HeroClass hero, int value)
        {
            ValidateHero(hero);
            int idx = (int)hero;
            int clamped = Bits.Clamp(value, 0, MaxMadness);
            _madness[idx] = clamped;
            if (clamped >= MaxMadness) _captured[idx] = true;
        }

        /// <summary>
        /// Изменяет безумие героя на delta (учитывая пассивку Воина при положительном росте, если applyPassive = true).
        /// Возвращает фактическое новое значение 0..100. При достижении 100 герой временно захватывается Глазом.
        /// </summary>
        public int AddMadness(HeroClass hero, int delta, bool applyPassive = true)
        {
            ValidateHero(hero);
            int effective = delta;
            if (applyPassive && hero == HeroClass.Fighter && delta > 0)
            {
                // Пассивка Воина «Зарубки щита»: −20% входящего безумия (минимум −1 при росте ≥ 5)
                int reduction = delta / 5;
                if (reduction == 0 && delta >= 5) reduction = 1;
                effective = Math.Max(1, delta - reduction);
            }
            int idx = (int)hero;
            int next = Bits.Clamp(_madness[idx] + effective, 0, MaxMadness);
            _madness[idx] = next;
            if (next >= MaxMadness) _captured[idx] = true;
            return next;
        }

        /// <summary>Освобождает героя, временно захваченного Глазом при 100% безумия.</summary>
        public bool LiberateHero(HeroClass hero, int madnessAfter = 65)
        {
            ValidateHero(hero);
            int idx = (int)hero;
            bool wasCaptured = _captured[idx];
            _captured[idx] = false;
            _madness[idx] = Bits.Clamp(madnessAfter, 0, MaxMadness - 1);
            return wasCaptured;
        }

        public void AddUnity(int delta) => TeamUnity = Bits.Clamp(TeamUnity + delta, 0, 100);

        public void AddEyeAlert(int delta) => EyeAlert = Bits.Clamp(EyeAlert + delta, 0, 100);

        public void AddCoins(int delta) => Coins = Math.Max(0, Coins + delta);

        // ------------------------------------------------------------------ Детерминированный PCG32

        /// <summary>Выводит детерминированный генератор Pcg32 для следующего броска и сдвигает RollCounter.</summary>
        public Pcg32 NextRollRng(out int rollIndex)
        {
            rollIndex = RollCounter++;
            ulong mixedSeed = SeedMix.Mix((ulong)(uint)Seed ^ ((ulong)(uint)rollIndex * 0x9E3779B97F4A7C15UL));
            ulong stream = StoryRngStreamKey ^ ((ulong)(uint)(rollIndex + 1) * 0xBF58476D1CE4E5B9UL);
            return new Pcg32(mixedSeed, stream);
        }

        // ------------------------------------------------------------------ Алгоритм (RunSummary)

        /// <summary>
        /// Записывает итог забега по доске (RunSummary) в состояние сюжета для механики «Алгоритм».
        /// Повышает тревогу/безумие, если Глаз угадал ≥70%, или снижает давление при частых блефах.
        /// </summary>
        public AlgorithmSnapshot RecordRun(RunSummary summary, bool applyStoryFallout = true)
        {
            AlgorithmSnapshot snap = AlgorithmSnapshot.FromRunSummary(summary);
            RecordAlgorithmSnapshot(snap, applyStoryFallout);
            return snap;
        }

        public void RecordAlgorithmSnapshot(AlgorithmSnapshot snapshot, bool applyStoryFallout = true)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            LastRun = snapshot.Clone();
            LastRun.HasRun = true;
            TotalRunsRecorded++;
            TotalBluffs += LastRun.BluffCount;
            TotalReads += LastRun.ReadCount;
            TotalFooled += LastRun.FooledCount;

            if (!applyStoryFallout) return;
            int resolved = LastRun.ReadCount + LastRun.FooledCount;
            if (resolved > 0)
            {
                if (LastRun.GuessedPercent >= 70)
                {
                    AddEyeAlert(10);
                    AddMadness(ActiveHero, 6);
                }
                else if (LastRun.GuessedPercent <= 35 && LastRun.BluffCount > 0)
                {
                    AddEyeAlert(-5);
                    AddUnity(4);
                }
            }
        }

        // ------------------------------------------------------------------ Флаги

        public bool HasFlag(string id) => !string.IsNullOrEmpty(id) && _flags.TryGetValue(id, out bool v) && v;

        public void SetFlag(string id, bool value = true)
        {
            if (string.IsNullOrEmpty(id)) throw new ArgumentException("Пустой id флага", nameof(id));
            if (value) _flags[id] = true;
            else _flags.Remove(id);
        }

        // ------------------------------------------------------------------ Улики

        public bool HasClue(string id) => IndexOfClue(id) >= 0;

        public StoryClue GetClue(string id)
        {
            int idx = IndexOfClue(id);
            return idx >= 0 ? _clues[idx] : null;
        }

        public bool AddClue(StoryClue clue)
        {
            if (clue == null) throw new ArgumentNullException(nameof(clue));
            if (string.IsNullOrEmpty(clue.Id)) throw new ArgumentException("Пустой Id улики", nameof(clue));
            int idx = IndexOfClue(clue.Id);
            if (idx >= 0)
            {
                _clues[idx] = clue.Clone();
                return false;
            }
            _clues.Insert(~idx, clue.Clone());
            return true;
        }

        public bool RemoveClue(string id)
        {
            int idx = IndexOfClue(id);
            if (idx < 0) return false;
            _clues.RemoveAt(idx);
            return true;
        }

        // ------------------------------------------------------------------ Свидетель (карты показаний)

        public bool HasTestimony(string id) => IndexOfTestimony(id) >= 0;

        public TestimonyCard GetTestimony(string id)
        {
            int idx = IndexOfTestimony(id);
            return idx >= 0 ? _testimonyCards[idx] : null;
        }

        /// <summary>
        /// Добавляет карту показаний «Свидетель». Если карта открыта команде и это новая карта,
        /// Бард (или капитан-Бард) дополнительно усиливает сплочённость команды.
        /// </summary>
        public bool AddTestimony(TestimonyCard card)
        {
            if (card == null) throw new ArgumentNullException(nameof(card));
            if (string.IsNullOrEmpty(card.Id)) throw new ArgumentException("Пустой Id карты показаний", nameof(card));
            ValidateHero(card.Hero);
            int idx = IndexOfTestimony(card.Id);
            if (idx >= 0)
            {
                bool wasShared = _testimonyCards[idx].SharedWithParty;
                _testimonyCards[idx] = card.Clone();
                if (wasShared) _testimonyCards[idx].SharedWithParty = true;
                if (!wasShared && card.SharedWithParty) ApplyShareUnityBonus(card.Hero);
                return false;
            }
            _testimonyCards.Insert(~idx, card.Clone());
            if (card.SharedWithParty) ApplyShareUnityBonus(card.Hero);
            return true;
        }

        public bool ShareTestimony(string id)
        {
            int idx = IndexOfTestimony(id);
            if (idx < 0) return false;
            if (_testimonyCards[idx].SharedWithParty) return false;
            _testimonyCards[idx].SharedWithParty = true;
            ApplyShareUnityBonus(_testimonyCards[idx].Hero);
            return true;
        }

        private void ApplyShareUnityBonus(HeroClass hero)
        {
            int bonus = (hero == HeroClass.Bard || Captain == HeroClass.Bard) ? 5 : 2;
            AddUnity(bonus);
        }

        // ------------------------------------------------------------------ Алиби и противоречия

        public bool RecordAlibi(AlibiRecord record)
        {
            if (record == null) throw new ArgumentNullException(nameof(record));
            if (string.IsNullOrEmpty(record.Id)) throw new ArgumentException("Пустой Id алиби", nameof(record));
            int idx = IndexOfAlibi(record.Id);
            if (idx >= 0)
            {
                _alibis[idx] = record.Clone();
                return false;
            }
            _alibis.Insert(~idx, record.Clone());
            return true;
        }

        /// <summary>
        /// Сопоставляет две записи (алиби / улика / карта Свидетеля) по их тегам alibiTag ↔ contradictsTag.
        /// Если найдено несовпадение, фиксирует противоречие в Алиби и возвращает true.
        /// </summary>
        public bool CompareAlibi(string idA, string idB, string explanation = null)
        {
            if (string.IsNullOrEmpty(idA) || string.IsNullOrEmpty(idB) || string.Equals(idA, idB, StringComparison.Ordinal))
                return false;
            if (!TryGetAlibiTags(idA, out string tagA, out string contraA)) return false;
            if (!TryGetAlibiTags(idB, out string tagB, out string contraB)) return false;

            bool clashes = (!string.IsNullOrEmpty(contraA) && string.Equals(contraA, tagB, StringComparison.Ordinal))
                        || (!string.IsNullOrEmpty(contraB) && string.Equals(contraB, tagA, StringComparison.Ordinal));
            if (!clashes) return false;

            return RegisterContradiction(idA, idB, explanation ?? ("Противоречие между " + idA + " и " + idB));
        }

        /// <summary>Автоматически проверяет все собранные улики и открытые карты Свидетеля против записанных Алиби.</summary>
        public int AutoDetectAlibiContradictions()
        {
            int found = 0;
            for (int a = 0; a < _alibis.Count; a++)
            {
                AlibiRecord alibi = _alibis[a];
                if (string.IsNullOrEmpty(alibi.AlibiTag)) continue;
                for (int c = 0; c < _clues.Count; c++)
                {
                    StoryClue clue = _clues[c];
                    if (string.Equals(clue.ContradictsTag, alibi.AlibiTag, StringComparison.Ordinal))
                    {
                        if (RegisterContradiction(alibi.Id, clue.Id,
                            "Улика «" + clue.Title + "» опровергает алиби: " + alibi.Claim))
                            found++;
                    }
                }
                for (int t = 0; t < _testimonyCards.Count; t++)
                {
                    TestimonyCard card = _testimonyCards[t];
                    if (!card.SharedWithParty) continue;
                    if (string.Equals(card.ContradictsTag, alibi.AlibiTag, StringComparison.Ordinal))
                    {
                        if (RegisterContradiction(alibi.Id, card.Id,
                            "Показание «" + card.Title + "» опровергает алиби: " + alibi.Claim))
                            found++;
                    }
                }
            }
            // Также проверяем прямые конфликты между уликами и открытыми показаниями
            for (int c = 0; c < _clues.Count; c++)
            {
                for (int t = 0; t < _testimonyCards.Count; t++)
                {
                    TestimonyCard card = _testimonyCards[t];
                    if (!card.SharedWithParty) continue;
                    if (CompareAlibi(_clues[c].Id, card.Id,
                        "Несовпадение между «" + _clues[c].Title + "» и «" + card.Title + "»"))
                        found++;
                }
            }
            return found;
        }

        private bool RegisterContradiction(string idA, string idB, string explanation)
        {
            // Канонизируем порядок пары для детерминизма
            if (string.CompareOrdinal(idA, idB) > 0)
            {
                string tmp = idA; idA = idB; idB = tmp;
            }
            for (int i = 0; i < _contradictions.Count; i++)
            {
                if (string.Equals(_contradictions[i].IdA, idA, StringComparison.Ordinal) &&
                    string.Equals(_contradictions[i].IdB, idB, StringComparison.Ordinal))
                    return false;
            }
            _contradictions.Add(new AlibiContradiction
            {
                IdA = idA,
                IdB = idB,
                Explanation = explanation ?? string.Empty,
            });
            _contradictions.Sort((x, y) =>
            {
                int cmp = string.CompareOrdinal(x.IdA, y.IdA);
                return cmp != 0 ? cmp : string.CompareOrdinal(x.IdB, y.IdB);
            });
            SetFlag(AlibiContradictionFlag, true);
            return true;
        }

        private bool TryGetAlibiTags(string id, out string alibiTag, out string contradictsTag)
        {
            int ai = IndexOfAlibi(id);
            if (ai >= 0) { alibiTag = _alibis[ai].AlibiTag; contradictsTag = string.Empty; return true; }
            int ci = IndexOfClue(id);
            if (ci >= 0) { alibiTag = _clues[ci].AlibiTag; contradictsTag = _clues[ci].ContradictsTag; return true; }
            int ti = IndexOfTestimony(id);
            if (ti >= 0) { alibiTag = _testimonyCards[ti].AlibiTag; contradictsTag = _testimonyCards[ti].ContradictsTag; return true; }
            alibiTag = string.Empty;
            contradictsTag = string.Empty;
            return false;
        }

        // ------------------------------------------------------------------ Аукцион

        public bool HasWonLot(string lotId) => IndexOfLot(lotId) >= 0;

        /// <summary>Оформляет выигрыш лота на Аукционе: списывает монеты, жертву памяти и/или безумие.</summary>
        public bool WinAuctionLot(string lotId, string title, int costCoins, string sacrificeMemoryId = "", int madnessDelta = 0, HeroClass? madnessTarget = null)
        {
            if (string.IsNullOrEmpty(lotId)) throw new ArgumentException("Пустой lotId", nameof(lotId));
            if (costCoins < 0) throw new ArgumentOutOfRangeException(nameof(costCoins));
            if (Coins < costCoins) return false;

            Coins -= costCoins;
            AuctionsResolved++;
            if (!string.IsNullOrEmpty(sacrificeMemoryId))
            {
                MemoriesSacrificed++;
                RemoveClue(sacrificeMemoryId);
                SetFlag("sacrificed_" + sacrificeMemoryId, true);
            }
            if (madnessDelta != 0)
                AddMadness(madnessTarget ?? ActiveHero, madnessDelta);

            int idx = IndexOfLot(lotId);
            var rec = new AuctionLotRecord
            {
                LotId = lotId,
                Title = title ?? lotId,
                CoinsSpent = costCoins,
                SacrificedMemoryId = sacrificeMemoryId ?? string.Empty,
            };
            if (idx >= 0) _wonLots[idx] = rec;
            else _wonLots.Insert(~idx, rec);
            return true;
        }

        public StoryState Clone() => FromJson(ToJson(false));

        // ------------------------------------------------------------------ Индексация (бинарный поиск)

        private int IndexOfClue(string id)
        {
            id = id ?? string.Empty;
            int lo = 0, hi = _clues.Count - 1;
            while (lo <= hi)
            {
                int mid = (lo + hi) >> 1;
                int c = string.CompareOrdinal(_clues[mid].Id, id);
                if (c == 0) return mid;
                if (c < 0) lo = mid + 1; else hi = mid - 1;
            }
            return ~lo;
        }

        private int IndexOfTestimony(string id)
        {
            id = id ?? string.Empty;
            int lo = 0, hi = _testimonyCards.Count - 1;
            while (lo <= hi)
            {
                int mid = (lo + hi) >> 1;
                int c = string.CompareOrdinal(_testimonyCards[mid].Id, id);
                if (c == 0) return mid;
                if (c < 0) lo = mid + 1; else hi = mid - 1;
            }
            return ~lo;
        }

        private int IndexOfAlibi(string id)
        {
            id = id ?? string.Empty;
            int lo = 0, hi = _alibis.Count - 1;
            while (lo <= hi)
            {
                int mid = (lo + hi) >> 1;
                int c = string.CompareOrdinal(_alibis[mid].Id, id);
                if (c == 0) return mid;
                if (c < 0) lo = mid + 1; else hi = mid - 1;
            }
            return ~lo;
        }

        private int IndexOfLot(string lotId)
        {
            lotId = lotId ?? string.Empty;
            int lo = 0, hi = _wonLots.Count - 1;
            while (lo <= hi)
            {
                int mid = (lo + hi) >> 1;
                int c = string.CompareOrdinal(_wonLots[mid].LotId, lotId);
                if (c == 0) return mid;
                if (c < 0) lo = mid + 1; else hi = mid - 1;
            }
            return ~lo;
        }

        private static void ValidateHero(HeroClass hero)
        {
            int idx = (int)hero;
            if (idx < 0 || idx >= HeroCatalog.Count)
                throw new ArgumentOutOfRangeException(nameof(hero), "Неизвестный класс героя: " + hero);
        }

        // ------------------------------------------------------------------ JSON (MiniJson)

        public string ToJson(bool pretty = true)
        {
            var w = new JsonWriter(pretty);
            w.BeginObject()
                .Field("version", Version)
                .Field("seed", Seed)
                .Field("rollCounter", RollCounter)
                .Field("captain", Captain.ToString())
                .Field("hasChosenCaptain", HasChosenCaptain)
                .Field("activeHero", ActiveHero.ToString())
                .Field("coins", Coins)
                .Field("teamUnity", TeamUnity)
                .Field("eyeAlert", EyeAlert)
                .Field("currentChapterId", CurrentChapterId ?? string.Empty)
                .Field("currentNodeId", CurrentNodeId ?? string.Empty)
                .Field("playerEndingChoice", PlayerEndingChoice.ToString())
                .Field("totalRunsRecorded", TotalRunsRecorded)
                .Field("totalBluffs", TotalBluffs)
                .Field("totalReads", TotalReads)
                .Field("totalFooled", TotalFooled)
                .Field("memoriesSacrificed", MemoriesSacrificed)
                .Field("auctionsResolved", AuctionsResolved);

            // Состояние 7 героев
            w.Name("heroes").BeginArray();
            for (int i = 0; i < HeroCatalog.Count; i++)
            {
                HeroClass h = (HeroClass)i;
                w.BeginObject()
                    .Field("hero", h.ToString())
                    .Field("madness", _madness[i])
                    .Field("captured", _captured[i])
                    .Field("arcStage", _arcStage[i])
                    .EndObject();
            }
            w.EndArray();

            // Алгоритм (последний забег)
            AlgorithmSnapshot lr = LastRun ?? new AlgorithmSnapshot();
            w.Name("lastRun").BeginObject()
                .Field("hasRun", lr.HasRun)
                .Field("levelId", lr.LevelId ?? string.Empty)
                .Field("distance", lr.Distance)
                .Field("score", lr.Score)
                .Field("read", lr.ReadCount)
                .Field("fooled", lr.FooledCount)
                .Field("guessedPercent", lr.GuessedPercent)
                .Field("bluffCount", lr.BluffCount)
                .Field("bestFooledStreak", lr.BestFooledStreak)
                .Field("courageCount", lr.CourageCount)
                .Field("avgConfidencePercent", lr.AvgConfidencePercent)
                .Field("style", lr.Style.ToString())
                .EndObject();

            // Улики
            w.Name("clues").BeginArray();
            for (int i = 0; i < _clues.Count; i++)
            {
                StoryClue c = _clues[i];
                w.BeginObject()
                    .Field("id", c.Id)
                    .Field("title", c.Title ?? string.Empty)
                    .Field("description", c.Description ?? string.Empty)
                    .Field("alibiTag", c.AlibiTag ?? string.Empty)
                    .Field("contradictsTag", c.ContradictsTag ?? string.Empty)
                    .Field("chapterId", c.ChapterId ?? string.Empty)
                    .EndObject();
            }
            w.EndArray();

            // Свидетель (карты показаний)
            w.Name("testimonyCards").BeginArray();
            for (int i = 0; i < _testimonyCards.Count; i++)
            {
                TestimonyCard t = _testimonyCards[i];
                w.BeginObject()
                    .Field("id", t.Id)
                    .Field("hero", t.Hero.ToString())
                    .Field("title", t.Title ?? string.Empty)
                    .Field("claim", t.Claim ?? string.Empty)
                    .Field("alibiTag", t.AlibiTag ?? string.Empty)
                    .Field("contradictsTag", t.ContradictsTag ?? string.Empty)
                    .Field("shared", t.SharedWithParty)
                    .EndObject();
            }
            w.EndArray();

            // Алиби
            w.Name("alibis").BeginArray();
            for (int i = 0; i < _alibis.Count; i++)
            {
                AlibiRecord a = _alibis[i];
                w.BeginObject()
                    .Field("id", a.Id)
                    .Field("claim", a.Claim ?? string.Empty)
                    .Field("alibiTag", a.AlibiTag ?? string.Empty)
                    .EndObject();
            }
            w.EndArray();

            w.Name("contradictions").BeginArray();
            for (int i = 0; i < _contradictions.Count; i++)
            {
                AlibiContradiction c = _contradictions[i];
                w.BeginObject()
                    .Field("idA", c.IdA)
                    .Field("idB", c.IdB)
                    .Field("explanation", c.Explanation ?? string.Empty)
                    .EndObject();
            }
            w.EndArray();

            // Аукцион
            w.Name("wonLots").BeginArray();
            for (int i = 0; i < _wonLots.Count; i++)
            {
                AuctionLotRecord lot = _wonLots[i];
                w.BeginObject()
                    .Field("lotId", lot.LotId)
                    .Field("title", lot.Title ?? string.Empty)
                    .Field("coinsSpent", lot.CoinsSpent)
                    .Field("sacrificedMemoryId", lot.SacrificedMemoryId ?? string.Empty)
                    .EndObject();
            }
            w.EndArray();

            // Флаги
            w.Name("flags").BeginArray();
            foreach (KeyValuePair<string, bool> kv in _flags)
            {
                if (kv.Value) w.Value(kv.Key);
            }
            w.EndArray();

            w.EndObject();
            return w.ToString();
        }

        /// <summary>Разбор StoryState из JSON (MiniJson). Отсутствующие поля получают безопасные умолчания.</summary>
        public static StoryState FromJson(string json)
        {
            if (!(JsonReader.Parse(json) is Dictionary<string, object> root))
                throw new FormatException("StoryState: ожидался JSON-объект");

            int version = JsonReader.Int(root, "version", 0);
            if (version > CurrentVersion)
                throw new FormatException("StoryState версии " + version + " новее поддерживаемой " + CurrentVersion);

            var s = new StoryState
            {
                Version = CurrentVersion,
                Seed = JsonReader.Int(root, "seed", 1337),
                RollCounter = Math.Max(0, JsonReader.Int(root, "rollCounter", 0)),
                HasChosenCaptain = JsonReader.Bool(root, "hasChosenCaptain", false),
                Coins = Math.Max(0, JsonReader.Int(root, "coins", DefaultCoins)),
                TeamUnity = Bits.Clamp(JsonReader.Int(root, "teamUnity", DefaultUnity), 0, 100),
                EyeAlert = Bits.Clamp(JsonReader.Int(root, "eyeAlert", 0), 0, 100),
                CurrentChapterId = JsonReader.Str(root, "currentChapterId"),
                CurrentNodeId = JsonReader.Str(root, "currentNodeId"),
                TotalRunsRecorded = Math.Max(0, JsonReader.Int(root, "totalRunsRecorded", 0)),
                TotalBluffs = Math.Max(0, JsonReader.Int(root, "totalBluffs", 0)),
                TotalReads = Math.Max(0, JsonReader.Int(root, "totalReads", 0)),
                TotalFooled = Math.Max(0, JsonReader.Int(root, "totalFooled", 0)),
                MemoriesSacrificed = Math.Max(0, JsonReader.Int(root, "memoriesSacrificed", 0)),
                AuctionsResolved = Math.Max(0, JsonReader.Int(root, "auctionsResolved", 0)),
            };

            if (HeroCatalog.TryParse(JsonReader.Str(root, "captain", "Fighter"), out HeroClass cap))
                s.Captain = cap;
            if (HeroCatalog.TryParse(JsonReader.Str(root, "activeHero", s.Captain.ToString()), out HeroClass act))
                s.ActiveHero = act;
            if (Enum.TryParse(JsonReader.Str(root, "playerEndingChoice", "None"), true, out EndingChoice ec) &&
                Enum.IsDefined(typeof(EndingChoice), ec))
                s.PlayerEndingChoice = ec;

            List<object> heroes = JsonReader.Arr(root, "heroes");
            if (heroes != null)
            {
                for (int i = 0; i < heroes.Count; i++)
                {
                    if (!(heroes[i] is Dictionary<string, object> ho)) continue;
                    if (!HeroCatalog.TryParse(JsonReader.Str(ho, "hero"), out HeroClass h)) continue;
                    int idx = (int)h;
                    s._madness[idx] = Bits.Clamp(JsonReader.Int(ho, "madness", 0), 0, MaxMadness);
                    s._captured[idx] = JsonReader.Bool(ho, "captured", false) || s._madness[idx] >= MaxMadness;
                    s._arcStage[idx] = Math.Max(0, JsonReader.Int(ho, "arcStage", 0));
                }
            }

            Dictionary<string, object> lr = JsonReader.Obj(root, "lastRun");
            if (lr != null)
            {
                s.LastRun.HasRun = JsonReader.Bool(lr, "hasRun", false);
                s.LastRun.LevelId = JsonReader.Str(lr, "levelId");
                s.LastRun.Distance = Math.Max(0, JsonReader.Int(lr, "distance", 0));
                s.LastRun.Score = Math.Max(0, JsonReader.Int(lr, "score", 0));
                s.LastRun.ReadCount = Math.Max(0, JsonReader.Int(lr, "read", 0));
                s.LastRun.FooledCount = Math.Max(0, JsonReader.Int(lr, "fooled", 0));
                s.LastRun.GuessedPercent = Bits.Clamp(JsonReader.Int(lr, "guessedPercent", 0), 0, 100);
                s.LastRun.BluffCount = Math.Max(0, JsonReader.Int(lr, "bluffCount", 0));
                s.LastRun.BestFooledStreak = Math.Max(0, JsonReader.Int(lr, "bestFooledStreak", 0));
                s.LastRun.CourageCount = Math.Max(0, JsonReader.Int(lr, "courageCount", 0));
                s.LastRun.AvgConfidencePercent = Bits.Clamp(JsonReader.Int(lr, "avgConfidencePercent", 0), 0, 100);
                if (Enum.TryParse(JsonReader.Str(lr, "style", "Rookie"), true, out PlayStyle st) &&
                    Enum.IsDefined(typeof(PlayStyle), st))
                    s.LastRun.Style = st;
            }

            List<object> clues = JsonReader.Arr(root, "clues");
            if (clues != null)
            {
                for (int i = 0; i < clues.Count; i++)
                {
                    if (!(clues[i] is Dictionary<string, object> co)) continue;
                    string id = JsonReader.Str(co, "id");
                    if (string.IsNullOrEmpty(id)) continue;
                    s.AddClue(new StoryClue
                    {
                        Id = id,
                        Title = JsonReader.Str(co, "title"),
                        Description = JsonReader.Str(co, "description"),
                        AlibiTag = JsonReader.Str(co, "alibiTag"),
                        ContradictsTag = JsonReader.Str(co, "contradictsTag"),
                        ChapterId = JsonReader.Str(co, "chapterId"),
                    });
                }
            }

            List<object> cards = JsonReader.Arr(root, "testimonyCards");
            if (cards != null)
            {
                for (int i = 0; i < cards.Count; i++)
                {
                    if (!(cards[i] is Dictionary<string, object> to)) continue;
                    string id = JsonReader.Str(to, "id");
                    if (string.IsNullOrEmpty(id)) continue;
                    HeroClass hero = HeroClass.Fighter;
                    HeroCatalog.TryParse(JsonReader.Str(to, "hero", "Fighter"), out hero);
                    var card = new TestimonyCard
                    {
                        Id = id,
                        Hero = hero,
                        Title = JsonReader.Str(to, "title"),
                        Claim = JsonReader.Str(to, "claim"),
                        AlibiTag = JsonReader.Str(to, "alibiTag"),
                        ContradictsTag = JsonReader.Str(to, "contradictsTag"),
                        SharedWithParty = JsonReader.Bool(to, "shared", true),
                    };
                    int idx = s.IndexOfTestimony(card.Id);
                    if (idx >= 0) s._testimonyCards[idx] = card;
                    else s._testimonyCards.Insert(~idx, card);
                }
            }

            List<object> alibis = JsonReader.Arr(root, "alibis");
            if (alibis != null)
            {
                for (int i = 0; i < alibis.Count; i++)
                {
                    if (!(alibis[i] is Dictionary<string, object> ao)) continue;
                    string id = JsonReader.Str(ao, "id");
                    if (string.IsNullOrEmpty(id)) continue;
                    s.RecordAlibi(new AlibiRecord
                    {
                        Id = id,
                        Claim = JsonReader.Str(ao, "claim"),
                        AlibiTag = JsonReader.Str(ao, "alibiTag"),
                    });
                }
            }

            List<object> contradictions = JsonReader.Arr(root, "contradictions");
            if (contradictions != null)
            {
                for (int i = 0; i < contradictions.Count; i++)
                {
                    if (!(contradictions[i] is Dictionary<string, object> xo)) continue;
                    string idA = JsonReader.Str(xo, "idA");
                    string idB = JsonReader.Str(xo, "idB");
                    if (string.IsNullOrEmpty(idA) || string.IsNullOrEmpty(idB)) continue;
                    s.RegisterContradiction(idA, idB, JsonReader.Str(xo, "explanation"));
                }
            }

            List<object> lots = JsonReader.Arr(root, "wonLots");
            if (lots != null)
            {
                for (int i = 0; i < lots.Count; i++)
                {
                    if (!(lots[i] is Dictionary<string, object> lo)) continue;
                    string lotId = JsonReader.Str(lo, "lotId");
                    if (string.IsNullOrEmpty(lotId)) continue;
                    var rec = new AuctionLotRecord
                    {
                        LotId = lotId,
                        Title = JsonReader.Str(lo, "title"),
                        CoinsSpent = Math.Max(0, JsonReader.Int(lo, "coinsSpent", 0)),
                        SacrificedMemoryId = JsonReader.Str(lo, "sacrificedMemoryId"),
                    };
                    int idx = s.IndexOfLot(lotId);
                    if (idx >= 0) s._wonLots[idx] = rec;
                    else s._wonLots.Insert(~idx, rec);
                }
            }

            List<object> flags = JsonReader.Arr(root, "flags");
            if (flags != null)
            {
                for (int i = 0; i < flags.Count; i++)
                {
                    if (flags[i] is string f && !string.IsNullOrEmpty(f))
                        s._flags[f] = true;
                }
            }

            return s;
        }
    }
}
