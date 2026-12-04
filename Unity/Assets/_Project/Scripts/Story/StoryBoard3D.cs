using System;
using Horse.Core;
using Horse.Gameplay.Descent;
using Horse.Gameplay.Enemies;
using Horse.Gameplay.Story.Eye;
using UnityEngine;

namespace Horse.Gameplay.Story
{
    /// <summary>
    /// The 3D board of a story run: the existing RibbonView (Blender tiles, marks, the captain's dice hero),
    /// the existing EnemyDirector (Pack A and Pack B), inside the descent shaft. Rules stay in GameSession;
    /// this class only listens to it and draws, so the run is the same deterministic run as before.
    /// </summary>
    internal sealed class StoryBoard3D : IDisposable
    {
        readonly DescentStage stage;
        readonly RibbonView ribbon;
        readonly EnemyDirector enemies;
        readonly ThemeData theme;
        readonly JuiceSettings juice;
        readonly GameParams rules;
        readonly BoardTorches torches;
        readonly StoryWalls walls;
        public GambitEyeView Eye { get; }
        GameSession session;
        MoveResult flight;
        int runSeed;
        bool jumping, landBouncing;
        float jumpProgress, landElapsed, scroll;

        public event Action<string> EnemyEvent;
        public string EnemyStatus => enemies.Status;
        public bool IsJumping => jumping;

        StoryBoard3D(DescentStage stage, ThemeData theme, ThemeData defaults, GameParams rules)
        {
            this.stage = stage;
            this.theme = theme;
            this.rules = rules;
            juice = theme.juice != null && theme.juice.jumpArcHeight > .01f ? theme.juice : JuiceSettings.CreateDefault();
            ribbon = new RibbonView(stage.BoardRoot, theme, defaults, rules.Columns);
            enemies = new EnemyDirector(stage.BoardRoot, message => EnemyEvent?.Invoke(message));
            EnemyMotion.Impact += EnemyImpact;
            DescentKit kit = DescentKit.Load();
            if (kit && kit.HasBoardMaterials)
                ribbon.ApplyStoryMasonry(kit.floorBasalt, kit.wallBasalt, kit.lavaCrackBed);
            walls = new StoryWalls(stage.BoardRoot, rules.Columns, kit);
            torches = new BoardTorches(stage.BoardRoot);
            Eye = GambitEyeView.Create(stage.BoardRoot, stage.View, ribbon.LandingPoint);
        }

        /// <summary>
        /// Story-only Dungeon colours for the hero effects, move marks and flames.
        /// The masonry uses the Lit materials in DescentKit.
        /// </summary>
        internal static ThemeData StoryTheme(ThemeData dungeon)
        {
            ThemeData nord = UnityEngine.Object.Instantiate(dungeon);
            nord.name = "Dungeon (story board)";
            nord.stoneColor = NordPalette.Step(NordPalette.WindhelmStone, .82f);
            nord.stoneDarkColor = NordPalette.Step(NordPalette.MorthalSoot, .4f);
            nord.dark = NordPalette.Step(NordPalette.DawnstarNight, .8f);
            nord.lightTile = NordPalette.Step(NordPalette.WindhelmStone, .95f);
            nord.background = NordPalette.Step(NordPalette.DawnstarNight, .2f);
            nord.fogColor = NordPalette.Step(NordPalette.DawnstarNight, .26f);
            nord.fogMimicColor = NordPalette.Step(NordPalette.SolitudeBlood, .4f);
            nord.ivory = NordPalette.WinterholdSnow;
            nord.mint = new Color32(255, 216, 171, 255);
            nord.amber = new Color32(255, 181, 102, 255);
            nord.danger = NordPalette.Danger;
            nord.bluffGlow = NordPalette.WinterholdIce;
            nord.eyeColor = NordPalette.Fire;
            nord.woodColor = NordPalette.MarkarthLeather;
            nord.metalColor = NordPalette.Step(NordPalette.WindhelmStone, .8f);
            nord.clothColor = NordPalette.SolitudeChar;
            nord.trimColor = NordPalette.MarkarthBronze;
            nord.glowColor = NordPalette.Step(NordPalette.Fire, .35f); // column slits: dim embers, not light
            nord.waxColor = NordPalette.DawnstarAsh;
            nord.flameColor = NordPalette.Fire;
            nord.flameCoreColor = NordPalette.FireCore;
            nord.candleFlameColor = NordPalette.Fire;
            nord.torchWarmGlow = NordPalette.Fire;
            nord.torchCoolGlow = NordPalette.Fire;
            return nord;
        }

        // An enemy strike connected: the camera takes the blow (the enemies already hold a 70 ms hit-stop).
        void EnemyImpact(float amplitude)
        {
            stage.Shake(Mathf.Min(amplitude * juice.biteShakeAmplitude / .19f, .2f), juice.biteShakeDuration * .6f);
            stage.Punch(amplitude * 4f);
        }

