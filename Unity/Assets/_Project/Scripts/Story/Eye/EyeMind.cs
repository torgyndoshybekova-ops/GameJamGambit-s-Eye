using System;
using Horse.Core;

namespace Horse.Gameplay.Story.Eye
{
    /// <summary>Что Глаз «чувствует» прямо сейчас. Показывается над доской во время забега.</summary>
    public enum EyeMood : byte
    {
        /// <summary>Нет развилки: Глаз смотрит и запоминает.</summary>
        Watching = 0,
        /// <summary>Развилка с Мимиком: Глаз назвал прогноз и уверен в нём.</summary>
        Confident = 1,
        /// <summary>«ПРОЧИТАН»: игрок прыгнул туда, куда предсказал Алгоритм.</summary>
        Triumphant = 2,
        /// <summary>«ОБМАНУЛ»: прогноз сломан, по линзе пошла трещина.</summary>
        Cracked = 3,
        /// <summary>Обманули при высокой уверенности (блеф) или дважды подряд.</summary>
        Angry = 4,
        /// <summary>Серия блефов: Глаз больше не верит своему прогнозу.</summary>
        Afraid = 5,
        /// <summary>Финальный забег: линза разбита.</summary>
        Shattered = 6,
        /// <summary>Финальный забег: Глаз победил.</summary>
        Victorious = 7,
    }

    /// <summary>Триггеры реплик Глаза. Строковые id совпадают с полем <c>trigger</c> в eye_lines.json.</summary>
    public static class EyeTrigger
    {
        public const string RunStart = "run_start";
        public const string Confidence = "confidence";
        public const string Read = "read";
        public const string ReadStreak = "read_streak_3";
        public const string Fooled = "fooled";
        public const string Bluff = "bluff";
        public const string BluffStreak = "bluff_streak";
        public const string RepeatMove = "repeat_move";
        public const string LowMadness = "low_madness";
        public const string HighMadness = "high_madness";
        public const string RunEnd = "run_end";
        public const string BossStart = "boss_start";
        public const string LensCrack = "lens_crack";
        public const string LensShattered = "lens_shattered";
        public const string BossWins = "boss_wins";
        public const string RunWon = "run.win";
        public const string RunLost = "run.lose";
        public const string Unsure = "fork.unsure";
        public const string LowEnergy = "energy.low";
        public const string EnemyHit = "enemy.hit";
        public const string HeroCaptured = "hero.captured";
        public const string AuctionPredicted = "auction.predicted";
        public const string AuctionLostToPlayer = "auction.lost_to_player";
        public const string AlibiWrong = "alibi.wrong";
        public const string AlibiContradiction = "alibi.contradiction";

        /// <summary>Все триггеры: проверка eye_lines.json и запасных реплик.</summary>
        public static readonly string[] All =
        {
            RunStart, Confidence, Read, ReadStreak, Fooled, Bluff, BluffStreak, RepeatMove,
            LowMadness, HighMadness, RunEnd, BossStart, LensCrack, LensShattered, BossWins,
            Unsure, LowEnergy, EnemyHit, HeroCaptured, AuctionPredicted, AuctionLostToPlayer, AlibiWrong, AlibiContradiction,
        };

        /// <summary>Чем выше, тем важнее: реплика с меньшим приоритетом не перебивает видимую более важную.</summary>
        public static int Priority(string trigger) => trigger switch
        {
            LensShattered or BossWins or HeroCaptured => 9,
            BossStart or LensCrack => 8,
            BluffStreak or ReadStreak => 7,
            Bluff => 6,
            Read or Fooled => 5,
            RepeatMove => 4,
            LowMadness or HighMadness or RunStart => 3,
            RunEnd or RunWon or RunLost => 2,
            EnemyHit or LowEnergy => 5,
            _ => 1,
        };
    }

    /// <summary>Одно изменение состояния Глаза: настроение, уверенность и (необязательно) реплика.</summary>
    public readonly struct EyeBeat
    {
        public readonly EyeMood Mood;
        public readonly int Confidence;
        public readonly string Trigger;

        public EyeBeat(EyeMood mood, int confidence, string trigger)
        {
            Mood = mood;
            Confidence = confidence;
            Trigger = trigger;
        }

        public bool HasLine => !string.IsNullOrEmpty(Trigger);
        public override string ToString() => Mood + " " + Confidence + "% " + (Trigger ?? "-");
    }

