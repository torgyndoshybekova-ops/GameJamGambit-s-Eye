using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using Horse.Core;
using Horse.Gameplay.Alibi;
using Horse.Gameplay.Auction;
using Horse.Gameplay.Gambit;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Horse.Gameplay.Story
{
    /// <summary>
    /// Automated play-through of the whole campaign, for the build and for the Editor:
    /// start screen → hero select → prologue → chapters I–VI (runs, Auction, Witness, Alibi) → cutscenes → ending → start screen.
    /// Start with <c>--gambit-walkthrough=&lt;report.txt&gt;</c> (optionally <c>--walk-choice=last</c> to take the last
    /// open choice instead of the first, and <c>--walk-shots=DIR</c> to save one frame (TGA) of each milestone screen). It presses what a player would press on each screen, writes every transition
    /// to the report, and records a break (ОБРЫВ) when nothing on screen moves for <see cref="StallSeconds"/>.
    /// The player's own save is moved aside for the run and put back afterwards.
    /// </summary>
    public sealed class CampaignWalkthrough : MonoBehaviour
    {
        const float StallSeconds = 40f, TotalSeconds = 1800f, Step = .2f, ShotHoldSeconds = 1.5f;
        const int MovesPerRun = 12;

        string reportPath, savePath, backupPath, shotsDir, pendingShot;
        float pendingSince;
        readonly HashSet<string> shots = new();
        bool takeLast, finished, completed, sawIntro, finishedIntro, sawChapterThreeEye;
        float started, lastProgress;
        string lastSignature = string.Empty;
        readonly List<string> breaks = new();
        readonly List<string> errors = new();
        readonly HashSet<string> chapters = new();
        readonly Dictionary<string, int> taken = new(); // node/choice pairs and how often picked: explore like a player, don't loop
        int runs, auctions, alibis, cutscenes, nodes, moves;
        CampaignDirector director;

        static readonly FieldInfo CurrentView = typeof(StoryNodeScreen).GetField("_currentView", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo LineIndex = typeof(StoryNodeScreen).GetField("_lineIndex", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo PortraitImage = typeof(StoryNodeScreen).GetField("_portraitImg", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo IntroClock = typeof(GambitIntro).GetField("clock", BindingFlags.Instance | BindingFlags.NonPublic);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            string report = Arg("--gambit-walkthrough=");
            if (report == null || FindFirstObjectByType<CampaignWalkthrough>()) return;
            var go = new GameObject("CampaignWalkthrough");
            DontDestroyOnLoad(go);
            var walk = go.AddComponent<CampaignWalkthrough>();
            walk.reportPath = report;
            walk.takeLast = Arg("--walk-choice=") == "last";
            walk.shotsDir = Arg("--walk-shots=");
            walk.MoveSaveAside();
            walk.Begin(); // after the fields: Awake already ran inside AddComponent
        }

        static string Arg(string prefix)
        {
            foreach (string arg in Environment.GetCommandLineArgs())
                if (arg.StartsWith(prefix, StringComparison.Ordinal)) return arg.Substring(prefix.Length);
            return null;
        }

        void MoveSaveAside()
        {
            savePath = Path.Combine(Application.persistentDataPath, CampaignDirector.DefaultSaveFileName);
            backupPath = savePath + ".walkthrough-backup";
            if (File.Exists(savePath)) File.Copy(savePath, backupPath, true);
            if (File.Exists(savePath)) File.Delete(savePath);
        }

        void RestoreSave()
        {
            try
            {
                if (File.Exists(savePath)) File.Delete(savePath);
                if (File.Exists(backupPath)) { File.Copy(backupPath, savePath, true); File.Delete(backupPath); }
            }
            catch (Exception error) { Log("save restore failed: " + error.Message); }
        }

        void Begin()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(reportPath)) ?? ".");
            File.WriteAllText(reportPath, "Gambit's Eye — автопроход кампании (" + (Application.isEditor ? "Editor" : "сборка") +
                                          ", выбор: " + (takeLast ? "последний" : "первый") + ")\n", Encoding.UTF8);
            Application.logMessageReceived += Captured;
            SceneManager.sceneLoaded += (scene, mode) => Log("сцена загружена: " + scene.name + (mode == LoadSceneMode.Additive ? " (аддитивно)" : ""));
            SceneManager.sceneUnloaded += scene => Log("сцена выгружена: " + scene.name);
            GambitCutscene.CutsceneFinished += c => Log("катсцена закончилась: " + c);
            Log($"версия {Application.version}; Development: {Debug.isDebugBuild}");
        }

        void Captured(string message, string stack, LogType type)
        {
            if (type != LogType.Exception && type != LogType.Error) return;
            if (message.StartsWith("[Walk]", StringComparison.Ordinal)) return;
            string line = type + ": " + message.Split('\n')[0];
            errors.Add(line);
            Log("ОШИБКА " + line);
        }

        IEnumerator Start()
        {
            started = lastProgress = Time.realtimeSinceStartup;
            while (!finished)
            {
                float now = Time.realtimeSinceStartup;
                if (now - started > TotalSeconds) { Break("время вышло (" + TotalSeconds + " с) — кампания не дошла до финала"); break; }
                if (!director) Hook();
                Drive();
                string signature = Signature();
                if (signature != lastSignature) { lastSignature = signature; lastProgress = now; }
                else if (now - lastProgress > StallSeconds)
                {
                    Break("ничего не меняется " + StallSeconds + " с: " + signature);
                    break;
                }
                yield return new WaitForSecondsRealtime(Step);
            }
            Finish();
        }

        void Hook()
        {
            director = FindFirstObjectByType<CampaignDirector>();
            if (!director) return;
            Log("CampaignDirector найден в сцене " + director.gameObject.scene.name);
            director.OnChapterStarted += c => { chapters.Add(c.ChapterId); Log("ГЛАВА " + c.ChapterId + " «" + c.Title + "»"); };
            director.OnCutsceneStarted += c => { cutscenes++; Log("катсцена началась: " + c); };
            director.OnBoardRunStarted += l => { runs++; moves = 0; Log("забег по доске: уровень " + l); };
            director.OnRunRecorded += s => Log("забег записан: дистанция " + s.Distance + ", угадано Глазом " + s.Hits + ", промахов " + s.Misses + ", причина " + s.Reason);
            director.OnAuctionClosed += r => { auctions++; Log("аукцион закрыт: лотов " + r.Outcomes.Count + ", монет " + r.CoinsRemaining); };
            director.OnAlibiClosed += r => { alibis++; Log("дуэль Алиби закрыта: ответов " + r.AnsweredClaims + ", ошибок " + r.Mistakes); };
            director.OnEndingResolved += e => Log("финал определён: " + e.Ending);
            director.OnCampaignCompleted += e => { completed = true; Log("КАМПАНИЯ ЗАВЕРШЕНА: " + e.Ending); StartCoroutine(AfterEnding()); };
            director.OnCampaignCancelled += () => Break("кампания отменена (кнопка «Назад» на выборе капитана)");
        }

        IEnumerator AfterEnding()
        {
            yield return new WaitForSecondsRealtime(3f);
            if (!AnyScreenVisible()) Break("после финала экран пустой: нет пути в меню или к новой игре");
            else if (director.StartScreen && director.StartScreen.IsVisible) Log("после финала — стартовый экран («Играть» начнёт заново)");
            finished = true;
        }

        void Drive()
        {
            if (!director) return;
            var intro = FindFirstObjectByType<GambitIntro>();
            if (intro)
            {
                if (!sawIntro) Log("интро началось");
                sawIntro = true;
                if (IntroElapsed(intro) >= 7.9f) Snap("00_intro");
                return;
            }
            if (sawIntro && !finishedIntro)
            {
                finishedIntro = true;
                Log("интро завершилось");
            }
            if (CutsceneLoaded()) return;

            if (director.StartScreen && director.StartScreen.IsVisible)
            {
                if (Snap(completed ? "09_start_after_ending" : "01_start")) return;
                if (!completed) { Log("стартовый экран → «Играть»"); director.StartScreen.Play(); }
                return;
            }

            if (director.HeroSelect.IsVisible)
            {
                if (Snap("02_captain")) return;
                director.HeroSelect.SelectHero(HeroClass.Wizard);
                director.HeroSelect.ConfirmSelection();
                Log("выбран капитан: Волшебник");
                return;
            }
            if (director.EndingView.IsVisible && Snap("08_ending")) return;
            if (director.EndingView.IsVisible) { director.EndingView.NextOrFinish(); return; }
            if (director.DossierScreen.IsVisible) { Log("досье Алгоритма → дальше"); director.DossierScreen.Continue(); return; }

            AuctionScreen auction = director.AuctionView;
            if (auction.IsOpen)
            {
                if (Snap("06_auction")) return;
                if (auction.CurrentRound != null && !auction.CurrentRound.IsResolved) auction.SubmitBid();
                else auction.NextLot();
                return;
            }

            AlibiScreen alibi = director.AlibiView;
            if (alibi.IsOpen && Snap("07_alibi")) return;
            if (alibi.IsOpen) { AnswerAlibi(alibi); return; }

            if (director.TrialPanels && director.TrialPanels.IsOpen)
            {
                ContinueTrial();
                return;
            }
            if (director.IsEyeDefeatVisible)
            {
                AcceptEyeDefeat();
                return;
            }

            StoryRunScreen run = director.RunScreen;
            if (run && run.IsOpen)
            {
                if (moves == 5 && Snap("05_board_run")) return;
                if (moves++ < MovesPerRun) run.CaptureMove(moves * 7 + moves / 3);
                else run.CaptureQuit();
                return;
            }

            StoryNodeScreen story = director.StoryScreen;
            if (story.IsVisible)
            {
                string chapter = director.State.CurrentChapterId;
                if (chapter == "prologue" && Snap("03_prologue")) return;
                if (chapter == "chapter1" && Snap("04_chapter1")) return;
                if (story.IsRollOverlayOpen) { story.SkipRollAndContinue(); return; }
                var view = CurrentView?.GetValue(story) as StoryNodeView;
                if (view == null) return;
                int line = LineIndex != null ? (int)LineIndex.GetValue(story) : 0;
                if (chapter == "chapter3" && view.Lines != null && line >= 0 && line < view.Lines.Count &&
                    view.Lines[line].PortraitId == "Eye" && CheckEyePortrait(story)) return;
                bool moreLines = view.Lines != null && line + 1 < view.Lines.Count;
                if (moreLines || view.Choices.Count == 0) { story.AdvanceLineOrContinue(); return; }
                // The least-picked choice wins (ties: first or last by --walk-choice), so hubs rotate their doors.
                int pick = -1, best = int.MaxValue;
                for (int i = 0; i < view.Choices.Count; i++)
                {
                    if (!view.Choices[i].IsEnabled) continue;
                    taken.TryGetValue(view.Node.Id + "/" + view.Choices[i].Choice.Id, out int times);
                    if (times < best || (times == best && takeLast)) { pick = i; best = times; }
                }
                if (pick < 0) { Break("узел " + view.Node.Id + ": нет ни одного доступного выбора"); finished = true; return; }
                nodes++;
                Log("узел " + view.Node.Id + " → выбор «" + view.Choices[pick].Choice.Text + "»");
                string key = view.Node.Id + "/" + view.Choices[pick].Choice.Id;
                taken[key] = best + 1;
                story.SelectChoice(pick);
            }
        }

        static float IntroElapsed(GambitIntro intro) => IntroClock?.GetValue(intro) is float value ? value : 0f;

        void ContinueTrial()
        {
            var trial = director.TrialPanels;
            if (director.State.CurrentChapterId == "chapter3")
            {
                for (int i = 0; i < EndingResolver.MinWitnessCards; i++)
                {
                    trial.SelectTestimony(i);
                    trial.PublishTestimony();
                }
                Log("зал свидетелей, открыто карт: " + director.State.SharedTestimonyCount);
            }
            else
            {
                for (int i = 0; i < HeroCatalog.Count && !trial.CanClose; i++)
                    trial.RollIntention(true);
                Log("обряд семи намерений завершён");
            }
            if (trial.CanClose) trial.Close();
            else
            {
                Break("испытание не разрешило продолжить: " + director.State.CurrentNodeId);
                finished = true;
            }
        }

        void AcceptEyeDefeat()
        {
            foreach (var button in director.GetComponentsInChildren<Button>())
            {
                Text label = button.GetComponentInChildren<Text>();
                if (button.interactable && label && label.text == "Принять")
                {
                    Log("поражение у Глаза → «Принять»");
                    button.onClick.Invoke();
                    return;
                }
            }
            Break("нет кнопки «Принять» после финального забега");
            finished = true;
        }

        bool CheckEyePortrait(StoryNodeScreen story)
        {
            if (!sawChapterThreeEye)
            {
                var shown = PortraitImage?.GetValue(story) as Image;
                var authored = Resources.Load<Sprite>("StoryPortraits/Eye");
                Texture2D texture = authored ? authored.texture : Resources.Load<Texture2D>("StoryPortraits/Eye");
                if (!shown || !shown.sprite || !texture || shown.sprite.texture != texture)
                {
                    Break("глава III: портрет Eye не показан в диалоге");
                    finished = true;
                    return true;
                }
                sawChapterThreeEye = true;
                Log($"глава III: в диалоге показан портрет Eye ({texture.width}×{texture.height})");
            }
            return Snap("05_chapter3_eye");
        }

        /// <summary>With --walk-shots=DIR: hold on a screen for a moment, save one frame of it, then go on.</summary>
        bool Snap(string name)
        {
            if (string.IsNullOrEmpty(shotsDir) || shots.Contains(name)) return false;
            float now = Time.realtimeSinceStartup;
            if (pendingShot != name) { pendingShot = name; pendingSince = now; return true; }
            if (now - pendingSince < ShotHoldSeconds) return true;
            shots.Add(name);
            StartCoroutine(SaveFrame(name));
            return true;
        }

        // The project ships without the ScreenCapture and ImageConversion modules: read the back buffer
        // at the end of the frame and write an uncompressed 32-bit TGA, as GambitCapture does.
        IEnumerator SaveFrame(string name)
        {
            yield return new WaitForEndOfFrame();
            int w = Screen.width, h = Screen.height;
            var readback = new Texture2D(w, h, TextureFormat.RGB24, false);
            readback.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
            Color32[] pixels = readback.GetPixels32();
            Destroy(readback);
            var tga = new byte[18 + pixels.Length * 4];
            tga[2] = 2; // uncompressed true colour, rows bottom-up
            tga[12] = (byte)w; tga[13] = (byte)(w >> 8); tga[14] = (byte)h; tga[15] = (byte)(h >> 8);
            tga[16] = 32; tga[17] = 8;
            int o = 18;
            foreach (Color32 c in pixels) { tga[o++] = c.b; tga[o++] = c.g; tga[o++] = c.r; tga[o++] = 255; }
            Directory.CreateDirectory(shotsDir);
            File.WriteAllBytes(Path.Combine(shotsDir, name + ".tga"), tga);
            Log("кадр " + name + ".tga");
        }

        int alibiActions;
        void AnswerAlibi(AlibiScreen alibi)
        {
            // Try every shared testimony card on the current claim, then move on; close after all claims.
            StoryState state = director.State;
            int claims = alibi.Duel != null ? alibi.Duel.Claims.Count : 3;
            int cards = Math.Max(1, state.TestimonyCards.Count);
            int claim = alibiActions / (cards + 1);
            if (claim >= claims) { alibi.Close(); alibiActions = 0; return; }
            int slot = alibiActions % (cards + 1);
            if (slot < state.TestimonyCards.Count) alibi.Answer(state.TestimonyCards[slot].Id);
            else alibi.NextClaim();
            alibiActions++;
        }

        static bool CutsceneLoaded()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).name.StartsWith("Cutscene_", StringComparison.Ordinal)) return true;
            return false;
        }

        bool AnyScreenVisible() => director && ((director.StartScreen && director.StartScreen.IsVisible) || director.HeroSelect.IsVisible || director.StoryScreen.IsVisible ||
                                                director.DossierScreen.IsVisible || director.EndingView.IsVisible ||
                                                director.AuctionView.IsOpen || director.AlibiView.IsOpen ||
                                                (director.RunScreen && director.RunScreen.IsOpen));

        string Signature()
        {
            var b = new StringBuilder();
            b.Append("сцена ").Append(SceneManager.GetActiveScene().name);
            var intro = FindFirstObjectByType<GambitIntro>();
            if (intro) b.Append(" · интро Gambit's Eye ").Append(Mathf.FloorToInt(IntroElapsed(intro)));
            if (CutsceneLoaded()) b.Append(" · катсцена ").Append(Time.frameCount / 12);
            if (director)
            {
                b.Append(" · глава ").Append(director.State.CurrentChapterId).Append(" узел ").Append(director.State.CurrentNodeId);
                if (director.StartScreen && director.StartScreen.IsVisible) b.Append(" · стартовый экран");
                if (director.HeroSelect.IsVisible) b.Append(" · выбор капитана");
                if (director.StoryScreen.IsVisible)
                    b.Append(" · экран сюжета, реплика ").Append(LineIndex != null ? LineIndex.GetValue(director.StoryScreen) : "?");
                if (director.DossierScreen.IsVisible) b.Append(" · досье");
                if (director.AuctionView.IsOpen) b.Append(" · аукцион ").Append(director.State.Coins);
                if (director.AlibiView.IsOpen) b.Append(" · алиби ").Append(alibiActions);
                if (director.RunScreen && director.RunScreen.IsOpen) b.Append(" · забег ход ").Append(moves);
                if (director.EndingView.IsVisible) b.Append(" · финальные слайды ").Append(Time.frameCount / 30);
                if (director.IsAwaitingBoardRun) b.Append(" · ждёт забег");
                if (director.IsAwaitingCutscene) b.Append(" · ждёт катсцену");
                if (!AnyScreenVisible() && !CutsceneLoaded()) b.Append(" · НИЧЕГО НЕ ПОКАЗАНО");
            }
            else b.Append(" · CampaignDirector ещё нет");
            return b.ToString();
        }

        void Break(string what)
        {
            breaks.Add(what);
            Log("ОБРЫВ " + what);
        }

        void Log(string line)
        {
            string text = "+" + (Time.realtimeSinceStartup - started).ToString("0.0") + " с  " + line;
            Debug.Log("[Walk] " + text);
            try { File.AppendAllText(reportPath, text + "\n", Encoding.UTF8); } catch { /* report is best effort */ }
        }

        void Finish()
        {
            var b = new StringBuilder("\nИТОГ\n");
            b.Append("главы: ").Append(string.Join(", ", chapters)).Append('\n');
            b.Append("узлов с выбором: ").Append(nodes).Append(", забегов: ").Append(runs).Append(", аукционов: ").Append(auctions)
             .Append(", дуэлей Алиби: ").Append(alibis).Append(", катсцен: ").Append(cutscenes).Append('\n');
            b.Append("ошибок в логе: ").Append(errors.Count).Append('\n');
            foreach (string e in errors) b.Append("  ").Append(e).Append('\n');
            b.Append("обрывов: ").Append(breaks.Count).Append('\n');
            foreach (string e in breaks) b.Append("  ОБРЫВ ").Append(e).Append('\n');
            File.AppendAllText(reportPath, b.ToString(), Encoding.UTF8);
            Debug.Log("[Walk] done, breaks " + breaks.Count + ", errors " + errors.Count);
            RestoreSave();
            int code = breaks.Count == 0 && errors.Count == 0 ? 0 : 3;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(code);
#else
            Application.Quit(code);
#endif
        }
    }
}