        /// <summary>Null when the descent stage or the Dungeon theme is missing: the caller keeps the text board.</summary>
        public static StoryBoard3D TryCreate(GameParams rules)
        {
            DescentStage stage = DescentStage.Active;
            ThemeData dungeon = Resources.Load<ThemeData>("Dungeon");
            ThemeData dream = Resources.Load<ThemeData>("Dream");
            if (!stage || !dungeon) return null;
            try
            {
                return new StoryBoard3D(stage, StoryTheme(dungeon), dream ? dream : dungeon, rules);
            }
            catch (Exception error)
            {
                Debug.LogError("Story board could not be built, using the text board: " + error);
                return null;
            }
        }

        /// <summary>Subscribe before session.Start(): rows are spawned during Start.</summary>
        public void Attach(GameSession run, int seed, bool withEnemies)
        {
            session = run;
            runSeed = seed;
            ribbon.SetVisible(true);
            ribbon.SetKnightVisible(true);
            ribbon.ResetRows(seed);
            ribbon.Pose(rules.Columns / 2, 0, 0, 0, 0);
            enemies.Begin(seed, withEnemies, () => run.Energy, cost => run.SpendEnergy(cost));
            run.OnRowSpawned += RowSpawned;
            run.OnWindowStarted += WindowStarted;
            run.OnMoved += Moved;
            jumping = landBouncing = false;
            stage.SetBoardMode(true);
            if (Eye)
            {
                stage.SetWorldEye(true);
                Eye.Begin();
            }
        }

        /// <summary>Call right after session.Start().</summary>
        public void Started()
        {
            scroll = Mathf.Max(session.Horse.Row, session.TapePosition + rules.StartLead);
            ribbon.Pose(session.Horse.Col, session.Horse.Row, 0, 0, scroll);
            ribbon.UpdateMarkVisibility(session.Horse, snapReveal: true);
            ribbon.SetStartPulse(true);
            torches.Tick(ribbon.ActorWorldPosition);
        }

        public void Detach()
        {
            if (session != null)
            {
                session.OnRowSpawned -= RowSpawned;
                session.OnWindowStarted -= WindowStarted;
                session.OnMoved -= Moved;
            }
            session = null;
            enemies.Clear();
            torches.Clear();
            ribbon.SetVisible(false);
            stage.SetBoardMode(false);
            if (Eye)
            {
                Eye.End();
                stage.SetWorldEye(false);
            }
            stage.Backdrop.LookAt(null);
        }

        void RowSpawned(RowData row)
        {
            ribbon.SpawnRow(row);
            enemies.RowSpawned(row);
        }

        void WindowStarted(WindowInfo window)
        {
            // A new window means the last jump has landed: the enemies take their turn first.
            enemies.NextTurn(session.Horse, session.SweepRow, theme);
            if (!session.IsRunning) return;
            ribbon.SetMimicPhase(window.Phase == WavePhase.Mimic);
            ribbon.ShowMoves(session.GetLegalMoves(), window.IsFork, window.IsOpenPrediction ? window.OpenPrediction : null);
            ribbon.UpdateMarkVisibility(session.Horse, snapReveal: session.InputLog.Count == 0);
        }

        /// <summary>The enemies may hold the hero (glue, grab): ask them before GameSession.TryMove.</summary>
        public bool TryBeginJump() => !jumping && enemies.TryBeginJump();

        void Moved(MoveResult result)
        {
            if (!result.Landed) return;
            ribbon.SetStartPulse(false);
            flight = result;
            jumpProgress = 0f;
            jumping = true;
            landBouncing = false;
            ribbon.ShowMoves(session.GetLegalMoves(), false);
            ribbon.SetKnightHeading(result.From, result.To);
            ribbon.ShowJumpTrajectory(result.From, result.To);
        }

