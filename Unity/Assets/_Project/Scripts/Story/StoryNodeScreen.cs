using System;
using System.Text;
using Horse.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Horse.Gameplay.Story
{
    /// <summary>
    /// Самостоятельный экран сюжетного узла Gambit's Eye:
    /// портрет из Art/DiceHeroes/Portraits, реплики и текст сцены, карточка лота Аукциона,
    /// панель карт Свидетеля и проверки Алиби, 2–3 выбора и 3D-бросок D20 (модель DiceHero_D20 катится).
    /// Подключается Ролью 1 в HorseGame через события без правки сцен.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StoryNodeScreen : MonoBehaviour
    {
        private const int MaxChoiceButtons = 4;

        [SerializeField] private int canvasSortingOrder = 105;
        [SerializeField] private GameObject diceHeroD20Prefab;
        [SerializeField] private float d20RollDurationSeconds = 1.15f;

        public event Action<StoryNodeView> OnNodeEntered;
        public event Action<StoryChoiceResolution> OnChoiceResolved;
        public event Action<D20RollResult> OnD20Rolled;
        public event Action<string> OnBoardRunRequested;
        public event Action<EndingEvaluation> OnEndingReached;
        public event Action<string> OnChapterCompleted;

        public bool IsVisible => _canvas != null && _canvas.gameObject.activeSelf;
        public bool IsRollOverlayOpen => _rollOverlayRoot != null && _rollOverlayRoot.activeSelf;
        public StoryNodeView CurrentView => _currentView;
        public StoryState CurrentState => _state;
        public D20RollVisualStage RollVisualStage => _d20Stage;
        /// <summary>Узел продолжения внутри текущей главы после завершения забега по доске (например chapter1.clink).</summary>
        public string PendingNextNodeId { get; private set; } = string.Empty;

        private Canvas _canvas;
        private D20RollVisualStage _d20Stage;
        private StoryRunner _runner;
        private StoryState _state;
        private StoryNodeView _currentView;
        private StoryChoiceResolution _pendingResolution;
        private int _lineIndex;
        private bool _built;
        private bool _rollSettled;
        private float _rollFakeNumberTimer;

        // Верхняя статусная панель (4 секретных слова + безумие)
        private Text _chapterTitleText;
        private Text _statusCoinsText;
        private Text _statusWitnessText;
        private Text _statusAlibiText;
        private Text _statusAlgoText;
        private Button _evidenceToggleBtn;

        // Левый портрет и безумие героя
        private Image _moodFrameBorder;
        private Image _portraitImg;
        private Text _speakerNameText;
        private Text _heroMadnessText;
        private Image _heroMadnessFill;

        // Правая область текста и лота Аукциона
        private Text _sceneTitleText;
        private Text _lineCounterText;
        private Text _bodyText;
        private Button _nextLineBtn;
        private Text _nextLineBtnLabel;

        private GameObject _auctionBannerRoot;
        private Text _auctionTitleText;
        private Text _auctionDescText;
        private Text _auctionCostsText;

        // Нижний блок выборов (2–3 выбора, до 4)
        private GameObject _choicesContainer;
        private readonly Button[] _choiceButtons = new Button[MaxChoiceButtons];
        private readonly Image[] _choiceBgs = new Image[MaxChoiceButtons];
        private readonly Outline[] _choiceOutlines = new Outline[MaxChoiceButtons];
        private readonly Text[] _choiceMainLabels = new Text[MaxChoiceButtons];
        private readonly Text[] _choiceSubLabels = new Text[MaxChoiceButtons];
        private readonly Text[] _choiceBadgeLabels = new Text[MaxChoiceButtons];

        private Button _linearContinueBtn;
        private Text _linearContinueLabel;

        // Всплывающая панель «Свидетель и Алиби»
        private GameObject _evidenceDrawerRoot;
        private Text _evidenceListText;
        private Text _alibiStatusDetailText;
        private Button _checkAlibiNowBtn;

        // Модальное окно броска D20 (модель DiceHero_D20 катится)
        private GameObject _rollOverlayRoot;
        private RawImage _d20ViewportImg;
        private Text _rollPromptText;
        private Text _rollBigNumberText;
        private Text _rollFormulaText;
        private Text _rollBandBadgeText;
        private Image _rollBandBadgeBg;
        private Text _rollOutcomeText;
        private Button _rollContinueBtn;
        private Text _rollContinueLabel;

        private void Awake()
        {
            BuildIfNeeded();
            Hide();
        }

        private void OnDestroy()
        {
            _d20Stage?.Dispose();
            _d20Stage = null;
        }

        private void Update()
        {
            if (!IsVisible) return;

            if (_d20Stage != null && IsRollOverlayOpen)
            {
                _d20Stage.Tick(Time.unscaledDeltaTime);
                if (!_rollSettled && _d20Stage.IsRolling)
                {
                    _rollFakeNumberTimer += Time.unscaledDeltaTime;
                    if (_rollFakeNumberTimer >= 0.06f)
                    {
                        _rollFakeNumberTimer = 0f;
                        int flicker = 1 + (Mathf.FloorToInt(Time.unscaledTime * 37f) % 20);
                        _rollBigNumberText.text = flicker.ToString();
                    }
                }
            }

            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            if (IsRollOverlayOpen)
            {
                if (kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame)
                    OnRollContinueClicked();
                return;
            }

            if (_evidenceDrawerRoot != null && _evidenceDrawerRoot.activeSelf)
            {
                if (kb.escapeKey.wasPressedThisFrame)
                    _evidenceDrawerRoot.SetActive(false);
                return;
            }

            if (HasMoreLines())
            {
                if (kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame)
                    AdvanceLineOrContinue();
                return;
            }

            if (_currentView != null && _currentView.Choices.Count > 0)
            {
                if (kb.digit1Key.wasPressedThisFrame) SelectChoice(0);
                else if (kb.digit2Key.wasPressedThisFrame) SelectChoice(1);
                else if (kb.digit3Key.wasPressedThisFrame) SelectChoice(2);
                else if (kb.digit4Key.wasPressedThisFrame) SelectChoice(3);
            }
            else if (kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame)
            {
                AdvanceLineOrContinue();
            }
        }

        /// <summary>Позволяет Роли 1 передать префаб/модель DiceHero_D20 программно.</summary>
        public void SetD20Prefab(GameObject prefab)
        {
            diceHeroD20Prefab = prefab;
            _d20Stage?.SetDiePrefab(prefab);
        }

        /// <summary>Загружает главу из Resources/Story/{chapterId}.json и открывает её.</summary>
        public void OpenChapterById(string chapterId, StoryState state, string startNodeId = null)
        {
            StoryChapter chapter = StoryCatalogLoader.LoadChapter(chapterId);
            OpenChapter(chapter, state, startNodeId);
        }

        /// <summary>Запускает готовую главу StoryChapter поверх StoryState.</summary>
        public void OpenChapter(StoryChapter chapter, StoryState state, string startNodeId = null)
        {
            if (chapter == null) throw new ArgumentNullException(nameof(chapter));
            _state = state ?? new StoryState();
            _runner = new StoryRunner(chapter, _state);

            BuildIfNeeded();
            StoryUiStyle.EnsureEventSystem();
            _canvas.gameObject.SetActive(true);
            CloseRollOverlay();
            if (_evidenceDrawerRoot != null) _evidenceDrawerRoot.SetActive(false);

            StoryNodeView view = string.IsNullOrEmpty(startNodeId)
                ? _runner.StartOrResume()
                : _runner.EnterNode(startNodeId);
            ShowNode(view, _state);
        }

        /// <summary>Отображает конкретный снимок узла StoryNodeView (подходит и для прямого управления извне).</summary>
        public void ShowNode(StoryNodeView view, StoryState state)
        {
            if (view == null) throw new ArgumentNullException(nameof(view));
            BuildIfNeeded();
            StoryUiStyle.EnsureEventSystem();

            _currentView = view;
            _state = state ?? _state ?? new StoryState();
            _lineIndex = 0;
            _pendingResolution = null;
            PendingNextNodeId = string.Empty;

            _canvas.gameObject.SetActive(true);
            CloseRollOverlay();

            RefreshStatusBar();
            RefreshSceneContent();
            OnNodeEntered?.Invoke(view);
        }

        public void Hide()
        {
            CloseRollOverlay();
            if (_evidenceDrawerRoot != null) _evidenceDrawerRoot.SetActive(false);
            if (_canvas != null) _canvas.gameObject.SetActive(false);
        }

        public void AdvanceLineOrContinue()
        {
            if (_currentView == null) return;
            if (HasMoreLines())
            {
                _lineIndex++;
                RefreshSceneContent();
                return;
            }
            if (_currentView.Choices.Count == 0 && _runner != null)
            {
                StoryChoiceResolution res = _runner.ContinueLinear();
                FinishResolution(res);
            }
        }

        public void SelectChoice(int visibleIndex)
        {
            if (_currentView == null || _runner == null) return;
            if (visibleIndex < 0 || visibleIndex >= _currentView.Choices.Count) return;
            EvaluatedStoryChoice ev = _currentView.Choices[visibleIndex];
            if (!ev.IsEnabled) return;
            SelectChoiceById(ev.Choice.Id);
        }

        public void SelectChoiceById(string choiceId)
        {
            if (_runner == null || string.IsNullOrEmpty(choiceId)) return;

            StoryChoiceResolution res = _runner.Choose(choiceId);
            RefreshStatusBar();

            if (res.Roll != null)
            {
                _pendingResolution = res;
                OnD20Rolled?.Invoke(res.Roll);
                OpenRollOverlay(res);
            }
            else
            {
                FinishResolution(res);
            }
        }

        /// <summary>Немедленно завершает текущую анимацию D20 и применяет переход (удобно для автотестов/пропуска).</summary>
        public void SkipRollAndContinue()
        {
            if (!IsRollOverlayOpen) return;
            if (!_rollSettled) _d20Stage?.SkipToSettle();
            OnRollContinueClicked();
        }

        private bool HasMoreLines() => _currentView != null && _currentView.Lines != null && _lineIndex + 1 < _currentView.Lines.Count;

        // ------------------------------------------------------------------ Обновление UI

        private void RefreshStatusBar()
        {
            if (_state == null) return;
            _chapterTitleText.text = _currentView != null && _currentView.Chapter != null
                ? _currentView.Chapter.Title.ToUpperInvariant()
                : "GAMBIT'S EYE";

            _statusCoinsText.text = "АУКЦИОН • Монеты: " + _state.Coins + "   Сплоч.: " + _state.TeamUnity + "%";
            _statusWitnessText.text = "СВИДЕТЕЛЬ: " + _state.SharedTestimonyCount + "/4";
            _statusWitnessText.color = _state.SharedTestimonyCount >= EndingResolver.MinWitnessCards
                ? StoryUiStyle.MintAccent
                : StoryUiStyle.IvoryText;

            _statusAlibiText.text = _state.AlibiContradictionFound ? "АЛИБИ: ПРОТИВОРЕЧИЕ ✓" : "АЛИБИ: ПРОВЕРКА";
            _statusAlibiText.color = _state.AlibiContradictionFound ? StoryUiStyle.MintAccent : StoryUiStyle.AmberAccent;

            if (_state.LastRun != null && _state.LastRun.HasRun)
                _statusAlgoText.text = "АЛГОРИТМ: " + _state.LastRun.GuessedPercent + "% • Блефы " + _state.LastRun.BluffCount;
            else
                _statusAlgoText.text = "АЛГОРИТМ: нет забега";
        }

        private void RefreshSceneContent()
        {
            if (_currentView == null) return;

            Color moodColor = StoryUiStyle.MoodAccentColor(_currentView.Node.Mood);
            _moodFrameBorder.color = moodColor;
            _sceneTitleText.text = string.IsNullOrEmpty(_currentView.Title)
                ? _currentView.Node.Id.ToUpperInvariant()
                : _currentView.Title.ToUpperInvariant();

            string speaker = _currentView.DefaultSpeaker;
            string portrait = _currentView.DefaultPortraitId;
            string text = string.Empty;

            if (_currentView.Lines != null && _currentView.Lines.Count > 0)
            {
                int idx = Mathf.Clamp(_lineIndex, 0, _currentView.Lines.Count - 1);
                ResolvedStoryLine line = _currentView.Lines[idx];
                speaker = line.Speaker;
                portrait = line.PortraitId;
                text = line.Text;
                _lineCounterText.text = "Реплика " + (idx + 1) + " / " + _currentView.Lines.Count;
            }
            else
            {
                _lineCounterText.text = string.Empty;
            }

            _speakerNameText.text = string.IsNullOrEmpty(speaker) ? HeroCatalog.NameRu(_currentView.SpotlightHero) : speaker;
            _portraitImg.sprite = StoryPortraitLoader.Load(portrait, _currentView.SpotlightHero);
            _portraitImg.preserveAspect = true;
            _bodyText.text = text;

            // Шкала безумия героя сцены
            HeroClass heroForBar = HeroCatalog.TryParse(portrait, out HeroClass parsedPortraitHero)
                ? parsedPortraitHero
                : _currentView.SpotlightHero;
            int mad = _state != null ? _state.GetMadness(heroForBar) : 0;
            bool captured = _state != null && _state.IsCapturedByEye(heroForBar);
            _heroMadnessText.text = HeroCatalog.NameRu(heroForBar) + " • Безумие: " + mad + "/100" + (captured ? " (ЗАХВАТ!)" : "");
            _heroMadnessText.color = StoryUiStyle.MadnessColor(mad);
            _heroMadnessFill.color = StoryUiStyle.MadnessColor(mad);
            _heroMadnessFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(mad / 100f), 1f);

            // Карточка лота Аукциона
            bool hasAuction = _currentView.Auction != null;
            _auctionBannerRoot.SetActive(hasAuction);
            StoryUiStyle.SetAnchors(_bodyText.rectTransform, 0f, 0.14f, 1f, hasAuction ? 0.56f : 0.83f);
            if (hasAuction)
            {
                AuctionSpec a = _currentView.Auction;
                _auctionTitleText.text = "ЛОТ АУКЦИОНА: " + a.LotTitle.ToUpperInvariant();
                _auctionDescText.text = a.LotDescription;
                _auctionCostsText.text = "Цена: " + a.CoinPrice + " мон.   |   Или память (+" + a.MemoryMadnessCost + " безумия)" +
                                         (a.AllowExpose ? "   |   Можно разоблачить (D20)" : "");
            }

            // Показываем либо кнопку «Далее» по репликам, либо выборы / финальное продолжение
            bool moreLines = HasMoreLines();
            _nextLineBtn.gameObject.SetActive(moreLines);
            if (moreLines)
            {
                _nextLineBtnLabel.text = "ДАЛЕЕ (" + (_lineIndex + 1) + "/" + _currentView.Lines.Count + ")";
                _choicesContainer.SetActive(false);
                _linearContinueBtn.gameObject.SetActive(false);
                return;
            }

            int count = _currentView.Choices.Count;
            _choicesContainer.SetActive(count > 0);
            _linearContinueBtn.gameObject.SetActive(count == 0);

            if (count == 0)
            {
                if (_currentView.TriggersBoardRun)
                    _linearContinueLabel.text = "ВЫЙТИ НА ДОСКУ (УРОВЕНЬ " + _currentView.Node.RunLevelId + ")";
                else if (_currentView.IsEndingNode && _currentView.EndingPreview != null)
                    _linearContinueLabel.text = "ФИНАЛ: «" + _currentView.EndingPreview.TitleRu.ToUpperInvariant() + "»";
                else
                    _linearContinueLabel.text = "ПРОДОЛЖИТЬ";
            }

            for (int i = 0; i < MaxChoiceButtons; i++)
            {
                bool active = i < count;
                _choiceButtons[i].gameObject.SetActive(active);
                if (!active) continue;

                EvaluatedStoryChoice ev = _currentView.Choices[i];
                _choiceButtons[i].interactable = ev.IsEnabled;
                _choiceBgs[i].color = ev.IsEnabled ? StoryUiStyle.ButtonBg : StoryUiStyle.ButtonDisabledBg;
                _choiceOutlines[i].effectColor = ev.IsEnabled
                    ? (ev.HasRoll ? StoryUiStyle.EyeViolet : StoryUiStyle.DividerGold)
                    : NordPalette.WithAlpha(NordPalette.DawnstarIron, 0.4f);

                _choiceMainLabels[i].text = (i + 1) + ".  " + ev.Choice.Text;
                _choiceMainLabels[i].color = ev.IsEnabled ? StoryUiStyle.IvoryText : StoryUiStyle.MutedText;

                string sub = ev.IsEnabled ? ev.Choice.Hint : ("НЕДОСТУПНО: " + ev.LockedReason);
                _choiceSubLabels[i].text = sub;
                _choiceSubLabels[i].color = ev.IsEnabled ? StoryUiStyle.MutedText : StoryUiStyle.DangerAccent;

                if (ev.HasRoll && ev.RollPreview != null)
                {
                    _choiceBadgeLabels[i].text = "D20 " + ev.RollPreview.FormatShortRu() + "\n" + HeroCatalog.NameRu(ev.RollHero);
                    _choiceBadgeLabels[i].color = StoryUiStyle.PrimaryAccent;
                }
                else
                {
                    _choiceBadgeLabels[i].text = ev.IsEnabled ? "ВЫБОР" : "ЗАКРЫТО";
                    _choiceBadgeLabels[i].color = ev.IsEnabled ? StoryUiStyle.MintAccent : StoryUiStyle.DangerAccent;
                }
            }
        }

        // ------------------------------------------------------------------ Панель «Свидетель и Алиби»

        private void ToggleEvidenceDrawer()
        {
            if (_evidenceDrawerRoot == null) return;
            bool next = !_evidenceDrawerRoot.activeSelf;
            _evidenceDrawerRoot.SetActive(next);
            if (next) RefreshEvidenceDrawer();
        }

        private void RefreshEvidenceDrawer()
        {
            if (_state == null) return;
            var sb = new StringBuilder();
            sb.Append("КАРТЫ ПОКАЗАНИЙ «СВИДЕТЕЛЬ» (").Append(_state.SharedTestimonyCount).Append("/4 открыто):\n");
            if (_state.TestimonyCards.Count == 0)
            {
                sb.Append("  • Пока не собрано ни одной карты показаний.\n");
            }
            else
            {
                for (int i = 0; i < _state.TestimonyCards.Count; i++)
                {
                    TestimonyCard c = _state.TestimonyCards[i];
                    sb.Append("  • [").Append(HeroCatalog.NameRu(c.Hero)).Append("] ")
                      .Append(c.Title).Append(c.SharedWithParty ? " (открыта)" : " (скрыта)")
                      .Append(" — ").Append(c.Claim).Append('\n');
                }
            }

            sb.Append("\nСОБРАННЫЕ УЛИКИ (").Append(_state.Clues.Count).Append("):\n");
            if (_state.Clues.Count == 0)
            {
                sb.Append("  • Улик пока нет.\n");
            }
            else
            {
                for (int i = 0; i < _state.Clues.Count; i++)
                {
                    StoryClue cl = _state.Clues[i];
                    sb.Append("  • ").Append(cl.Title).Append(" — ").Append(cl.Description).Append('\n');
                }
            }

            sb.Append("\nЛОТЫ АУКЦИОНА (").Append(_state.WonLots.Count).Append("):\n");
            if (_state.WonLots.Count == 0)
                sb.Append("  • Лоты ещё не выиграны.\n");
            else
                for (int i = 0; i < _state.WonLots.Count; i++)
                    sb.Append("  • ").Append(_state.WonLots[i].Title).Append('\n');

            _evidenceListText.text = sb.ToString();

            if (_state.AlibiContradictionFound)
            {
                string detail = _state.Contradictions.Count > 0 ? _state.Contradictions[0].Explanation : "Противоречие доказано.";
                _alibiStatusDetailText.text = "АЛИБИ ВСКРЫТО ✓  " + detail;
                _alibiStatusDetailText.color = StoryUiStyle.MintAccent;
            }
            else
            {
                _alibiStatusDetailText.text = "АЛИБИ: записано версий " + _state.Alibis.Count + ". Нажмите «Сопоставить Алиби», чтобы проверить несовпадения.";
                _alibiStatusDetailText.color = StoryUiStyle.AmberAccent;
            }
        }

        private void OnManualCheckAlibiClicked()
        {
            if (_state == null) return;
            int newlyFound = _state.AutoDetectAlibiContradictions();
            RefreshStatusBar();
            RefreshEvidenceDrawer();
            if (newlyFound > 0 && _runner != null)
            {
                _currentView = _runner.GetCurrentView();
                RefreshSceneContent();
            }
        }

        // ------------------------------------------------------------------ Оверлей 3D-броска D20

        private void OpenRollOverlay(StoryChoiceResolution res)
        {
            _rollSettled = false;
            _rollFakeNumberTimer = 0f;
            _rollOverlayRoot.SetActive(true);

            D20RollResult r = res.Roll;
            string prompt = res.Choice != null && res.Choice.Roll != null && !string.IsNullOrEmpty(res.Choice.Roll.Prompt)
                ? res.Choice.Roll.Prompt
                : ("Бросок D20 — " + HeroCatalog.NameRu(r.Hero));
            _rollPromptText.text = prompt.ToUpperInvariant();
            _rollBigNumberText.text = "?";
            _rollBigNumberText.color = StoryUiStyle.PrimaryAccent;
            _rollFormulaText.text = "Кость D20 катится по каменным плитам...";
            _rollBandBadgeText.text = "БРОСОК D20...";
            _rollBandBadgeBg.color = StoryUiStyle.ButtonBg;
            _rollOutcomeText.text = string.Empty;
            _rollContinueLabel.text = "ПРОПУСТИТЬ АНИМАЦИЮ";

            _d20Stage.StartRoll(r, () => RevealRollResult(res), d20RollDurationSeconds);
        }

        private void RevealRollResult(StoryChoiceResolution res)
        {
            _rollSettled = true;
            D20RollResult r = res.Roll;
            Color bandColor = StoryUiStyle.BandColor(r.Band);

            _rollBigNumberText.text = r.ClampedTotal.ToString();
            _rollBigNumberText.color = bandColor;

            D20RollModifierBreakdown m = r.Modifiers;
            _rollFormulaText.text =
                "Грань: " + r.NaturalRoll +
                "   |   Алгоритм: " + FormatSigned(m.AlgorithmTotal) +
                "   |   Класс (" + HeroCatalog.NameRu(r.Hero) + "): " + FormatSigned(m.ClassBonus) +
                (m.SupportBonus != 0 ? "   |   Поддержка: " + FormatSigned(m.SupportBonus) : "") +
                (m.MadnessPenalty != 0 ? "   |   Безумие: " + FormatSigned(m.MadnessPenalty) : "") +
                "   ⇒   ИТОГ: " + r.ClampedTotal;

            _rollBandBadgeText.text = r.BandTitleRu.ToUpperInvariant() + "  (" + r.BandRangeLabel + ")";
            _rollBandBadgeBg.color = new Color(bandColor.r * 0.28f, bandColor.g * 0.28f, bandColor.b * 0.28f, 0.96f);
            _rollBandBadgeText.color = bandColor;

            string extra = res.AlibiContradictionNewlyFound
                ? "\n\n[АЛИБИ] Найдено противоречие в версии Глаза!"
                : string.Empty;
            _rollOutcomeText.text = (res.OutcomeText ?? string.Empty) + extra;
            _rollContinueLabel.text = "ПРОДОЛЖИТЬ";
        }

        private void OnRollContinueClicked()
        {
            if (!_rollSettled)
            {
                _d20Stage?.SkipToSettle();
                return;
            }
            StoryChoiceResolution res = _pendingResolution;
            _pendingResolution = null;
            CloseRollOverlay();
            if (res != null) FinishResolution(res);
        }

        private void CloseRollOverlay()
        {
            if (_rollOverlayRoot != null) _rollOverlayRoot.SetActive(false);
            _d20Stage?.SetVisible(false);
        }

        private void FinishResolution(StoryChoiceResolution res)
        {
            OnChoiceResolved?.Invoke(res);

            if (res.ResolvedEnding != null && res.ChapterCompleted)
            {
                Hide();
                OnEndingReached?.Invoke(res.ResolvedEnding);
                return;
            }

            // Узел kind="run" внутри главы (например chapter1.board → chapter1.clink):
            // сначала запускаем забег по доске через OnBoardRunRequested, а переход к nextNodeId делаем после возврата.
            bool midChapterBoardRun = _currentView != null
                && _currentView.TriggersBoardRun
                && !string.IsNullOrEmpty(res.RequestedRunLevelId)
                && !res.ChapterCompleted
                && OnBoardRunRequested != null;
            if (midChapterBoardRun)
            {
                PendingNextNodeId = res.NextNodeId ?? string.Empty;
                Hide();
                OnBoardRunRequested.Invoke(res.RequestedRunLevelId);
                return;
            }

            if (!string.IsNullOrEmpty(res.NextNodeId) && _runner != null)
            {
                StoryNodeView nextView = _runner.EnterNode(res.NextNodeId);
                ShowNode(nextView, _state);
                return;
            }

            string chapterId = _currentView != null && _currentView.Chapter != null ? _currentView.Chapter.ChapterId : string.Empty;
            PendingNextNodeId = string.Empty;
            Hide();
            if (!string.IsNullOrEmpty(res.RequestedRunLevelId))
                OnBoardRunRequested?.Invoke(res.RequestedRunLevelId);
            OnChapterCompleted?.Invoke(chapterId);
        }

        private static string FormatSigned(int v) => v > 0 ? "+" + v : v.ToString();

        // ------------------------------------------------------------------ Построение UI

        private void BuildIfNeeded()
        {
            if (_built) return;
            _built = true;

            _canvas = StoryUiStyle.CreateOverlayCanvas(transform, "StoryNodeCanvas", canvasSortingOrder);
            RectTransform root = _canvas.GetComponent<RectTransform>();

            Image dim = StoryUiStyle.CreatePanel(root, "Backdrop", StoryUiStyle.BackdropDim, raycast: true);
            StoryUiStyle.Stretch(dim.rectTransform);

            Image frame = StoryUiStyle.CreatePanel(root, "StoryFrame", StoryUiStyle.CardBg);
            StoryUiStyle.SetAnchors(frame.rectTransform, 0.03f, 0.035f, 0.97f, 0.965f);
            StoryUiStyle.AddBorder(frame, StoryUiStyle.DividerGold, 2f);

            // 1. Верхняя панель статуса 4 секретных слов
            Image topBar = StoryUiStyle.CreatePanel(frame.transform, "StatusTopBar", StoryUiStyle.TopBarBg);
            StoryUiStyle.SetAnchors(topBar.rectTransform, 0f, 0.90f, 1f, 1f);

            _chapterTitleText = StoryUiStyle.CreateText(topBar.transform, "ChapterTitle", "", 17, StoryUiStyle.PrimaryAccent, TextAnchor.MiddleLeft, FontStyle.Bold);
            StoryUiStyle.SetAnchors(_chapterTitleText.rectTransform, 0.018f, 0.45f, 0.56f, 0.96f);

            _statusAlgoText = StoryUiStyle.CreateText(topBar.transform, "AlgoStat", "", 13, StoryUiStyle.EyeViolet, TextAnchor.MiddleLeft, FontStyle.Bold);
            StoryUiStyle.SetAnchors(_statusAlgoText.rectTransform, 0.018f, 0.05f, 0.34f, 0.48f);

            _statusCoinsText = StoryUiStyle.CreateText(topBar.transform, "AuctionStat", "", 13, StoryUiStyle.AmberAccent, TextAnchor.MiddleLeft, FontStyle.Bold);
            StoryUiStyle.SetAnchors(_statusCoinsText.rectTransform, 0.35f, 0.05f, 0.66f, 0.48f);

            _statusWitnessText = StoryUiStyle.CreateText(topBar.transform, "WitnessStat", "", 14, StoryUiStyle.IvoryText, TextAnchor.MiddleRight, FontStyle.Bold);
            StoryUiStyle.SetAnchors(_statusWitnessText.rectTransform, 0.58f, 0.48f, 0.80f, 0.94f);

            _statusAlibiText = StoryUiStyle.CreateText(topBar.transform, "AlibiStat", "", 13, StoryUiStyle.AmberAccent, TextAnchor.MiddleRight, FontStyle.Bold);
            StoryUiStyle.SetAnchors(_statusAlibiText.rectTransform, 0.64f, 0.05f, 0.80f, 0.48f);

            _evidenceToggleBtn = StoryUiStyle.CreateButton(topBar.transform, "BtnEvidence", "СВИДЕТЕЛЬ / АЛИБИ", 13,
                StoryUiStyle.ButtonBg, StoryUiStyle.MintAccent, StoryUiStyle.MintAccent,
                ToggleEvidenceDrawer, out _, out _);
            StoryUiStyle.SetAnchors(_evidenceToggleBtn.GetComponent<RectTransform>(), 0.815f, 0.16f, 0.985f, 0.84f);

            // 2. Центральная область: слева портрет, справа реплика + Аукцион
            Image mainCard = StoryUiStyle.CreatePanel(frame.transform, "SceneArea", StoryUiStyle.CardInnerBg);
            StoryUiStyle.SetAnchors(mainCard.rectTransform, 0.02f, 0.36f, 0.98f, 0.885f);
            _moodFrameBorder = StoryUiStyle.CreatePanel(mainCard.transform, "MoodAccent", StoryUiStyle.DividerGold);
            StoryUiStyle.SetAnchors(_moodFrameBorder.rectTransform, 0f, 0.985f, 1f, 1f);

            // Левая колонка: портрет из Art/DiceHeroes/Portraits + шкала безумия
            Image portraitCard = StoryUiStyle.CreatePanel(mainCard.transform, "PortraitCard", NordPalette.WithAlpha(NordPalette.Step(NordPalette.DawnstarNight, 0.22f), 0.95f));
            StoryUiStyle.SetAnchors(portraitCard.rectTransform, 0.018f, 0.05f, 0.305f, 0.94f);
            StoryUiStyle.AddBorder(portraitCard, StoryUiStyle.DividerGold, 1.3f);

            RectTransform pRt = StoryUiStyle.CreateRect("PortraitImage", portraitCard.transform);
            StoryUiStyle.SetAnchors(pRt, 0.06f, 0.22f, 0.94f, 0.96f);
            _portraitImg = pRt.gameObject.AddComponent<Image>();
            _portraitImg.preserveAspect = true;
            _portraitImg.raycastTarget = false;

            _speakerNameText = StoryUiStyle.CreateText(portraitCard.transform, "Speaker", "", 19, StoryUiStyle.PrimaryAccent, TextAnchor.MiddleCenter, FontStyle.Bold);
            StoryUiStyle.SetAnchors(_speakerNameText.rectTransform, 0.04f, 0.11f, 0.96f, 0.22f);

            _heroMadnessText = StoryUiStyle.CreateText(portraitCard.transform, "MadnessLbl", "", 12, StoryUiStyle.MintAccent, TextAnchor.MiddleCenter);
            StoryUiStyle.SetAnchors(_heroMadnessText.rectTransform, 0.04f, 0.045f, 0.96f, 0.115f);

            Image madTrack = StoryUiStyle.CreatePanel(portraitCard.transform, "MadTrack", NordPalette.WithAlpha(NordPalette.Step(NordPalette.MorthalSoot, 0.7f), 0.9f));
            StoryUiStyle.SetAnchors(madTrack.rectTransform, 0.08f, 0.018f, 0.92f, 0.042f);
            _heroMadnessFill = StoryUiStyle.CreatePanel(madTrack.transform, "MadFill", StoryUiStyle.MintAccent);
            StoryUiStyle.SetAnchors(_heroMadnessFill.rectTransform, 0f, 0f, 0f, 1f);

            // Правая колонка: заголовок сцены, текст, Аукцион-баннер, кнопка «Далее»
            RectTransform textCol = StoryUiStyle.CreateRect("DialogueColumn", mainCard.transform);
            StoryUiStyle.SetAnchors(textCol, 0.325f, 0.05f, 0.98f, 0.94f);

            _sceneTitleText = StoryUiStyle.CreateText(textCol, "SceneTitle", "", 22, StoryUiStyle.IvoryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            StoryUiStyle.SetAnchors(_sceneTitleText.rectTransform, 0f, 0.85f, 0.76f, 1f);

            _lineCounterText = StoryUiStyle.CreateText(textCol, "LineCounter", "", 13, StoryUiStyle.MutedText, TextAnchor.MiddleRight);
            StoryUiStyle.SetAnchors(_lineCounterText.rectTransform, 0.76f, 0.86f, 1f, 0.99f);

            // Баннер лота Аукциона (показывается на узлах kind="auction")
            Image aucPanel = StoryUiStyle.CreatePanel(textCol, "AuctionBanner", NordPalette.WithAlpha(NordPalette.Step(NordPalette.MarkarthLeather, 0.55f), 0.92f));
            StoryUiStyle.SetAnchors(aucPanel.rectTransform, 0f, 0.57f, 1f, 0.84f);
            StoryUiStyle.AddBorder(aucPanel, StoryUiStyle.AmberAccent, 1.5f);
            _auctionBannerRoot = aucPanel.gameObject;

            _auctionTitleText = StoryUiStyle.CreateText(aucPanel.transform, "AucTitle", "", 15, StoryUiStyle.PrimaryAccent, TextAnchor.MiddleLeft, FontStyle.Bold);
            StoryUiStyle.SetAnchors(_auctionTitleText.rectTransform, 0.02f, 0.62f, 0.98f, 0.95f);
            _auctionDescText = StoryUiStyle.CreateText(aucPanel.transform, "AucDesc", "", 13, StoryUiStyle.IvoryText, TextAnchor.MiddleLeft);
            StoryUiStyle.SetAnchors(_auctionDescText.rectTransform, 0.02f, 0.30f, 0.98f, 0.64f);
            _auctionCostsText = StoryUiStyle.CreateText(aucPanel.transform, "AucCosts", "", 13, StoryUiStyle.AmberAccent, TextAnchor.MiddleLeft, FontStyle.Bold);
            StoryUiStyle.SetAnchors(_auctionCostsText.rectTransform, 0.02f, 0.04f, 0.98f, 0.32f);
            _auctionBannerRoot.SetActive(false);

            _bodyText = StoryUiStyle.CreateText(textCol, "BodyText", "", 20, StoryUiStyle.IvoryText, TextAnchor.UpperLeft);
            StoryUiStyle.SetAnchors(_bodyText.rectTransform, 0f, 0.14f, 1f, 0.56f);

            _nextLineBtn = StoryUiStyle.CreateButton(textCol, "BtnNextLine", "ДАЛЕЕ", 15,
                StoryUiStyle.PrimaryAccent, StoryUiStyle.DarkInk, Color.white,
                AdvanceLineOrContinue, out _, out _nextLineBtnLabel);
            StoryUiStyle.SetAnchors(_nextLineBtn.GetComponent<RectTransform>(), 0.68f, 0f, 1f, 0.13f);

            // 3. Нижняя зона: 2–3 выбора (до 4) или кнопка «Продолжить»
            RectTransform choicesRt = StoryUiStyle.CreateRect("ChoicesContainer", frame.transform);
            StoryUiStyle.SetAnchors(choicesRt, 0.02f, 0.03f, 0.98f, 0.34f);
            _choicesContainer = choicesRt.gameObject;

            float rowH = 1f / MaxChoiceButtons;
            for (int i = 0; i < MaxChoiceButtons; i++)
            {
                int idx = i;
                float top = 1f - i * rowH;
                float bot = top - rowH + 0.025f;

                Image bg = StoryUiStyle.CreatePanel(choicesRt, "Choice_" + i, StoryUiStyle.ButtonBg, raycast: true);
                StoryUiStyle.SetAnchors(bg.rectTransform, 0f, bot, 1f, top - 0.01f);
                Outline outline = StoryUiStyle.AddBorder(bg, StoryUiStyle.DividerGold, 1.3f);

                var btn = bg.gameObject.AddComponent<Button>();
                btn.targetGraphic = bg;
                btn.onClick.AddListener(() => SelectChoice(idx));

                Text mainLbl = StoryUiStyle.CreateText(bg.transform, "Main", "", 17, StoryUiStyle.IvoryText, TextAnchor.MiddleLeft, FontStyle.Bold);
                StoryUiStyle.SetAnchors(mainLbl.rectTransform, 0.018f, 0.42f, 0.80f, 0.94f);

                Text subLbl = StoryUiStyle.CreateText(bg.transform, "Sub", "", 13, StoryUiStyle.MutedText, TextAnchor.MiddleLeft);
                StoryUiStyle.SetAnchors(subLbl.rectTransform, 0.018f, 0.05f, 0.80f, 0.44f);

                Text badge = StoryUiStyle.CreateText(bg.transform, "Badge", "", 13, StoryUiStyle.PrimaryAccent, TextAnchor.MiddleCenter, FontStyle.Bold);
                StoryUiStyle.SetAnchors(badge.rectTransform, 0.81f, 0.08f, 0.985f, 0.92f);

                _choiceButtons[i] = btn;
                _choiceBgs[i] = bg;
                _choiceOutlines[i] = outline;
                _choiceMainLabels[i] = mainLbl;
                _choiceSubLabels[i] = subLbl;
                _choiceBadgeLabels[i] = badge;
            }

            _linearContinueBtn = StoryUiStyle.CreateButton(frame.transform, "BtnLinearContinue", "ПРОДОЛЖИТЬ", 18,
                StoryUiStyle.PrimaryAccent, StoryUiStyle.DarkInk, Color.white,
                AdvanceLineOrContinue, out _, out _linearContinueLabel);
            StoryUiStyle.SetAnchors(_linearContinueBtn.GetComponent<RectTransform>(), 0.28f, 0.10f, 0.72f, 0.24f);

            // 4. Панель «Свидетель и Алиби»
            BuildEvidenceDrawer(root);

            // 5. Модальное окно 3D-броска D20 (DiceHero_D20 катится)
            BuildD20RollOverlay(root);
        }

        private void BuildEvidenceDrawer(RectTransform root)
        {
            Image dim = StoryUiStyle.CreatePanel(root, "EvidenceOverlay", NordPalette.WithAlpha(NordPalette.Step(NordPalette.DawnstarNight, 0.08f), 0.82f), raycast: true);
            StoryUiStyle.Stretch(dim.rectTransform);
            _evidenceDrawerRoot = dim.gameObject;

            Image card = StoryUiStyle.CreatePanel(dim.transform, "EvidenceCard", StoryUiStyle.CardBg);
            StoryUiStyle.SetAnchors(card.rectTransform, 0.14f, 0.12f, 0.86f, 0.88f);
            StoryUiStyle.AddBorder(card, StoryUiStyle.MintAccent, 2f);

            Text title = StoryUiStyle.CreateText(card.transform, "Title", "ЖУРНАЛ: СВИДЕТЕЛЬ, УЛИКИ И АЛИБИ", 22, StoryUiStyle.MintAccent, TextAnchor.MiddleCenter, FontStyle.Bold);
            StoryUiStyle.SetAnchors(title.rectTransform, 0.04f, 0.88f, 0.96f, 0.97f);

            _evidenceListText = StoryUiStyle.CreateText(card.transform, "List", "", 15, StoryUiStyle.IvoryText, TextAnchor.UpperLeft);
            StoryUiStyle.SetAnchors(_evidenceListText.rectTransform, 0.04f, 0.24f, 0.96f, 0.86f);

            _alibiStatusDetailText = StoryUiStyle.CreateText(card.transform, "AlibiDetail", "", 15, StoryUiStyle.AmberAccent, TextAnchor.MiddleLeft, FontStyle.Bold);
            StoryUiStyle.SetAnchors(_alibiStatusDetailText.rectTransform, 0.04f, 0.13f, 0.96f, 0.23f);

            _checkAlibiNowBtn = StoryUiStyle.CreateButton(card.transform, "BtnCheckAlibi", "СОПОСТАВИТЬ АЛИБИ", 15,
                StoryUiStyle.PrimaryAccent, StoryUiStyle.DarkInk, Color.white,
                OnManualCheckAlibiClicked, out _, out _);
            StoryUiStyle.SetAnchors(_checkAlibiNowBtn.GetComponent<RectTransform>(), 0.05f, 0.03f, 0.48f, 0.115f);

            Button closeBtn = StoryUiStyle.CreateButton(card.transform, "BtnCloseEvidence", "ЗАКРЫТЬ", 15,
                StoryUiStyle.ButtonBg, StoryUiStyle.IvoryText, StoryUiStyle.DividerGold,
                () => _evidenceDrawerRoot.SetActive(false), out _, out _);
            StoryUiStyle.SetAnchors(closeBtn.GetComponent<RectTransform>(), 0.52f, 0.03f, 0.95f, 0.115f);

            _evidenceDrawerRoot.SetActive(false);
        }

        private void BuildD20RollOverlay(RectTransform root)
        {
            _d20Stage = new D20RollVisualStage(transform, diceHeroD20Prefab);

            Image dim = StoryUiStyle.CreatePanel(root, "D20RollOverlay", NordPalette.WithAlpha(NordPalette.Step(NordPalette.DawnstarNight, 0.08f), 0.86f), raycast: true);
            StoryUiStyle.Stretch(dim.rectTransform);
            _rollOverlayRoot = dim.gameObject;

            Image card = StoryUiStyle.CreatePanel(dim.transform, "D20RollCard", StoryUiStyle.CardBg);
            StoryUiStyle.SetAnchors(card.rectTransform, 0.16f, 0.10f, 0.84f, 0.90f);
            StoryUiStyle.AddBorder(card, StoryUiStyle.PrimaryAccent, 2f);

            _rollPromptText = StoryUiStyle.CreateText(card.transform, "Prompt", "БРОСОК D20", 19, StoryUiStyle.PrimaryAccent, TextAnchor.MiddleCenter, FontStyle.Bold);
            StoryUiStyle.SetAnchors(_rollPromptText.rectTransform, 0.04f, 0.88f, 0.96f, 0.97f);

            // 3D-окно модели DiceHero_D20 (слева)
            Image vpFrame = StoryUiStyle.CreatePanel(card.transform, "D20ViewportFrame", StoryUiStyle.CardInnerBg);
            StoryUiStyle.SetAnchors(vpFrame.rectTransform, 0.04f, 0.34f, 0.46f, 0.86f);
            StoryUiStyle.AddBorder(vpFrame, StoryUiStyle.DividerGold, 1.4f);

            RectTransform rawRt = StoryUiStyle.CreateRect("D20RawImage", vpFrame.transform);
            StoryUiStyle.Stretch(rawRt, 6f, 6f);
            _d20ViewportImg = rawRt.gameObject.AddComponent<RawImage>();
            _d20ViewportImg.texture = _d20Stage.OutputTexture;
            _d20ViewportImg.raycastTarget = false;

            // Правая часть: выпавшее число, формула модификатора, диапазон README
            _rollBigNumberText = StoryUiStyle.CreateText(card.transform, "BigRoll", "20", 72, StoryUiStyle.PrimaryAccent, TextAnchor.MiddleCenter, FontStyle.Bold);
            StoryUiStyle.SetAnchors(_rollBigNumberText.rectTransform, 0.49f, 0.56f, 0.96f, 0.86f);

            _rollBandBadgeBg = StoryUiStyle.CreatePanel(card.transform, "BandBadge", StoryUiStyle.ButtonBg);
            StoryUiStyle.SetAnchors(_rollBandBadgeBg.rectTransform, 0.50f, 0.44f, 0.95f, 0.55f);
            StoryUiStyle.AddBorder(_rollBandBadgeBg, StoryUiStyle.DividerGold, 1.2f);
            _rollBandBadgeText = StoryUiStyle.CreateText(_rollBandBadgeBg.transform, "BandTxt", "", 16, StoryUiStyle.IvoryText, TextAnchor.MiddleCenter, FontStyle.Bold);
            StoryUiStyle.Stretch(_rollBandBadgeText.rectTransform, 8f, 4f);

            _rollFormulaText = StoryUiStyle.CreateText(card.transform, "Formula", "", 14, StoryUiStyle.MutedText, TextAnchor.MiddleCenter);
            StoryUiStyle.SetAnchors(_rollFormulaText.rectTransform, 0.48f, 0.33f, 0.96f, 0.43f);

            // Текст сюжетного исхода внизу
            Image outBox = StoryUiStyle.CreatePanel(card.transform, "OutcomeBox", StoryUiStyle.CardInnerBg);
            StoryUiStyle.SetAnchors(outBox.rectTransform, 0.04f, 0.14f, 0.96f, 0.31f);
            _rollOutcomeText = StoryUiStyle.CreateText(outBox.transform, "OutcomeTxt", "", 17, StoryUiStyle.IvoryText, TextAnchor.MiddleCenter);
            StoryUiStyle.Stretch(_rollOutcomeText.rectTransform, 14f, 8f);

            _rollContinueBtn = StoryUiStyle.CreateButton(card.transform, "BtnRollContinue", "ПРОДОЛЖИТЬ", 17,
                StoryUiStyle.PrimaryAccent, StoryUiStyle.DarkInk, Color.white,
                OnRollContinueClicked, out _, out _rollContinueLabel);
            StoryUiStyle.SetAnchors(_rollContinueBtn.GetComponent<RectTransform>(), 0.28f, 0.03f, 0.72f, 0.115f);

            _rollOverlayRoot.SetActive(false);
        }
    }
}