    /// <summary>
    /// Переводит события забега (GameSession) в состояние Глаза. Без Unity: проверяется в редакторе и в Core-раннере.
    /// До хода — «уверенность N%»; «ПРОЧИТАН» → торжество; «ОБМАНУЛ» → трещина или злость; серия блефов → страх.
    /// </summary>
    public sealed class EyeMind
    {
        /// <summary>Подряд угаданных ходов, после которых Глаз торжествует особой репликой.</summary>
        public const int ReadStreakForLine = 3;
        /// <summary>Подряд обманов, после которых Глаз боится (или <see cref="BluffsForFear"/> блефа подряд).</summary>
        public const int FooledStreakForFear = 3;
        public const int BluffsForFear = 2;
        /// <summary>Безумие капитана, ниже которого Глаз жалуется, что его не слышат.</summary>
        public const int LowMadness = 20;
        public const int HighMadness = 70;
        /// <summary>Повтор хода комментируется не чаще, чем раз в столько ходов.</summary>
        public const int RepeatCooldownMoves = 4;

        readonly int bluffConfidence;

        public EyeMood Mood { get; private set; } = EyeMood.Watching;
        /// <summary>Уверенность Алгоритма в текущем прогнозе, 0 вне развилки с Мимиком.</summary>
        public int Confidence { get; private set; }
        public int ReadStreak { get; private set; }
        public int FooledStreak { get; private set; }
        public int BluffStreak { get; private set; }
        public int Reads { get; private set; }
        public int Fooled { get; private set; }
        public int Bluffs { get; private set; }
        public int Moves { get; private set; }

        JumpDir? lastDir;
        int lastRepeatLineMove = -RepeatCooldownMoves;
        bool openPrediction;

        public EyeMind(int bluffConfidencePercent = 70)
        {
            bluffConfidence = Math.Max(1, bluffConfidencePercent);
        }

        /// <summary>Начало забега. Безумие капитана задаёт первую реплику (низкое/высокое/обычная).</summary>
        public EyeBeat BeginRun(int captainMadness, bool boss)
        {
            Mood = boss ? EyeMood.Confident : EyeMood.Watching;
            Confidence = 0;
            ReadStreak = FooledStreak = BluffStreak = 0;
            Reads = Fooled = Bluffs = Moves = 0;
            lastDir = null;
            lastRepeatLineMove = -RepeatCooldownMoves;
            string trigger = boss ? EyeTrigger.BossStart
                : captainMadness <= LowMadness ? EyeTrigger.LowMadness
                : captainMadness >= HighMadness ? EyeTrigger.HighMadness
                : EyeTrigger.RunStart;
            return new EyeBeat(Mood, Confidence, trigger);
        }

        /// <summary>Новое окно хода. В развилке с Мимиком Глаз объявляет уверенность до хода игрока.</summary>
        public EyeBeat OnWindow(bool isMimic, int confidencePercent, bool predictionShown)
        {
            if (!isMimic)
            {
                Confidence = 0;
                openPrediction = false;
                if (Mood == EyeMood.Confident) Mood = EyeMood.Watching;
                return new EyeBeat(Mood, 0, null);
            }

            Confidence = Math.Max(0, Math.Min(100, confidencePercent));
            openPrediction = predictionShown;
            // Страх держится, пока игрок не даст себя прочитать.
            if (Mood != EyeMood.Afraid) Mood = EyeMood.Confident;
            string trigger = Confidence >= 80 ? EyeTrigger.Confidence :
                Confidence > 0 && Confidence <= 55 ? EyeTrigger.Unsure : null;
            return new EyeBeat(Mood, Confidence, trigger);
        }

