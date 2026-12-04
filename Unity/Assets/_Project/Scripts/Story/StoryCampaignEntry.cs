using System;
using System.Collections;
using System.IO;
using Horse.Core;
using Horse.Gameplay.Auction;
using Horse.Gameplay.Alibi;
using Horse.Gameplay.Descent;
using Horse.Gameplay.Gambit;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Horse.Gameplay.Story
{
    /// <summary>Independent playable story entry; existing Intro and expedition scenes stay untouched.</summary>
    public sealed class StoryCampaignEntry : MonoBehaviour
    {
        public StoryState State { get; private set; }
        public AuctionBidHistory BidHistory { get; private set; }
        StoryChapter chapter;
        StoryNodeScreen story;
        HeroSelectScreen captain;
        AuctionScreen auction;
        AlibiScreen alibi;
        StoryRunScreen run;
        AlgorithmDossierScreen dossier;
        string savePath;
        string pendingNext;
        Action afterCutscene;
        bool busy, readOnlySave;
        readonly bool[] previouslyCaptured = new bool[HeroCatalog.Count];
        DescentStage descent;
        AudioSource fallVoice;

        void Start()
        {
            savePath = Path.Combine(Application.persistentDataPath, "gambit-campaign.json");
            State = new StoryState(); BidHistory = new AuctionBidHistory();
            if (File.Exists(savePath))
            {
                try { StoryMechanicsJson.Load(File.ReadAllText(savePath), out var state, out var history); State = state; BidHistory = history; }
                catch (Exception error) { Debug.LogError("Campaign save could not be read: " + error.Message); readOnlySave = true; }
            }
            chapter = StoryCatalogLoader.LoadChapter("campaign_route");
            foreach (HeroDefinition hero in HeroCatalog.All) previouslyCaptured[(int)hero.Class] = State.IsCapturedByEye(hero.Class);
            story = gameObject.AddComponent<StoryNodeScreen>();
            captain = gameObject.AddComponent<HeroSelectScreen>();
            auction = gameObject.AddComponent<AuctionScreen>();
            alibi = gameObject.AddComponent<AlibiScreen>();
            run = gameObject.AddComponent<StoryRunScreen>();
            dossier = gameObject.AddComponent<AlgorithmDossierScreen>();
            story.OnNodeEntered += Entered;
            story.OnChoiceResolved += resolution =>
            {
                ApplyWard();
                if (!string.IsNullOrEmpty(resolution.NextNodeId)) State.CurrentNodeId = resolution.NextNodeId;
                Save();
            };
            story.OnEndingReached += ShowEnding;
            auction.StateChanged += Save;
            alibi.StateChanged += Save;
            auction.Finished += Resume;
            alibi.Finished += Resume;
            run.Finished += RunFinished;
            dossier.OnContinueRequested += () => { dossier.Hide(); Resume(); };
            captain.OnCaptainConfirmed += _ => { captain.Hide(); Save(); StartCoroutine(PlayCutscene("Cutscene_Prologue", BeginStory)); };
            GambitCutscene.CutsceneFinished += CutsceneFinished;
            // The board shows the captain's own die.
            ActiveHero.Provider = () => HeroCatalog.Get(State.Captain).Id;
            descent = DescentStage.Ensure(transform, DescentDepth.ForNode(State.CurrentNodeId));
            if (SkipIntroRequested()) OpenCampaign();
            else GambitIntro.Play(transform, descent, OpenCampaign);
        }

        void OpenCampaign()
        {
            descent.Backdrop.SetChapter(DescentDepth.ForNode(State.CurrentNodeId), animate: false);
            if (State.HasChosenCaptain) BeginStory(); else captain.Show(State);
        }

        static bool SkipIntroRequested()
        {
            foreach (string arg in Environment.GetCommandLineArgs())
                if (arg == "--skip-intro") return true;
            return false;
        }

        /// <summary>Each chapter sinks the party deeper: fall through the shaft when the chapter changes.</summary>
        void SinkTo(string nodeId)
        {
            if (!descent) return;
            DescentChapter next = DescentDepth.ForNode(nodeId, descent.Backdrop.Chapter);
            if (next == descent.Backdrop.Chapter) return;
            descent.Backdrop.SetChapter(next, animate: true);
            descent.ShowDepthFor(4f);
            descent.Shake(.12f, 2.2f);
            if (!fallVoice) fallVoice = gameObject.AddComponent<AudioSource>();
            fallVoice.PlayOneShot(DescentAudio.Fall(), .8f);
        }

        void BeginStory() => OpenNode(null);

        internal StoryRunScreen RunScreen => run;
        internal DescentStage Descent => descent;

        /// <summary>Capture and trailer tooling: choose a captain and jump into a story node.</summary>
        internal void CaptureOpen(HeroClass hero, string nodeId)
        {
            State.SelectCaptain(hero);
            captain.Hide();
            busy = false;
            OpenNode(nodeId);
        }

        /// <summary>Capture only: three published testimony cards (from Story/testimony.json) for the Witness drawer.</summary>
        internal void CaptureTestimony()
        {
            State.AddTestimony(new TestimonyCard { Id = "card.warrior", Hero = HeroClass.Fighter, Title = "Щит на рычаге", Claim = "Щит дрожал не от удара." });
            State.AddTestimony(new TestimonyCard { Id = "card.wizard", Hero = HeroClass.Wizard, Title = "Поправка на сомнение", Claim = "Я узнаю свой почерк." });
            State.AddTestimony(new TestimonyCard { Id = "card.sorcerer", Hero = HeroClass.Sorcerer, Title = "Число после броска", Claim = "Линза назвала восемнадцать. Кость упала на шесть." });
        }

        void OpenNode(string nodeId)
        {
            foreach (StoryNode node in chapter.Nodes)
                if (State.HasFlag("campaign_entered_" + node.Id)) node.OnEnter.Clear();
            story.OpenChapter(chapter, State, nodeId);
        }

        void Entered(StoryNodeView view)
        {
            SinkTo(view.Node.Id);
            ApplyWard();
            State.SetFlag("campaign_entered_" + view.Node.Id);
            Save();
            // Defer until StoryNodeScreen.ShowNode finishes its own rendering.
            if (view.Node.Kind == StoryNodeKind.Auction || view.Node.Kind == StoryNodeKind.Alibi ||
                view.Node.Kind == StoryNodeKind.Run || view.Node.Id == "heart_vision")
                StartCoroutine(OpenMechanic(view));
        }

        IEnumerator OpenMechanic(StoryNodeView view)
        {
            if (busy) yield break;
            busy = true;
            yield return null;
            story.Hide();
            pendingNext = view.Node.NextNodeId;
            if (view.Node.Kind == StoryNodeKind.Auction)
                auction.Open(State, BidHistory, LoadData("Auction", "chapter_ii_lots"));
            else if (view.Node.Kind == StoryNodeKind.Alibi)
                alibi.Open(State, LoadData("Alibi", "final_claims"));
            else if (view.Node.Kind == StoryNodeKind.Run)
            {
                if (descent) run.SetChapterName(descent.Backdrop.Level.Title.ToUpperInvariant());
                run.Open(State);
                Save();
            }
            else yield return PlayCutscene("Cutscene_Heart", Resume);
        }

        public void RecordRun(RunSummary summary)
        {
            if (summary == null) throw new ArgumentNullException(nameof(summary));
            State.RecordRun(summary);
            State.AddCoins(summary.Hits);
            ApplyWard();
            Save();
        }

        void RunFinished(RunSummary summary)
        {
            RecordRun(summary);
            State.CurrentNodeId = pendingNext;
            Save();
            dossier.Show(summary, State, "Галерея предсказаний");
        }

        void ApplyWard()
        {
            // StoryRunner uses the original StoryState API; reconcile capture once after its effects.
            foreach (HeroDefinition hero in HeroCatalog.All)
            {
                if (!previouslyCaptured[(int)hero.Class] && State.IsCapturedByEye(hero.Class) && State.HasFlag(AuctionRewards.ProtectionFlag))
                {
                    State.LiberateHero(hero.Class, 99);
                    State.SetFlag(AuctionRewards.ProtectionFlag, false);
                }
                previouslyCaptured[(int)hero.Class] = State.IsCapturedByEye(hero.Class);
            }
        }

        void Resume()
        {
            busy = false;
            Save();
            if (!string.IsNullOrEmpty(pendingNext)) OpenNode(pendingNext);
        }

        IEnumerator PlayCutscene(string scene, Action completed)
        {
            afterCutscene = completed;
            if (descent) descent.Suspend(true);
            // The story scene remains active. GambitCutscene suppresses its default expedition jump
            // when its own additive scene is not active, using its existing public event contract.
            yield return SceneManager.LoadSceneAsync(scene, LoadSceneMode.Additive);
        }

        void CutsceneFinished(GambitCutscene.Chapter finished)
        {
            string scene = finished == GambitCutscene.Chapter.Prologue ? "Cutscene_Prologue" : "Cutscene_Heart";
            Action completed = afterCutscene;
            if (completed == null) return;
            afterCutscene = null;
            StartCoroutine(UnloadCutscene(scene, completed));
        }

        IEnumerator UnloadCutscene(string scene, Action completed)
        {
            yield return SceneManager.UnloadSceneAsync(scene);
            if (descent) descent.Suspend(false);
            completed();
        }

        void ShowEnding(EndingEvaluation ending)
        {
            Save();
            RectTransform frame = MechanicsUi.Frame(transform, "Ending", out Canvas canvas);
            MechanicsUi.Label(frame, ending.TitleRu, .07f, .72f, .86f, .18f, 36);
            MechanicsUi.Label(frame, ending.SummaryRu, .07f, .28f, .86f, .40f, 24);
            MechanicsUi.Button(frame, "Вернуться к выбору", .07f, .10f, .86f, .12f, () =>
            { Destroy(canvas.gameObject); OpenNode("final_choice"); });
        }

        static string LoadData(string folder, string id)
        {
            string path = Path.Combine(Application.streamingAssetsPath, folder, id + ".json");
            if (File.Exists(path)) return File.ReadAllText(path);
            TextAsset asset = Resources.Load<TextAsset>(folder + "/" + id);
            if (asset == null) throw new FileNotFoundException(folder + "/" + id);
            return asset.text;
        }

        public void Save()
        {
            if (readOnlySave || State == null || string.IsNullOrEmpty(savePath)) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(savePath));
                string temporary = savePath + ".tmp";
                File.WriteAllText(temporary, StoryMechanicsJson.Save(State, BidHistory));
                if (File.Exists(savePath)) File.Replace(temporary, savePath, null); else File.Move(temporary, savePath);
            }
            catch (Exception error) { Debug.LogError("Campaign save failed: " + error.Message); }
        }

        void OnApplicationPause(bool paused) { if (paused) Save(); }
        void OnApplicationQuit() => Save();
        void OnDestroy() { GambitCutscene.CutsceneFinished -= CutsceneFinished; }
    }
}
