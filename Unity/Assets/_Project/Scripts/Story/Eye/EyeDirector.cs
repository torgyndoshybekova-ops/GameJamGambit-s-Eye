using System;
using System.Collections.Generic;
using Horse.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Horse.Gameplay.Story.Eye
{
    /// <summary>
    /// Глаз Гамбита слушает GameSession: отправляет прогнозы и реакции линзе над доской,
    /// выбирает субтитры из eye_lines.json и считает трещины в финале.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EyeDirector : MonoBehaviour
    {
        const int SortingOrder = 160;
        const float LineSeconds = 3.2f;
        const float LingerSeconds = 2.8f;

        public EyeMind Mind { get; private set; } = new EyeMind();
        public EyeLens Lens { get; } = new EyeLens();
        public EyeLineBook Lines { get; private set; }
        public EyeMemory Memory { get; private set; }

        public bool IsAttached => session != null;
        public bool IsBoss { get; private set; }
        public string CurrentLine { get; private set; } = string.Empty;
        public string CurrentTrigger { get; private set; } = string.Empty;
        public bool IsOverlayVisible => canvas && canvas.gameObject.activeSelf;

        /// <summary>Каждое изменение состояния Глаза с готовой репликой (пустой, если реплики нет).</summary>
        public event Action<EyeBeat, string> Beat;
        /// <summary>Финальный забег: пятая трещина разбила линзу.</summary>
        public event Action LensShattered;

        GameSession session;
        StoryState state;
        string chapterId = string.Empty;
        float lineTimer, lingerTimer;
        int linePriority;
        bool lowEnergyReported;

        Canvas canvas;
        Text lineText;
        GambitEyeView worldEye;

        /// <summary>Готовит реплики и память. persistMemory=false — память только на время сессии (проверки).</summary>
        public void Configure(bool persistMemory)
        {
            Lines ??= EyeLineBook.Load();
            if (Memory == null) Memory = EyeMemory.Open(persistMemory);
            if (Lines.Problems.Count > 0)
                Debug.LogWarning("EyeDirector: eye_lines.json — " + string.Join("; ", Lines.Problems));
        }

        /// <summary>Подменить реплики (проверки и Роль 5 при отладке текста).</summary>
        public void UseLines(EyeLineBook book) => Lines = book ?? EyeLineBook.FromJson(null);

        /// <summary>Подключиться к забегу до session.Start(), чтобы поймать первое окно.</summary>
        public void Attach(GameSession run, StoryState storyState, string chapter, bool boss = false, GambitEyeView worldEye = null)
        {
            if (run == null) return;
            if (Lines == null || Memory == null) Configure(persistMemory: true);
            Detach();
            session = run;
            this.worldEye = worldEye;
            state = storyState;
            chapterId = chapter ?? string.Empty;
            IsBoss = boss;
            Mind = new EyeMind(run.Params.BluffConfidencePercent);
            Lens.Reset();
            linePriority = 0;
            lineTimer = lingerTimer = 0f;
            lowEnergyReported = false;
            CurrentLine = CurrentTrigger = string.Empty;

            run.OnWindowStarted += HandleWindow;
            run.OnMoved += HandleMove;
            run.OnGameOver += HandleGameOver;
            run.OnExternalEnergySpent += HandleExternalEnergySpent;

            int madness = storyState != null ? storyState.GetMadness(storyState.Captain) : 0;
            Show(true);
            EyeBeat opening = Mind.BeginRun(madness, boss);
            if (opening.Trigger == EyeTrigger.LowMadness && Lines.IsAuthored(EyeTrigger.RunStart, chapterId))
                opening = new EyeBeat(opening.Mood, opening.Confidence, EyeTrigger.RunStart);
            Emit(opening, force: true);
        }

        /// <summary>Отписаться от забега и спрятать панель.</summary>
        public void Detach()
        {
            if (session != null)
            {
                session.OnWindowStarted -= HandleWindow;
                session.OnMoved -= HandleMove;
                session.OnGameOver -= HandleGameOver;
                session.OnExternalEnergySpent -= HandleExternalEnergySpent;
                session = null;
            }
            worldEye = null;
            lingerTimer = 0f;
            Show(false);
        }

        /// <summary>Новая кампания: Глаз забывает игрока.</summary>
        public void ForgetCampaign()
        {
            Configure(false);
            Memory.Reset();
        }

        void HandleWindow(WindowInfo window)
        {
            if (session == null || (IsBoss && Lens.IsShattered)) return;
            EyeBeat beat = Mind.OnWindow(window.IsMimic, window.MimicConfidencePercent, session.OpenPrediction.HasValue);
            if (worldEye)
            {
                worldEye.SetConfidence(beat.Confidence / 100f);
                // A sealed forecast must not point the player to its tile.
                worldEye.LookAt(window.OpenPrediction?.Apply(window.From));
            }
            Emit(beat, direction: window.OpenPrediction);
            CheckEnergy();
        }

        void HandleMove(MoveResult result)
        {
            if (session == null || !result.Landed) return;
            int percent = Mind.Confidence;
            EyeBeat beat = Mind.OnMove(result.Outcome, result.Dir);
            if (worldEye && result.Outcome == MoveOutcome.Read)
            {
                worldEye.LookAt(result.To);
                worldEye.React(EyeReaction.Read);
            }
            else if (worldEye && result.Outcome == MoveOutcome.Fooled)
                worldEye.React(EyeReaction.Fooled);
            if (IsBoss && Lens.Register(result.Outcome))
            {
                if (Lens.IsShattered)
                {
                    if (worldEye) worldEye.Shatter();
                    Emit(Mind.EndBoss(shattered: true), force: true);
                    LensShattered?.Invoke();
                    return;
                }
                if (worldEye) worldEye.Crack(Lens.Cracks);
                // Трещина линзы важнее обычной реплики об обмане.
                beat = new EyeBeat(beat.Mood, beat.Confidence, EyeTrigger.LensCrack);
            }
            Emit(beat, direction: result.Dir, percent: percent);
            CheckEnergy();
        }

        void CheckEnergy()
        {
            if (session == null || !session.IsRunning) return;
            if (4L * session.Energy >= session.MaxEnergy)
            {
                lowEnergyReported = false;
                return;
            }
            if (!lowEnergyReported && (lineTimer <= 0f || linePriority <= EyeTrigger.Priority(EyeTrigger.LowEnergy)))
                lowEnergyReported = Emit(new EyeBeat(Mind.Mood, Mind.Confidence, EyeTrigger.LowEnergy));
        }

        void HandleExternalEnergySpent(int spent)
        {
            Emit(new EyeBeat(Mind.Mood, Mind.Confidence, EyeTrigger.EnemyHit), force: true, number: spent);
            CheckEnergy();
        }

        /// <summary>Shows one campaign line outside a board run, using the same catalogue and token values.</summary>
        internal void Speak(string trigger, StoryState storyState, string chapter, HeroClass? hero = null, int? number = null)
        {
            if (Lines == null) Configure(persistMemory: true);
            state = storyState;
            chapterId = chapter ?? string.Empty;
            if (!IsAttached)
            {
                IsBoss = false;
                lingerTimer = LineSeconds;
            }
            Show(true);
            Emit(new EyeBeat(EyeMood.Watching, 0, trigger), force: true, hero: hero, number: number);
        }

        void HandleGameOver(RunSummary summary)
        {
            GameSession ended = session;
            if (ended == null) return;
            if (IsBoss)
            {
                if (!Lens.IsShattered) Emit(Mind.EndBoss(shattered: false), force: true);
            }
            else
            {
                Memory?.Absorb(ended);
                bool completed = summary.Reason == GameOverReason.LevelComplete ||
                    (summary.Reason == GameOverReason.Quit && summary.Distance >= StoryRunScreen.GoalRow);
                Emit(Mind.EndRun(completed), force: true);
            }
            ended.OnWindowStarted -= HandleWindow;
            ended.OnMoved -= HandleMove;
            ended.OnGameOver -= HandleGameOver;
            ended.OnExternalEnergySpent -= HandleExternalEnergySpent;
            session = null;
            worldEye = null;
            // Последняя реплика ещё немного видна поверх экрана итогов.
            lingerTimer = LingerSeconds;
        }

        bool Emit(EyeBeat beat, bool force = false, JumpDir? direction = null, int? percent = null,
            HeroClass? hero = null, int? number = null)
        {
            string line = string.Empty;
            if (beat.HasLine)
            {
                int priority = EyeTrigger.Priority(beat.Trigger);
                // Уверенность до хода показывается всегда числом; текстом — только если сейчас нет реплики важнее.
                if (force || lineTimer <= 0f || priority >= linePriority)
                {
                    line = Lines != null ? Lines.Next(beat.Trigger, chapterId, Values(beat, direction, percent, hero, number)) : string.Empty;
                    if (!string.IsNullOrEmpty(line))
                    {
                        CurrentLine = line;
                        CurrentTrigger = beat.Trigger;
                        linePriority = priority;
                        lineTimer = LineSeconds;
                    }
                }
            }
            Refresh();
            Beat?.Invoke(beat, line);
            return !string.IsNullOrEmpty(line);
        }

        Dictionary<string, string> Values(EyeBeat beat, JumpDir? direction, int? percent, HeroClass? hero, int? number)
        {
            string captain = state != null ? HeroCatalog.NameRu(state.Captain) : "капитан";
            HeroClass? actor = hero ?? (IsAttached ? state?.Captain : state?.ActiveHero);
            string confidence = (percent ?? beat.Confidence).ToString();
            string dir = direction switch
            {
                JumpDir.LongLeft or JumpDir.WideLeft => "влево",
                JumpDir.LongRight or JumpDir.WideRight => "вправо",
                _ => "по привычному пути", // A sealed forecast stays sealed.
            };
            return new Dictionary<string, string>
            {
                ["captain"] = captain,
                ["hero"] = actor.HasValue ? HeroCatalog.NameRu(actor.Value) : "герой",
                ["confidence"] = confidence,
                ["percent"] = confidence,
                ["dir"] = dir,
                ["n"] = (number ?? Lens.Cracks).ToString(),
                ["streak"] = Math.Max(Mind.ReadStreak, Mind.FooledStreak).ToString(),
                ["cracks"] = Lens.Cracks.ToString(),
                ["left"] = Lens.Remaining.ToString(),
                ["memory"] = (Memory != null ? Memory.Moves : 0).ToString(),
            };
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (lineTimer > 0f)
            {
                lineTimer -= dt;
                if (lineTimer <= 0f) linePriority = 0;
            }
            CheckEnergy();
            if (session == null && lingerTimer > 0f)
            {
                lingerTimer -= dt;
                if (lingerTimer <= 0f) Show(false);
            }
            Refresh();
        }

        void Show(bool visible)
        {
            if (visible) Build();
            if (canvas) canvas.gameObject.SetActive(visible);
            if (visible) Refresh();
        }

        void Refresh()
        {
            if (lineText) lineText.text = lineTimer > 0f || !IsAttached ? CurrentLine : string.Empty;
        }

        void Build()
        {
            if (canvas) return;
            canvas = StoryUiStyle.CreateOverlayCanvas(transform, "Eye subtitles", SortingOrder);
            var raycaster = canvas.GetComponent<GraphicRaycaster>();
            if (raycaster) raycaster.enabled = false;
            lineText = StoryUiStyle.CreateText(canvas.transform, "Line", "", 23, StoryUiStyle.PrimaryAccent,
                TextAnchor.MiddleCenter, FontStyle.Italic);
            StoryUiStyle.SetAnchors(lineText.rectTransform, .24f, .077f, .76f, .155f);
            var outline = lineText.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(.015f, .008f, .007f, .95f);
            outline.effectDistance = new Vector2(1.5f, -1.5f);
        }
        void OnDestroy() => Detach();
    }
}
