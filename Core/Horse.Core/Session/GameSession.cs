using System;
using System.Collections.Generic;

namespace Horse.Core
{
    public enum SessionState : byte
    {
        NotStarted = 0,
        Running = 1,
        GameOver = 2,
    }

    /// <summary>
    /// Один забег. Детерминирован: результат — чистая функция от (seed, GameParams, профиль
    /// на момент создания, последовательность Tick/TryMove). Не потокобезопасен.
    ///
    /// Время делится на окна решения. Длина окна (задаёт директор волн) — это МАКСИМУМ на решение:
    /// ход сразу закрывает окно, конь прыгает JumpDurationMs, после приземления открывается следующее
    /// окно. Не сходил до дедлайна — таймаут, следующее окно открывается сразу. В начале окна
    /// вычисляются легальные ходы; если это развилка (ровно 2 метки) в фазе Мимика и Мимик не
    /// отступил по правилу пощады — предсказатель записывает прогноз в журнал. В течение окна
    /// принимается один ход; в конце окна лента сдвигается. Не сходил — таймаут: штраф, конь стоит,
    /// запас до края ленты уменьшается.
    /// </summary>
    public sealed class GameSession
    {
        /// <summary>Новый ряд ленты появился впереди (рисовать).</summary>
        public event Action<RowData> OnRowSpawned;
        /// <summary>Ход разрешён (в т.ч. таймаут окна: Outcome == Timeout, Landed == false).</summary>
        public event Action<MoveResult> OnMoved;

        /// <summary>Energy actually spent by a board enemy or another external caller, before a possible game over.</summary>
        public event Action<int> OnExternalEnergySpent;
        /// <summary>Забег окончен.</summary>
        public event Action<RunSummary> OnGameOver;
        /// <summary>Открылось новое окно решения (развилка/Мимик/кураж — в WindowInfo).</summary>
        public event Action<WindowInfo> OnWindowStarted;
        /// <summary>Кураж включился (true) / закончился (false).</summary>
        public event Action<bool> OnCourageChanged;
        /// <summary>
        /// Сработало правило пощады: Мимик отступает. Аргумент — ряд, с которого он может вернуться
        /// (конец текущей фазы Мимика). Вызывается после OnMoved того хода, который её включил.
        /// </summary>
        public event Action<int> OnMercy;
        /// <summary>
        /// Уровень пройден (цель ReachRow или CollectMarks достигнута). Приходит после OnMoved этого хода и перед
        /// OnGameOver (Reason = LevelComplete). Итог неудачной попытки — в <see cref="LevelResult"/>.
        /// </summary>
        public event Action<LevelResult> OnLevelComplete;

        private static readonly LegalMove[] NoMoves = new LegalMove[0];

        private readonly GameParams _p;
        private readonly int _seed;
        private readonly WaveDirector _director;
        private readonly TrackGenerator _track;
        private readonly MimicPredictor _predictor;
        private readonly MimicJournal _journal = new MimicJournal();
        private readonly Pcg32 _courageRng;
        private readonly List<LegalMove> _legal = new List<LegalMove>(4);
        private readonly List<InputRecord> _inputs = new List<InputRecord>(256);
        private readonly int[] _moveCounts = new int[JumpDirs.Count];

        private SessionState _state;
        private long _clock;
        private Cell _horse;
        private int _sweepRow;
        private int _energy;
        private int _peakEnergy;
        private int _nextRowToSpawn;
        private bool _inTick;

        // окно
        private int _windowIndex = -1;
        private long _windowOpenAt;
        private long _windowDeadline;
        private bool _windowMoved;
        private bool _jumped;          // окно закрыто ходом (а не таймаутом); конь в прыжке до _nextOpenAt
        private int _moveExtraSweep;   // доп. сдвиг края ленты при промахе (MissTapeSurge)
        private long _moveAt;
        private long _nextOpenAt;
        private bool _softRead;
        private readonly long _tutorialBase;   // сколько развилок Мимика у профиля было до забега; −1 — без обучения
        private readonly int _runsPlayed;      // сыгранных забегов профиля до этого; −1 — неизвестно
        private readonly bool _newbieRun;
        private bool _costWaived;
        private int _windowCost;
        private int _missPenalty;
        private int _readPenalty;
        private bool _isFork;
        private JumpDir _forkA, _forkB;
        private int _markTargets;
        private WavePhase _windowPhase;
        private int _windowCycle;
        private MimicJournalEntry _pendingMimic;
        private WindowInfo _window;