        public void Tick(float dt)
        {
            if (session == null) return;
            if (EnemyMotion.Frozen) dt = 0f; // hit-stop: the whole board holds the frame
            if (jumping)
            {
                jumpProgress = session.IsJumping ? session.JumpProgress : Mathf.Min(1f, jumpProgress + dt / Mathf.Max(.05f, rules.JumpDurationMs / 1000f));
                AnimateJump();
            }
            else
            {
                if (session.IsRunning && session.InputLog.Count > 0)
                    scroll = Mathf.Max(session.Horse.Row, session.TapePosition + rules.StartLead);
                ribbon.SweepBefore(Mathf.Max(session.SweepRow, session.Horse.Row - 1));
                float squash = 0f, hop = 0f;
                if (landBouncing)
                {
                    landElapsed += dt;
                    float t = Mathf.Clamp01(landElapsed / Mathf.Max(.04f, juice.landBounceDuration));
                    if (t >= 1f) landBouncing = false;
                    else if (t < .34f) squash = juice.landSquashDepth * Mathf.Sin(Mathf.PI * t / .34f);
                    else
                    {
                        float r = (t - .34f) / .66f, wave = Mathf.Sin(Mathf.PI * r);
                        squash = -juice.landReboundStretch * wave * (1f - r * .45f);
                        hop = juice.landReboundHop * wave;
                    }
                }
                ribbon.Pose(session.Horse.Col, session.Horse.Row, hop, squash, scroll);
            }
            ribbon.AnimateVisuals(dt);
            enemies.Tick(dt, ribbon.BoardOrigin);
            torches.Tick(ribbon.ActorWorldPosition);
        }

        void AnimateJump()
        {
            float seconds = Mathf.Max(.05f, rules.JumpDurationMs / 1000f);
            float crouch = Mathf.Clamp(juice.crouchDuration / seconds, .08f, .42f);
            float column, row, height, squash, tilt;
            if (jumpProgress < crouch)
            {
                float wave = Mathf.Sin(Mathf.PI * jumpProgress / crouch);
                column = flight.From.Col;
                row = flight.From.Row;
                height = 0f;
                squash = juice.crouchSquash * wave;
                tilt = juice.crouchLeanDeg * wave;
            }
            else
            {
                float air = Mathf.InverseLerp(crouch, 1f, jumpProgress);
                float hang = Mathf.Clamp(juice.apexHangStrength, 0f, .7f);
                float u = Mathf.Clamp01(air + hang * Mathf.Sin(2f * Mathf.PI * air) / (2f * Mathf.PI));
                float arch = Mathf.Pow(Mathf.Clamp01(4f * u * (1f - u)), juice.apexPlateauPower);
                column = Mathf.Lerp(flight.From.Col, flight.To.Col, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.18f, 1f, u)));
                row = Mathf.Lerp(flight.From.Row, flight.To.Row, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, .84f, u)));
                height = juice.jumpArcHeight * arch; // RibbonView lowers the arc for a rolling die
                float envelope = Mathf.Sin(Mathf.PI * u);
                squash = -juice.airStretch * (.35f + .65f * Mathf.Abs(1f - 2f * u)) * envelope;
                tilt = Mathf.Lerp(-juice.airTiltDeg, juice.airTiltDeg, u) * envelope;
            }
            scroll = Mathf.Max(row, session.TapePosition + rules.StartLead);
            ribbon.SweepBefore(Mathf.Max(session.SweepRow, flight.From.Row - 1));
            ribbon.Pose(column, row, height, squash, scroll, tilt);
            ribbon.SetRollProgress(jumpProgress);
            ribbon.UpdateJumpTrajectoryProgress(jumpProgress);
            if (jumpProgress < 1f) return;

            jumping = false;
            landBouncing = true;
            landElapsed = 0f;
            scroll = Mathf.Max(flight.To.Row, session.TapePosition + rules.StartLead);
            ribbon.Pose(flight.To.Col, flight.To.Row, 0f, juice.landSquashDepth * .5f, scroll, 0f);
            ribbon.TriggerKnightLand();
            if (flight.Predicted)
            {
                // The Eye guessed the move: it flares, the board bites, the camera jolts.
                ribbon.TriggerMimicBite(flight.To, Vector2.zero);
                ribbon.TriggerTileImpact(flight.To, false, true, juice, theme.danger);
                stage.Shake(.22f, .28f);
                stage.Punch(.8f);
            }
            else if (flight.Hit)
            {
                Color flash = flight.Fooled ? theme.amber : theme.mint;
                ribbon.ConsumeMark(flight.To, flash);
                ribbon.TriggerTileImpact(flight.To, true, flight.Fooled, juice, flash);
                stage.Shake(flight.Fooled ? .1f : .05f, .12f);
            }
            else
            {
                ribbon.TriggerTileImpact(flight.To, false, false, juice, theme.mint);
                stage.Shake(.03f, .08f);
            }
            ribbon.UpdateMarkVisibility(flight.To, snapReveal: false);
            if (enemies.StrikeAround(flight.To))
            {
                EnemyMotion.HitStop(.06f);
                stage.Shake(.07f, .12f);
            }
        }

        public void Dispose()
        {
            EnemyMotion.Impact -= EnemyImpact;
            Detach();
            torches.Dispose();
            enemies.Dispose();
            ribbon.Dispose();
            walls.Dispose();
            if (Eye) UnityEngine.Object.Destroy(Eye.gameObject);
            UnityEngine.Object.Destroy(theme);
        }
    }
}
