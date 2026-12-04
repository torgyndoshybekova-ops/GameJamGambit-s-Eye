using System;
using System.Collections.Generic;
using Horse.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Horse.Gameplay.Story.Eye
{
    /// <summary>
    /// Глаз Гамбита слушает GameSession: управляет 3D-глазом над доской (SetConfidence, LookAt, React, Crack, Shatter),
    /// выводит только субтитр реплики снизу (≤2 строки) и 5 точек трещин в финальном бою (без карточки и полосы уверенности).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EyeDirector : MonoBehaviour
    {
        const int SortingOrder = 160;
        const int MaxSubtitleLines = 2;
        const int MaxSubtitleCharsPerLine = 62;
        const int MinSubtitleCharsPerLine = 14;
        const float LineSeconds = 3.2f;
        const float LingerSeconds = 2.8f;

        public EyeMind Mind { get; private set; } = new EyeMind();
        public EyeLens Lens { get; } = new EyeLens();
        public EyeLineBook Lines { get; private set; }
        public EyeMemory Memory { get; private set; }

        public bool IsAttached => session != null;
        public bool IsBoss { get; private set; }
        public GambitEyeView WorldEye => worldEye;
        public string CurrentLine { get; private set; } = string.Empty;
        public string CurrentTrigger { get; private set; } = string.Empty;
        public bool IsOverlayVisible => canvas && canvas.gameObject.activeSelf;
        /// <summary>Субтитр на экране и сколько строк Unity его нарисовал (автопроход сборки).</summary>
        public string SubtitleShown => lineText ? lineText.text : string.Empty;
        public int SubtitleRenderedLines => lineText && lineText.text.Length > 0 ? RenderedLines(lineText, lineText.text, lineText.rectTransform.rect.width) : 0;
        public bool CrackDotsVisible => crackDotsRoot && crackDotsRoot.activeInHierarchy;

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
        GameObject crackDotsRoot;
        readonly Image[] crackDots = new Image[EyeLens.MaxCracks];
        GambitEyeView worldEye;
        static Sprite dotSprite;
        string fittedRaw;
        float fittedWidth = -1f;
        string fittedText = string.Empty;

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

            if (this.worldEye)
            {
                this.worldEye.SetConfidence(0f);
                this.worldEye.LookAt(null);
            }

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
            if (worldEye)
            {
                if (result.Outcome == MoveOutcome.Read)
                {
                    worldEye.LookAt(result.To);
                    worldEye.React(EyeReaction.Read);
                }
                else if (result.Outcome == MoveOutcome.Fooled)
                {
                    worldEye.React(EyeReaction.Fooled);
                }
                else
                {
                    worldEye.LookAt(null);
                }
            }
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
            Refresh();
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
            if (lineText)
            {
                string raw = lineTimer > 0f || !IsAttached ? CurrentLine : string.Empty;
                float width = lineText.rectTransform.rect.width;
                if (!string.Equals(raw, fittedRaw, StringComparison.Ordinal) || !Mathf.Approximately(width, fittedWidth))
                {
                    fittedRaw = raw;
                    fittedWidth = width;
                    fittedText = FitSubtitle(lineText, raw, width);
                }
                lineText.text = fittedText;
            }
            if (crackDotsRoot)
            {
                // Точки трещин — только пока идёт финальный забег: после него реплика ещё видна, точки нет.
                bool dots = IsBoss && IsAttached;
                crackDotsRoot.SetActive(dots);
                if (dots)
                {
                    Color lit = StoryUiStyle.PrimaryAccent;
                    Color dim = NordPalette.WithAlpha(StoryUiStyle.MutedText, .32f);
                    for (int i = 0; i < crackDots.Length; i++)
                    {
                        if (crackDots[i]) crackDots[i].color = i < Lens.Cracks ? lit : dim;
                    }
                }
            }
        }

        void Build()
        {
            if (canvas) return;
            canvas = StoryUiStyle.CreateOverlayCanvas(transform, "Eye subtitles", SortingOrder);
            var raycaster = canvas.GetComponent<GraphicRaycaster>();
            if (raycaster) raycaster.enabled = false;

            // Субтитр реплики Глаза снизу над кнопками ходов (строго ≤ 2 строки, без карточки и полосы уверенности).
            lineText = StoryUiStyle.CreateText(canvas.transform, "Line", "", 22, StoryUiStyle.PrimaryAccent,
                TextAnchor.MiddleCenter, FontStyle.Italic);
            StoryUiStyle.SetAnchors(lineText.rectTransform, .16f, .115f, .84f, .205f);
            lineText.lineSpacing = 1.12f;
            var outline = lineText.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(.015f, .008f, .007f, .95f);
            outline.effectDistance = new Vector2(1.5f, -1.5f);

            // 5 точек трещин линзы в боссе (снизу по центру под субтитром).
            RectTransform dotsRt = StoryUiStyle.CreateRect("BossCrackDots", canvas.transform);
            dotsRt.anchorMin = dotsRt.anchorMax = new Vector2(.5f, .062f);
            dotsRt.pivot = new Vector2(.5f, .5f);
            dotsRt.sizeDelta = new Vector2(160f, 24f);
            dotsRt.anchoredPosition = Vector2.zero;
            crackDotsRoot = dotsRt.gameObject;

            Sprite dot = DotSprite();
            for (int i = 0; i < crackDots.Length; i++)
            {
                RectTransform rt = StoryUiStyle.CreateRect("Crack " + (i + 1), dotsRt);
                rt.anchorMin = rt.anchorMax = new Vector2(.5f, .5f);
                rt.pivot = new Vector2(.5f, .5f);
                rt.sizeDelta = new Vector2(16f, 16f);
                rt.anchoredPosition = new Vector2((i - 2) * 32f, 0f);
                Image img = rt.gameObject.AddComponent<Image>();
                img.sprite = dot;
                img.color = NordPalette.WithAlpha(StoryUiStyle.MutedText, .32f);
                img.raycastTarget = false;
                var dotOutline = rt.gameObject.AddComponent<Outline>();
                dotOutline.effectColor = new Color(.015f, .008f, .007f, .92f);
                dotOutline.effectDistance = new Vector2(1.2f, -1.2f);
                crackDots[i] = img;
            }
            crackDotsRoot.SetActive(false);
        }

        /// <summary>
        /// Субтитр, который Unity нарисует в ≤ 2 строки в рамке шириной <paramref name="width"/>: на узком экране
        /// (портрет 1080×1920, узкое окно) 62 символа не помещаются в строку, и Text сам перенёс бы их в 3-ю.
        /// Меряем отрисовку и уменьшаем длину строки, пока строк не станет ≤ 2.
        /// </summary>
        public static string FitSubtitle(Text text, string raw, float width)
        {
            string formatted = FormatSubtitle(raw);
            if (text == null || text.font == null || string.IsNullOrEmpty(formatted) || width <= 1f) return formatted;

            for (int perLine = MaxSubtitleCharsPerLine; ; perLine -= 4)
            {
                if (RenderedLines(text, formatted, width) <= MaxSubtitleLines || perLine - 4 < MinSubtitleCharsPerLine) return formatted;
                formatted = FormatSubtitle(raw, perLine - 4);
            }
        }

        /// <summary>Сколько строк Unity нарисует из <paramref name="value"/> в рамке этой ширины (без обрезки по высоте).</summary>
        public static int RenderedLines(Text text, string value, float width)
        {
            if (text == null || text.font == null || string.IsNullOrEmpty(value) || width <= 1f) return 0;
            TextGenerationSettings settings = text.GetGenerationSettings(new Vector2(width, 4096f));
            settings.horizontalOverflow = HorizontalWrapMode.Wrap;
            settings.verticalOverflow = VerticalWrapMode.Overflow;
            settings.resizeTextForBestFit = false;
            TextGenerator generator = text.cachedTextGeneratorForLayout;
            generator.Populate(value, settings);
            return generator.lineCount;
        }

        /// <summary>Гарантирует, что субтитр Глаза занимает не более 2 строк по <paramref name="charsPerLine"/> символов.</summary>
        public static string FormatSubtitle(string raw) => FormatSubtitle(raw, MaxSubtitleCharsPerLine);

        public static string FormatSubtitle(string raw, int charsPerLine)
        {
            charsPerLine = Math.Max(MinSubtitleCharsPerLine, charsPerLine);
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            string[] words = raw.Replace('\r', ' ').Replace('\n', ' ')
                .Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0) return string.Empty;

            var lines = new List<string>(MaxSubtitleLines);
            string current = words[0];
            bool truncated = false;
            for (int i = 1; i < words.Length; i++)
            {
                string next = words[i];
                if (current.Length + 1 + next.Length <= charsPerLine)
                {
                    current += " " + next;
                }
                else if (lines.Count + 1 < MaxSubtitleLines)
                {
                    lines.Add(current);
                    current = next;
                }
                else
                {
                    truncated = true;
                    break;
                }
            }
            lines.Add(current);

            if (truncated)
            {
                string last = lines[lines.Count - 1];
                if (last.Length >= charsPerLine)
                    last = last.Substring(0, charsPerLine - 1).TrimEnd();
                lines[lines.Count - 1] = last.TrimEnd('.', ',', ';', ':', '—', '-') + "…";
            }
            return string.Join("\n", lines);
        }

        static Sprite DotSprite()
        {
            if (dotSprite) return dotSprite;
            const int size = 32;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "EyeCrackDot",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var px = new Color32[size * size];
            float inv = 2f / size;
            for (int y = 0; y < size; y++)
            {
                float py = (y + .5f) * inv - 1f;
                for (int x = 0; x < size; x++)
                {
                    float pxC = (x + .5f) * inv - 1f;
                    float r = Mathf.Sqrt(pxC * pxC + py * py);
                    float a = Mathf.Clamp01((.86f - r) / .14f);
                    px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            dotSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(.5f, .5f), 100f);
            return dotSprite;
        }
        void OnDestroy() => Detach();
    }
}
