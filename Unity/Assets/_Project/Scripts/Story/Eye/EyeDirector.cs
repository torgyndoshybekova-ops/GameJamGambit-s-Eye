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

            run.OnWindowStarted += HandleWindow;
            run.OnMoved += HandleMove;
            run.OnGameOver += HandleGameOver;

            int madness = storyState != null ? storyState.GetMadness(storyState.Captain) : 0;
            Show(true);
            Emit(Mind.BeginRun(madness, boss), force: true);
        }

        /// <summary>Отписаться от забега и спрятать панель.</summary>
        public void Detach()
        {
            if (session != null)
            {
                session.OnWindowStarted -= HandleWindow;
                session.OnMoved -= HandleMove;
                session.OnGameOver -= HandleGameOver;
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
            if (session == null) return;
            EyeBeat beat = Mind.OnWindow(window.IsMimic, window.MimicConfidencePercent, session.OpenPrediction.HasValue);
            Emit(beat);
        }

        void HandleMove(MoveResult result)
        {
            if (session == null || !result.Landed) return;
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
            Emit(beat);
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
                Emit(Mind.EndRun());
            }
            ended.OnWindowStarted -= HandleWindow;
            ended.OnMoved -= HandleMove;
            ended.OnGameOver -= HandleGameOver;
            session = null;
            // Последняя реплика ещё немного видна поверх экрана итогов.
            lingerTimer = LingerSeconds;
        }

        void Emit(EyeBeat beat, bool force = false)
        {
            string line = string.Empty;
            if (beat.HasLine)
            {
                int priority = EyeTrigger.Priority(beat.Trigger);
                // Уверенность до хода показывается всегда числом; текстом — только если сейчас нет реплики важнее.
                if (force || lineTimer <= 0f || priority >= linePriority)
                {
                    line = Lines != null ? Lines.Next(beat.Trigger, chapterId, Values(beat)) : string.Empty;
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
        }

        Dictionary<string, string> Values(EyeBeat beat)
        {
            string captain = state != null ? HeroCatalog.NameRu(state.Captain) : "капитан";
            return new Dictionary<string, string>
            {
                ["captain"] = captain,
                ["confidence"] = beat.Confidence.ToString(),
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
            moodText.text = "ГЛАЗ ГАМБИТА · " + EyeMind.MoodTitleRu(Mind.Mood).ToUpperInvariant();
            moodText.color = MoodColor(Mind.Mood);
            bool deciding = Mind.Confidence > 0;
            confidenceText.text = deciding ? "Уверенность " + Mind.Confidence + "%" : "Алгоритм ждёт развилку";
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
                lensText.text = Lens.IsShattered ? "Линза разбита — дуэль Алиби"
                    : "Линза: " + Lens.Cracks + " / " + EyeLens.MaxCracks + " трещин · обманите Глаз";
        }

        void Build()
        {
            if (canvas) return;
            canvas = StoryUiStyle.CreateOverlayCanvas(transform, "EyeDirectorCanvas", SortingOrder);
            var raycaster = canvas.GetComponent<GraphicRaycaster>();
            if (raycaster) raycaster.enabled = false; // панель только показывает, клики идут на доску

            Image card = StoryUiStyle.CreatePanel(canvas.transform, "Eye card", NordPalette.WithAlpha(StoryUiStyle.DarkInk, .78f));
            StoryUiStyle.SetAnchors(card.rectTransform, .64f, .66f, .985f, .975f);
            StoryUiStyle.AddBorder(card, StoryUiStyle.DividerGold, 1f);

            moodGlow = StoryUiStyle.CreatePanel(card.transform, "Eye glow", StoryUiStyle.EyeViolet);
            StoryUiStyle.SetAnchors(moodGlow.rectTransform, 0f, .97f, 1f, 1f);

            moodText = StoryUiStyle.CreateText(card.transform, "Mood", "", 17, StoryUiStyle.IvoryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            StoryUiStyle.SetAnchors(moodText.rectTransform, .04f, .78f, .96f, .95f);

            confidenceText = StoryUiStyle.CreateText(card.transform, "Confidence", "", 16, StoryUiStyle.MutedText);
            StoryUiStyle.SetAnchors(confidenceText.rectTransform, .04f, .64f, .96f, .78f);

            Image track = StoryUiStyle.CreatePanel(card.transform, "Confidence track", NordPalette.WithAlpha(StoryUiStyle.MutedText, .18f));
            StoryUiStyle.SetAnchors(track.rectTransform, .04f, .59f, .96f, .63f);
            confidenceFill = StoryUiStyle.CreatePanel(track.transform, "Confidence fill", StoryUiStyle.EyeViolet);
            StoryUiStyle.SetAnchors(confidenceFill.rectTransform, 0f, 0f, 0f, 1f);

            lineText = StoryUiStyle.CreateText(card.transform, "Line", "", 17, StoryUiStyle.PrimaryAccent, TextAnchor.UpperLeft, FontStyle.Italic);
            StoryUiStyle.SetAnchors(lineText.rectTransform, .04f, .2f, .96f, .56f);

            lensText = StoryUiStyle.CreateText(card.transform, "Lens", "", 15, StoryUiStyle.AmberAccent);
            StoryUiStyle.SetAnchors(lensText.rectTransform, .04f, .02f, .62f, .18f);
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