        // кураж
        private long _courageStart = long.MaxValue;
        private long _courageEnd = long.MinValue;
        private bool _courageShown;
        private int _courageCharge;
        private int _fooledRun;
        private int _bestFooledStreak;
        private int _courageCount;

        // статистика
        private int _hits, _misses, _timeouts, _forks, _mimicForks, _read, _fooled, _mimicMissed, _bluffs;
        private long _fooledScore;
        private long _confidenceSum;

        private RunSummary _summary;
        private readonly LevelDefinition _level;
        private LevelResult _levelResult;

        internal bool ProfileRecorded;
        internal bool ProgressRecorded;

        /// <param name="seed">Seed забега: определяет ленту, волны и длительность куража.</param>
        /// <param name="profile">Профиль игрока: из него берётся накопленная статистика предсказателя. Не изменяется сессией.</param>
        /// <param name="parameters">Параметры (копируются). null — по умолчанию.</param>
        /// <param name="runsPlayed">
        /// Сколько забегов профиль уже сыграл (для поблажек новичка, GameParams.NewbieRuns). null — взять
        /// profile.RunsPlayed; без профиля — неизвестно (не новичок). Хранит счётчик вызывающая сторона.
        /// </param>
        /// <param name="level">
        /// Уровень: его ширина, темп, директор, энергия и механики накладываются на <paramref name="parameters"/>,
        /// забег кончается на ряду GoalRow (LevelComplete). null — бесконечный режим. Ленту уровня задаёт
        /// <paramref name="seed"/>: для одинаковой ленты у всех передавайте level.Seed (см. LevelDefinition.CreateSession).
        /// </param>
        public GameSession(int seed, PlayerProfile profile = null, GameParams parameters = null, int? runsPlayed = null,
            LevelDefinition level = null)
        {
            _level = level?.Clone();
            _p = _level != null ? _level.ApplyTo(parameters) : (parameters ?? GameParams.CreateDefault()).Clone();
            _p.Validate();
            _seed = seed;
            _director = new WaveDirector(seed, _p);
            _track = new TrackGenerator(seed, _p, _director);
            _predictor = new MimicPredictor(_p);
            if (profile != null) _predictor.ImportCounts(profile.PredictorGlobal, profile.PredictorPair, _p.ProfileCarryOverPercent);
            _courageRng = SeedMix.Create(seed, RngStream.Courage, 0);
            _tutorialBase = profile != null ? Math.Max(0L, profile.MimicForks) : -1L;
            _runsPlayed = runsPlayed.HasValue ? Math.Max(0, runsPlayed.Value) : profile != null ? Math.Max(0, profile.RunsPlayed) : -1;
            _newbieRun = _p.IsNewbieRun(_runsPlayed);
            _state = SessionState.NotStarted;
            _horse = new Cell(_p.Columns / 2, 0);
            _energy = _p.StartEnergy;
            _peakEnergy = _energy;
            _sweepRow = -_p.StartLead;
        }

        // ------------------------------------------------------------------ состояние

        public int Seed => _seed;
        public SessionState State => _state;
        public bool IsRunning => _state == SessionState.Running;
        /// <summary>Копия параметров, с которыми идёт забег (новая копия на каждый вызов — кэшируйте).</summary>
        public GameParams Params => _p.Clone();
        public int MaxEnergy => _p.MaxEnergy;
        public int Columns => _p.Columns;

        /// <summary>Игровые часы, мкс от Start().</summary>
        public long ClockMicros => _clock;
        public float ClockSeconds => _clock / 1_000_000f;

        public Cell Horse => _horse;
        public int Energy => _energy;
        /// <summary>Очки: ряды + попадания (кроме «ПРОЧИТАН») + «ОБМАНУЛ» × длина серии (× блеф).</summary>
        public int Score => (int)Math.Min(int.MaxValue, (long)_horse.Row * _p.ScorePerRow + (long)(_hits - _read) * _p.ScorePerHit + _fooledScore);

        /// <summary>Ряд, который лента уже накрыла: ряды ниже/равные SweepRow - 1 исчезли. Конь жив, пока Horse.Row ≥ SweepRow.</summary>
        public int SweepRow => _sweepRow;
        /// <summary>Запас рядов до края ленты (0 — следующий таймаут смертелен).</summary>
        public int Lead => _horse.Row - _sweepRow;
        /// <summary>
        /// Плавная позиция ленты для рендера. Пока игрок думает, лента едет по доле окна; после хода — плавно
        /// доезжает к приземлению до SweepRow следующего окна (включая догон, если конь убежал дальше MaxLead).
        /// </summary>
        public float TapePosition
        {
            get
            {
                if (_state != SessionState.Running) return _sweepRow;
                if (!_jumped) return _sweepRow + WindowProgress;
                // во время прыжка лента плавно едет туда, где окажется при приземлении (с учётом догона MaxLead и промаха)
                float from = _sweepRow + WindowProgress;
                int target = Math.Max(_sweepRow + _p.TapeRowsPerWindow + _moveExtraSweep, _horse.Row - _p.MaxLead);
                return from + (target - from) * JumpProgress;
            }
        }