        /// <summary>Ход игрока приземлился. Возвращает новое настроение и триггер реплики.</summary>
        public EyeBeat OnMove(MoveOutcome outcome, JumpDir dir)
        {
            if (outcome == MoveOutcome.Rejected || outcome == MoveOutcome.Timeout)
                return new EyeBeat(Mood, Confidence, null);

            Moves++;
            bool repeated = lastDir.HasValue && lastDir.Value == dir;
            lastDir = dir;
            string trigger = null;

            switch (outcome)
            {
                case MoveOutcome.Read:
                    Reads++;
                    ReadStreak++;
                    FooledStreak = 0;
                    BluffStreak = 0;
                    Mood = EyeMood.Triumphant;
                    trigger = ReadStreak % ReadStreakForLine == 0 ? EyeTrigger.ReadStreak : EyeTrigger.Read;
                    break;

                case MoveOutcome.Fooled:
                    Fooled++;
                    FooledStreak++;
                    ReadStreak = 0;
                    bool bluff = !openPrediction && Confidence >= bluffConfidence;
                    if (bluff)
                    {
                        Bluffs++;
                        BluffStreak++;
                    }
                    if (BluffStreak >= BluffsForFear || FooledStreak >= FooledStreakForFear)
                    {
                        Mood = EyeMood.Afraid;
                        trigger = FooledStreak % FooledStreakForFear == 0
                            ? EyeTrigger.BluffStreak : bluff ? EyeTrigger.Bluff : EyeTrigger.Fooled;
                    }
                    else if (bluff || FooledStreak >= 2)
                    {
                        Mood = EyeMood.Angry;
                        trigger = bluff ? EyeTrigger.Bluff : EyeTrigger.Fooled;
                    }
                    else
                    {
                        Mood = EyeMood.Cracked;
                        trigger = EyeTrigger.Fooled;
                    }
                    break;

                default:
                    ReadStreak = FooledStreak = BluffStreak = 0;
                    if (Mood == EyeMood.Triumphant || Mood == EyeMood.Cracked || Mood == EyeMood.Confident) Mood = EyeMood.Watching;
                    if (repeated && Moves - lastRepeatLineMove >= RepeatCooldownMoves)
                    {
                        lastRepeatLineMove = Moves;
                        trigger = EyeTrigger.RepeatMove;
                    }
                    break;
            }

            Confidence = 0;
            openPrediction = false;
            return new EyeBeat(Mood, 0, trigger);
        }

        /// <summary>Финальный забег закончился: разбита ли линза.</summary>
        public EyeBeat EndBoss(bool shattered)
        {
            Mood = shattered ? EyeMood.Shattered : EyeMood.Victorious;
            Confidence = 0;
            return new EyeBeat(Mood, 0, shattered ? EyeTrigger.LensShattered : EyeTrigger.BossWins);
        }

        /// <summary>Обычный забег закончился.</summary>
        public EyeBeat EndRun(bool? won = null)
        {
            Confidence = 0;
            if (Mood == EyeMood.Confident) Mood = EyeMood.Watching;
            return new EyeBeat(Mood, 0, won.HasValue ? (won.Value ? EyeTrigger.RunWon : EyeTrigger.RunLost) : EyeTrigger.RunEnd);
        }

        public static string MoodTitleRu(EyeMood mood) => mood switch
        {
            EyeMood.Confident => "уверен",
            EyeMood.Triumphant => "торжествует",
            EyeMood.Cracked => "трещина",
            EyeMood.Angry => "злится",
            EyeMood.Afraid => "боится",
            EyeMood.Shattered => "линза разбита",
            EyeMood.Victorious => "победил",
            _ => "наблюдает",
        };
    }

    /// <summary>
    /// Линза финального Глаза: пять трещин. Каждый удачный обман («ОБМАНУЛ») — трещина; пятая разбивает линзу.
    /// </summary>
    public sealed class EyeLens
    {
        public const int MaxCracks = 5;

        public int Cracks { get; private set; }
        public bool IsShattered => Cracks >= MaxCracks;
        public int Remaining => Math.Max(0, MaxCracks - Cracks);

        /// <summary>Учесть исход хода. true, если по линзе пошла новая трещина.</summary>
        public bool Register(MoveOutcome outcome)
        {
            if (outcome != MoveOutcome.Fooled || IsShattered) return false;
            Cracks++;
            return true;
        }

        public void Reset() => Cracks = 0;
    }
}
