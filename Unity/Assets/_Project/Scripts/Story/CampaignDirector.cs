using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Horse.Core;
using Horse.Gameplay.Alibi;
using Horse.Gameplay.Auction;
using Horse.Gameplay.Descent;
using Horse.Gameplay.Gambit;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Horse.Gameplay.Story
{
    /// <summary>
    /// Контракт запуска забега по доске для Роли 1 (HorseGame.StartStoryRun):
    /// принимает levelId (например "1-13") и коллбек завершения с RunSummary.
    /// </summary>
    public delegate void StoryRunStarter(string levelId, Action<RunSummary> onCompleted);

    /// <summary>
    /// Главный дирижёр сюжетной кампании Gambit's Eye (только Scripts/Story/*):
    /// - Читает campaign.json и prologue/chapter1..6.json из PR #6 через StoryCatalogLoader;
    /// - Показывает узлы в StoryNodeScreen (и выбор капитана в HeroSelectScreen);
    /// - На OnBoardRunRequested вызывает HorseGame.StartStoryRun (контракт с Ролью 1; фолбэк StoryRunScreen),
    ///   передаёт RunSummary в StoryState.RecordRun и открывает AlgorithmDossierScreen;
    /// - Узлы аукциона / алиби перенаправляет в AuctionScreen / AlibiScreen из PR #7/#8 (AuctionScreenContext / AlibiScreenContext / Closed);
    /// - Воспроизводит аддитивные катсцены Cutscene_Prologue / Cutscene_Heart по GambitCutscene.CutsceneFinished;
    /// - В финале вызывает EndingResolver и показывает иллюстрированные слайды endings.slides.json + Art/Story/*.png.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed partial class CampaignDirector : MonoBehaviour
    {
        public const string DefaultSaveFileName = "gambit-campaign.json";
        private const string FlagBriefingDone = "director_briefing_done";
        private const string FlagCutscenePrologue = "director_cutscene_prologue_done";
        private const string FlagCutsceneHeart = "director_cutscene_heart_done";
        private const string FlagNodeEnteredPrefix = "director_entered_";

        // Сохраняем сериализованные поля PR #8 для сцены StoryCampaign.unity
        [SerializeField] private TextAsset auctionCatalog;
        [SerializeField] private TextAsset alibiCatalog;
        [SerializeField] private TextAsset testimonyCatalog;
        [SerializeField] private bool autoStartOnPlay = true;
        [SerializeField] private bool playCutscenes = true;
        [SerializeField] private bool showDossierAfterRun = true;
        [SerializeField] private bool persistToDisk = true;
        [SerializeField] private GameObject diceHeroD20Prefab;

        public event Action<StoryChapter> OnChapterStarted;
        public event Action<string> OnBoardRunStarted;
        public event Action<RunSummary> OnRunRecorded;
        public event Action<AuctionScreenResult> OnAuctionClosed;
        public event Action<AlibiScreenResult> OnAlibiClosed;
        public event Action<GambitCutscene.Chapter> OnCutsceneStarted;
        public event Action<EndingEvaluation> OnEndingResolved;
        public event Action<EndingEvaluation> OnCampaignCompleted;
        public event Action OnCampaignCancelled;

        /// <summary>Явный делегат запуска доски (Роль 1 может задать director.BoardRunStarter = horseGame.StartStoryRun).</summary>
        public StoryRunStarter BoardRunStarter { get; set; }

        /// <summary>
        /// Опциональный запускатель катсцены (если возвращает true, CampaignDirector ждёт GambitCutscene.CutsceneFinished).
        /// По умолчанию аддитивно загружает Cutscene_Prologue / Cutscene_Heart через SceneManager.LoadSceneAsync.
        /// </summary>
        public Func<GambitCutscene.Chapter, bool> CutsceneLauncher { get; set; }

        public bool AutoStartOnPlay { get => autoStartOnPlay; set => autoStartOnPlay = value; }
        public bool PlayCutscenes { get => playCutscenes; set => playCutscenes = value; }
        public bool ShowDossierAfterRun { get => showDossierAfterRun; set => showDossierAfterRun = value; }
        public bool PersistToDisk { get => persistToDisk; set => persistToDisk = value; }

        public CampaignManifest Manifest { get; private set; }
        public EndingSlidesCatalog EndingSlides { get; private set; }
        public StoryState State { get; private set; }
        public AuctionBidHistory BidHistory { get; private set; }
        public StoryChapter CurrentChapter { get; private set; }
        public bool IsRunning { get; private set; }
        public bool IsAwaitingBoardRun { get; private set; }
        public bool IsAwaitingCutscene => _afterCutscene != null;

        public HeroSelectScreen HeroSelect => _heroSelect;
        public StoryNodeScreen StoryScreen => _storyScreen;
        public AlgorithmDossierScreen DossierScreen => _dossierScreen;
        public AuctionScreen AuctionView => _auctionScreen;
        public AlibiScreen AlibiView => _alibiScreen;
        public EndingSlidesScreen EndingView => _endingSlidesScreen;
        public CampaignTrialPanels TrialPanels => _trialPanels;

        private HeroSelectScreen _heroSelect;
        private StoryNodeScreen _storyScreen;
        private AlgorithmDossierScreen _dossierScreen;
        private AuctionScreen _auctionScreen;
        private AlibiScreen _alibiScreen;
        private StoryRunScreen _fallbackRunScreen;
        private EndingSlidesScreen _endingSlidesScreen;
        private CampaignTrialPanels _trialPanels;

        private HorseGame _horseGame;
        private string _savePath;
        private bool _initialized;
        private bool _mechanicBusy;
        private bool _readOnlySave;
        private readonly bool[] _previouslyCaptured = new bool[HeroCatalog.Count];

        private string _pendingResumeChapterId = string.Empty;
        private string _pendingResumeNodeId = string.Empty;
        private string _activeCutsceneScene = string.Empty;
        private Action _afterCutscene;

        // Standalone story scene only (no Ride host): the shaft the party falls down between chapters.
        private DescentStage _descent;
        private AudioSource _fallVoice;
        private StoryStartScreen _startScreen;
        private const string FlagCampaignCompleted = "director_campaign_completed";
        // «Главное меню» reloads the scene; the intro is not played again on that reload.
        private static bool _skipIntroOnce;

        // Каноническая привязка 7 карт показаний PR #6 (chapter3.json / testimony.json) к 3 утверждениям Глаза (alibi.json / final_claims.json)
        private static readonly Dictionary<string, (string AlibiTag, string ContradictsTag)> CardTagMap =
            new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase)
            {
                { "card.warrior", ("team_signal", "captain_alone_decided") },
                { "card.bard", ("shared_oath", "captain_alone_decided") },
                { "card.wizard", ("possible_outcomes", "eye_infallible") },
                { "card.druid", ("earlier_expedition", "first_descent") },
                { "card.warlock", ("doubt_is_allowed", "eye_infallible") },
                { "card.ranger", ("earlier_expedition", "first_descent") },
                { "card.sorcerer", ("prediction_is_fallible", "eye_infallible") },
            };

        private void Awake()
        {
            EnsureInitialized();
        }

        private void Start()
        {
            if (!autoStartOnPlay || IsRunning) return;
            // Ride hosts the campaign on its own board. Standalone (StoryCampaign.unity) the story gets its own stage:
            // the descent shaft, the captain's die on the 3D board and the Gambit's Eye intro before the first screen.
            if (_horseGame != null)
            {
                StartCampaign();
                return;
            }
            ActiveHero.Provider = () => HeroCatalog.Get(State.Captain).Id;
            _descent = DescentStage.Ensure(transform, DescentDepth.ForChapter(State.CurrentChapterId));
            BuildStartScreen();
            bool skipIntro = _skipIntroOnce || SkipIntroRequested();
            _skipIntroOnce = false;
            if (skipIntro) ShowStartScreen();
            else GambitIntro.Play(transform, _descent, ShowStartScreen);
        }

        // ------------------------------------------------------------------ Стартовый экран и пауза (StoryCampaign.unity)

        internal StoryStartScreen StartScreen => _startScreen;

        private void BuildStartScreen()
        {
            _startScreen = GetOrAdd<StoryStartScreen>();
            _startScreen.PlayRequested += PlayFromStartScreen;
            _startScreen.MenuRequested += ReturnToStartScreen;
            _startScreen.CampaignActive = () => IsRunning || IsAwaitingBoardRun || _mechanicBusy;
            _startScreen.PauseBlocked = () => FindFirstObjectByType<GambitIntro>() != null || IsAwaitingCutscene ||
                                              _heroSelect.IsVisible || EvidenceDrawerOpen();
            OnCampaignCancelled += ShowStartScreen;
            OnCampaignCompleted += _ =>
            {
                State.SetFlag(FlagCampaignCompleted, true);
                Save();
                _endingSlidesScreen.Hide();
                ShowStartScreen();
            };
        }

        private bool EvidenceDrawerOpen()
        {
            FieldInfo drawer = typeof(StoryNodeScreen).GetField("_evidenceDrawerRoot", BindingFlags.Instance | BindingFlags.NonPublic);
            return drawer?.GetValue(_storyScreen) is GameObject root && root && root.activeSelf;
        }

        private void ShowStartScreen()
        {
            if (_descent) _descent.Backdrop.SetChapter(DescentDepth.ForChapter(State.CurrentChapterId), animate: false);
            _heroSelect.Hide();
            // Scripted captures go straight on, as if «Играть» was pressed.
            if (FindFirstObjectByType<GambitCapture>()) { PlayFromStartScreen(); return; }
            _startScreen.Show();
        }

        private void PlayFromStartScreen()
        {
            _startScreen.Hide();
            // A finished campaign starts over; an unfinished one continues from its save.
            if (State.HasFlag(FlagCampaignCompleted)) ResetAndRestartCampaign();
            else StartCampaign();
        }

        private void ReturnToStartScreen()
        {
            Save();
            _skipIntroOnce = true;
            SceneManager.LoadScene(gameObject.scene.name);
        }

        private static bool SkipIntroRequested()
        {
            foreach (string arg in Environment.GetCommandLineArgs())
                if (arg == "--skip-intro") return true;
            return false;
        }

        /// <summary>Each chapter sinks the party deeper: fall through the shaft when the chapter changes.</summary>
        private void SinkTo(string chapterId)
        {
            if (!_descent) return;
            DescentChapter next = DescentDepth.ForChapter(chapterId, _descent.Backdrop.Chapter);
            if (next == _descent.Backdrop.Chapter) return;
            _descent.Backdrop.SetChapter(next, animate: true);
            _descent.ShowDepthFor(4f);
            _descent.Shake(.12f, 2.2f);
            if (!_fallVoice) _fallVoice = gameObject.AddComponent<AudioSource>();
            _fallVoice.PlayOneShot(DescentAudio.Fall(), .8f);
        }

        private void OnApplicationPause(bool paused) { if (paused) Save(); }
        private void OnApplicationQuit() => Save();

        private void OnDestroy()
        {
            GambitCutscene.CutsceneFinished -= HandleCutsceneFinished;
            ReleaseEye();
        }

        /// <summary>Инициализирует экраны, читает campaign.json и endings.slides.json, подписывается на события.</summary>
        public void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;

            _savePath = Path.Combine(Application.persistentDataPath, DefaultSaveFileName);
            _horseGame = GetComponent<HorseGame>() ?? FindFirstObjectByType<HorseGame>();

            Manifest = StoryCatalogLoader.LoadCampaignManifest();
            EndingSlides = StoryCatalogLoader.LoadEndingSlides();

            State = new StoryState();
            BidHistory = new AuctionBidHistory();
            if (persistToDisk) TryLoadSave();
            SyncCapturedSnapshot();

            _heroSelect = GetOrAdd<HeroSelectScreen>();
            _storyScreen = GetOrAdd<StoryNodeScreen>();
            _dossierScreen = GetOrAdd<AlgorithmDossierScreen>();
            _auctionScreen = GetOrAdd<AuctionScreen>();
            _alibiScreen = GetOrAdd<AlibiScreen>();
            _fallbackRunScreen = GetOrAdd<StoryRunScreen>();
            _endingSlidesScreen = GetOrAdd<EndingSlidesScreen>();
            _trialPanels = GetOrAdd<CampaignTrialPanels>();

            if (diceHeroD20Prefab != null)
                _storyScreen.SetD20Prefab(diceHeroD20Prefab);

            _heroSelect.OnCaptainConfirmed += HandleCaptainConfirmed;
            _heroSelect.OnBackRequested += HandleHeroSelectCancelled;

            _storyScreen.OnNodeEntered += HandleNodeEntered;
            _storyScreen.OnChoiceResolved += HandleChoiceResolved;
            _storyScreen.OnBoardRunRequested += HandleBoardRunRequested;
            _storyScreen.OnEndingReached += HandleEndingReached;
            _storyScreen.OnChapterCompleted += HandleChapterCompleted;

            _auctionScreen.StateChanged += HandleMechanicStateChanged;
            _auctionScreen.Closed += HandleAuctionClosed;

            _alibiScreen.StateChanged += HandleMechanicStateChanged;
            _alibiScreen.Closed += HandleAlibiClosed;

            _fallbackRunScreen.Finished += HandleBoardRunCompleted;
            _dossierScreen.OnContinueRequested += HandleDossierContinued;

            _endingSlidesScreen.OnFinished += HandleEndingSlidesFinished;
            _endingSlidesScreen.OnRestartRequested += ResetAndRestartCampaign;

            GambitCutscene.CutsceneFinished += HandleCutsceneFinished;
            InitializeEye();
        }

        /// <summary>Запускает или продолжает кампанию Gambit's Eye (prologue → chapter1..chapter6 → финал).</summary>
        public void StartCampaign(StoryState externalState = null, bool forceRestart = false)
        {
            EnsureInitialized();
            IsRunning = true;
            _mechanicBusy = false;
            IsAwaitingBoardRun = false;

            if (forceRestart)
            {
                State = externalState ?? new StoryState();
                BidHistory = new AuctionBidHistory();
                SyncCapturedSnapshot();
                Save();
            }
            else if (externalState != null)
            {
                State = externalState;
                SyncCapturedSnapshot();
            }

            bool afterPrologue = Manifest.IndexOfChapter(State.CurrentChapterId) > 0;
            if (!State.HasChosenCaptain && (afterPrologue || State.HasFlag(FlagBriefingDone)))
            {
                _heroSelect.Show(State);
                return;
            }
            BeginOrResumeStory();
        }

        /// <summary>Открывает конкретную главу (например "prologue", "chapter1".."chapter6") и узел.</summary>
        public void OpenChapter(string chapterId, string startNodeId = null)
        {
            EnsureInitialized();
            if (string.IsNullOrWhiteSpace(chapterId))
                throw new ArgumentException("Пустой chapterId", nameof(chapterId));

            // Перед Главой V «Сердце Глаза» один раз проигрываем катсцену Cutscene_Heart
            if (string.Equals(chapterId, "chapter5", StringComparison.OrdinalIgnoreCase) &&
                !State.HasFlag(FlagCutsceneHeart) &&
                string.IsNullOrEmpty(startNodeId))
            {
                State.SetFlag(FlagCutsceneHeart, true);
                Save();
                PlayCutsceneOrContinue(GambitCutscene.Chapter.Heart, () => OpenChapterImmediate(chapterId, startNodeId));
                return;
            }

            OpenChapterImmediate(chapterId, startNodeId);
        }

        /// <summary>Останавливает активный показ экранов кампании и сохраняет прогресс.</summary>
        public void StopCampaign()
        {
            if (!_initialized) return;
            IsRunning = false;
            _mechanicBusy = false;
            IsAwaitingBoardRun = false;
            _storyScreen?.Hide();
            _heroSelect?.Hide();
            _dossierScreen?.Hide();
            _endingSlidesScreen?.Hide();
            _trialPanels?.Hide();
            _fallbackRunScreen?.Hide();
            _eye?.Detach();
            _finalEyeRunActive = false;
            HideEyeDefeat();
            Save();
        }

        /// <summary>Сбрасывает прогресс кампании и удаляет локальное сохранение.</summary>
        public void ResetCampaign()
        {
            EnsureInitialized();
            State = new StoryState();
            BidHistory = new AuctionBidHistory();
            CurrentChapter = null;
            _pendingResumeChapterId = string.Empty;
            _pendingResumeNodeId = string.Empty;
            SyncCapturedSnapshot();
            _eye?.ForgetCampaign();
            if (persistToDisk && !string.IsNullOrEmpty(_savePath) && File.Exists(_savePath))
            {
                try { File.Delete(_savePath); }
                catch (Exception ex) { Debug.LogWarning("CampaignDirector: delete save failed: " + ex.Message); }
            }
        }

        /// <summary>Записывает RunSummary в StoryState (совместимый метод контракта PR #8).</summary>
        public void RecordRun(RunSummary summary)
        {
            if (summary == null) throw new ArgumentNullException(nameof(summary));
            EnsureInitialized();
            State.RecordRun(summary);
            State.AddCoins(Math.Max(0, summary.Hits));
            ReconcileCaptureWard();
            Save();
        }

        /// <summary>Принимает RunSummary от внешнего хоста (HorseGame.StartStoryRun), обновляет StoryState и открывает Досье.</summary>
        public void CompleteBoardRun(RunSummary summary)
        {
            if (summary == null) throw new ArgumentNullException(nameof(summary));
            HandleBoardRunCompleted(summary);
        }

        /// <summary>Принудительно показывает финальные слайды по формуле EndingResolver (для тестов/отладки).</summary>
        public EndingEvaluation ResolveAndShowEnding(EndingChoice? explicitChoice = null)
        {
            EnsureInitialized();
            EndingEvaluation resolved = EndingResolver.Resolve(State, explicitChoice);
            ShowEndingSlides(resolved);
            return resolved;
        }

        // ------------------------------------------------------------------ Поток глав

        private void BeginOrResumeStory()
        {
            bool hasSavedChapter = !string.IsNullOrEmpty(State.CurrentChapterId)
                                && Manifest.IndexOfChapter(State.CurrentChapterId) >= 0;

            if (State.HasFlag(FlagBriefingDone) && (!hasSavedChapter || State.CurrentChapterId == "prologue"))
                BeginChapterOne();
            else if (hasSavedChapter)
                OpenChapterImmediate(State.CurrentChapterId, State.CurrentNodeId);
            else
                OpenInitialChapter();
        }

        private void BeginChapterOne()
        {
            // The Eye intro (GambitIntro) is the only opening of the game: the dice-on-the-steps prologue
            // cutscene is no longer played, the captain goes straight into chapter I.
            if (!State.HasFlag(FlagCutscenePrologue))
            {
                State.SetFlag(FlagCutscenePrologue, true);
                Save();
            }
            OpenChapter("chapter1");
        }

        private void OpenInitialChapter()
        {
            CampaignChapterEntry first = Manifest.Chapters.Count > 0
                ? Manifest.Chapters[0]
                : new CampaignChapterEntry("prologue", "prologue.wake");
            OpenChapterImmediate(first.ChapterId, first.EntryNodeId);
        }

        private void OpenChapterImmediate(string chapterId, string startNodeId)
        {
            StoryChapter loaded = StoryCatalogLoader.LoadChapter(chapterId);
            CurrentChapter = loaded;

            // Очищаем уже выполненные onEnter в текущей главе, чтобы не дублировать улики/карты при возврате
            for (int i = 0; i < loaded.Nodes.Count; i++)
            {
                StoryNode n = loaded.Nodes[i];
                if (State.HasFlag(EnteredFlagKey(loaded.ChapterId, n.Id)))
                    n.OnEnter.Clear();
            }

            string targetNode = ResolveResumeNode(loaded, startNodeId);

            State.CurrentChapterId = loaded.ChapterId;
            State.CurrentNodeId = targetNode;
            Save();

            OnChapterStarted?.Invoke(loaded);
            _storyScreen.OpenChapter(loaded, State, targetNode);
        }

        private static string ResolveResumeNode(StoryChapter chapter, string nodeId)
        {
            if (string.IsNullOrEmpty(nodeId)) return chapter.EntryNodeId;
            if (chapter.GetNode(nodeId) != null) return nodeId;
            string checkpoint = chapter.ChapterId switch
            {
                "chapter1" => "chapter1.algorithm",
                "chapter2" => nodeId.StartsWith("auction.", StringComparison.Ordinal) ? "auction.lot.1" :
                    nodeId == "chapter2.pact" || nodeId == "chapter2.pact_roll" || nodeId == "chapter2.auction" ?
                        "chapter2.board" : "chapter2.closed",
                "chapter3" => nodeId == "chapter3.possession" || nodeId == "chapter3.foreseen" ?
                    "chapter3.voice" : "chapter3.testimony",
                "chapter5" => "chapter5.rings",
                "chapter6" => nodeId.StartsWith("chapter6.intent.", StringComparison.Ordinal) ? "chapter6.shared_consent" :
                    nodeId.StartsWith("alibi.", StringComparison.Ordinal) ? "alibi.claim.1" : "chapter6.ending",
                _ => chapter.EntryNodeId
            };
            return chapter.GetNode(checkpoint) != null ? checkpoint : chapter.EntryNodeId;
        }

        private void HandleCaptainConfirmed(HeroClass captain)
        {
            State.SelectCaptain(captain);
            Save();
            BeginOrResumeStory();
        }

        private void HandleHeroSelectCancelled()
        {
            IsRunning = false;
            if (OnCampaignCancelled == null && LeaveStandaloneCampaign(restart: false)) return;
            OnCampaignCancelled?.Invoke();
        }

        // ------------------------------------------------------------------ Обработка узлов (Аукцион / Алиби / Безумие)

        private void HandleNodeEntered(StoryNodeView view)
        {
            if (view == null || view.Node == null) return;

            ReconcileCaptureWard();
            string chId = view.Chapter != null ? view.Chapter.ChapterId : State.CurrentChapterId;
            SinkTo(chId);
            State.CurrentChapterId = chId;
            State.CurrentNodeId = view.Node.Id;
            State.SetFlag(EnteredFlagKey(chId, view.Node.Id), true);
            Save();

            if (_mechanicBusy) return;

            if (view.Node.Id == "chapter3.testimony" || view.Node.Id == "chapter6.shared_consent")
            {
                OpenTrialPanel(view);
                return;
            }

            if (ShouldOpenAuctionScreen(view))
            {
                OpenAuctionMechanic(view);
                return;
            }

            if (ShouldOpenAlibiScreen(view))
            {
                // Глава VI: сначала финальный забег против Глаза, дуэль Алиби — только с разбитой линзой.
                if (TryStartFinalEyeRun(view)) return;
                OpenAlibiMechanic(view);
            }
        }

        private void HandleChoiceResolved(StoryChoiceResolution resolution)
        {
            ReconcileCaptureWard();
            bool departingForRun = _storyScreen.CurrentView?.TriggersBoardRun == true
                                   && !string.IsNullOrEmpty(resolution?.RequestedRunLevelId);
            if (!departingForRun && resolution != null && !string.IsNullOrEmpty(resolution.NextNodeId))
                State.CurrentNodeId = resolution.NextNodeId;
            Save();
        }

        private void HandleChapterCompleted(string chapterId)
        {
            if (IsAwaitingBoardRun || _mechanicBusy) return;

            if (chapterId == "prologue")
            {
                State.SetFlag(FlagBriefingDone, true);
                Save();
                if (State.HasChosenCaptain) BeginChapterOne();
                else _heroSelect.Show(State);
                return;
            }

            Save();
            CampaignChapterEntry next = Manifest.GetNextChapter(chapterId);
            if (next != null)
            {
                OpenChapter(next.ChapterId, null);
                return;
            }

            EndingEvaluation resolved = EndingResolver.Resolve(State);
            ShowEndingSlides(resolved);
        }

        private void OpenTrialPanel(StoryNodeView view)
        {
            _mechanicBusy = true;
            _pendingResumeChapterId = view.Chapter.ChapterId;
            _pendingResumeNodeId = view.Node.NextNodeId;
            _storyScreen.Hide();

            if (view.Node.Id == "chapter3.testimony")
            {
                string json = testimonyCatalog ? testimonyCatalog.text : StoryCatalogLoader.LoadRawStoryJson("testimony");
                _trialPanels.OpenTestimony(State, json, HandleMechanicStateChanged, CloseTrialPanel);
            }
            else
            {
                _trialPanels.OpenRitual(State, HandleMechanicStateChanged, CloseTrialPanel);
            }
        }

        private void CloseTrialPanel()
        {
            _mechanicBusy = false;
            ResumeAfterMechanic();
        }

        // ------------------------------------------------------------------ Аукцион (PR #7/#8 AuctionScreen + AuctionScreenContext)

        private bool ShouldOpenAuctionScreen(StoryNodeView view)
        {
            if (view.Node.Kind != StoryNodeKind.Auction) return false;
            return !State.HasFlag("director_auction_completed_" + (view.Chapter != null ? view.Chapter.ChapterId : "ch"));
        }

        private void OpenAuctionMechanic(StoryNodeView view)
        {
            _mechanicBusy = true;
            _pendingResumeChapterId = view.Chapter != null ? view.Chapter.ChapterId : State.CurrentChapterId;
            _pendingResumeNodeId = ResolvePostAuctionNodeId(view);
            _storyScreen.Hide();

            string lotsJson = LoadAuthoredMechanicsJson("Auction", "chapter_ii_lots", "auction", auctionCatalog);
            _auctionScreen.Open(new AuctionScreenContext(State, BidHistory, lotsJson));
        }

        private string ResolvePostAuctionNodeId(StoryNodeView view)
        {
            if (view.Chapter != null && view.Chapter.GetNode("chapter2.closed") != null)
                return "chapter2.closed";
            if (!string.IsNullOrEmpty(view.Node.NextNodeId))
                return view.Node.NextNodeId;
            return string.Empty;
        }

        private void HandleAuctionClosed(AuctionScreenResult result)
        {
            _mechanicBusy = false;
            State.SetFlag("director_auction_completed_" + _pendingResumeChapterId, true);
            BridgeAuctionRewardsToChapterFlags();
            Save();
            OnAuctionClosed?.Invoke(result);
            ResumeAfterMechanic();
        }

        /// <summary>Синхронизирует выигранные лоты PR #7/#8 (auction.json / chapter_ii_lots) с флагами и уликами глав PR #6.</summary>
        private void BridgeAuctionRewardsToChapterFlags()
        {
            if (State.HasWonLot("clink_route_map"))
            {
                State.SetFlag("auction.won.lot.route_map", true);
            }
            else
            {
                State.AddClue(new StoryClue
                {
                    Id = "clue.upward_tracks",
                    Title = "Следы вверх",
                    Description = "На карте Клинка ступени нарисованы снизу вверх — следы ведут к выходу.",
                    AlibiTag = "tracks_upward",
                    ContradictsTag = "first_descent",
                    ChapterId = _pendingResumeChapterId,
                });
            }

            if (State.HasWonLot("clink_captain_medallion"))
            {
                State.SetFlag("auction.won.lot.captain_medallion", true);
                State.AddClue(new StoryClue
                {
                    Id = "clue.future_dates",
                    Title = "Завтрашняя дата",
                    Description = "На внутренней крышке медальона выгравирована завтрашняя дата и семь отметок.",
                    AlibiTag = "future_date",
                    ContradictsTag = "first_descent",
                    ChapterId = _pendingResumeChapterId,
                });
            }

            if (State.HasWonLot("clink_seven_name_tokens"))
            {
                State.SetFlag("auction.won.lot.named_tokens", true);
                State.AddClue(new StoryClue
                {
                    Id = "clue.names_wall",
                    Title = "Семь имён на стене",
                    Description = "На жетонах выбиты те же семь имён, что и под фреской в галерее.",
                    ChapterId = _pendingResumeChapterId,
                });
            }
        }

        // ------------------------------------------------------------------ Алиби (PR #7/#8 AlibiScreen + AlibiScreenContext)

        private bool ShouldOpenAlibiScreen(StoryNodeView view)
        {
            if (view.Node.Kind != StoryNodeKind.Alibi) return false;
            if (State.HasFlag("director_alibi_completed_" + (view.Chapter != null ? view.Chapter.ChapterId : "ch")))
                return false;

            // Вводный узел chapter6.entry ведёт на alibi.claim.1 (тоже kind="alibi"):
            // сначала даём игроку прочитать вступительные реплики, а дуэль открываем на alibi.claim.1.
            if (view.Chapter != null && !string.IsNullOrEmpty(view.Node.NextNodeId))
            {
                StoryNode next = view.Chapter.GetNode(view.Node.NextNodeId);
                if (next != null && next.Kind == StoryNodeKind.Alibi)
                    return false;
            }
            return true;
        }

        private void OpenAlibiMechanic(StoryNodeView view)
        {
            _mechanicBusy = true;
            _pendingResumeChapterId = view.Chapter != null ? view.Chapter.ChapterId : State.CurrentChapterId;
            _pendingResumeNodeId = ResolvePostAlibiNodeId(view);
            _storyScreen.Hide();

            EnrichTestimonyContradictionTags();
            string claimsJson = LoadAuthoredMechanicsJson("Alibi", "final_claims", "alibi", alibiCatalog);
            _alibiScreen.Open(new AlibiScreenContext(State, claimsJson));
        }

        private string ResolvePostAlibiNodeId(StoryNodeView view)
        {
            if (view.Chapter != null && view.Chapter.GetNode("chapter6.decision") != null)
                return "chapter6.decision";
            if (!string.IsNullOrEmpty(view.Node.NextNodeId))
                return view.Node.NextNodeId;
            return string.Empty;
        }

        private void HandleAlibiClosed(AlibiScreenResult result)
        {
            _mechanicBusy = false;
            State.SetFlag("director_alibi_completed_" + _pendingResumeChapterId, true);
            if (State.HasFlag(AlibiDuel.BrokenFlag))
                State.SetFlag(StoryState.AlibiContradictionFlag, true);
            Save();
            OnAlibiClosed?.Invoke(result);
            ResumeAfterMechanic();
        }

        /// <summary>
        /// Дополняет карты показаний из PR #6 (chapter3.json) тегами из testimony.json / канонической карты
        /// для дуэли AlibiDuel, не перезаписывая уже заполненные теги.
        /// </summary>
        private void EnrichTestimonyContradictionTags()
        {
            for (int i = 0; i < State.TestimonyCards.Count; i++)
            {
                TestimonyCard card = State.TestimonyCards[i];
                if (!string.IsNullOrEmpty(card.ContradictsTag)) continue;
                if (CardTagMap.TryGetValue(card.Id, out var tags))
                {
                    TestimonyCard updated = card.Clone();
                    if (string.IsNullOrEmpty(updated.AlibiTag)) updated.AlibiTag = tags.AlibiTag;
                    updated.ContradictsTag = tags.ContradictsTag;
                    State.AddTestimony(updated);
                }
            }
        }

        private string LoadAuthoredMechanicsJson(string folder, string fallbackResourceId, string authoredStoryId, TextAsset inspectorAsset)
        {
            // 1. Внешнее переопределение StreamingAssets/{folder}/{fallbackResourceId}.json
            string streamingPath = Path.Combine(Application.streamingAssetsPath, folder, fallbackResourceId + ".json");
            if (File.Exists(streamingPath))
                return File.ReadAllText(streamingPath);

            // 2. Инспектор-ссылка со сцены StoryCampaign.unity (PR #8)
            if (inspectorAsset != null && !string.IsNullOrWhiteSpace(inspectorAsset.text))
                return inspectorAsset.text;

            // 3. Канонический авторский каталог PR #6/#8 (StreamingAssets/Story → Assets/_Project/Story → Resources/Story)
            try
            {
                return StoryCatalogLoader.LoadRawStoryJson(authoredStoryId);
            }
            catch (FileNotFoundException)
            {
                // 4. Ресурс PR #7 (Resources/Auction/chapter_ii_lots или Resources/Alibi/final_claims)
                return StoryCatalogLoader.LoadMechanicsJson(folder, fallbackResourceId);
            }
        }

        // ------------------------------------------------------------------ Забег по доске (HorseGame.StartStoryRun → RecordRun)

        private void HandleBoardRunRequested(string levelId)
        {
            if (IsAwaitingBoardRun) return;
            IsAwaitingBoardRun = true;
            _pendingResumeChapterId = CurrentChapter != null ? CurrentChapter.ChapterId : State.CurrentChapterId;
            _pendingResumeNodeId = _storyScreen != null ? _storyScreen.PendingNextNodeId : string.Empty;
            Save();

            OnBoardRunStarted?.Invoke(levelId);

            // 1. Явно переданный делегат Роли 1
            if (BoardRunStarter != null)
            {
                BoardRunStarter.Invoke(levelId, HandleBoardRunCompleted);
                return;
            }

            // 2. Контракт с Ролью 1: HorseGame.StartStoryRun(...) на активном объекте HorseGame
            if (TryInvokeHorseGameStartStoryRun(levelId, HandleBoardRunCompleted))
                return;

            // 3. Автономный фолбэк (StoryRunScreen поверх штатного GameSession)
            if (_descent) _fallbackRunScreen.SetChapterName(_descent.Backdrop.Level.Title.ToUpperInvariant());
            _fallbackRunScreen.Open(State);
        }

        private bool TryInvokeHorseGameStartStoryRun(string levelId, Action<RunSummary> onCompleted)
        {
            if (_horseGame == null) _horseGame = GetComponent<HorseGame>() ?? FindFirstObjectByType<HorseGame>();
            if (_horseGame == null) return false;

            Type hostType = _horseGame.GetType();
            const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance;

            // 1) StartStoryRun(string levelId, bool openPredictionHint, Action<RunSummary> onFinished)
            MethodInfo m3Bool = hostType.GetMethod("StartStoryRun", flags, null,
                new[] { typeof(string), typeof(bool), typeof(Action<RunSummary>) }, null);
            if (m3Bool != null)
            {
                bool openHint = AuctionRewards.ConsumeRunHint(State);
                m3Bool.Invoke(_horseGame, new object[] { levelId, openHint, onCompleted });
                return true;
            }

            // 2) StartStoryRun(string levelId, StoryState state, Action<RunSummary> onFinished)
            MethodInfo m3State = hostType.GetMethod("StartStoryRun", flags, null,
                new[] { typeof(string), typeof(StoryState), typeof(Action<RunSummary>) }, null);
            if (m3State != null)
            {
                m3State.Invoke(_horseGame, new object[] { levelId, State, onCompleted });
                return true;
            }

            // 3) StartStoryRun(string levelId, Action<RunSummary> onFinished)
            MethodInfo m2Str = hostType.GetMethod("StartStoryRun", flags, null,
                new[] { typeof(string), typeof(Action<RunSummary>) }, null);
            if (m2Str != null)
            {
                m2Str.Invoke(_horseGame, new object[] { levelId, onCompleted });
                return true;
            }

            // 4) StartStoryRun(int levelIndex, Action<RunSummary> onFinished)
            MethodInfo m2Int = hostType.GetMethod("StartStoryRun", flags, null,
                new[] { typeof(int), typeof(Action<RunSummary>) }, null);
            if (m2Int != null)
            {
                int idx = ParseLevelIndex(levelId);
                m2Int.Invoke(_horseGame, new object[] { idx, onCompleted });
                return true;
            }

            return false;
        }

        private void HandleBoardRunCompleted(RunSummary summary)
        {
            if (summary == null) return;
            if (TryCompleteFinalEyeRun(summary)) return;
            IsAwaitingBoardRun = false;

            RecordRun(summary);
            if (!string.IsNullOrEmpty(_pendingResumeNodeId))
                State.CurrentNodeId = _pendingResumeNodeId;
            Save();

            OnRunRecorded?.Invoke(summary);

            if (showDossierAfterRun && _pendingResumeChapterId == "chapter1")
            {
                string chapterTitle = CurrentChapter != null ? CurrentChapter.Title : "Галерея предсказаний";
                _dossierScreen.Show(summary, State, chapterTitle);
            }
            else
            {
                ResumeAfterMechanic();
            }
        }

        private void HandleDossierContinued()
        {
            ResumeAfterMechanic();
        }

        private void ResumeAfterMechanic()
        {
            string chapterId = _pendingResumeChapterId;
            string nodeId = _pendingResumeNodeId;
            _pendingResumeChapterId = string.Empty;
            _pendingResumeNodeId = string.Empty;

            if (!string.IsNullOrEmpty(chapterId) && !string.IsNullOrEmpty(nodeId))
            {
                OpenChapterImmediate(chapterId, nodeId);
                return;
            }

            CampaignChapterEntry next = Manifest.GetNextChapter(chapterId);
            if (next != null)
            {
                OpenChapter(next.ChapterId, null);
                return;
            }

            EndingEvaluation resolved = EndingResolver.Resolve(State);
            ShowEndingSlides(resolved);
        }

        // ------------------------------------------------------------------ Катсцены (GambitCutscene.CutsceneFinished)

        private void PlayCutsceneOrContinue(GambitCutscene.Chapter cutscene, Action onComplete)
        {
            if (!playCutscenes)
            {
                onComplete?.Invoke();
                return;
            }

            if (CutsceneLauncher != null)
            {
                _storyScreen?.Hide();
                _heroSelect?.Hide();
                _activeCutsceneScene = string.Empty;
                _afterCutscene = onComplete;
                OnCutsceneStarted?.Invoke(cutscene);
                if (!CutsceneLauncher.Invoke(cutscene))
                {
                    Action fallback = _afterCutscene;
                    _afterCutscene = null;
                    fallback?.Invoke();
                }
                return;
            }

            string sceneName = cutscene == GambitCutscene.Chapter.Prologue ? "Cutscene_Prologue" : "Cutscene_Heart";
            bool canLoadByName = Application.CanStreamedLevelBeLoaded(sceneName);
#if UNITY_EDITOR
            bool canLoadInEditor = Application.isPlaying && File.Exists(Path.Combine(Application.dataPath, "_Project", "Scenes", sceneName + ".unity"));
            if (!Application.isPlaying || (!canLoadByName && !canLoadInEditor))
#else
            if (!Application.isPlaying || !canLoadByName)
#endif
            {
                onComplete?.Invoke();
                return;
            }

            _storyScreen?.Hide();
            _heroSelect?.Hide();
            _activeCutsceneScene = sceneName;
            // The shaft sleeps while the additive cutscene owns the screen.
            if (_descent) _descent.Suspend(true);
            _afterCutscene = () =>
            {
                if (_descent) _descent.Suspend(false);
                onComplete?.Invoke();
            };
            OnCutsceneStarted?.Invoke(cutscene);
            StartCoroutine(LoadAdditiveCutsceneRoutine(sceneName, canLoadByName));
        }

        private IEnumerator LoadAdditiveCutsceneRoutine(string sceneName, bool canLoadByName)
        {
            AsyncOperation loadOp;
#if UNITY_EDITOR
            if (!canLoadByName)
            {
                loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                    "Assets/_Project/Scenes/" + sceneName + ".unity",
                    new LoadSceneParameters(LoadSceneMode.Additive));
            }
            else
            {
                loadOp = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Additive);
            }