        public int WindowIndex => _windowIndex;
        public WindowInfo CurrentWindow => _window;
        /// <summary>В текущем окне ещё можно сходить (окно открыто и конь не в прыжке).</summary>
        public bool CanMove => _state == SessionState.Running && !_windowMoved;
        /// <summary>Конь в прыжке: ход сделан, следующее окно откроется при приземлении.</summary>
        public bool IsJumping => _state == SessionState.Running && _jumped;
        /// <summary>0..1 — сколько из максимума на решение уже прошло (после хода замирает на моменте хода).</summary>
        public float WindowProgress
        {
            get
            {
                long len = _windowDeadline - _windowOpenAt;
                if (len <= 0) return 0f;
                long t = (_jumped ? _moveAt : _clock) - _windowOpenAt;
                return t <= 0 ? 0f : (t >= len ? 1f : (float)t / len);
            }
        }
        /// <summary>0..1 — сколько прошло от прыжка (0, если конь не прыгает).</summary>
        public float JumpProgress
        {
            get
            {
                if (!_jumped) return 0f;
                long len = _nextOpenAt - _moveAt;
                if (len <= 0) return 1f;
                long t = _clock - _moveAt;
                return t <= 0 ? 0f : (t >= len ? 1f : (float)t / len);
            }
        }
        /// <summary>Сколько осталось на решение (0 после хода).</summary>
        public float WindowTimeLeftSeconds => _windowMoved ? 0f : Math.Max(0L, _windowDeadline - _clock) / 1_000_000f;

        public bool IsCourageActive => _courageShown;
        /// <summary>Текущая серия «ОБМАНУЛ» подряд (от неё зависит награда за следующий «ОБМАНУЛ»).</summary>
        public int FooledStreak => _fooledRun;

        /// <summary>
        /// Уверенность Мимика в прогнозе текущего окна, 50..100 (0 — в этом окне Мимик не предсказывает).
        /// Направление прогноза скрыто до конца окна; это только «насколько он уверен».
        /// </summary>
        public int MimicConfidencePercent => _window.MimicConfidencePercent;

        /// <summary>
        /// Обучающий Мимик: в этом окне прогноз ОТКРЫТ — направление доступно интерфейсу до хода
        /// (первые TutorialOpenForks развилок нового профиля). Иначе null: прогноз запечатан до конца окна.
        /// </summary>
        public JumpDir? OpenPrediction => _window.OpenPrediction;

        /// <summary>Сколько забегов профиль сыграл до этого забега (−1 — неизвестно: нет профиля и runsPlayed).</summary>
        public int RunsPlayedBefore => _runsPlayed;
        /// <summary>Забег новичка (первые GameParams.NewbieRuns забегов профиля): «ПРОЧИТАН» мягче — NewbieReadPenalty.</summary>
        public bool IsNewbieRun => _newbieRun;

        /// <summary>Пощада: Мимик отступил и не делает прогнозов, пока конь не дойдёт до конца фазы Мимика.</summary>
        public bool IsMercyActive => _state == SessionState.Running && _director.IsMercyActive(_horse.Row);
        /// <summary>Сколько последних развилок Мимик угадал / сколько учтено в окне правила пощады.</summary>
        public int MercyRecentReads => _director.RecentReads;
        public int MercyRecentForks => _director.RecentForks;

        public MimicJournal Journal => _journal;
        public IReadOnlyList<InputRecord> InputLog => _inputs;

        /// <summary>Итоги (null до конца забега).</summary>
        public RunSummary Summary => _summary;

