using System;
using System.Collections;
using System.IO;
using Horse.Core;
using Horse.Gameplay.Descent;
using Horse.Gameplay.Enemies;
using UnityEngine;
using UnityEngine.UI;

namespace Horse.Gameplay.Story
{
    /// <summary>
    /// Automatic captures of the story campaign for screenshots and the trailer. Inactive without its argument.
    ///   GambitsEye.exe --gambit-shots=DIR     stills of the intro, the run and every chapter of the descent
    ///   GambitsEye.exe --gambit-video=DIR     30 fps frame sequence of the same tour (ffmpeg makes the MP4)
    ///   add --gambit-bestiary                 instead: 7 dice heroes against 7 enemies, attacks, a step, hurt, deaths
    ///                                         (also writes layout.txt with label positions for the poster)
    ///   add --gambit-trailer                  instead: the 60–90 s trailer take with captions for the four secret words
    ///   add --gambit-ffmpeg=PATH              with --gambit-video: pipe frames straight into ffmpeg (DIR/trailer_raw.mp4)
    /// Add --fresh-campaign to start from an empty save (deletes gambit-campaign.json of this build only).
    /// </summary>
    public sealed class GambitCapture : MonoBehaviour
    {
        const int Fps = 30;
        string outDir;
        bool video, bestiary, trailer, dialog;
        string ffmpeg;
        System.Diagnostics.Process encoder;
        Stream encoderInput;
        byte[] raw;
        int encoderWidth, encoderHeight;
        Action<float> ticker; // per-frame work of the bestiary (enemy turns are ticked by hand there)
        int frame;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            string shots = Arg("--gambit-shots="), frames = Arg("--gambit-video=");
            if (shots == null && frames == null) return;
            if (Arg("--fresh-campaign") != null)
            {
                string save = Path.Combine(GambitDataPath.Root, "gambit-campaign.json");
                if (File.Exists(save)) File.Delete(save);
            }
            var go = new GameObject("GambitCapture");
            DontDestroyOnLoad(go);
            var capture = go.AddComponent<GambitCapture>();
            capture.outDir = frames ?? shots;
            capture.video = frames != null;
            capture.bestiary = Arg("--gambit-bestiary") != null;
            capture.trailer = Arg("--gambit-trailer") != null;
            capture.dialog = Arg("--gambit-dialog") != null;
            capture.ffmpeg = Arg("--gambit-ffmpeg=");
        }

        static string Arg(string prefix)
        {
            foreach (string arg in Environment.GetCommandLineArgs())
                if (arg.StartsWith(prefix, StringComparison.Ordinal)) return arg.Substring(prefix.Length);
            return null;
        }

