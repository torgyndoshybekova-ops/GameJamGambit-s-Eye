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

namespace Horse.Gameplay.Story
{
    /// <summary>
    /// Automated play-through of the whole campaign, for the build and for the Editor:
    /// Intro → hero select → prologue → chapters I–VI (runs, Auction, Witness, Alibi) → cutscenes → ending slides.
    /// Start with <c>--gambit-walkthrough=&lt;report.txt&gt;</c> (optionally <c>--walk-choice=last</c> to take the last
    /// open choice instead of the first). It presses what a player would press on each screen, writes every transition
    /// to the report, and records a break (ОБРЫВ) when nothing on screen moves for <see cref="StallSeconds"/>.
    /// The player's own save is moved aside for the run and put back afterwards.
    /// </summary>
    public sealed class CampaignWalkthrough : MonoBehaviour
    {
        const float StallSeconds = 40f, TotalSeconds = 1800f, Step = .2f;
        const int MovesPerRun = 12;

        string reportPath, savePath, backupPath;
        bool takeLast, finished, completed;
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
            if (!director || FindFirstObjectByType<GambitIntro>() || CutsceneLoaded()) return;

            if (director.StartScreen && director.StartScreen.IsVisible)
            {
                if (!completed) { Log("стартовый экран → «Играть»"); director.StartScreen.Play(); }
                return;
            }

            if (director.HeroSelect.IsVisible)
            {
                director.HeroSelect.SelectHero(HeroClass.Wizard);
                director.HeroSelect.ConfirmSelection();
                Log("выбран капитан: Волшебник");
                return;
            }
            if (director.EndingView.IsVisible) { director.EndingView.NextOrFinish(); return; }
            if (director.DossierScreen.IsVisible) { Log("досье Алгоритма → дальше"); director.DossierScreen.Continue(); return; }

            AuctionScreen auction = director.AuctionView;
            if (auction.IsOpen)
            {
                if (auction.CurrentRound != null && !auction.CurrentRound.IsResolved) auction.SubmitBid();
                else auction.NextLot();
                return;
            }

            AlibiScreen alibi = director.AlibiView;
            if (alibi.IsOpen) { AnswerAlibi(alibi); return; }

            StoryRunScreen run = director.RunScreen;
            if (run && run.IsOpen)
            {
                if (moves++ < MovesPerRun) run.CaptureMove(moves * 7 + moves / 3);
                else run.CaptureQuit();
                return;
            }

            StoryNodeScreen story = director.StoryScreen;
            if (story.IsVisible)
            {
                if (story.IsRollOverlayOpen) { story.SkipRollAndContinue(); return; }
                var view = CurrentView?.GetValue(story) as StoryNodeView;
                if (view == null) return;
                int line = LineIndex != null ? (int)LineIndex.GetValue(story) : 0;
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
            if (FindFirstObjectByType<GambitIntro>()) b.Append(" · интро Gambit's Eye");
            if (CutsceneLoaded()) b.Append(" · катсцена");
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