        /// <summary>Уровень (копия; null — бесконечный режим).</summary>
        public LevelDefinition Level => _level?.Clone();
        public bool IsLevel => _level != null;
        /// <summary>Тип цели уровня (ReachRow в бесконечном режиме).</summary>
        public LevelGoalType GoalType => _level != null ? _level.GoalType : LevelGoalType.ReachRow;
        /// <summary>Текущий прогресс цели (ряд коня при ReachRow, собранные метки при CollectMarks; 0 — бесконечный режим).</summary>
        public int GoalProgress => _level == null ? 0 : (_level.GoalType == LevelGoalType.CollectMarks ? _hits : _horse.Row);
        /// <summary>Целевое значение уровня (GoalRow при ReachRow, GoalMarks при CollectMarks; 0 — бесконечный режим).</summary>
        public int GoalTarget => _level != null ? _level.GoalTarget : 0;
        /// <summary>Ряд цели уровня при ReachRow (0 — бесконечный режим или CollectMarks).</summary>
        public int GoalRow => _level != null && _level.GoalType == LevelGoalType.ReachRow ? _level.GoalRow : 0;
        /// <summary>Число меток цели при CollectMarks (0 — бесконечный режим или ReachRow).</summary>
        public int GoalMarks => _level != null && _level.GoalType == LevelGoalType.CollectMarks ? _level.GoalMarks : 0;
        /// <summary>Сколько меток собрал конь в этом забеге.</summary>
        public int Hits => _hits;
        /// <summary>Итог попытки уровня: null до конца забега и в бесконечном режиме.</summary>
        public LevelResult LevelResult => _levelResult;

        /// <summary>Ряд ленты (сгенерированный и ещё не отброшенный).</summary>
        public RowData GetRow(int index) => _track.GetRow(index);
        public bool TryGetRow(int index, out RowData row) => _track.TryGetRow(index, out row);
        /// <summary>Фаза волны в данном ряду.</summary>
        public WavePhase GetPhase(int row) => _director.GetPhase(row);

        /// <summary>Легальные ходы в текущем окне (пусто, если ход уже сделан или забег не идёт). Список действителен до следующего окна.</summary>
        public IReadOnlyList<LegalMove> GetLegalMoves() => CanMove ? (IReadOnlyList<LegalMove>)_legal : NoMoves;

        /// <summary>Распределение предсказателя (ppm) для развилки a|b — для отладки/инструментов, не для UI во время окна.</summary>
        public void DebugPredictorDistribution(JumpDir a, JumpDir b, long[] outPpm) => _predictor.ComputeDistribution(a, b, outPpm);

        // ------------------------------------------------------------------ управление

        public void Start()
        {
            if (_state != SessionState.NotStarted) throw new InvalidOperationException("Сессия уже запускалась");
            _state = SessionState.Running;
            _clock = 0;
            SpawnRows();
            if (_state == SessionState.Running) OpenWindow(0);
        }

        /// <summary>Продвинуть время на dt секунд (из Update). Внутри время — целые микросекунды.</summary>
        public void Tick(float dt)
        {
            if (float.IsNaN(dt) || dt <= 0f) return;
            TickMicros((long)Math.Round(dt * 1_000_000.0));
        }

        /// <summary>Продвинуть время на целое число микросекунд (для сервера и повторов).</summary>
        public void TickMicros(long micros)
        {
            if (_state != SessionState.Running || micros <= 0) return;
            if (_inTick) throw new InvalidOperationException("Tick нельзя вызывать из обработчика события сессии");
            _inTick = true;
            try
            {
                long target = _clock + micros;
                while (_state == SessionState.Running)
                {
                    // ход закрыл окно → следующее при приземлении; иначе — по дедлайну (таймаут)
                    long next = _jumped ? _nextOpenAt : _windowDeadline;
                    if (next > target) break;
                    _clock = next;
                    CloseWindow();
                    if (_state == SessionState.Running) OpenWindow(_clock);
                }
                if (_state == SessionState.Running) _clock = target;
            }
            finally
            {
                _inTick = false;
            }
        }