#else
            loadOp = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Additive);
#endif
            if (loadOp == null)
            {
                Action fallback = _afterCutscene;
                _afterCutscene = null;
                _activeCutsceneScene = string.Empty;
                fallback?.Invoke();
                yield break;
            }
            yield return loadOp;
        }

        private void HandleCutsceneFinished(GambitCutscene.Chapter finished)
        {
            Action callback = _afterCutscene;
            if (callback == null) return;
            _afterCutscene = null;

            string sceneName = _activeCutsceneScene;
            _activeCutsceneScene = string.Empty;

            if (Application.isPlaying && !string.IsNullOrEmpty(sceneName) && SceneManager.GetSceneByName(sceneName).isLoaded)
                StartCoroutine(UnloadCutsceneAndContinue(sceneName, callback));
            else
                callback.Invoke();
        }

        private static IEnumerator UnloadCutsceneAndContinue(string sceneName, Action callback)
        {
            AsyncOperation unload = SceneManager.UnloadSceneAsync(sceneName);
            if (unload != null) yield return unload;
            callback?.Invoke();
        }

        // ------------------------------------------------------------------ Запись трейлера и кадров (GambitCapture)

        internal StoryRunScreen RunScreen => _fallbackRunScreen;
        internal DescentStage Descent => _descent;

        /// <summary>Capture only: choose a captain and open a chapter at a node, as if the party had walked there.</summary>
        internal void CaptureOpen(HeroClass hero, string chapterId, string nodeId = null)
        {
            State.SelectCaptain(hero);
            _heroSelect.Hide();
            _dossierScreen.Hide();
            _mechanicBusy = false;
            IsAwaitingBoardRun = false;
            IsRunning = true;
            OpenChapterImmediate(chapterId, nodeId);
        }

        /// <summary>Capture only: the first board run, Chapter I (Gallery of predictions), on the story's own board.</summary>
        internal void CaptureRun(HeroClass hero)
        {
            CaptureOpen(hero, "chapter1", "chapter1.board");
            _storyScreen.Hide();
            HandleBoardRunRequested("1-13");
        }

        /// <summary>Capture only: the Chapter II auction of Clink.</summary>
        internal void CaptureAuction(HeroClass hero)
        {
            CaptureOpen(hero, "chapter2", "auction.lot.1");
            if (_auctionScreen.IsOpen) return;
            _mechanicBusy = true;
            _storyScreen.Hide();
            _auctionScreen.Open(new AuctionScreenContext(State, BidHistory,
                LoadAuthoredMechanicsJson("Auction", "chapter_ii_lots", "auction", auctionCatalog)));
        }

        /// <summary>Capture only: the Chapter VI Alibi duel with the Eye.</summary>
        internal void CaptureAlibi(HeroClass hero)
        {
            CaptureOpen(hero, "chapter6", "chapter6.entry");
            if (_alibiScreen.IsOpen) return;
            _mechanicBusy = true;
            _storyScreen.Hide();
            EnrichTestimonyContradictionTags();
            _alibiScreen.Open(new AlibiScreenContext(State,
                LoadAuthoredMechanicsJson("Alibi", "final_claims", "alibi", alibiCatalog)));
        }

        /// <summary>Capture only: three published testimony cards (from Story/testimony.json) for the Witness drawer.</summary>
        internal void CaptureTestimony()
        {
            State.AddTestimony(new TestimonyCard { Id = "card.warrior", Hero = HeroClass.Fighter, Title = "Щит на рычаге", Claim = "Щит дрожал не от удара." });
            State.AddTestimony(new TestimonyCard { Id = "card.wizard", Hero = HeroClass.Wizard, Title = "Поправка на сомнение", Claim = "Я узнаю свой почерк." });
            State.AddTestimony(new TestimonyCard { Id = "card.sorcerer", Hero = HeroClass.Sorcerer, Title = "Число после броска", Claim = "Линза назвала восемнадцать. Кость упала на шесть." });
        }

        // ------------------------------------------------------------------ Финал: EndingResolver → endings.slides.json + Art/Story/*.png

        private void HandleEndingReached(EndingEvaluation _)
        {
            EndingEvaluation resolved = EndingResolver.Resolve(State);
            ShowEndingSlides(resolved);
        }

        private void ShowEndingSlides(EndingEvaluation resolved)
        {
            _storyScreen?.Hide();
            Save();
            OnEndingResolved?.Invoke(resolved);

            EndingSlideDeck deck = EndingSlides != null ? EndingSlides.Get(resolved.Ending) : null;
            _endingSlidesScreen.Show(resolved, deck);
        }

        private void HandleEndingSlidesFinished(EndingEvaluation evaluation)
        {
            IsRunning = false;
            // The descent is over: the next start is a new one, not the same ending again.
            ResetCampaign();
            bool hosted = OnCampaignCompleted != null;
            OnCampaignCompleted?.Invoke(evaluation);
            if (!hosted) LeaveStandaloneCampaign(restart: true);
        }

        private void ResetAndRestartCampaign()
        {
            ResetCampaign();
            StartCampaign(forceRestart: true);
        }

        // ------------------------------------------------------------------ Защита Медальона и сохранение

        private void HandleMechanicStateChanged()
        {
            ReconcileCaptureWard();
            Save();
        }

        private void ReconcileCaptureWard()
        {
            if (State == null) return;
            foreach (HeroDefinition hero in HeroCatalog.All)
            {
                int idx = (int)hero.Class;
                if (!_previouslyCaptured[idx] && State.IsCapturedByEye(hero.Class) && State.HasFlag(AuctionRewards.ProtectionFlag))
                {
                    State.LiberateHero(hero.Class, 99);
                    State.SetFlag(AuctionRewards.ProtectionFlag, false);
                }
                bool captured = State.IsCapturedByEye(hero.Class);
                if (captured && !_previouslyCaptured[idx])
                    _eye?.Speak(Horse.Gameplay.Story.Eye.EyeTrigger.HeroCaptured, State, State.CurrentChapterId, hero.Class);
                _previouslyCaptured[idx] = captured;
            }
        }

        private void SyncCapturedSnapshot()
        {
            if (State == null) return;
            for (int i = 0; i < HeroCatalog.Count; i++)
                _previouslyCaptured[i] = State.IsCapturedByEye((HeroClass)i);
        }

        public void Save()
        {
            if (!persistToDisk || _readOnlySave || State == null || BidHistory == null || string.IsNullOrEmpty(_savePath))
                return;
            try
            {
                string dir = Path.GetDirectoryName(_savePath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                string tmp = _savePath + ".tmp";
                File.WriteAllText(tmp, StoryMechanicsJson.Save(State, BidHistory));
                if (File.Exists(_savePath)) File.Replace(tmp, _savePath, null);
                else File.Move(tmp, _savePath);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("CampaignDirector: save failed: " + ex.Message);
            }
        }

        private void TryLoadSave()
        {
            if (string.IsNullOrEmpty(_savePath) || !File.Exists(_savePath)) return;
            try
            {
                StoryMechanicsJson.Load(File.ReadAllText(_savePath), out StoryState loadedState, out AuctionBidHistory loadedHistory);
                State = loadedState;
                BidHistory = loadedHistory;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("CampaignDirector: could not load save: " + ex.Message);
                _readOnlySave = true;
            }
        }

        private T GetOrAdd<T>() where T : Component
        {
            T existing = GetComponent<T>();
            return existing != null ? existing : gameObject.AddComponent<T>();
        }

        private static string EnteredFlagKey(string chapterId, string nodeId) => FlagNodeEnteredPrefix + chapterId + "_" + nodeId;

        private static int ParseLevelIndex(string levelId)
        {
            if (string.IsNullOrWhiteSpace(levelId)) return 0;
            int dash = levelId.LastIndexOf('-');
            string tail = dash >= 0 ? levelId.Substring(dash + 1) : levelId;
            return int.TryParse(tail, out int oneBased) && oneBased > 0 ? oneBased - 1 : 0;
        }
    }
}
