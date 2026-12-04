using System;
using System.Collections.Generic;
using Horse.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Horse.Gameplay.Story.Eye
{
    /// <summary>
    /// Глаз Гамбита во время забега. Слушает GameSession (окна, ходы, конец) и показывает над доской:
    /// настроение Глаза, «уверенность N%» до хода, реплику из eye_lines.json и (в финале) трещины линзы.
    /// Работает и на доске StoryCampaign (StoryRunScreen), и в Ride (HorseGame.StorySessionStarted).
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
        Image moodGlow, confidenceFill;
        Text moodText, confidenceText, lineText, lensText;
        readonly Image[] pips = new Image[EyeLens.MaxCracks];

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
        public void Attach(GameSession run, StoryState storyState, string chapter, bool boss = false)
        {
            if (run == null) return;
            if (Lines == null || Memory == null) Configure(persistMemory: true);
            Detach();
            session = run;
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
            Emit(beat, direction: window.OpenPrediction);
            CheckEnergy();
        }

        void HandleMove(MoveResult result)
        {
            if (session == null || !result.Landed) return;
            int percent = Mind.Confidence;
            EyeBeat beat = Mind.OnMove(result.Outcome, result.Dir);
            if (IsBoss && Lens.Register(result.Outcome))
            {
                if (Lens.IsShattered)
                {
                    Emit(Mind.EndBoss(shattered: true), force: true);
                    LensShattered?.Invoke();
                    return;
                }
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
            if (moodGlow && IsOverlayVisible)
            {
                // Глаз «дышит»: быстрее, когда боится или злится.
                float speed = Mind.Mood is EyeMood.Afraid or EyeMood.Angry ? 7f : 2.2f;
                Color c = MoodColor(Mind.Mood);
                c.a = .6f + .3f * Mathf.Sin(Time.unscaledTime * speed);
                moodGlow.color = c;
            }
        }

        // ------------------------------------------------------------------ Панель над доской

        void Show(bool visible)
        {
            if (visible) Build();
            if (canvas) canvas.gameObject.SetActive(visible);
            if (visible) Refresh();
        }

        void Refresh()
        {
            if (!canvas) return;
            moodText.text = "Глаз Гамбита: " + EyeMind.MoodTitleRu(Mind.Mood);
            moodText.color = MoodColor(Mind.Mood);
            bool deciding = Mind.Confidence > 0;
            confidenceText.text = deciding ? "Уверенность " + Mind.Confidence + "%" : string.Empty;
            confidenceFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(Mind.Confidence / 100f), 1f);
            confidenceFill.color = Mind.Confidence >= 70 ? StoryUiStyle.DangerAccent : StoryUiStyle.EyeViolet;
            lineText.text = lineTimer > 0f || !IsAttached ? CurrentLine : string.Empty;

            lensText.gameObject.SetActive(IsBoss);
            for (int i = 0; i < pips.Length; i++)
            {
                pips[i].gameObject.SetActive(IsBoss);
                pips[i].color = i < Lens.Cracks ? StoryUiStyle.PrimaryAccent : NordPalette.WithAlpha(StoryUiStyle.MutedText, .25f);
            }
            if (IsBoss)
                lensText.text = Lens.IsShattered ? "Линза разбита, впереди дуэль Алиби"
                    : "Трещин на линзе " + Lens.Cracks + " из " + EyeLens.MaxCracks + ". Обманите Глаз";
        }

        void Build()
        {
            if (canvas) return;
            canvas = StoryUiStyle.CreateOverlayCanvas(transform, "EyeDirectorCanvas", SortingOrder);
            var raycaster = canvas.GetComponent<GraphicRaycaster>();
            if (raycaster) raycaster.enabled = false; // панель только показывает, клики идут на доску

            Image card = StoryUiStyle.CreatePanel(canvas.transform, "Eye card", NordPalette.WithAlpha(StoryUiStyle.CardBg, .94f));
            StoryUiStyle.SetAnchors(card.rectTransform, .785f, .8f, .985f, .975f); // a small plate in the corner, clear of the windows
            StoryUiStyle.AddBorder(card, StoryUiStyle.DividerGold, 1f);

            moodGlow = StoryUiStyle.CreatePanel(card.transform, "Eye glow", StoryUiStyle.EyeViolet);
            StoryUiStyle.SetAnchors(moodGlow.rectTransform, 0f, 1f, 0f, 1f); // no coloured top bar

            moodText = StoryUiStyle.CreateText(card.transform, "Mood", "", 14, StoryUiStyle.IvoryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            StoryUiStyle.SetAnchors(moodText.rectTransform, .05f, .74f, .95f, .96f);

            confidenceText = StoryUiStyle.CreateText(card.transform, "Confidence", "", 12, StoryUiStyle.MutedText);
            StoryUiStyle.SetAnchors(confidenceText.rectTransform, .05f, .57f, .95f, .74f);

            Image track = StoryUiStyle.CreatePanel(card.transform, "Confidence track", NordPalette.WithAlpha(StoryUiStyle.MutedText, .18f));
            StoryUiStyle.SetAnchors(track.rectTransform, .05f, .52f, .95f, .56f);
            confidenceFill = StoryUiStyle.CreatePanel(track.transform, "Confidence fill", StoryUiStyle.EyeViolet);
            StoryUiStyle.SetAnchors(confidenceFill.rectTransform, 0f, 0f, 0f, 1f);

            lineText = StoryUiStyle.CreateText(card.transform, "Line", "", 13, StoryUiStyle.PrimaryAccent, TextAnchor.UpperLeft);
            StoryUiStyle.SetAnchors(lineText.rectTransform, .05f, .16f, .95f, .5f);
            lineText.resizeTextForBestFit = true; lineText.resizeTextMinSize = 10; lineText.resizeTextMaxSize = 13;

            lensText = StoryUiStyle.CreateText(card.transform, "Lens", "", 12, StoryUiStyle.AmberAccent);
            StoryUiStyle.SetAnchors(lensText.rectTransform, .05f, .01f, .62f, .16f);
            for (int i = 0; i < pips.Length; i++)
            {
                pips[i] = StoryUiStyle.CreatePanel(card.transform, "Crack " + (i + 1), StoryUiStyle.MutedText);
                float x = .66f + i * .062f;
                StoryUiStyle.SetAnchors(pips[i].rectTransform, x, .06f, x + .045f, .15f);
                pips[i].rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            }
        }

        static Color MoodColor(EyeMood mood) => mood switch
        {
            EyeMood.Confident => StoryUiStyle.EyeViolet,
            EyeMood.Triumphant or EyeMood.Victorious => StoryUiStyle.DangerAccent,
            EyeMood.Cracked => StoryUiStyle.MintAccent,
            EyeMood.Angry => StoryUiStyle.AmberAccent,
            EyeMood.Afraid or EyeMood.Shattered => StoryUiStyle.PrimaryAccent,
            _ => StoryUiStyle.IvoryText,
        };

        void OnDestroy() => Detach();
    }
}