        /// <summary>Попытка хода. Один ход за окно; за край ленты нельзя.</summary>
        public MoveResult TryMove(JumpDir dir)
        {
            if (_state != SessionState.Running) return MoveResult.Rejected(MoveReject.NotRunning, dir, _horse, _energy, _windowIndex, GoalType, GoalProgress, GoalTarget);
            if (!dir.IsValid()) return MoveResult.Rejected(MoveReject.InvalidDirection, dir, _horse, _energy, _windowIndex, GoalType, GoalProgress, GoalTarget);
            if (_windowMoved) return MoveResult.Rejected(MoveReject.AlreadyMoved, dir, _horse, _energy, _windowIndex, GoalType, GoalProgress, GoalTarget);

            int li = -1;
            for (int i = 0; i < _legal.Count; i++)
                if (_legal[i].Dir == dir) { li = i; break; }
            if (li < 0) return MoveResult.Rejected(MoveReject.OffBoard, dir, _horse, _energy, _windowIndex, GoalType, GoalProgress, GoalTarget);

            LegalMove move = _legal[li];
            Cell from = _horse;
            Cell to = move.Target;
            bool hit = move.HasMark;
            _horse = to;
            _windowMoved = true;
            _jumped = true;
            _moveExtraSweep = (!hit && _p.MissTapeSurge) ? dir.DeltaRow() : 0;
            _moveAt = _clock;
            _nextOpenAt = _clock + _p.JumpDurationMs * 1000L;

            MoveOutcome outcome;
            MimicVerdict verdict = MimicVerdict.Pending;
            if (_pendingMimic != null)
            {
                if (dir == _pendingMimic.SealedPrediction) { outcome = MoveOutcome.Read; verdict = MimicVerdict.Read; }
                else if (hit) { outcome = MoveOutcome.Fooled; verdict = MimicVerdict.Fooled; }
                else { outcome = MoveOutcome.Miss; verdict = MimicVerdict.Missed; }
            }
            else
            {
                outcome = hit ? MoveOutcome.Hit : MoveOutcome.Miss;
            }

            int streak = outcome == MoveOutcome.Fooled ? _fooledRun + 1 : 0;
            bool bluff = outcome == MoveOutcome.Fooled && !_pendingMimic.IsOpen && _pendingMimic.SealedConfidence >= _p.BluffConfidencePercent;
            int delta;
            switch (outcome)
            {
                case MoveOutcome.Hit: delta = _p.HitGain; break;
                case MoveOutcome.Read:
                    delta = -_readPenalty;
                    break;
                case MoveOutcome.Fooled:
                    delta = _p.FooledGains[Math.Min(streak, _p.FooledGains.Length) - 1] + (bluff ? _p.BluffBonusEnergy : 0);
                    break;
                default: delta = -_missPenalty; break;
            }
            if (!_costWaived) delta -= _windowCost;
            int applied = ApplyEnergy(delta);

            if (hit) _hits++; else _misses++;
            if (outcome == MoveOutcome.Read) _read++;
            else if (outcome == MoveOutcome.Fooled)
            {
                _fooled++;
                _fooledScore += (long)_p.ScorePerFooled * streak * (bluff ? _p.BluffScoreMultiplier : 1);
                if (bluff) _bluffs++;
            }
            else if (verdict == MimicVerdict.Missed) _mimicMissed++;
            _moveCounts[(int)dir]++;

            // Учимся только после разрешения: прогноз этого окна уже записан и не меняется.
            _predictor.Observe(dir, _markTargets, _isFork, _forkA, _forkB);
            bool courageTriggered = UpdateStreak(outcome);
            if (_pendingMimic != null) _pendingMimic.Resolve(dir, verdict);
            bool mercyTriggered = (outcome == MoveOutcome.Read || outcome == MoveOutcome.Fooled)
                && _director.RecordMimicVerdict(outcome == MoveOutcome.Read, _pendingMimic.SealedConfidence, from.Row);
            _inputs.Add(new InputRecord(_windowIndex, _clock, dir));

            var result = new MoveResult(true, hit, outcome == MoveOutcome.Read, outcome == MoveOutcome.Fooled, _energy,
                outcome, MoveReject.None, dir, from, to, applied, _windowIndex, _isFork, _pendingMimic != null,
                _costWaived, courageTriggered, mercyTriggered, bluff, streak, GoalType, GoalProgress, GoalTarget);

            SpawnRows();
            OnMoved?.Invoke(result);
            if (mercyTriggered && _state == SessionState.Running) OnMercy?.Invoke(_director.MercyUntilRow);
            // цель уровня важнее нуля энергии: дошёл / собрал последнюю метку — пройден
            if (_state == SessionState.Running && IsGoalReached()) EndGame(GameOverReason.LevelComplete);
            if (_state == SessionState.Running && _energy <= 0) EndGame(GameOverReason.Exhausted);
            return result;
        }

        private bool IsGoalReached()
        {
            if (_level == null) return false;
            return _level.GoalType == LevelGoalType.CollectMarks
                ? _hits >= _level.GoalMarks
                : _horse.Row >= _level.GoalRow;
        }