        IEnumerator Start()
        {
            Directory.CreateDirectory(outDir);
            Screen.SetResolution(1920, 1080, FullScreenMode.Windowed);
            Application.runInBackground = true;
            // A take is scripted: stray keys or clicks on the window (skip intro, WASD) must not change it.
            foreach (UnityEngine.InputSystem.InputDevice device in UnityEngine.InputSystem.InputSystem.devices.ToArray())
                UnityEngine.InputSystem.InputSystem.DisableDevice(device);
            if (video)
            {
                Time.captureFramerate = Fps;
                // The intro, camera and run tick on unscaled time: hold the real frame rate at the capture rate too.
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = Fps;
                Directory.CreateDirectory(Path.Combine(outDir, "frames"));
            }
            yield return null;
            var entry = FindFirstObjectByType<CampaignDirector>();
            while (!entry) { yield return null; entry = FindFirstObjectByType<CampaignDirector>(); }
            if (video && !string.IsNullOrEmpty(ffmpeg)) StartEncoder(Path.Combine(outDir, "trailer_raw.mp4"));
            if (dialog)
            {
                yield return Dialog(entry);
                Debug.Log("[GambitCapture] done: " + outDir);
                Application.Quit(0);
                yield break;
            }
            if (bestiary || trailer)
            {
                yield return trailer ? Trailer(entry) : Bestiary(entry);
                FinishEncoder();
                Debug.Log("[GambitCapture] done: " + outDir + " frames " + frame);
                Application.Quit(0);
                yield break;
            }

            // Intro.
            yield return Hold(1.4f, "01_intro_eye");
            yield return Without("Shaft L3", "01p_without_back_wall");
            yield return Hold(3.2f, "02_intro_fall");
            yield return Hold(3.3f, "03_intro_title");
            yield return Hold(3.6f, "04_intro_inscription");
            while (FindFirstObjectByType<GambitIntro>()) yield return Tick();
            // The start menu and the pause card (timeScale 0 there, so frames, not seconds).
            var menu = FindFirstObjectByType<StoryStartScreen>();
            if (menu)
            {
                menu.Show();
                yield return Hold(1.2f, "04m_start_menu");
                menu.Hide();
                menu.Pause();
                for (int i = 0; i < 40; i++) yield return null;
                yield return new WaitForEndOfFrame();
                File.WriteAllBytes(Path.Combine(outDir, "04p_pause.tga"), Grab());
                menu.Resume();
            }
            yield return Hold(1.6f, "05_captain_select");

            // The first run: Gallery of predictions, falling there from the prologue.
            entry.CaptureRun(HeroClass.Wizard);
            yield return Hold(1.1f, "06_descent_fall");
            yield return Hold(2.6f, "07_run_board");
            StoryRunScreen run = entry.RunScreen;
            for (int move = 0; move < 18 && run && run.IsOpen; move++)
            {
                run.CaptureMove(move * 7 + move / 3);
                yield return Hold(.62f, move == 4 ? "08_run_jump" : move == 11 ? "09_run_enemies" : null);
            }
            yield return Hold(.8f, "10_run_later");

            // Every chapter of the descent, looking down the shaft at the Eye.
            DescentStage stage = entry.Descent;
            if (run && run.IsOpen) run.CaptureQuit();
            yield return Hold(1.2f, "10b_algorithm_dossier");
            yield return MechanicsShots(entry);
            if (stage)
            {
                foreach (Canvas canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                    if (canvas.name != "Depth meter") canvas.enabled = false;
                stage.SetBoardMode(false, instant: true);
                for (int c = 0; c < DescentDepth.Count; c++)
                {
                    stage.Backdrop.SetChapter((DescentChapter)c, animate: c > 0);
                    yield return Hold(c > 0 ? 2.9f : .8f, null);
                    stage.Backdrop.Predict();
                    yield return Hold(.35f, $"{11 + c:00}_chapter_{(DescentChapter)c}");
                }
                yield return Endings(entry);
                yield return HeartCutscene(entry);
            }
            Debug.Log("[GambitCapture] done: " + outDir);
            Application.Quit(0);
        }

        // ---- Story windows: a choice with its consequences, then a D20 roll with numbered faces

        IEnumerator Dialog(CampaignDirector entry)
        {
            while (FindFirstObjectByType<GambitIntro>()) yield return Tick();
            entry.CaptureOpen(HeroClass.Wizard, "chapter4", "chapter4.save");
            yield return Hold(1.2f, "d00a_line_typing");
            yield return Hold(3.5f, "d00b_line");
            entry.CaptureOpen(HeroClass.Wizard, "chapter4", "chapter4.archive");
            yield return Hold(4.5f, "d01_choices");
            entry.CaptureOpen(HeroClass.Wizard, "chapter2", "chapter2.closed");
            yield return Hold(5f, "d01b_three_choices");
            entry.CaptureOpen(HeroClass.Wizard, "prologue", "prologue.gate");
            yield return Hold(5f, "d01c_prologue_gate");
            entry.CaptureOpen(HeroClass.Wizard, "chapter5", "chapter5.rings");
            yield return Hold(5f, "d02_roll_choices");
            var screen = FindFirstObjectByType<StoryNodeScreen>();
            screen.SelectChoiceById("roll");
            yield return Hold(.5f, "d03_roll_spin");
            yield return Hold(2.2f, "d04_roll_settled");
            yield return Hold(1.5f, "d05_roll_breathing");
            screen.SkipRollAndContinue();
            screen.Hide();
            var select = FindFirstObjectByType<HeroSelectScreen>();
            if (select)
            {
                select.Show(entry.State, HeroClass.Fighter);
                yield return Hold(1.2f, "d06_captain_a");
                select.SelectHero(HeroClass.Wizard);
                yield return Hold(.25f, "d07_captain_hop");
                yield return Hold(.9f, "d08_captain_b");
                select.Hide();
            }
        }

        // ---- The four endings, played on the Eye: two victories, two defeats

        IEnumerator Endings(CampaignDirector entry)
        {
            EndingSlidesScreen view = entry.EndingView;
            if (!view) yield break;
            // The ending view sits on the director with every other story screen: wake only its own canvas.
            foreach (Canvas canvas in view.GetComponentsInChildren<Canvas>(true))
                canvas.enabled = canvas.name == "EndingSlidesCanvas" || canvas.transform.parent?.name == "EndingSlidesCanvas";
            var endings = new (StoryEnding ending, string title)[]
            {
                (StoryEnding.Witness, "Свидетель"), (StoryEnding.FreeFall, "Свободное падение"),
                (StoryEnding.SeventhTurn, "Седьмой виток"), (StoryEnding.PerfectRoll, "Идеальный бросок"),
            };
            for (int i = 0; i < endings.Length; i++)
            {
                EndingEvaluation evaluation = EndingResolver.Resolve(entry.State, EndingChoice.SealAgain);
                // A capture only: force the ending to show each one (the setters are internal to Horse.Core).
                typeof(EndingEvaluation).GetProperty(nameof(EndingEvaluation.Ending)).SetValue(evaluation, endings[i].ending);
                typeof(EndingEvaluation).GetProperty(nameof(EndingEvaluation.TitleRu)).SetValue(evaluation, endings[i].title);
                view.Show(evaluation);
                yield return Hold(2f, $"{18 + i:00}_ending_{endings[i].ending}_a");
                yield return Hold(3f, $"{18 + i:00}_ending_{endings[i].ending}_b");
                yield return Hold(2.5f, $"{18 + i:00}_ending_{endings[i].ending}_c");
                yield return Hold(2.5f, $"{18 + i:00}_ending_{endings[i].ending}_d");
                yield return Hold(2.5f, $"{18 + i:00}_ending_{endings[i].ending}_e");
                view.Hide();
                yield return Hold(.3f, null);
            }
        }

        // Hides the shaft pieces whose name starts with the prefix for one still, to see what each one draws.
        IEnumerator Without(string prefix, string shot)
        {
            var hidden = new System.Collections.Generic.List<Renderer>();
            foreach (MeshRenderer renderer in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                if (renderer.enabled && renderer.name.StartsWith(prefix, StringComparison.Ordinal)) { renderer.enabled = false; hidden.Add(renderer); }
            yield return Hold(.05f, shot);
            foreach (Renderer renderer in hidden) if (renderer) renderer.enabled = true;
        }

        // ---- The Heart cutscene, played the way the campaign plays it before chapter V

        IEnumerator HeartCutscene(CampaignDirector entry)
        {
            var play = typeof(CampaignDirector).GetMethod("PlayCutsceneOrContinue",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (play == null) yield break;
            bool over = false;
            play.Invoke(entry, new object[] { Horse.Gameplay.Gambit.GambitCutscene.Chapter.Heart, (Action)(() => over = true) });
            Horse.Gameplay.Gambit.GambitCutscene cutscene = null;
            for (float wait = 0f; !cutscene && wait < 10f; wait += Time.unscaledDeltaTime)
            {
                yield return Tick();
                cutscene = FindFirstObjectByType<Horse.Gameplay.Gambit.GambitCutscene>();
            }
            if (!cutscene) yield break;
            float[] at = { .6f, 3.5f, 8.2f, 11f, 15f, 20f, 24f, 27f, 28.6f };
            for (int i = 0; i < at.Length; i++)
            {
                cutscene.CaptureSeek(at[i]);
                yield return Hold(.25f, $"22_heart_{i}_{at[i]:0.0}s".Replace(',', '.'));
            }
            cutscene.Skip();
            for (float wait = 0f; !over && wait < 5f; wait += Time.unscaledDeltaTime) yield return Tick();
        }

        // ---- Bestiary: seven heroes against seven enemies -------------------------------------------------

        static readonly EnemyType[] Seven =
        {
            EnemyType.Boggle, EnemyType.Quickling, EnemyType.Magmin, EnemyType.Mimic,
            EnemyType.Darkling, EnemyType.Gargoyle, EnemyType.WillOWisp
        };

        IEnumerator Bestiary(CampaignDirector entry, bool trailer = false)
        {
            while (FindFirstObjectByType<GambitIntro>()) yield return Tick();
            yield return Tick();
            DescentStage stage = entry.Descent;
            var hidden = new System.Collections.Generic.List<Canvas>();
            foreach (Canvas canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                if (canvas.enabled && (captions == null || canvas != captions.canvas))
                {
                    canvas.enabled = false;
                    hidden.Add(canvas);
                }
            stage.Backdrop.SetChapter(DescentChapter.Gallery, animate: false);
            stage.SetBoardMode(true, instant: true);
            stage.SetBoardFraming(new Vector3(0f, .3f, .1f), 7.9f, 38f, 40f);

            ThemeData dungeon = Resources.Load<ThemeData>("Dungeon");
            ThemeData dream = Resources.Load<ThemeData>("Dream");
            const int columns = 7, enemyRow = 2;
            ThemeData theme = StoryBoard3D.StoryTheme(dungeon);
            var ribbon = new RibbonView(stage.BoardRoot, theme, dream ? dream : dungeon, columns);
            DescentKit kit = DescentKit.Load();
            if (kit && kit.HasBoardMaterials)
                ribbon.ApplyStoryMasonry(kit.floorBasalt, kit.wallBasalt, kit.lavaCrackBed);
            var walls = new StoryWalls(stage.BoardRoot, columns, kit);
            var torches = new BoardTorches(stage.BoardRoot);
            ribbon.SetVisible(true);
            ribbon.ResetRows(7);
            for (int row = -2; row < 16; row++) ribbon.SpawnRow(new RowData(row, 0, WavePhase.Calm, 0, 0, columns));
            ribbon.Pose(3, 0, 0f, 0f, 1f);
            ribbon.SetKnightVisible(false);
            var board = new GameObject("Bestiary board").transform;
            board.SetParent(stage.BoardRoot, false);
            board.position = ribbon.BoardOrigin;

            // Heroes on the near row: dice a little larger than a Smazen, smaller than the Gargoyle.
            var catalog = Resources.Load<DiceHeroCatalog>("DiceHeroes");
            var heroes = new Transform[columns];
            int h = 0;
            foreach (HeroDefinition hero in HeroCatalog.All)
            {
                var item = catalog ? catalog.Find(hero.Id) : null;
                if (item == null || !item.model) { h++; continue; }
                Transform die = Instantiate(item.model, board, false).transform;
                var animator = die.GetComponent<Animator>();
                if (animator) animator.enabled = false;
                die.localRotation = Quaternion.identity;
                die.localPosition = new Vector3(h, 0f, 0f);
                Fit(die, .5f);
                heroes[h++] = die;
            }

            var units = new IEnemyUnit[columns];
            for (int c = 0; c < columns; c++)
            {
                bool packA = c < 4;
                GameObject prefab = Resources.Load<GameObject>((packA ? "PackA/" : "PackB/") + Seven[c]);
                var unit = Instantiate(prefab, board, false).GetComponent<IEnemyUnit>();
                unit.Initialize(new Cell(c, enemyRow), dungeon);
                units[c] = unit;
            }
            yield return Tick();
            yield return Tick();
            if (!trailer) WriteLayout(stage.View, board, heroes, units);
            ticker = dt =>
            {
                ribbon.AnimateVisuals(dt);
                torches.Tick(board.position + new Vector3(3f, 0f, 1.5f));
                foreach (IEnemyUnit unit in units) unit.TickVisuals(dt);
            };
            EnemyMotion Body(int c) => ((Component)units[c]).GetComponent<EnemyMotion>();
            Cell Front(int c) => new(c, enemyRow - 1);
            Cell Hero(int c) => new(c, 0);
            float pace = trailer ? .75f : 1f;
            if (trailer) Caption("7 ГЕРОЕВ ПРОТИВ 7 ВРАГОВ", "Смазень · Скокрень · Магмин · Мимик · Тенегран · Горгулья · Блуждающий огонёк", 4.2f);

            yield return Hold(1.8f * pace, "b01_bestiary_idle");

            // Each enemy shows its signature move, left to right.
            for (int c = 0; c < columns; c++)
            {
                IEnemyUnit unit = units[c];
                EnemyMotion body = Body(c);
                switch (Seven[c])
                {
                    case EnemyType.Quickling: unit.OnPlayerTurnStart(Hero(c)); break;
                    case EnemyType.Darkling:
                    case EnemyType.Gargoyle: unit.OnPlayerTurnStart(Hero(c)); unit.OnPlayerLandedOn(Front(c)); break;
                    case EnemyType.WillOWisp:
                        if (body)
                        {
                            body.Strike(new Vector3(0f, 0f, -1f));
                            body.Lightning(new Vector3(0f, 0f, -enemyRow));
                        }
                        break;
                    default: unit.OnPlayerLandedOn(unit.Cell); break;
                }
                yield return Hold(.42f * pace, c == 3 ? "b02_bestiary_strikes" : c == 6 ? "b03_bestiary_strikes_late" : null);
            }
            yield return Hold(.9f * pace, "b04_bestiary_revealed");

            // One cell toward the heroes: anticipation, travel, overshoot, spring, each in its own manner.
            for (int c = 0; c < columns; c++)
            {
                Transform root = ((Component)units[c]).transform;
                Vector3 before = root.localPosition;
                root.localPosition = before + Vector3.back * .5f;
                EnemyMotion body = Body(c);
                if (body)
                {
                    body.Travel(before - root.localPosition);
                    body.Face(new Vector3(0f, 0f, -1f));
                }
                yield return Hold(.12f, c == 4 ? "b05_bestiary_step" : null);
            }
            yield return Hold(.8f * pace, null);

            // Hurt: an emission flash and a squash.
            for (int c = 0; c < columns; c++)
            {
                if (units[c] is PackAEnemy a) a.TryHit(40, 1);
                else if (units[c] is PackBEnemy b) b.TryHit(40, 1);
                yield return Hold(.06f, c == 6 ? "b06_bestiary_hurt" : null);
            }
            yield return Hold(.7f * pace, null);

            // Seven deaths, none of them a SetActive(false).
            if (trailer) Caption("У КАЖДОГО — СВОЯ СМЕРТЬ", "в портал, в шлейф, взрывом, досками, пеплом, камнем, в точку", 3.4f);
            for (int c = 0; c < columns; c++)
            {
                units[c].OnDefeated();
                yield return Hold(.38f * (trailer ? .85f : 1f), c == 1 ? "b07_death_trail" : c == 3 ? "b08_death_planks" : c == 5 ? "b09_death_stone" : null);
            }
            yield return Hold(1.4f * pace, "b10_bestiary_after");
            ticker = null;
            stage.ResetBoardFraming();
            if (trailer)
            {
                Destroy(board.gameObject);
                torches.Dispose();
                ribbon.Dispose();
                walls.Dispose();
                Destroy(theme);
                stage.SetBoardMode(false, instant: true);
                foreach (Canvas canvas in hidden) if (canvas) canvas.enabled = true;
            }
            Debug.Log("[GambitCapture] bestiary done: " + outDir);
        }

        // ---- Trailer: one take, 60–90 s, every secret word named on screen -----------------------------------
        // Start screen and the fall → captain → run with the Eye (read / fooled) → Auction → Witness → Alibi →
        // the fight with the Eye (cracks, the lens breaks) → an ending → title card.

        IEnumerator Trailer(CampaignDirector entry)
        {
            BuildCaptions();
            // 1. The start: the fall down the shaft to the Eye and the title (about 11 s).
            while (FindFirstObjectByType<GambitIntro>()) yield return Tick();

            // 2. The captain: seven D20 heroes, one of them leads.
            FindFirstObjectByType<StoryNodeScreen>()?.Hide();
            var select = FindFirstObjectByType<HeroSelectScreen>();
            if (select) select.Show(entry.State, HeroClass.Fighter);
            yield return Hold(.4f, null);
            Caption("7 ГЕРОЕВ-КУБИКОВ D20", "капитан экспедиции решает, чьей костью бросать", 3.4f, top: true);
            yield return Hold(1.4f, null);
            if (select) select.SelectHero(HeroClass.Wizard);
            yield return Hold(2.2f, null);
            if (select) select.Hide();

            // 3. The run: the Eye reads the player, then the player fools it.
            entry.CaptureRun(HeroClass.Wizard);
            yield return Hold(.6f, null);
            Caption("АЛГОРИТМ", "Глаз учится на вас и называет ваш следующий ход", 3.2f);
            yield return Hold(2.4f, null);
            StoryRunScreen run = entry.RunScreen;
            // The Eye's two answers to a fork, named once each as they happen.
            bool readShown = false, foolShown = false;
            GameSession watched = Session(run);
            void OnMoved(MoveResult result)
            {
                if (result.Outcome == MoveOutcome.Read && !readShown)
                {
                    readShown = true;
                    Caption("ПРОЧИТАЛ", "вы прыгнули туда, где ждал Глаз: он становится сильнее", 2.6f);
                }
                else if (result.Outcome == MoveOutcome.Fooled && !foolShown)
                {
                    foolShown = true;
                    Caption("ОБМАНУЛИ", "прыжок буквой Г туда, где Глаз вас не ждал", 2.6f);
                }
            }
            if (watched != null) watched.OnMoved += OnMoved;
            for (int move = 0; move < 22 && run && run.IsOpen && !(readShown && foolShown && move >= 12); move++)
            {
                bool fork = Session(run) is GameSession now && now.CurrentWindow.IsMimic;
                int named = (readShown ? 1 : 0) + (foolShown ? 1 : 0);
                // Read the first fork, fool the next one, then mix.
                run.CaptureMove(PickMove(run, fool: readShown && (!foolShown || move % 2 == 1), move * 7 + move / 3));
                yield return Hold(fork ? 1.2f : .55f, null);
                // A new word on screen gets time to be read before the next jump.
                if ((readShown ? 1 : 0) + (foolShown ? 1 : 0) > named) yield return Hold(1.6f, null);
            }
            if (watched != null) watched.OnMoved -= OnMoved;
            if (run && run.IsOpen) run.CaptureQuit();
            yield return Hold(1.2f, null);
            var dossier = FindFirstObjectByType<AlgorithmDossierScreen>();
            if (dossier) dossier.Hide();

            // 4. Auction.
            entry.CaptureAuction(HeroClass.Wizard);
            yield return Hold(.5f, null);
            Caption("АУКЦИОН", "метки из забега становятся монетами: торгуйтесь за защиту героев", 3.6f, top: true);
            yield return Hold(2f, null);
            var auction = FindFirstObjectByType<Horse.Gameplay.Auction.AuctionScreen>();
            try { if (auction && auction.IsOpen) auction.SubmitBid(); } catch (Exception error) { Debug.LogWarning(error.Message); }
            yield return Hold(2f, null);
            if (auction) foreach (Canvas c in auction.GetComponentsInChildren<Canvas>(true)) c.gameObject.SetActive(false);

            // 5. Witness.
            entry.CaptureTestimony();
            entry.CaptureOpen(HeroClass.Wizard, "chapter3", "chapter3.entry");
            yield return Hold(.8f, null);
            var node = FindFirstObjectByType<StoryNodeScreen>();
            if (node)
                typeof(StoryNodeScreen).GetMethod("ToggleEvidenceDrawer",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.Invoke(node, null);
            Caption("СВИДЕТЕЛЬ", "карты показаний: кто из семерых видел, как Глаз делает ход", 3.6f, top: true);
            yield return Hold(3.8f, null);
            if (node) node.Hide();

            // 6. Alibi.
            entry.CaptureAlibi(HeroClass.Wizard);
            yield return Hold(.8f, null);
            Caption("АЛИБИ", "докажите Глазу, что последний ход был вашим", 3.6f, top: true);
            yield return Hold(2f, null);
            var alibi = FindFirstObjectByType<Horse.Gameplay.Alibi.AlibiScreen>();
            try { if (alibi) alibi.NextClaim(); } catch (Exception error) { Debug.LogWarning(error.Message); }
            yield return Hold(1.8f, null);
            if (alibi) foreach (Canvas c in alibi.GetComponentsInChildren<Canvas>(true)) c.gameObject.SetActive(false);

            // 7. The fight with the Eye: every fooled prediction cracks the lens, the fifth breaks it.
            yield return EyeFight(entry);

            // 8. An ending: the Eye no longer decides for the heroes.
            yield return TrailerEnding(entry);

            // End card.
            Title("GAMBIT’S EYE", "«В этот раз бросьте иначе»\nАлгоритм · Аукцион · Свидетель · Алиби", 4.6f);
            yield return Hold(4.8f, null);
        }

        /// <summary>The secret-word windows for the design review: Auction, the Witness journal, Alibi.</summary>
        IEnumerator MechanicsShots(CampaignDirector entry)
        {
            var dossier = FindFirstObjectByType<AlgorithmDossierScreen>();
            if (dossier) dossier.Hide();
            entry.CaptureAuction(HeroClass.Wizard);
            yield return Hold(1.4f, "10c_auction");
            var auction = FindFirstObjectByType<Horse.Gameplay.Auction.AuctionScreen>();
            if (auction) foreach (Canvas c in auction.GetComponentsInChildren<Canvas>(true)) c.gameObject.SetActive(false);
            entry.CaptureTestimony();
            entry.CaptureOpen(HeroClass.Wizard, "chapter3", "chapter3.entry");
            yield return Hold(.8f, null);
            var node = FindFirstObjectByType<StoryNodeScreen>();
            if (node)
                typeof(StoryNodeScreen).GetMethod("ToggleEvidenceDrawer",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.Invoke(node, null);
            yield return Hold(1.2f, "10d_witness_journal");
            if (node) node.Hide();
            entry.CaptureAlibi(HeroClass.Wizard);
            yield return Hold(1.4f, "10e_alibi");
            var alibi = FindFirstObjectByType<Horse.Gameplay.Alibi.AlibiScreen>();
            if (alibi) foreach (Canvas c in alibi.GetComponentsInChildren<Canvas>(true)) c.gameObject.SetActive(false);
        }

        IEnumerator EyeFight(CampaignDirector entry)
        {
            const System.Reflection.BindingFlags Private =
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            entry.CaptureOpen(HeroClass.Wizard, CampaignDirector.FinalEyeChapterId, "chapter6.entry");
            typeof(CampaignDirector).GetField("_finalEyeResumeNode", Private)?.SetValue(entry, "chapter6.entry");
            var start = typeof(CampaignDirector).GetMethod("StartFinalEyeRun", Private);
            if (start == null) yield break;
            start.Invoke(entry, null);
            yield return Hold(.8f, null);
            Caption("БОЙ С ГЛАЗОМ", "каждый обман — трещина на линзе, пятый разбивает её", 3.4f);
            StoryRunScreen run = entry.RunScreen;
            Horse.Gameplay.Story.Eye.EyeDirector eye = entry.EyeView;
            for (float t = 0f; t < 26f && run && run.IsOpen && eye && !eye.Lens.IsShattered; )
            {
                bool fork = Session(run) is GameSession now && now.CurrentWindow.IsMimic;
                run.CaptureMove(PickMove(run, fool: true, (int)(t * 10f)));
                float wait = fork ? 1.7f : .55f;
                yield return Hold(wait, null);
                t += wait;
            }
            if (eye && eye.Lens.IsShattered) Caption("ЛИНЗА РАЗБИТА", "Глаз больше не видит ваш следующий ход", 3f, top: true);
            yield return Hold(3.2f, null);
            if (run && run.IsOpen) run.CaptureQuit();
            foreach (Canvas canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                if (canvas != captions.canvas && canvas.name != "Depth meter") canvas.enabled = false;
        }

        IEnumerator TrailerEnding(CampaignDirector entry)
        {
            EndingSlidesScreen view = entry.EndingView;
            if (!view) yield break;
            foreach (Canvas canvas in view.GetComponentsInChildren<Canvas>(true))
                canvas.enabled = canvas.name == "EndingSlidesCanvas" || canvas.transform.parent?.name == "EndingSlidesCanvas";
            EndingEvaluation evaluation = EndingResolver.Resolve(entry.State, EndingChoice.SealAgain);
            typeof(EndingEvaluation).GetProperty(nameof(EndingEvaluation.Ending)).SetValue(evaluation, StoryEnding.Witness);
            typeof(EndingEvaluation).GetProperty(nameof(EndingEvaluation.TitleRu)).SetValue(evaluation, "Свидетель");
            view.Show(evaluation);
            Caption("ЧЕТЫРЕ ФИНАЛА", "Свидетель · Свободное падение · Седьмой виток · Идеальный бросок", 3.6f, top: true);
            yield return Hold(7.5f, null);
            view.Hide();
        }

        static GameSession Session(StoryRunScreen run)
        {
            var field = typeof(StoryRunScreen).GetField("session",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            return run && field?.GetValue(run) is GameSession session && session.IsRunning ? session : null;
        }

        static JumpDir? Prediction(StoryRunScreen run) => Session(run)?.OpenPrediction;

        static JumpDir? SealedPrediction(GameSession session)
        {
            const System.Reflection.BindingFlags Any = System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
            object pending = typeof(GameSession).GetField("_pendingMimic", Any)?.GetValue(session);
            if (pending == null) return null;
            Type type = pending.GetType();
            object value = type.GetProperty("SealedPrediction", Any)?.GetValue(pending) ?? type.GetField("SealedPrediction", Any)?.GetValue(pending);
            return value is JumpDir dir ? dir : null;
        }

        /// <summary>
        /// The index for CaptureMove. With an open prediction: the predicted mark (read) or another mark (fooled).
        /// On a hidden fork of the Eye: one of its two marks. Otherwise a move onto a mark.
        /// </summary>
        static int PickMove(StoryRunScreen run, bool fool, int seed)
        {
            GameSession session = Session(run);
            if (session == null) return seed;
            var legal = session.GetLegalMoves();
            if (legal.Count == 0) return seed;
            // A scripted take plays the part of a player who reads the Eye: it looks at the sealed prediction.
            JumpDir? predicted = session.OpenPrediction ?? SealedPrediction(session);
            for (int i = 0; i < legal.Count; i++)
            {
                int k = ((seed + i) % legal.Count + legal.Count) % legal.Count;
                if (!legal[k].HasMark) continue;
                if (predicted.HasValue && (legal[k].Dir == predicted.Value) == fool) continue;
                return k;
            }
            for (int i = 0; i < legal.Count; i++)
                if (legal[i].HasMark) return i;
            return seed;
        }

        sealed class Captions
        {
            public Canvas canvas;
            public CanvasGroup band, title;
            public Text word, line, titleWord, titleLine;
            public float bandUntil, titleUntil;
        }

        Captions captions;

        void BuildCaptions()
        {
            captions = new Captions { canvas = StoryUiStyle.CreateOverlayCanvas(transform, "Trailer captions", 400) };
            Image band = StoryUiStyle.CreatePanel(captions.canvas.transform, "Band", NordPalette.WithAlpha(NordPalette.Step(NordPalette.DawnstarNight, .2f), .8f));
            StoryUiStyle.SetAnchors(band.rectTransform, 0f, .07f, 1f, .25f);
            captions.band = band.gameObject.AddComponent<CanvasGroup>();
            captions.word = StoryUiStyle.CreateText(band.transform, "Word", "", 52, StoryUiStyle.PrimaryAccent, TextAnchor.MiddleCenter);
            captions.word.verticalOverflow = VerticalWrapMode.Overflow;
            StoryUiStyle.SetAnchors(captions.word.rectTransform, .02f, .42f, .98f, 1f);
            captions.line = StoryUiStyle.CreateText(band.transform, "Line", "", 26, StoryUiStyle.IvoryText, TextAnchor.MiddleCenter);
            captions.line.verticalOverflow = VerticalWrapMode.Overflow;
            StoryUiStyle.SetAnchors(captions.line.rectTransform, .02f, .04f, .98f, .46f);
            Image card = StoryUiStyle.CreatePanel(captions.canvas.transform, "Title", new Color(0f, 0f, 0f, 0f));
            StoryUiStyle.SetAnchors(card.rectTransform, 0f, .3f, 1f, .78f);
            captions.title = card.gameObject.AddComponent<CanvasGroup>();
            captions.titleWord = StoryUiStyle.CreateText(card.transform, "Word", "", 150, StoryUiStyle.PrimaryAccent, TextAnchor.MiddleCenter);
            captions.titleWord.verticalOverflow = VerticalWrapMode.Overflow;
            StoryUiStyle.SetAnchors(captions.titleWord.rectTransform, 0f, .45f, 1f, 1f);
            captions.titleLine = StoryUiStyle.CreateText(card.transform, "Line", "", 34, StoryUiStyle.IvoryText, TextAnchor.UpperCenter);
            captions.titleLine.verticalOverflow = VerticalWrapMode.Overflow;
            StoryUiStyle.SetAnchors(captions.titleLine.rectTransform, 0f, 0f, 1f, .45f);
            captions.band.alpha = captions.title.alpha = 0f;
        }

        void Caption(string word, string line, float seconds, bool top = false)
        {
            if (captions == null) return;
            // Over the board the band sits low (the Eye's card is top right); over a window it moves to the top.
            var band = (RectTransform)captions.band.transform;
            band.anchorMin = new Vector2(0f, top ? .8f : .07f);
            band.anchorMax = new Vector2(1f, top ? .98f : .25f);
            Debug.Log($"[GambitCapture] cue {frame / (float)Fps:0.00} caption {word}");
            captions.word.text = word;
            captions.line.text = line;
            captions.bandUntil = Time.time + seconds;
        }

        void Title(string word, string line, float seconds)
        {
            if (captions == null) return;
            Debug.Log($"[GambitCapture] cue {frame / (float)Fps:0.00} title {word}");
            captions.titleWord.text = word;
            captions.titleLine.text = line;
            captions.titleUntil = Time.time + seconds;
            captions.bandUntil = 0f;
        }

        void UpdateCaptions(float dt)
        {
            if (captions == null) return;
            float k = 1f - Mathf.Exp(-10f * dt);
            captions.band.alpha = Mathf.Lerp(captions.band.alpha, Time.time < captions.bandUntil ? 1f : 0f, k);
            captions.title.alpha = Mathf.Lerp(captions.title.alpha, Time.time < captions.titleUntil ? 1f : 0f, k);
        }

        static void Fit(Transform model, float height)
        {
            model.localScale = Vector3.one;
            var bounds = new Bounds();
            bool any = false;
            foreach (Renderer r in model.GetComponentsInChildren<Renderer>())
            {
                if (!any) bounds = r.bounds;
                else bounds.Encapsulate(r.bounds);
                any = true;
            }
            if (!any || bounds.size.y < 1e-3f) return;
            float k = height / bounds.size.y;
            model.localScale = Vector3.one * k;
            // Stand on the tile: lift by however far the scaled model reaches below its pivot.
            float floor = model.parent ? model.parent.position.y : 0f;
            model.position += Vector3.up * (floor - (model.position.y + (bounds.min.y - model.position.y) * k));
        }

        void WriteLayout(Camera view, Transform board, Transform[] heroes, IEnemyUnit[] units)
        {
            var lines = new System.Text.StringBuilder();
            void Line(string kind, string name, Vector3 local)
            {
                Vector3 p = view.WorldToScreenPoint(board.TransformPoint(local));
                lines.AppendLine($"{kind}\t{name}\t{p.x:0}\t{Screen.height - p.y:0}");
            }
            int i = 0;
            foreach (HeroDefinition hero in HeroCatalog.All)
            {
                if (i < heroes.Length && heroes[i]) Line("hero", hero.NameRu + " · " + hero.DieLabel, new Vector3(i, 0f, -.62f));
                i++;
            }
            for (int c = 0; c < units.Length; c++)
                Line("enemy", EnemyLook.NameRu(units[c].Type), new Vector3(c, 1.3f, 2f));
            File.WriteAllText(Path.Combine(outDir, "layout.txt"), lines.ToString());
        }

        IEnumerator Hold(float seconds, string shot)
        {
            float end = Time.time + seconds;
            while (Time.time < end) yield return Tick();
            if (shot != null && !video)
            {
                yield return new WaitForEndOfFrame();
                File.WriteAllBytes(Path.Combine(outDir, shot + ".tga"), Grab());
            }
            yield return Tick();
        }

        Texture2D readback;
        byte[] tga;

        /// <summary>The back buffer as an uncompressed 32-bit TGA (the screen capture module is not in this project).</summary>
        byte[] Grab()
        {
            int w = Screen.width, h = Screen.height;
            if (!readback || readback.width != w || readback.height != h)
            {
                if (readback) Destroy(readback);
                readback = new Texture2D(w, h, TextureFormat.RGBA32, false);
                tga = new byte[18 + w * h * 4];
                tga[2] = 2;
                tga[12] = (byte)(w & 255); tga[13] = (byte)(w >> 8);
                tga[14] = (byte)(h & 255); tga[15] = (byte)(h >> 8);
                tga[16] = 32; tga[17] = 8;
            }
            readback.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
            var pixels = readback.GetRawTextureData<Color32>();
            int o = 18;
            for (int i = 0; i < w * h; i++)
            {
                Color32 c = pixels[i];
                tga[o++] = c.b; tga[o++] = c.g; tga[o++] = c.r; tga[o++] = 255;
            }
            return tga;
        }

        IEnumerator Tick()
        {
            ticker?.Invoke(EnemyMotion.FrameDelta);
            UpdateCaptions(Time.deltaTime);
            yield return new WaitForEndOfFrame();
            if (!video) yield break;
            if (frame % 300 == 0) Debug.Log($"[GambitCapture] frame {frame}: dt {Time.deltaTime:0.0000}, unscaled {Time.unscaledDeltaTime:0.0000}");
            if (encoderInput != null) WriteFrame();
            else File.WriteAllBytes(Path.Combine(outDir, "frames", $"f{frame:00000}.tga"), Grab());
            frame++;
        }

        void StartEncoder(string output)
        {
            encoderWidth = Screen.width;
            encoderHeight = Screen.height;
            var info = new System.Diagnostics.ProcessStartInfo(ffmpeg,
                $"-y -loglevel error -f rawvideo -pix_fmt rgba -s {encoderWidth}x{encoderHeight} -r {Fps} -i - " +
                $"-vf vflip -c:v libx264 -preset medium -crf 17 -pix_fmt yuv420p \"{output}\"")
            {
                UseShellExecute = false,
                RedirectStandardInput = true,
                CreateNoWindow = true,
            };
            try
            {
                encoder = System.Diagnostics.Process.Start(info);
                encoderInput = encoder.StandardInput.BaseStream;
                Debug.Log($"[GambitCapture] encoding {encoderWidth}x{encoderHeight} to {output}");
            }
            catch (Exception error)
            {
                Debug.LogError("[GambitCapture] ffmpeg did not start, writing TGA frames: " + error.Message);
                encoder = null;
                encoderInput = null;
            }
        }

        void WriteFrame()
        {
            if (Screen.width != encoderWidth || Screen.height != encoderHeight) return;
            if (!readback || readback.width != encoderWidth || readback.height != encoderHeight)
            {
                if (readback) Destroy(readback);
                readback = new Texture2D(encoderWidth, encoderHeight, TextureFormat.RGBA32, false);
            }
            readback.ReadPixels(new Rect(0, 0, encoderWidth, encoderHeight), 0, 0, false);
            var data = readback.GetRawTextureData<byte>();
            if (raw == null || raw.Length != data.Length) raw = new byte[data.Length];
            data.CopyTo(raw);
            encoderInput.Write(raw, 0, raw.Length);
        }

        void FinishEncoder()
        {
            if (encoder == null) return;
            encoderInput.Flush();
            encoderInput.Close();
            encoder.WaitForExit(120000);
            Debug.Log("[GambitCapture] ffmpeg exit " + (encoder.HasExited ? encoder.ExitCode.ToString() : "timeout"));
            encoder = null;
            encoderInput = null;
        }
    }

    /// <summary>
    /// Where the campaign, the story state and the Eye's memory live: persistentDataPath, or the folder given by
    /// --gambit-data=DIR. Captures and checks pass a scratch folder, so they never touch a player's save.
    /// </summary>
    public static class GambitDataPath
    {
        static string root;

        public static string Root
        {
            get
            {
                if (root != null) return root;
                root = Application.persistentDataPath;
                foreach (string arg in System.Environment.GetCommandLineArgs())
                {
                    if (!arg.StartsWith("--gambit-data=", System.StringComparison.Ordinal)) continue;
                    string dir = arg.Substring("--gambit-data=".Length).Trim('"');
                    if (dir.Length == 0) continue;
                    Directory.CreateDirectory(dir);
                    root = dir;
                }
                return root;
            }
        }
    }
}
