using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Horse.Core;
using Horse.Gameplay.Gambit;
using Horse.Gameplay.Story.Eye;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace Horse.Gameplay.Story.Editor
{
    /// <summary>
    /// Автопроверки сюжетных экранов и CampaignDirector в Unity Editor / batchmode (по образцу PackAChecks),
    /// плюс синхронизация портретов и сюжетных ассетов PR #6 (JSON + Art/Story/*.png) в Resources для Windows .exe.
    /// </summary>
    public static class StoryScreenChecks
    {
        private static readonly string[] PortraitNames =
        {
            "Fighter", "Bard", "Wizard", "Druid", "Warlock", "Ranger", "Sorcerer", "D20"
        };

        private static readonly string[] CampaignStoryFiles =
        {
            "campaign.json",
            "prologue.json",
            "chapter1.json",
            "chapter2.json",
            "chapter3.json",
            "chapter4.json",
            "chapter5.json",
            "chapter6.json",
            "endings.slides.json",
            "auction.json",
            "alibi.json",
            "testimony.json",
            "eye_lines.json",
        };

        private static readonly string[] EndingArtFiles =
        {
            "free_fall-01.png", "free_fall-02.png",
            "perfect_roll-01.png", "perfect_roll-02.png",
            "seventh_loop-01.png", "seventh_loop-02.png",
            "witness-01.png", "witness-02.png",
        };

        [MenuItem("Tools/Story/Sync Portraits From Art")]
        public static void SyncPortraitsFromArt()
        {
            string repoRoot = Directory.GetParent(Directory.GetParent(Application.dataPath).FullName).FullName;
            string srcDir = Path.Combine(repoRoot, "Art", "DiceHeroes", "Portraits");
            string dstDir = Path.Combine(Application.dataPath, "_Project", "Scripts", "Story", "Resources", "StoryPortraits");
            Directory.CreateDirectory(dstDir);

            int copied = 0;
            for (int i = 0; i < PortraitNames.Length; i++)
            {
                string src = Path.Combine(srcDir, PortraitNames[i] + ".png");
                string dst = Path.Combine(dstDir, PortraitNames[i] + ".png");
                if (File.Exists(src))
                {
                    File.Copy(src, dst, overwrite: true);
                    copied++;
                }
            }
            AssetDatabase.Refresh();
            for (int i = 0; i < PortraitNames.Length; i++)
            {
                string assetPath = "Assets/_Project/Scripts/Story/Resources/StoryPortraits/" + PortraitNames[i] + ".png";
                ConfigureUiSprite(assetPath, 1024);
            }
            Debug.Log("StoryScreenChecks: synced and configured " + copied + " sprite portraits from Art/DiceHeroes/Portraits.");
        }

        [MenuItem("Tools/Story/Sync Campaign Content")]
        public static void SyncCampaignContent()
        {
            string repoRoot = Directory.GetParent(Directory.GetParent(Application.dataPath).FullName).FullName;
            string storySrcDir = Path.Combine(Application.dataPath, "_Project", "Story");
            string streamDir = Path.Combine(Application.streamingAssetsPath, "Story");
            string storyDstDir = Path.Combine(Application.dataPath, "_Project", "Scripts", "Story", "Resources", "Story");
            string artSrcDir = Path.Combine(repoRoot, "Art", "Story");
            string artDstDir = Path.Combine(Application.dataPath, "_Project", "Scripts", "Story", "Resources", "StoryEndings");
            Directory.CreateDirectory(storyDstDir);
            Directory.CreateDirectory(artDstDir);

            int copiedJson = 0;
            for (int i = 0; i < CampaignStoryFiles.Length; i++)
            {
                string src = Path.Combine(streamDir, CampaignStoryFiles[i]);
                if (!File.Exists(src)) src = Path.Combine(storySrcDir, CampaignStoryFiles[i]);
                string dst = Path.Combine(storyDstDir, CampaignStoryFiles[i]);
                if (File.Exists(src))
                {
                    File.Copy(src, dst, overwrite: true);
                    copiedJson++;
                }
            }

            int copiedArt = 0;
            for (int i = 0; i < EndingArtFiles.Length; i++)
            {
                string src = Path.Combine(artSrcDir, EndingArtFiles[i]);
                string dst = Path.Combine(artDstDir, EndingArtFiles[i]);
                if (File.Exists(src))
                {
                    File.Copy(src, dst, overwrite: true);
                    copiedArt++;
                }
            }

            AssetDatabase.Refresh();
            for (int i = 0; i < EndingArtFiles.Length; i++)
            {
                string assetPath = "Assets/_Project/Scripts/Story/Resources/StoryEndings/" + EndingArtFiles[i];
                ConfigureUiSprite(assetPath, 2048);
            }
            Debug.Log("StoryScreenChecks: synced " + copiedJson + " story JSON files and configured " + copiedArt + " ending slide sprites.");
        }

        [MenuItem("Tools/Story/Check Story Screens")]
        public static void Run()
        {
            RunCoreScreenChecks();
            RunCampaignDirectorChecks();
        }

        [Serializable] sealed class EyeLineCatalogCheck { public int formatVersion; public EyeLineCheck[] lines; }
        [Serializable] sealed class EyeLineCheck
        {
            public string id, trigger, text;
            public int minChapter, maxChapter, weight;
        }

        static void CheckCompactContent(CampaignManifest manifest)
        {
            var keys = new HashSet<string>(StringComparer.Ordinal)
            {
                "run.start", "run.start.boss", "fork.confident", "fork.unsure", "read", "read.streak3",
                "fooled", "bluff", "fooled.streak3", "repeat.pattern", "energy.low", "enemy.hit", "run.win",
                "run.lose", "madness.high", "hero.captured", "boss.crack", "boss.shatter", "auction.predicted",
                "auction.lost_to_player", "alibi.wrong", "alibi.contradiction"
            };
            string catalog = StoryCatalogLoader.LoadRawStoryJson("eye_lines");
            var lines = JsonUtility.FromJson<EyeLineCatalogCheck>(catalog);
            var book = EyeLineBook.FromJson(catalog);
            Require(book.Problems.Count == 0 && book.AuthoredCount == lines.lines.Length, "EyeLineBook accepts the entire catalogue");
            foreach (string trigger in keys) Require(book.IsAuthored(trigger), "Authored Eye line for " + trigger);
            Require(book.IsAuthored(EyeTrigger.RunLost, "chapter3") && book.IsAuthored(EyeTrigger.BossWins, "chapter6"),
                "Ordinary and final losses share the authored loss without mixing it into wins");
            var win = lines.lines.Where(l => l.trigger == EyeTrigger.RunWon).Select(l => l.text).ToHashSet();
            var lose = lines.lines.Where(l => l.trigger == EyeTrigger.RunLost).Select(l => l.text).ToHashSet();
            Require(win.Contains(book.Next(EyeTrigger.RunWon, "chapter3")), "Won run reads the authored win pool");
            Require(lose.Contains(book.Next(EyeTrigger.RunLost, "chapter3")), "Ordinary loss reads the authored loss pool");
            Require(lose.Contains(book.Next(EyeTrigger.BossWins, "chapter6")), "Final loss reads the authored loss pool");
            Require(!book.IsAuthored(EyeTrigger.BossWins, "chapter5"), "Boss loss is only authored in the final chapter");
            Debug.Log("EyeLineBook: IsAuthored true for all " + keys.Count + " trigger keys.");
            Require(lines.formatVersion == 1 && lines.lines.Length is >= 30 and <= 40, "Eye line format and line count");
            Require(keys.SetEquals(lines.lines.Select(l => l.trigger)), "Eye line trigger contract");
            Require(lines.lines.Select(l => l.id).Distinct().Count() == lines.lines.Length, "Unique Eye line IDs");
            foreach (var line in lines.lines)
                Require(line.text.Length is > 0 and <= 90 && line.weight > 0 && line.minChapter >= 0 &&
                    line.minChapter <= line.maxChapter && line.maxChapter <= 6, "Invalid Eye line: " + line.id);

            var levelIds = LevelCatalog.Chapter1().Select(level => level.Id).ToHashSet();
            levelIds.Add(StoryRunScreen.FinalBossLevelId);
            foreach (var entry in manifest.Chapters)
            {
                var chapter = StoryCatalogLoader.LoadChapter(entry.ChapterId);
                int runs = chapter.Nodes.Count(n => n.Kind == StoryNodeKind.Run);
                bool prologue = chapter.ChapterId == "prologue";
                Require(runs == (prologue ? 0 : 1), "Exactly one board run in " + chapter.ChapterId);
                Require(chapter.Nodes.Where(n => n.Kind == StoryNodeKind.Run).All(n => levelIds.Contains(n.RunLevelId)), "Known board IDs");
                Require(chapter.Nodes.SelectMany(n => n.Lines).All(l => l.Text.Length <= 90), "Short text in " + chapter.ChapterId);
                int longest = LongestPath(chapter, chapter.EntryNodeId);
                Require(prologue ? longest == 3 : longest is >= 4 and <= 6, "Text screen budget in " + chapter.ChapterId + ": " + longest);
                if (!prologue)
                    Require(chapter.Nodes.Any(n => n.Title == "Что мы узнали" && n.Lines.Count == 1), "Missing chapter takeaway");
            }
        }

        static int LongestPath(StoryChapter chapter, string nodeId)
        {
            if (string.IsNullOrEmpty(nodeId)) return 0;
            var node = chapter.GetNode(nodeId);
            int next = LongestPath(chapter, node.NextNodeId);
            foreach (var choice in node.Choices)
            {
                next = Math.Max(next, LongestPath(chapter, choice.NextNodeId));
                foreach (var outcome in choice.Outcomes.Values)
                    next = Math.Max(next, LongestPath(chapter, outcome.NextNodeId));
            }
            return next + (node.Kind == StoryNodeKind.Ending ? 0 : Math.Max(1, node.Lines.Count));
        }

        internal static void Click(GameObject host, string canvasName, string label)
        {
            var canvas = host.GetComponentsInChildren<Canvas>(true).Single(c => c.name == canvasName);
            var button = canvas.GetComponentsInChildren<Button>(true).Single(b => b.GetComponentInChildren<Text>().text == label);
            Require(button.gameObject.activeInHierarchy && button.interactable, "Unavailable button: " + label);
            button.onClick.Invoke();
        }

        static void DriveBoss(GameSession session)
        {
            int fooled = 0;
            for (int turn = 0; turn < 140 && session.IsRunning && fooled < EyeLens.MaxCracks; turn++)
            {
                var legal = session.GetLegalMoves();
                var prediction = session.OpenPrediction;
                var chosen = legal.FirstOrDefault(m => m.HasMark && m.Dir != prediction);
                if (chosen.HasMark && session.TryMove(chosen.Dir).Fooled) fooled++;
                if (fooled < EyeLens.MaxCracks)
                    session.TickMicros((session.Params.JumpDurationMs + 5) * 1000L);
            }
            Require(fooled == EyeLens.MaxCracks, "A player can defeat the boss by avoiding highlighted marks");
        }

        [MenuItem("Tools/Story/Check Campaign Director")]
        public static void RunCampaignDirectorChecks()
        {
            // 1. Проверка campaign.json и валидации всех 7 глав PR #6 (prologue + chapter1..6)
            CampaignManifest manifest = StoryCatalogLoader.LoadCampaignManifest();
            Require(manifest != null && manifest.Chapters.Count == 7,
                "Expected 7 chapters in campaign.json, got: " + (manifest != null ? manifest.Chapters.Count : 0));
            CheckCompactContent(manifest);

            for (int i = 0; i < manifest.Chapters.Count; i++)
            {
                CampaignChapterEntry entry = manifest.Chapters[i];
                StoryChapter ch = StoryCatalogLoader.LoadChapter(entry.ChapterId);
                Require(ch != null && ch.Nodes.Count > 0, "Failed to load PR #6 chapter: " + entry.ChapterId);
                if (!string.IsNullOrEmpty(entry.EntryNodeId))
                    Require(ch.GetNode(entry.EntryNodeId) != null,
                        "Entry node '" + entry.EntryNodeId + "' missing in " + entry.ChapterId);
            }

            // 2. Проверка endings.slides.json и всех 8 иллюстраций Art/Story/*.png
            EndingSlidesCatalog slidesCatalog = StoryCatalogLoader.LoadEndingSlides();
            StoryEnding[] allEndings =
            {
                StoryEnding.SeventhTurn, StoryEnding.FreeFall, StoryEnding.Witness, StoryEnding.PerfectRoll
            };
            for (int i = 0; i < allEndings.Length; i++)
            {
                EndingSlideDeck deck = slidesCatalog.Get(allEndings[i]);
                Require(deck != null && deck.Slides.Count == 2,
                    "Expected 2 slides in endings.slides.json for " + allEndings[i]);
                for (int s = 0; s < deck.Slides.Count; s++)
                {
                    Sprite sp = StoryCatalogLoader.LoadEndingSlideSprite(deck.Slides[s].ImagePath, allEndings[i]);
                    Require(sp != null && sp.texture != null && sp.texture.width >= 512,
                        "Ending slide PNG failed to load at full resolution: " + deck.Slides[s].ImagePath);
                }
            }

            // 3. Сквозной прогон CampaignDirector: выбор капитана → Cutscene_Prologue → prologue → chapter1 + HorseGame.StartStoryRun + RecordRun → Auction → Testimony → Cutscene_Heart → Alibi → EndingResolver + EndingSlidesScreen
            var host = new GameObject("CampaignDirectorTestHost") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                var director = host.AddComponent<CampaignDirector>();
                director.PersistToDisk = false;
                director.PlayCutscenes = true;
                director.ShowDossierAfterRun = true;

                var startedCutscenes = new List<GambitCutscene.Chapter>();
                var startedBoardRuns = new List<string>();
                Action<RunSummary> pendingRunCallback = null;
                RunSummary recordedSummary = null;
                bool auctionClosedFired = false;
                bool alibiClosedFired = false;
                EndingEvaluation completedEnding = null;

                // Проверяем интеграцию с реальными сценами катсцен и статическим GambitCutscene.CutsceneFinished
                director.CutsceneLauncher = chapter =>
                {
                    startedCutscenes.Add(chapter);
                    TriggerRealCutsceneFinished(chapter);
                    return true;
                };

                // Проверяем контракт с Ролью 1 (HorseGame.StartStoryRun)
                director.BoardRunStarter = (levelId, onFinished) =>
                {
                    startedBoardRuns.Add(levelId);
                    pendingRunCallback = onFinished;
                };

                director.OnRunRecorded += s => recordedSummary = s;
                director.OnAuctionClosed += _ => auctionClosedFired = true;
                director.OnAlibiClosed += res => alibiClosedFired = res.WitnessUnlocked;
                director.OnCampaignCompleted += ev => completedEnding = ev;

                // New games read the three opening screens before the captain and gate cutscene.
                director.StartCampaign(new StoryState(2026) { Coins = 12 }, forceRestart: true);
                Require(director.StoryScreen.CurrentView.Node.Id == "prologue.wake", "Expected the seven living dice briefing");
                Require(!director.HeroSelect.IsVisible, "Captain selection follows the briefing");
                director.StoryScreen.AdvanceLineOrContinue();
                Require(director.StoryScreen.CurrentView.Node.Id == "prologue.captain", "Expected the Eye briefing");
                director.StoryScreen.AdvanceLineOrContinue();
                Require(director.StoryScreen.CurrentView.Node.Id == "prologue.gate", "Expected the player objective");
                director.StoryScreen.SelectChoiceById("together");
                Require(director.HeroSelect.IsVisible, "Captain selection after the third screen");
                director.HeroSelect.SelectHero(HeroClass.Bard);
                director.HeroSelect.ConfirmSelection();
                Require(startedCutscenes.Count == 1 && startedCutscenes[0] == GambitCutscene.Chapter.Prologue,
                    "Expected Cutscene_Prologue after the briefing and captain");

                Require(director.CurrentChapter.ChapterId == "chapter1",
                    "Expected automatic transition from prologue to chapter1, got: " + director.CurrentChapter.ChapterId);
                Require(director.StoryScreen.CurrentView.Node.Id == "chapter1.foyer", "Expected chapter1.foyer");

                // chapter1.foyer → chapter1.board (kind="run", runLevelId="1-13") → BoardRunStarter → RunSummary → RecordRun → AlgorithmDossierScreen → chapter1.clink
                director.StoryScreen.SelectChoiceById("inspect");
                Require(director.StoryScreen.CurrentView.Node.Id == "chapter1.board", "Expected chapter1.board");
                director.StoryScreen.AdvanceLineOrContinue();

                Require(director.IsAwaitingBoardRun, "Director should await board run after chapter1.board");
                Require(startedBoardRuns.Count == 1 && startedBoardRuns[0] == "1-13",
                    "Expected BoardRunStarter call with levelId '1-13'");
                Require(pendingRunCallback != null, "Expected non-null RunSummary callback");

                RunSummary runSummary = BuildSampleRunSummary();
                pendingRunCallback.Invoke(runSummary);
                Require(!director.IsAwaitingBoardRun, "Board run should complete after RunSummary callback");
                Require(recordedSummary == runSummary, "OnRunRecorded should fire with RunSummary");
                Require(director.State.LastRun != null && director.State.LastRun.HasRun,
                    "StoryState.RecordRun should populate State.LastRun");
                Require(director.DossierScreen.IsVisible, "AlgorithmDossierScreen should open after board run");

                director.DossierScreen.Continue();
                Require(!director.DossierScreen.IsVisible, "AlgorithmDossierScreen should close on Continue");
                Require(director.StoryScreen.CurrentView.Node.Id == "chapter1.clink",
                    "Expected chapter1 to resume at chapter1.clink, got: " + director.StoryScreen.CurrentView.Node.Id);

                void EnterBoard(int chapter, string level, string destination)
                {
                    director.OpenChapter("chapter" + chapter);
                    director.StoryScreen.AdvanceLineOrContinue();
                    Require(director.StoryScreen.CurrentView.Node.Id == "chapter" + chapter + ".board",
                        "Expected a run in chapter " + chapter);
                    director.StoryScreen.AdvanceLineOrContinue();
                    Require(director.IsAwaitingBoardRun && startedBoardRuns[^1] == level, "Board ID for chapter " + chapter);
                    pendingRunCallback.Invoke(runSummary);
                    Require(director.StoryScreen.CurrentView.Node.Id == destination, "Post-run node in chapter " + chapter);
                }

                director.State.Coins = 20;
                EnterBoard(2, "1-09", "auction.lot.1");
                Require(director.AuctionView.IsOpen, "AuctionScreen should open after the Chapter II run");
                int guard = 0;
                while (director.AuctionView.IsOpen && guard++ < 6)
                {
                    if (director.AuctionView.CurrentRound != null && !director.AuctionView.CurrentRound.IsResolved)
                        director.AuctionView.SubmitBid();
                    director.AuctionView.NextLot();
                }
                Require(!director.AuctionView.IsOpen, "AuctionScreen should close after finishing all lots");
                Require(auctionClosedFired, "Expected typed AuctionScreen.Closed callback");
                Require(director.StoryScreen.CurrentView.Node.Id == "chapter2.closed",
                    "Expected chapter2 to resume at chapter2.closed, got: " + director.StoryScreen.CurrentView.Node.Id);
                Require(director.State.HasFlag("auction.won.lot.route_map") || director.State.HasClue("clue.upward_tracks"),
                    "Expected PR #7 Auction rewards bridged to PR #6 chapter2 flags/clues");

                EnterBoard(3, "1-14", "chapter3.testimony");
                for (int i = 0; i < 4; i++)
                {
                    Click(host, "WitnessHall", HeroCatalog.NameRu((HeroClass)i));
                    Click(host, "WitnessHall", "Рассказать всем");
                }
                Require(director.State.SharedTestimonyCount >= 4, "The witness panel shares four distinct cards");
                Click(host, "WitnessHall", "К голосу капитана");
                Require(director.StoryScreen.CurrentView.Node.Id == "chapter3.voice", "Witness panel resumes the chapter");

                EnterBoard(4, "1-10", "chapter4.archive");
                EnterBoard(5, "1-15", "chapter5.rings");
                Require(startedCutscenes.Count == 2 && startedCutscenes[1] == GambitCutscene.Chapter.Heart,
                    "Expected Cutscene_Heart in chapter five");

                director.OpenChapter("chapter6");
                director.StoryScreen.AdvanceLineOrContinue();
                Require(director.StoryScreen.CurrentView.Node.Id == "chapter6.board", "Expected the final boss node");
                director.StoryScreen.AdvanceLineOrContinue();
                Require(director.IsAwaitingBoardRun, "Campaign awaits the boss");
                var boss = director.BoardRunView;
                boss.Session.SpendEnergy(boss.Session.Energy);
                Require(!director.AlibiView.IsOpen && !director.EndingView.IsVisible, "Defeat waits for a decision");
                Click(host, "EyeDefeat", "Повторить бой");
                var cracks = new List<int>();
                int shatters = 0;
                director.EyeView.Beat += (beat, _) =>
                {
                    if (beat.Trigger == EyeTrigger.LensCrack) cracks.Add(director.EyeView.Lens.Cracks);
                    if (beat.Trigger == EyeTrigger.LensShattered) shatters++;
                };
                DriveBoss(boss.Session);
                Require(cracks.SequenceEqual(new[] { 1, 2, 3, 4 }) && shatters == 1, "Five foiled forecasts break the lens");
                boss.EndRun(immediate: true);

                Require(director.AlibiView.Duel != null, "PR #7/#8 AlibiScreen should open on alibi.claim.1");
                int claimIdx = -1;
                for (int i = 0; i < director.AlibiView.Duel.Claims.Count; i++)
                {
                    if (string.Equals(director.AlibiView.Duel.Claims[i].AlibiTag, "captain_alone_decided", StringComparison.OrdinalIgnoreCase))
                    {
                        claimIdx = i;
                        break;
                    }
                }
                Require(claimIdx >= 0, "Expected claim with alibiTag 'captain_alone_decided' in alibi.json");
                AlibiAnswer answer = director.AlibiView.Duel.Answer(claimIdx, "card.bard");
                Require(answer == AlibiAnswer.Contradiction,
                    "Expected enriched PR #6 card.bard to prove contradiction in PR #7/#8 AlibiDuel, got: " + answer);
                director.AlibiView.Close();

                Require(alibiClosedFired, "Expected typed AlibiScreen.Closed with WitnessUnlocked=true");
                Require(director.State.AlibiContradictionFound, "AlibiContradictionFound should be true after AlibiScreen");
                Require(director.StoryScreen.CurrentView.Node.Id == "chapter6.decision",
                    "Expected chapter6 to resume at chapter6.decision, got: " + director.StoryScreen.CurrentView.Node.Id);

                // All seven rolls happen in one ritual panel before the final takeaway.
                director.StoryScreen.SelectChoiceById("rewrite");
                string[] intentions =
                {
                    "Я останусь у рычага.", "Каждому — своя строка.", "Записывать исход после броска.",
                    "Отпустить тех, кто устал.", "Дать покровителю право возразить.",
                    "Оставить дорогу тем, кто придёт.", "Отпустить обод, когда все готовы."
                };
                foreach (string intention in intentions)
                    Click(host, "WitnessRitual", intention);
                Click(host, "WitnessRitual", "Закончить обряд");
                Require(director.StoryScreen.CurrentView.Node.Id == "chapter6.release", "Final chapter takeaway after all seven rolls");
                director.StoryScreen.SelectChoiceById("accept");
                director.StoryScreen.AdvanceLineOrContinue();

                EndingEvaluation witnessEval = EndingResolver.Resolve(director.State);
                Require(witnessEval.Ending == StoryEnding.Witness, "Expected Witness ending with 4 cards + Alibi contradiction");
                Require(director.EndingView.IsVisible && director.EndingView.SlideCount == 2,
                    "EndingSlidesScreen should show 2 slides for Witness");
                Require(director.EndingView.CurrentSlideSprite != null && director.EndingView.CurrentSlideSprite.texture.width >= 512,
                    "EndingSlidesScreen should display real Art/Story PNG slide 1");
                director.EndingView.NextOrFinish();
                Require(director.EndingView.CurrentSlideIndex == 1, "Expected advance to slide 2");
                Require(director.EndingView.CurrentSlideSprite != null && director.EndingView.CurrentSlideSprite.texture.width >= 512,
                    "EndingSlidesScreen should display real Art/Story PNG slide 2");
                director.EndingView.NextOrFinish();
                Require(!director.EndingView.IsVisible && completedEnding != null && completedEnding.Ending == StoryEnding.Witness,
                    "Expected OnCampaignCompleted(Witness) after final slide");

                EndingEvaluation loopEval = director.ResolveAndShowEnding(EndingChoice.SealAgain);
                Require(loopEval.Ending == StoryEnding.SeventhTurn && director.EndingView.SlideCount == 2,
                    "Expected SeventhTurn ending slides");
                director.EndingView.Finish();

                EndingEvaluation fallEval = director.ResolveAndShowEnding(EndingChoice.ShatterHeart);
                Require(fallEval.Ending == StoryEnding.FreeFall && director.EndingView.SlideCount == 2,
                    "Expected FreeFall ending slides");
                director.EndingView.Finish();

                var doomedState = new StoryState(77) { TeamUnity = 10 };
                for (int h = 0; h < HeroCatalog.Count; h++) doomedState.SetMadness((HeroClass)h, 85);
                director.StartCampaign(doomedState, forceRestart: false);
                EndingEvaluation perfectEval = director.ResolveAndShowEnding(EndingChoice.SealAgain);
                Require(perfectEval.Ending == StoryEnding.PerfectRoll && director.EndingView.SlideCount == 2,
                    "Expected PerfectRoll ending slides");
                director.EndingView.Finish();

                Debug.Log("CampaignDirectorChecks PASSED: three opening screens, six runs, Eye lines, boss (loss, retry, five foiled forecasts), testimony, seven ritual rolls, and ending slides.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        private static void RunCoreScreenChecks()
        {
            var host = new GameObject("StoryScreensTestHost") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                // 1. Проверка загрузки всех 8 портретов
                for (int i = 0; i < PortraitNames.Length; i++)
                {
                    Sprite sp = StoryPortraitLoader.Load(PortraitNames[i]);
                    Require(sp != null && sp.texture != null && sp.texture.width >= 64,
                        "Portrait failed to load: " + PortraitNames[i]);
                }

                // 2. Проверка HeroSelectScreen (7 героев, пассивки, выбор капитана)
                var state = new StoryState(2026);
                var heroScreen = host.AddComponent<HeroSelectScreen>();
                HeroClass? confirmedCaptain = null;
                int highlights = 0;
                heroScreen.OnHeroHighlighted += _ => highlights++;
                heroScreen.OnCaptainConfirmed += cap => confirmedCaptain = cap;

                heroScreen.Show(state);
                Require(heroScreen.IsVisible, "HeroSelectScreen should be visible after Show");
                for (int h = 0; h < HeroCatalog.Count; h++)
                    heroScreen.SelectHero((HeroClass)h);
                Require(highlights >= HeroCatalog.Count, "Expected highlight events for all 7 heroes");

                heroScreen.SelectHero(HeroClass.Bard);
                heroScreen.ConfirmSelection();
                Require(confirmedCaptain == HeroClass.Bard, "OnCaptainConfirmed should fire Bard");
                Require(state.HasChosenCaptain && state.Captain == HeroClass.Bard, "StoryState captain should be Bard");
                Require(!heroScreen.IsVisible, "HeroSelectScreen should hide after ConfirmSelection");

                // 3. Проверка StoryNodeScreen + example_chapter.json + 3D DiceHero_D20 roll
                var storyScreen = host.AddComponent<StoryNodeScreen>();
                int nodesEntered = 0;
                D20RollResult lastRoll = null;
                string requestedLevel = null;
                string completedChapter = null;
                storyScreen.OnNodeEntered += _ => nodesEntered++;
                storyScreen.OnD20Rolled += r => lastRoll = r;
                storyScreen.OnBoardRunRequested += lvl => requestedLevel = lvl;
                storyScreen.OnChapterCompleted += ch => completedChapter = ch;

                storyScreen.OpenChapterById(StoryCatalogLoader.DefaultExampleChapterId, state);
                Require(storyScreen.IsVisible, "StoryNodeScreen should be visible");
                Require(storyScreen.RollVisualStage != null && storyScreen.RollVisualStage.IsUsingDiceHeroModel,
                    "Expected D20RollVisualStage to load DiceHero_D20.fbx in Editor");

                // Пролистываем реплики первого узла и делаем D20-бросок проверки Алиби
                storyScreen.AdvanceLineOrContinue();
                storyScreen.SelectChoiceById("check_alibi_now");
                Require(lastRoll != null && storyScreen.IsRollOverlayOpen, "D20 roll overlay should open on roll choice");
                storyScreen.RollVisualStage.Tick(0.4f);
                storyScreen.SkipRollAndContinue();
                Require(!storyScreen.IsRollOverlayOpen, "Roll overlay should close after continue");
                Require(storyScreen.CurrentView.Node.Id == "market_auction_medallion", "Should advance to Auction node");

                // Узел Аукциона: перебиваем ставку монетами
                storyScreen.AdvanceLineOrContinue();
                storyScreen.SelectChoiceById("bid_coins");
                Require(state.HasWonLot("lot_captain_medallion"), "Auction lot should be won");
                Require(state.HasTestimony("wit_bard_song"), "Witness card should be granted");
                Require(storyScreen.CurrentView.Node.Id == "market_nightfall", "Should advance to run node");

                // Финал главы с запросом уровня 1-05
                storyScreen.AdvanceLineOrContinue();
                storyScreen.AdvanceLineOrContinue();
                Require(requestedLevel == "1-05", "Expected board run request for level 1-05, got: " + requestedLevel);
                Require(completedChapter == StoryCatalogLoader.DefaultExampleChapterId, "Expected chapter completion callback");
                Require(nodesEntered == 3, "Expected 3 entered nodes, got: " + nodesEntered);

                // 4. Проверка «Досье Алгоритма» (AlgorithmDossierScreen)
                var dossier = host.AddComponent<AlgorithmDossierScreen>();
                bool continued = false;
                dossier.OnContinueRequested += () => continued = true;

                var snap = new AlgorithmSnapshot
                {
                    HasRun = true,
                    LevelId = "1-05",
                    Distance = 42,
                    Score = 880,
                    ReadCount = 17,
                    FooledCount = 8,
                    GuessedPercent = 68,
                    BluffCount = 2,
                    BestFooledStreak = 2,
                    Style = PlayStyle.RightHanded,
                };
                state.RecordAlgorithmSnapshot(snap, applyStoryFallout: false);
                dossier.ShowSnapshot(snap, state, "Глава II — Рынок последнего шанса");
                Require(dossier.IsVisible, "AlgorithmDossierScreen should be visible");
                Require(dossier.LastHeadline == "Глаз угадал тебя на 68%",
                    "Unexpected dossier headline: " + dossier.LastHeadline);
                dossier.Continue();
                Require(continued && !dossier.IsVisible, "AlgorithmDossierScreen should fire OnContinueRequested and hide");

                // 5. Проверка JSON-сохранения StoryState
                string savedJson = state.ToJson(false);
                StoryState loaded = StoryState.FromJson(savedJson);
                Require(loaded.ToJson(false) == savedJson, "StoryState JSON round-trip mismatch");

                Debug.Log("StoryScreenChecks PASSED: portraits, HeroSelectScreen, StoryNodeScreen (DiceHero_D20), AlgorithmDossierScreen, JSON save.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        private static void TriggerRealCutsceneFinished(GambitCutscene.Chapter chapter)
        {
            string sceneName = chapter == GambitCutscene.Chapter.Prologue ? "Cutscene_Prologue" : "Cutscene_Heart";
            var preview = EditorSceneManager.OpenPreviewScene("Assets/_Project/Scenes/" + sceneName + ".unity");
            try
            {
                GambitCutscene cutscene = null;
                foreach (GameObject root in preview.GetRootGameObjects())
                    if (root.TryGetComponent(out GambitCutscene found)) cutscene = found;
                Require(cutscene != null, "GambitCutscene missing in scene: " + sceneName);
                cutscene.Skip();
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(preview);
            }
        }

        private static RunSummary BuildSampleRunSummary()
        {
            RunSummary captured = null;
            var session = new GameSession(2026);
            session.OnGameOver += s => captured = s;
            session.Start();
            for (int i = 0; i < 8 && session.IsRunning; i++)
            {
                var moves = session.GetLegalMoves();
                if (moves.Count == 0) break;
                session.TryMove(moves[i % moves.Count].Dir);
                session.Tick(0.45f);
            }
            if (session.IsRunning) session.Quit();
            Require(captured != null, "Expected GameSession to emit RunSummary");
            return captured;
        }

        private static void ConfigureUiSprite(string assetPath, int maxSize)
        {
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null) return;
            bool dirty = false;
            if (importer.textureType != TextureImporterType.Sprite) { importer.textureType = TextureImporterType.Sprite; dirty = true; }
            if (!importer.alphaIsTransparency) { importer.alphaIsTransparency = true; dirty = true; }
            if (importer.mipmapEnabled) { importer.mipmapEnabled = false; dirty = true; }
            if (importer.maxTextureSize > maxSize) { importer.maxTextureSize = maxSize; dirty = true; }
            if (dirty) importer.SaveAndReimport();
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("StoryScreenChecks: " + message);
        }
    }
}