        /// <summary>
        /// Внешняя трата энергии (враги на доске). Возвращает, сколько списано на самом деле. Ноль энергии кончает забег.
        /// На уровнях без энергии ничего не делает. В InputLog не пишется: Replay забега с врагами разойдётся с оригиналом.
        /// </summary>
        public int SpendEnergy(int amount)
        {
            if (_state != SessionState.Running || amount <= 0 || (_level != null && !_level.Mechanics.Energy)) return 0;
            int spent = -ApplyEnergy(-amount);
            if (spent > 0) OnExternalEnergySpent?.Invoke(spent);
            if (_energy <= 0) EndGame(GameOverReason.Exhausted);
            return spent;
        }

        /// <summary>Завершить забег досрочно.</summary>
        public void Quit()
        {
            if (_state == SessionState.Running) EndGame(GameOverReason.Quit);
        }

        // ------------------------------------------------------------------ окно

        private void OpenWindow(long at)
        {
            _windowIndex++;
            _windowOpenAt = at;
            BlockPlan plan = _director.GetBlockForRow(_horse.Row);
            _windowPhase = plan.Phase;
            _windowCycle = plan.Cycle;
            _windowDeadline = at + _director.GetWindowMs(plan) * 1000L;
            // мягкий старт: по ряду коня в начале окна (лента та же — меняется только экономика)
            int row = _horse.Row;
            int baseCost = _p.WindowCostAt(row);
            _missPenalty = _p.MissPenaltyAt(row);
            bool softStart = baseCost != _p.WindowCost || _missPenalty != _p.MissPenalty;
            _windowCost = baseCost + (plan.Cycle >= _p.WindowCostIncreaseFromCycle ? _p.WindowCostIncrease : 0);
            _windowMoved = false;
            _jumped = false;
            _moveExtraSweep = 0;
            BuildLegalMoves();

            bool courage = at >= _courageStart && at < _courageEnd;
            _costWaived = courage;
            bool courageChanged = courage != _courageShown;
            _courageShown = courage;

            // Прогноз Мимика: строго в начале окна, до ввода. Дальше не меняется.
            // Пощада: Мимик отступил до конца фазы — развилка есть, прогноза нет.
            _pendingMimic = null;
            bool mercy = _director.IsMercyActive(_horse.Row);
            if (_isFork) _forks++;
            int mimicConfidence = 0;
            _softRead = false;
            JumpDir? openPrediction = null;
            if (_isFork && plan.Phase == WavePhase.Mimic && !mercy)
            {
                JumpDir prediction = _predictor.Predict(_forkA, _forkB, out int confidence);
                mimicConfidence = confidence;
                // обучающий Мимик: номер развилки за всю жизнь профиля (без профиля — обучения нет)
                long lifetimeFork = _tutorialBase < 0 ? long.MaxValue : _tutorialBase + _mimicForks;
                bool open = _p.MimicOpenPredictions || lifetimeFork < _p.TutorialOpenForks;
                _softRead = lifetimeFork < _p.TutorialSoftReadForks;
                if (open) openPrediction = prediction;
                _pendingMimic = _journal.Commit(_windowIndex, at, _horse, _forkA, _forkB, prediction, confidence, open);
                _mimicForks++;
                _confidenceSum += confidence;
            }

            _readPenalty = ComputeReadPenalty();

            _window = new WindowInfo(_windowIndex, at, _windowDeadline, plan.Phase, plan.Cycle, _horse, _markTargets,
                _isFork, _pendingMimic != null, _forkA, _forkB, courage, mercy, _p.ShowMimicConfidence ? mimicConfidence : 0, _costWaived ? 0 : _windowCost,
                openPrediction, _missPenalty, _readPenalty, softStart, GoalType, GoalProgress, GoalTarget);

            if (courageChanged) OnCourageChanged?.Invoke(courage);
            if (_state == SessionState.Running) OnWindowStarted?.Invoke(_window);
        }

        /// <summary>Штраф «ПРОЧИТАН» окна: обычный, в забеге новичка — не больше NewbieReadPenalty, на обучающей развилке — не больше обучающего.</summary>
        private int ComputeReadPenalty()
        {
            int penalty = _p.ReadPenalty;
            if (_newbieRun) penalty = Math.Min(penalty, _p.NewbieReadPenalty);
            if (_softRead) penalty = Math.Min(penalty, (_p.ReadPenalty * _p.TutorialReadPenaltyPercent + 50) / 100);
            return penalty;
        }

