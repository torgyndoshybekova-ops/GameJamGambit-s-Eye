using System;
using Horse.Core;
using UnityEngine;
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
        const int DefaultGoalRow = 65;
        public const string FinalBossLevelId = "eye-boss";
        public const int LensIntegrity = 5;
        public event Action<int> BossLensCracked;
        public event Action BossLensShattered;
        public event Action<RunSummary> Finished;
        Canvas canvas;
        Text status, prediction, enemyLine;
        Image background, frame;
        readonly Text[,] cells = new Text[8, 5];
        readonly Button[] moves = new Button[4];
        Button leave;
        Text leaveCaption;
        StoryState bossState;
        RunSummary bossVictory;
        int cracks;
        bool IsBoss => bossState != null;
        GameSession session;
        StoryBoard3D board;
        bool hints, laidOut;
        string chapterName = "ГАЛЕРЕЯ ПРЕДСКАЗАНИЙ";
        float enemyLineTime;

        /// <summary>Optional title for the next run, e.g. the chapter it belongs to.</summary>
        public void SetChapterName(string name) { if (!string.IsNullOrEmpty(name)) chapterName = name; }

        public void Open(StoryState state, string levelId = null)
        {
            Build();
            canvas.gameObject.SetActive(true);
            bossState = levelId == FinalBossLevelId ? state : null;
            bossVictory = null;
            cracks = 0;
            enemyLineTime = 0f;
            leave.gameObject.SetActive(!IsBoss);
            leaveCaption.text = "Вернуться с уликами";

            GameParams parameters = IsBoss ? BossParameters() : GameParams.CreateDefault();
            hints = IsBoss || AuctionRewards.ConsumeRunHint(state);
            parameters.MimicOpenPredictions = hints;
            board ??= StoryBoard3D.TryCreate(parameters);
            if (board != null)
            {
                parameters.JumpDurationMs = 400;
                board.EnemyEvent -= ShowEnemyEvent;
                board.EnemyEvent += ShowEnemyEvent;
            }
            ApplyLayout(board != null);
            int seed = unchecked(state.Seed + state.TotalRunsRecorded);
            session = new GameSession(seed, parameters: parameters);
            session.OnGameOver += Complete;
            if (IsBoss) session.OnMoved += DamageLens;
            board?.Attach(session, seed, withEnemies: !IsBoss);
            session.Start();
            board?.Started();
            Refresh();
        }

        internal static GameParams BossParameters()
        {
            var parameters = GameParams.CreateDefault();
            parameters.IntroCalmBlocks = 0;
            parameters.CalmBlocksMin = parameters.CalmBlocksMax = parameters.BreatherBlocks = 0;
            parameters.MimicBlocksStart = parameters.MimicBlocksMax = 2;
            parameters.MimicOpenPredictions = true;
            parameters.MercyWindowForks = 0;
            parameters.StartEnergy = 80;
            parameters.BaseWindowMs = 1700;
            return parameters;
        }

        void DamageLens(MoveResult move)
        {
            if (!move.Fooled || cracks >= LensIntegrity) return;
            cracks++;
            if (cracks == LensIntegrity) BossLensShattered?.Invoke();
            else BossLensCracked?.Invoke(cracks);
        }

        void Update()
        {
            if (session == null || !canvas || !canvas.gameObject.activeSelf) return;
            if (session.IsRunning)
            {
                ReadKeyboard();
                // In 3D the tape waits for the first move, like the main game: time to look at the board first.
                if ((!IsBoss && board == null) || session.InputLog.Count > 0) session.Tick(Time.unscaledDeltaTime);
            }
            board?.Tick(Time.unscaledDeltaTime);
            if (session == null) return;
            Refresh();
            if (!session.IsRunning) return;
            if (IsBoss)
            {
                if (cracks == LensIntegrity && (board == null || !board.IsJumping)) session.Quit();
            }
            else if (session.Horse.Row >= DefaultGoalRow) session.Quit();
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
            session.OnMoved -= DamageLens;
            board?.Detach();
            if (IsBoss)
            {
                if (cracks == LensIntegrity) bossVictory = summary;
                leaveCaption.text = bossVictory != null ? "К Алиби" : "Повторить бой";
                leave.gameObject.SetActive(true);
                return;
            }
            canvas.gameObject.SetActive(false);
            Finished?.Invoke(summary);
        }

        void LeaveOrRetry()
        {
            if (!IsBoss) { session?.Quit(); return; }
            if (bossVictory == null) { Open(bossState, FinalBossLevelId); return; }
            RunSummary summary = bossVictory;
            bossVictory = null;
            canvas.gameObject.SetActive(false);
            Finished?.Invoke(summary);
        }

        internal void Hide()
        {
            if (session != null)
            {
                session.OnMoved -= DamageLens;
                session.OnGameOver -= Complete;
                board?.Detach();
                session = null;
            }
            if (canvas != null) canvas.gameObject.SetActive(false);
        }

        void Move(JumpDir dir)
        {
            if (session == null || !session.IsRunning || (IsBoss && cracks == LensIntegrity)) return;
            bool legal = false;
            foreach (var move in session.GetLegalMoves()) legal |= move.Dir == dir;
            if (!legal) return;
            if (board != null && !board.TryBeginJump()) return;
            if (session.IsRunning) session.TryMove(dir);
            Refresh();
        }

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
            status.text = IsBoss
                ? $"ГЛАЗ ГАМБИТА  ·  Линза {LensIntegrity - cracks}/{LensIntegrity}  ·  Энергия {session.Energy}"
                : ShortChapter() + "  ·  " + session.Horse.Row + "/" + DefaultGoalRow + "  ·  энергия " + session.Energy +
                    (session.InputLog.Count == 0 ? "\nБуквой Г — на золотые метки" : "");
            prediction.text = session.OpenPrediction.HasValue
                ? "Алгоритм ждёт " + Direction(session.OpenPrediction.Value) + " — сломайте прогноз"
                : "Алгоритм · " + session.MimicConfidencePercent + "%";
            enemyLineTime = Mathf.Max(0f, enemyLineTime - Time.unscaledDeltaTime);
            if (IsBoss && !session.IsRunning)
            {
                prediction.text = bossVictory != null ? "Линза разбита. Настало время Алиби." : "Линза выдержала. Начните бой снова.";
                enemyLine.text = "";
            }
            else if (IsBoss)
                enemyLine.text = "Выберите другую метку, чтобы повредить линзу.";
            else if (enemyLineTime <= 0f)
                enemyLine.text = board != null ? board.EnemyStatus : "";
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
                moves[i].interactable = legal && (board == null || !board.IsJumping) && (!IsBoss || cracks < LensIntegrity);
            }
        }

        /// <summary>"Глава I" out of "Глава I · Галерея предсказаний".</summary>
        string ShortChapter()
        {
            int dot = chapterName.IndexOf(" · ", System.StringComparison.Ordinal);
            if (dot < 0) dot = chapterName.IndexOf(" • ", System.StringComparison.Ordinal);
            return dot > 0 ? chapterName.Substring(0, dot) : chapterName;
        }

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
            RectTransform frameRect = MechanicsUi.Frame(transform, "StoryBoard", out canvas);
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
            leave = MechanicsUi.Button(frameRect, "Вернуться с уликами", .76f, .65f, .21f, .09f, LeaveOrRetry);
            leaveCaption = leave.GetComponentInChildren<Text>();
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
            Place(status, .02f, .885f, .6f, .985f, 20, StoryUiStyle.IvoryText);
            Place(prediction, .02f, .845f, .6f, .885f, 18, StoryUiStyle.MintAccent);
            Place(enemyLine, .02f, .805f, .6f, .845f, 17, enemyLine.color);
            for (int i = 0; i < 4; i++)
            {
                JumpDir direction = (JumpDir)i;
                StoryUiStyle.SetAnchors(moves[i].GetComponent<RectTransform>(), .015f + i * .095f, .025f, .1f + i * .095f, .105f);
                var label = moves[i].GetComponentInChildren<Text>();
                if (label) label.text = Key(direction) + "  " + Direction(direction);
            }
            StoryUiStyle.SetAnchors(leave.GetComponent<RectTransform>(), .82f, .025f, .985f, .105f);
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
