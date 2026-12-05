using System;
using Horse.Core;
using UnityEngine;
using Horse.Gameplay.Story.Eye;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Horse.Gameplay.Story
{
    /// <summary>
    /// A story run over the existing deterministic GameSession. With the descent stage present the run is drawn
    /// as the 3D board (StoryBoard3D: dice hero, enemies, the Eye); otherwise as the compact text board.
    /// </summary>
    public sealed class StoryRunScreen : MonoBehaviour
    {
        internal const int GoalRow = 65;
        public event Action<RunSummary> Finished;
        /// <summary>Сессия создана, но ещё не запущена: EyeDirector подписывается здесь, чтобы поймать первое окно.</summary>
        public event Action<GameSession> SessionStarted;
        Canvas canvas;
        Text status, prediction, enemyLine;
        Image background, frame;
        RectTransform confidenceFill;
        Image confidenceFillImage;
        readonly Text[,] cells = new Text[8, 5];
        readonly Button[] moves = new Button[4];
        Button leave;
        GameSession session;
        StoryBoard3D board;
        bool hints, laidOut, finalRun, endRequested;
        string chapterName = "Галерея предсказаний";
        float enemyLineTime;

        /// <summary>Optional title for the next run, e.g. the chapter it belongs to.</summary>
        public void SetChapterName(string name) { if (!string.IsNullOrEmpty(name)) chapterName = name; }

        public void Open(StoryState state) => Open(state, null);

        /// <summary>
        /// Финальный забег Главы VI: скрытые прогнозы с учётом всей памяти кампании.
        /// Забег завершается при разрушении линзы или поражении.
        /// </summary>
        public void OpenFinal(StoryState state, PlayerProfile eyeMemory) => Open(state, eyeMemory ?? new PlayerProfile());

        void Open(StoryState state, PlayerProfile finalMemory)
        {
            Build();
            canvas.gameObject.SetActive(true);
            finalRun = finalMemory != null;
            endRequested = false;
            hints = !finalRun && AuctionRewards.ConsumeRunHint(state);
            GameParams parameters = GameParams.CreateDefault();
            parameters.MimicOpenPredictions = hints;
            if (finalRun) parameters.ProfileCarryOverPercent = 100;
            board ??= StoryBoard3D.TryCreate(parameters);
            if (board != null)
            {
                // The dice hero rolls a little longer than the knight leapt (HorseGame uses the same 400 ms).
                parameters.JumpDurationMs = 400;
                board.EnemyEvent -= ShowEnemyEvent;
                board.EnemyEvent += ShowEnemyEvent;
            }
            ApplyLayout(board != null);
            int seed = unchecked(state.Seed + state.TotalRunsRecorded);
            session = finalRun ? new GameSession(seed, finalMemory, parameters) : new GameSession(seed, parameters: parameters);
            session.OnGameOver += Complete;
            if (leave) leave.gameObject.SetActive(!finalRun);
            board?.Attach(session, seed, withEnemies: true);
            SessionStarted?.Invoke(session);
            session.Start();
            board?.Started();
            Refresh();
        }

        void Update()
        {
            if (session == null || !canvas || !canvas.gameObject.activeSelf) return;
            if (session.IsRunning && endRequested)
            {
                // Let the last jump land and the glass separate before the story resumes.
                if (board == null || (!board.IsJumping && (!board.Eye || board.Eye.FinishedBreaking))) session.Quit();
                else if (session.IsJumping) session.Tick(Time.unscaledDeltaTime);
            }
            else if (session.IsRunning)
            {
                ReadKeyboard();
                // In 3D the tape waits for the first move, like the main game: time to look at the board first.
                if (board == null || session.InputLog.Count > 0) session.Tick(Time.unscaledDeltaTime);
            }
            board?.Tick(Time.unscaledDeltaTime);
            if (session == null) return;
            Refresh();
            // A finite story expedition; failure also continues the narrative.
            if (!finalRun && session.IsRunning && session.Horse.Row >= GoalRow) session.Quit();
        }

        void ReadKeyboard()
        {
            var keys = Keyboard.current;
            if (keys == null) return;
            if (keys.aKey.wasPressedThisFrame || keys.leftArrowKey.wasPressedThisFrame) Move(JumpDir.WideLeft);
            else if (keys.wKey.wasPressedThisFrame || keys.upArrowKey.wasPressedThisFrame) Move(JumpDir.LongLeft);
            else if (keys.sKey.wasPressedThisFrame || keys.downArrowKey.wasPressedThisFrame) Move(JumpDir.LongRight);
            else if (keys.dKey.wasPressedThisFrame || keys.rightArrowKey.wasPressedThisFrame) Move(JumpDir.WideRight);
        }

        void Complete(RunSummary summary)
        {
            session.OnGameOver -= Complete;
            board?.Detach();
            canvas.gameObject.SetActive(false);
            Finished?.Invoke(summary);
        }

        void Move(JumpDir dir)
        {
            if (session == null || !session.IsRunning || endRequested) return;
            bool legal = false;
            foreach (var move in session.GetLegalMoves()) legal |= move.Dir == dir;
            if (!legal) return;
            if (board != null && !board.TryBeginJump()) return;
            if (session.IsRunning) session.TryMove(dir);
            Refresh();
        }

        /// <summary>
        /// Закончить забег (например, линза Глаза разбита). По умолчанию — на следующем кадре, когда прыжок
        /// приземлился; immediate — сразу (проверки в редакторе). Итог придёт через <see cref="Finished"/>.
        /// </summary>
        public void EndRun(bool immediate = false)
        {
            if (session == null || !session.IsRunning) return;
            if (immediate) session.Quit();
            else endRequested = true;
        }

        internal void Hide()
        {
            if (session != null)
            {
                session.OnGameOver -= Complete;
                board?.Detach();
                session = null;
            }
            if (canvas != null) canvas.gameObject.SetActive(false);
        }

        public bool IsFinalRun => finalRun;
        public bool IsEndRequested => endRequested;
        /// <summary>Текущий забег (для EyeDirector и проверок); null до первого Open.</summary>
        public GameSession Session => session;

        internal GambitEyeView EyeFor(GameSession run) => session == run ? board?.Eye : null;

        internal bool IsOpen => session != null && session.IsRunning && canvas && canvas.gameObject.activeSelf;

        /// <summary>Capture tooling: play the pick-th legal move (wraps), as if a key was pressed.</summary>
        internal void CaptureMove(int pick)
        {
            if (session == null || !session.IsRunning) return;
            var legal = session.GetLegalMoves();
            if (legal.Count == 0) return;
            Move(legal[((pick % legal.Count) + legal.Count) % legal.Count].Dir);
        }

        internal void CaptureQuit() => session?.Quit();

        void ShowEnemyEvent(string message)
        {
            if (!enemyLine) return;
            enemyLine.text = message;
            enemyLineTime = 2.4f;
        }

        void Refresh()
        {
            if (session == null) return;
            // One short line; the how-to only until the first jump.
            status.text = ShortChapter() + ", " + (finalRun ? "ряд " + session.Horse.Row : "ряд " + session.Horse.Row + " из " + GoalRow) + ", энергия " + session.Energy +
                (session.InputLog.Count == 0 ? "\n" + OpeningHint() : "");
            prediction.text = session.OpenPrediction.HasValue
                ? "Алгоритм ждёт " + Direction(session.OpenPrediction.Value) + ". Сломайте прогноз"
                : "Алгоритм уверен на " + session.MimicConfidencePercent + "%";
            if (confidenceFill)
            {
                // The Algorithm's certainty as a bar of heated metal: gold when unsure, red when it has read you.
                float p = Mathf.Clamp01(session.MimicConfidencePercent / 100f);
                confidenceFill.anchorMax = new Vector2(Mathf.Max(.02f, p), 1f);
                confidenceFillImage.color = Color.Lerp(StoryUiStyle.PrimaryAccent, StoryUiStyle.DangerAccent, p);
                prediction.color = session.OpenPrediction.HasValue ? StoryUiStyle.DangerAccent : StoryUiStyle.PrimaryAccent;
            }
            enemyLineTime = Mathf.Max(0f, enemyLineTime - Time.unscaledDeltaTime);
            if (enemyLineTime <= 0f) enemyLine.text = board != null ? board.EnemyStatus : "";
            enemyLine.color = enemyLineTime > 0f ? StoryUiStyle.DangerAccent : StoryUiStyle.AmberAccent;
            if (board == null)
            {
                for (int r = 0; r < 8; r++)
                for (int c = 0; c < 5; c++)
                {
                    int row = session.Horse.Row + r;
                    cells[r, c].text = r == 0 && c == session.Horse.Col ? "D20" : session.GetRow(row).HasMark(c) ? "◆" : "·";
                    cells[r, c].color = r == 0 && c == session.Horse.Col ? StoryUiStyle.MintAccent : StoryUiStyle.PrimaryAccent;
                }
            }
            var legalMoves = session.GetLegalMoves();
            for (int i = 0; i < moves.Length; i++)
            {
                bool legal = false;
                foreach (var move in legalMoves) if ((int)move.Dir == i) legal = true;
                moves[i].interactable = legal && (board == null || !board.IsJumping);
            }
        }

        /// <summary>"Глава I" out of "Глава I · Галерея предсказаний".</summary>
        string ShortChapter()
        {
            int dot = chapterName.IndexOf(" · ", System.StringComparison.Ordinal);
            if (dot < 0) dot = chapterName.IndexOf(" • ", System.StringComparison.Ordinal);
            return dot > 0 ? chapterName.Substring(0, dot) : chapterName;
        }

        string OpeningHint() => finalRun ? "Обманите Глаз пять раз, чтобы разбить линзу" : "Буквой Г — на золотые метки";

        static string Direction(JumpDir dir) => dir switch
        {
            JumpDir.WideLeft => "←2 ↑1", JumpDir.LongLeft => "←1 ↑2",
            JumpDir.LongRight => "→1 ↑2", _ => "→2 ↑1"
        };

        static string Key(JumpDir dir) => dir switch
        {
            JumpDir.WideLeft => "A", JumpDir.LongLeft => "W", JumpDir.LongRight => "S", _ => "D"
        };

        void Build()
        {
            if (canvas != null) return;
            // Gameplay HUD: no menu skin over the board
            RectTransform frameRect = MechanicsUi.Frame(transform, "StoryBoard", out canvas, plain: true);
            frame = frameRect.GetComponent<Image>();
            background = frameRect.parent.GetComponent<Image>();
            status = MechanicsUi.Label(frameRect, "", .03f, .85f, .94f, .12f, 20);
            prediction = MechanicsUi.Label(frameRect, "", .03f, .76f, .94f, .08f, 18);
            enemyLine = MechanicsUi.Label(frameRect, "", .03f, .70f, .94f, .06f, 18);
            for (int r = 0; r < 8; r++)
            for (int c = 0; c < 5; c++)
            {
                Image cell = StoryUiStyle.CreatePanel(frameRect, "Tile", (c + r) % 2 == 0 ? StoryUiStyle.ButtonBg : StoryUiStyle.CardInnerBg);
                StoryUiStyle.SetAnchors(cell.rectTransform, .25f + c * .10f, .20f + r * .064f, .345f + c * .10f, .26f + r * .064f);
                cells[r, c] = MechanicsUi.Label(cell.transform, "", 0, 0, 1, 1, 22);
                cells[r, c].alignment = TextAnchor.MiddleCenter;
            }
            for (int i = 0; i < 4; i++)
            {
                JumpDir direction = (JumpDir)i;
                moves[i] = MechanicsUi.Button(frameRect, Direction(direction), .04f + i * .235f, .08f, .215f, .10f, () => Move(direction));
            }
            leave = MechanicsUi.Button(frameRect, "Вернуться с уликами", .76f, .65f, .21f, .09f, () => session?.Quit());
        }

        /// <summary>3D: clear the dim and the card so the board shows; buttons go to the bottom corners.</summary>
        void ApplyLayout(bool threeD)
        {
            foreach (Text cell in cells) cell.transform.parent.gameObject.SetActive(!threeD);
            if (!threeD || laidOut) return;
            laidOut = true;
            background.color = Color.clear;
            background.raycastTarget = false;
            frame.color = Color.clear;
            var outline = frame.GetComponent<Outline>();
            if (outline) outline.enabled = false;
            StoryUiStyle.SetAnchors(frame.rectTransform, 0f, 0f, 1f, 1f);
            // Concept HUD: no boxes over the board, only soft shade at the top and bottom edges.
            Band(frame.transform, "Top shade", .70f, 1f, top: true);
            Band(frame.transform, "Bottom shade", 0f, .2f, top: false);
            Place(status, .02f, .89f, .6f, .985f, 20, StoryUiStyle.IvoryText);
            Place(prediction, .02f, .852f, .6f, .89f, 18, StoryUiStyle.PrimaryAccent);
            Place(enemyLine, .02f, .80f, .6f, .84f, 17, enemyLine.color);
            ConfidenceBar(frame.transform, .022f, .843f, .24f, .85f);
            // The four jumps are stone keys: the letter large, the jump small beside it.
            for (int i = 0; i < 4; i++)
            {
                JumpDir direction = (JumpDir)i;
                StoryUiStyle.SetAnchors(moves[i].GetComponent<RectTransform>(), .012f + i * .1f, .022f, .106f + i * .1f, .112f);
                var label = moves[i].GetComponentInChildren<Text>();
                Font body = label ? label.font : null;
                StoneSkin.Button(moves[i], label);
                if (!label) continue;
                label.font = body; // the arrows are not in the title font
                label.supportRichText = true;
                label.text = "<size=26><b>" + Key(direction) + "</b></size>   " + Direction(direction);
            }
            StoneSkin.Button(leave, leave.GetComponentInChildren<Text>(), chevron: true);
            StoryUiStyle.SetAnchors(leave.GetComponent<RectTransform>(), .80f, .022f, .988f, .112f);
        }

        void ConfidenceBar(Transform parent, float x0, float y0, float x1, float y1)
        {
            Image track = StoryUiStyle.CreatePanel(parent, "ConfidenceTrack", new Color(0f, 0f, 0f, .55f));
            StoryUiStyle.SetAnchors(track.rectTransform, x0, y0, x1, y1);
            confidenceFillImage = StoryUiStyle.CreatePanel(track.transform, "ConfidenceGlow", StoryUiStyle.PrimaryAccent);
            confidenceFill = confidenceFillImage.rectTransform;
            confidenceFill.anchorMin = Vector2.zero;
            confidenceFill.anchorMax = new Vector2(.02f, 1f);
            confidenceFill.offsetMin = confidenceFill.offsetMax = Vector2.zero;
        }

        static Sprite shade;

        /// <summary>A vertical fade from deep shadow to clear, drawn behind the HUD text.</summary>
        static void Band(Transform parent, string name, float y0, float y1, bool top)
        {
            if (!shade)
            {
                var tex = new Texture2D(1, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "HUD shade" };
                for (int y = 0; y < 64; y++)
                {
                    float t = y / 63f;
                    tex.SetPixel(0, y, new Color(.01f, .012f, .018f, .9f * t * t * (3f - 2f * t)));
                }
                tex.Apply();
                shade = Sprite.Create(tex, new Rect(0, 0, 1, 64), new Vector2(.5f, .5f), 100f);
            }
            Image band = StoryUiStyle.CreatePanel(parent, name, Color.white);
            band.sprite = shade;
            StoryUiStyle.SetAnchors(band.rectTransform, 0f, y0, 1f, y1);
            band.rectTransform.localScale = new Vector3(1f, top ? 1f : -1f, 1f);
            band.transform.SetAsFirstSibling();
        }

        static void Place(Text label, float x0, float y0, float x1, float y1, int size, Color color)
        {
            StoryUiStyle.SetAnchors(label.rectTransform, x0, y0, x1, y1);
            label.fontSize = size;
            label.color = color;
            var shadow = label.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, .85f);
            shadow.effectDistance = new Vector2(1.5f, -1.5f);
        }

        void OnDestroy() => board?.Dispose();
    }
}