        private void BuildLegalMoves()
        {
            _legal.Clear();
            int marks = 0;
            JumpDir a = JumpDir.WideLeft, b = JumpDir.WideLeft;
            for (int i = 0; i < JumpDirs.Count; i++)
            {
                var d = (JumpDir)i;
                Cell to = d.Apply(_horse);
                if (to.Col < 0 || to.Col >= _p.Columns) continue;
                bool mark = _track.GetRow(to.Row).HasMark(to.Col);
                _legal.Add(new LegalMove(d, to, mark));
                if (!mark) continue;
                if (marks == 0) a = d; else if (marks == 1) b = d;
                marks++;
            }
            _markTargets = marks;
            _isFork = marks == 2;
            _forkA = a;
            _forkB = b;
        }

        private void CloseWindow()
        {
            if (!_windowMoved)
            {
                int delta = -_p.TimeoutPenalty - (_costWaived ? 0 : _windowCost);
                int applied = ApplyEnergy(delta);
                _timeouts++;
                UpdateStreak(MoveOutcome.Timeout);
                if (_pendingMimic != null)
                {
                    _pendingMimic.Resolve(null, MimicVerdict.Timeout);
                    _mimicMissed++;
                }
                var result = new MoveResult(false, false, false, false, _energy, MoveOutcome.Timeout, MoveReject.None,
                    default, _horse, _horse, applied, _windowIndex, _isFork, _pendingMimic != null, _costWaived, false,
                    false, false, 0, GoalType, GoalProgress, GoalTarget);
                _windowMoved = true;
                OnMoved?.Invoke(result);
                if (_state != SessionState.Running) return;
                if (_energy <= 0) { EndGame(GameOverReason.Exhausted); return; }
            }

            // Лента едет на игрока (на уровнях без энергии промах дополнительно двигает ленту — запас падает на 1).
            _sweepRow += _p.TapeRowsPerWindow + _moveExtraSweep;
            _moveExtraSweep = 0;
            if (_horse.Row - _sweepRow > _p.MaxLead) _sweepRow = _horse.Row - _p.MaxLead;
            if (_horse.Row < _sweepRow) { EndGame(GameOverReason.Swept); return; }

            _track.PruneBelow(_sweepRow - 2);
            SpawnRows();
        }

        private int ApplyEnergy(int delta)
        {
            int before = _energy;
            _energy = Bits.Clamp(_energy + delta, 0, _p.MaxEnergy);
            if (_energy > _peakEnergy) _peakEnergy = _energy;
            return _energy - before;
        }

        /// <summary>Серия «ОБМАНУЛ» и кураж. Возвращает true, если кураж включился этим ходом.</summary>
        private bool UpdateStreak(MoveOutcome outcome)
        {
            switch (outcome)
            {
                case MoveOutcome.Fooled:
                    _fooledRun++;
                    if (_fooledRun > _bestFooledStreak) _bestFooledStreak = _fooledRun;
                    _courageCharge++;
                    if (_p.CourageEnabled && _courageCharge >= _p.CourageStreak)
                    {
                        _courageCharge = 0;
                        TriggerCourage();
                        return true;
                    }
                    return false;
                case MoveOutcome.Read:
                    _fooledRun = 0;
                    _courageCharge = 0;
                    return false;
                case MoveOutcome.Miss:
                case MoveOutcome.Timeout:
                    if (_p.CourageStreakResetOnMiss) { _fooledRun = 0; _courageCharge = 0; }
                    return false;
                default:
                    return false;
            }
        }

        /// <summary>
        /// Кураж начинается со следующего окна (после приземления) и длится 4–5 с (из потока seed): окна,
        /// открывшиеся в этом интервале, не списывают расход энергии. Повторный кураж продлевает текущий.
        /// </summary>
        private void TriggerCourage()
        {
            long durationUs = _courageRng.Range(_p.CourageMinMs, _p.CourageMaxMs) * 1000L;
            long start = _jumped ? _nextOpenAt : _windowDeadline;
            bool active = _courageStart <= start && start < _courageEnd;
            if (active) _courageEnd = Math.Max(_courageEnd, start + durationUs);
            else
            {
                _courageStart = start;
                _courageEnd = start + durationUs;
            }
            _courageCount++;
        }

        private void SpawnRows()
        {
            int target = Math.Max(_horse.Row, _sweepRow) + _p.ViewRowsAhead;
            while (_nextRowToSpawn <= target && _state == SessionState.Running)
            {
                RowData row = _track.GetRow(_nextRowToSpawn++);
                OnRowSpawned?.Invoke(row);
            }
        }

        private void EndGame(GameOverReason reason)
        {
            if (_state == SessionState.GameOver) return;
            _state = SessionState.GameOver;
            if (_pendingMimic != null && !_pendingMimic.IsResolved) _pendingMimic.Resolve(null, MimicVerdict.Abandoned);
            _courageShown = false;
            _summary = BuildSummary(reason);
            if (_level != null)
            {
                bool done = reason == GameOverReason.LevelComplete;
                _levelResult = new LevelResult
                {
                    LevelId = _level.Id,
                    Completed = done,
                    Stars = _level.CountStars(done, _summary.Score, _summary.BluffCount),
                    Score = _summary.Score,
                    BluffCount = _summary.BluffCount,
                    GuessedPercent = _summary.GuessedPercent,
                    DurationMs = _summary.DurationMs,
                    Distance = _summary.Distance,
                    Hits = _summary.Hits,
                    GoalType = _level.GoalType,
                    GoalProgress = GoalProgress,
                    GoalTarget = _level.GoalTarget,
                    GoalRow = _level.GoalType == LevelGoalType.ReachRow ? _level.GoalRow : 0,
                    Reason = reason,
                };
                if (done) OnLevelComplete?.Invoke(_levelResult);
            }
            OnGameOver?.Invoke(_summary);
        }

        private RunSummary BuildSummary(GameOverReason reason)
        {
            int total = 0;
            foreach (int c in _moveCounts) total += c;
            var counts = (int[])_moveCounts.Clone();
            var percents = new int[JumpDirs.Count];
            for (int i = 0; i < percents.Length; i++) percents[i] = Bits.Percent(counts[i], total);
            int resolved = _read + _fooled;

            var s = new RunSummary
            {
                Seed = _seed,
                LevelId = _level?.Id,
                Reason = reason,
                DurationMs = _clock / 1000,
                Windows = _windowIndex + 1,
                Distance = _horse.Row,
                Hits = _hits,
                Misses = _misses,
                Timeouts = _timeouts,
                Forks = _forks,
                MimicForks = _mimicForks,
                ReadCount = _read,
                FooledCount = _fooled,
                MimicMissed = _mimicMissed,
                GuessedPercent = Bits.Percent(_read, resolved),
                AvgConfidencePercent = _mimicForks > 0 ? (int)((_confidenceSum + _mimicForks / 2) / _mimicForks) : 0,
                MoveCounts = counts,
                MovePercents = percents,
                RightPercent = Bits.Percent(counts[(int)JumpDir.LongRight] + counts[(int)JumpDir.WideRight], total),
                LongPercent = Bits.Percent(counts[(int)JumpDir.LongLeft] + counts[(int)JumpDir.LongRight], total),
                BestFooledStreak = _bestFooledStreak,
                CourageCount = _courageCount,
                BluffCount = _bluffs,
                MercyCount = _director.MercyCount,
                FinalEnergy = _energy,
                PeakEnergy = _peakEnergy,
            };
            s.Score = Score;
            s.Style = PlayStyles.Classify(counts, _read, _fooled, _p);
            return s;
        }

        internal MimicPredictor Predictor => _predictor;

        // ------------------------------------------------------------------ повтор

        /// <summary>
        /// Детерминированный повтор забега по журналу ввода (для сервера/античита и тестов).
        /// endClockMicros — момент конца забега (Summary.DurationMs * 1000 или Clock при Quit).
        /// profile, parameters, runsPlayed и level — те же, что у исходной сессии.
        /// Бросает InvalidOperationException при рассинхронизации.
        /// </summary>
        public static RunSummary Replay(int seed, IReadOnlyList<InputRecord> inputs, long endClockMicros,
            PlayerProfile profile = null, GameParams parameters = null, int? runsPlayed = null, LevelDefinition level = null)
        {
            var s = new GameSession(seed, profile, parameters, runsPlayed, level);
            s.Start();
            foreach (InputRecord rec in inputs)
            {
                if (s.State != SessionState.Running) throw new InvalidOperationException("Повтор: забег закончился раньше ввода " + rec);
                if (rec.ClockMicros > s.ClockMicros) s.TickMicros(rec.ClockMicros - s.ClockMicros);
                if (s.State != SessionState.Running || s.WindowIndex != rec.WindowIndex)
                    throw new InvalidOperationException("Повтор: рассинхронизация на " + rec + " (окно " + s.WindowIndex + ")");
                MoveResult r = s.TryMove(rec.Dir);
                if (!r.Landed) throw new InvalidOperationException("Повтор: ход отклонён " + rec + " — " + r.Reject);
            }
            if (s.State == SessionState.Running && endClockMicros > s.ClockMicros) s.TickMicros(endClockMicros - s.ClockMicros);
            if (s.State == SessionState.Running) s.Quit();
            return s.Summary;
        }
    }
}
