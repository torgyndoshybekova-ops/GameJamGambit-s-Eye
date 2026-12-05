using System;
using System.Text;
using Horse.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Horse.Gameplay.Story
{
    /// <summary>
    /// Самостоятельный экран сюжетного узла Gambit's Eye:
    /// портрет из Art/DiceHeroes/Portraits, реплики и текст сцены, карточка лота Аукциона,
    /// панель карт Свидетеля и проверки Алиби, 2–3 выбора и 3D-бросок D20 (модель DiceHero_D20 катится).
    /// Подключается Ролью 1 в HorseGame через события без правки сцен.
    ///
    /// Look: the shaft and the Eye stay visible above a single dialogue band. The speaker (the Narrator first) steps
    /// in from the side, breathes, hops on every new line and answers when clicked; the text is told letter by
    /// letter; choices are plain lines that light up under the pointer. The cave hums and drips around it
    /// (<see cref="StoryAmbience"/>).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StoryNodeScreen : MonoBehaviour
    {
        private const int MaxChoiceButtons = 4;
        private const float LettersPerSecond = 70f;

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

        // Верхняя строка: глава и 4 секретных слова
        private Text _chapterTitleText;
        private Text _statusLineText;
        private Button _evidenceToggleBtn;

        // Говорящий: портрет без рамки, имя, безумие
        private RectTransform _speakerRig;
        private Image _portraitImg;
        private Text _speakerNameText;
        private Text _heroMadnessText;
        private Image _heroMadnessFill;
        private Text _asideText;

        // Полоса диалога
        private RectTransform _band;
        private AspectRatioFitter _portraitFitter;
        private const float SpeakerFeet = .16f;
        private CanvasGroup _bandGroup;
        private Text _sceneTitleText;
        private Text _bodyText;
        private Button _nextLineBtn;
        private Text _nextLineBtnLabel;

        private GameObject _auctionBannerRoot;
        private Text _auctionTitleText;
        private Text _auctionDescText;
        private Text _auctionCostsText;

        // Выборы: простые строки, подсвечиваются под курсором
        private GameObject _choicesContainer;
        private readonly Button[] _choiceButtons = new Button[MaxChoiceButtons];
        private readonly CanvasGroup[] _choiceGroups = new CanvasGroup[MaxChoiceButtons];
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

        // Анимация: вход экрана, говорящий, печать текста, появление выборов
        private string _fullText = string.Empty;
        private float _typed;
        private float _clock, _entrance = 1f, _speakerIn = 1f, _hop, _poke, _asideLeft, _choicesShownAt = -1f;
        private string _lastSpeaker;
        private int _asideIndex;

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
            Animate(Mathf.Min(Time.unscaledDeltaTime, .05f));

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
                    UserAdvance();
                return;
            }

            if (_currentView != null && _currentView.Choices.Count > 0)
            {
                if (!TextDone)
                {
                    if (kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame) FinishTyping();
                }
                else if (kb.digit1Key.wasPressedThisFrame) SelectChoice(0);
                else if (kb.digit2Key.wasPressedThisFrame) SelectChoice(1);
                else if (kb.digit3Key.wasPressedThisFrame) SelectChoice(2);
                else if (kb.digit4Key.wasPressedThisFrame) SelectChoice(3);
            }
            else if (kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame)
            {
                UserAdvance();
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

            // A new chapter: the band rises, the Narrator steps in and starts telling.
            _entrance = 0f;
            _lastSpeaker = null;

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

            bool wasHidden = !_canvas.gameObject.activeSelf;
            _currentView = view;
            _state = state ?? _state ?? new StoryState();
            _lineIndex = 0;
            _pendingResolution = null;
            PendingNextNodeId = string.Empty;

            _canvas.gameObject.SetActive(true);
            CloseRollOverlay();
            if (wasHidden) { _entrance = 0f; _lastSpeaker = null; }
            StoryAmbience.SetDialogue(true);

            RefreshStatusBar();
            RefreshSceneContent();
            OnNodeEntered?.Invoke(view);
        }

        public void Hide()
        {
            CloseRollOverlay();
            if (_evidenceDrawerRoot != null) _evidenceDrawerRoot.SetActive(false);
            if (_canvas != null && _canvas.gameObject.activeSelf) StoryAmbience.SetDialogue(false);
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

        /// <summary>The player's "next": the first press finishes the line being told, the second moves on.</summary>
        private void UserAdvance()
        {
            if (!TextDone) { FinishTyping(); return; }
            AdvanceLineOrContinue();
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

        private bool TextDone => _typed >= _fullText.Length;

        private void FinishTyping()
        {
            _typed = _fullText.Length;
            _bodyText.text = _fullText;
        }

        // ------------------------------------------------------------------ Обновление UI

        private void RefreshStatusBar()
        {
            if (_state == null) return;
            _chapterTitleText.text = _currentView != null && _currentView.Chapter != null
                ? _currentView.Chapter.Title
                : "Gambit's Eye";

            // One calm line under the chapter: each secret word in ivory, its value in its own colour.
            string algo = _state.LastRun != null && _state.LastRun.HasRun
                ? "угадал " + _state.LastRun.GuessedPercent + "%"
                : "ждёт забега";
            bool witness = _state.SharedTestimonyCount >= EndingResolver.MinWitnessCards;
            var sb = new StringBuilder();
            Stat(sb, "Алгоритм", algo, StoryUiStyle.EyeViolet);
            Stat(sb, "Аукцион", _state.Coins + " " + Coins(_state.Coins), StoryUiStyle.AmberAccent);
            Stat(sb, "Сплочённость", _state.TeamUnity + "%", StoryUiStyle.AmberAccent);
            Stat(sb, "Свидетель", _state.SharedTestimonyCount + " из 4", witness ? StoryUiStyle.MintAccent : StoryUiStyle.IvoryText);
            Stat(sb, "Алиби", _state.AlibiContradictionFound ? "вскрыто" : "не проверено",
                _state.AlibiContradictionFound ? StoryUiStyle.MintAccent : StoryUiStyle.DangerAccent);
            _statusLineText.text = sb.ToString();
        }

        private static void Stat(StringBuilder sb, string word, string value, Color color)
        {
            if (sb.Length > 0) sb.Append("<color=#8a7f6c>   ·   </color>");
            sb.Append(word).Append("  <color=#").Append(ColorUtility.ToHtmlStringRGB(color)).Append('>').Append(value).Append("</color>");
        }

        private static string Coins(int n)
        {
            int m = Math.Abs(n) % 100, d = m % 10;
            if (m >= 11 && m <= 14) return "монет";
            return d == 1 ? "монета" : d >= 2 && d <= 4 ? "монеты" : "монет";
        }

        private void RefreshSceneContent()
        {
            if (_currentView == null) return;

            _sceneTitleText.text = string.IsNullOrEmpty(_currentView.Title) ? string.Empty : _currentView.Title.TrimEnd('.');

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
            }

            string speakerName = string.IsNullOrEmpty(speaker) ? HeroCatalog.NameRu(_currentView.SpotlightHero) : speaker;
            _speakerNameText.text = speakerName;
            _portraitImg.sprite = StoryPortraitLoader.Load(portrait, _currentView.SpotlightHero);
            if (_portraitFitter && _portraitImg.sprite)
                _portraitFitter.aspectRatio = _portraitImg.sprite.rect.width / Mathf.Max(1f, _portraitImg.sprite.rect.height);
            _portraitImg.preserveAspect = true;

            // A new speaker steps in from the side; the same one hops: a new line has begun.
            if (speakerName != _lastSpeaker) _speakerIn = 0f;
            else _hop = 1f;
            _lastSpeaker = speakerName;
            _asideLeft = 0f;
            StoryAmbience.Murmur(speakerName, (float)_currentView.Node.Mood);

            _fullText = text ?? string.Empty;
            _typed = 0f;
            _bodyText.text = string.Empty;

            // Шкала безумия героя сцены
            HeroClass heroForBar = HeroCatalog.TryParse(portrait, out HeroClass parsedPortraitHero)
                ? parsedPortraitHero
                : _currentView.SpotlightHero;
            int mad = _state != null ? _state.GetMadness(heroForBar) : 0;
            bool captured = _state != null && _state.IsCapturedByEye(heroForBar);
            _heroMadnessText.text = HeroCatalog.NameRu(heroForBar) + ", безумие " + mad + " из 100" + (captured ? ", во власти Глаза" : "");
            _heroMadnessText.color = StoryUiStyle.MadnessColor(mad);
            _heroMadnessFill.color = StoryUiStyle.MadnessColor(mad);
            _heroMadnessFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(mad / 100f), 1f);

            // Лот Аукциона
            bool hasAuction = _currentView.Auction != null;
            _auctionBannerRoot.SetActive(hasAuction);
            if (hasAuction)
            {
                AuctionSpec a = _currentView.Auction;
                _auctionTitleText.text = "Лот Аукциона: " + a.LotTitle;
                _auctionDescText.text = a.LotDescription;
                _auctionCostsText.text = "Цена " + a.CoinPrice + " " + Coins(a.CoinPrice) + " или память (безумие +" + a.MemoryMadnessCost + ")" +
                                         (a.AllowExpose ? ". Можно разоблачить броском D20" : "");
            }

            // Либо «Дальше» по репликам, либо выборы / финальное продолжение
            bool moreLines = HasMoreLines();
            _nextLineBtn.gameObject.SetActive(moreLines);
            _choicesShownAt = -1f;
            if (moreLines)
            {
                _nextLineBtnLabel.text = "Дальше";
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
                    _linearContinueLabel.text = "Выйти на доску";
                else if (_currentView.IsEndingNode && _currentView.EndingPreview != null)
                    _linearContinueLabel.text = "Финал «" + _currentView.EndingPreview.TitleRu + "»";
                else
                    _linearContinueLabel.text = "Продолжить";
            }

            for (int i = 0; i < MaxChoiceButtons; i++)
            {
                bool active = i < count;
                _choiceButtons[i].gameObject.SetActive(active);
                if (!active) continue;

                EvaluatedStoryChoice ev = _currentView.Choices[i];
                _choiceButtons[i].interactable = ev.IsEnabled;
                _choiceGroups[i].alpha = 0f;

                _choiceMainLabels[i].text = (i + 1) + ". " + ev.Choice.Text;
                _choiceMainLabels[i].color = ev.IsEnabled ? StoryUiStyle.IvoryText : StoryUiStyle.MutedText;

                // Under the choice: what it costs and gives, so the player knows what they are picking. A closed one says why.
                string sub = ev.IsEnabled ? ChoiceConsequences(ev) : ev.LockedReason;
                _choiceSubLabels[i].text = sub;
                _choiceSubLabels[i].color = ev.IsEnabled ? StoryUiStyle.MutedText : StoryUiStyle.DangerAccent;

                if (ev.HasRoll && ev.RollPreview != null)
                {
                    _choiceBadgeLabels[i].text = "Бросок D20 " + ev.RollPreview.FormatShortRu() + ", " + HeroCatalog.NameRu(ev.RollHero);
                    _choiceBadgeLabels[i].color = StoryUiStyle.PrimaryAccent;
                }
                else
                {
                    _choiceBadgeLabels[i].text = ev.IsEnabled ? string.Empty : "Закрыто";
                    _choiceBadgeLabels[i].color = StoryUiStyle.DangerAccent;
                }
                LayoutChoiceRow(i, count);
            }
        }

        /// <summary>
        /// Rows share the choice area between the choices actually shown, so two choices get tall rows
        /// with the consequence on a second line. When a row is too low for two lines (four choices),
        /// the consequence follows the choice on the same line. The choice text itself is never cut off.
        /// </summary>
        private void LayoutChoiceRow(int i, int count)
        {
            int rows = Mathf.Clamp(count, 2, MaxChoiceButtons);
            float rowH = 1f / rows;
            var slot = (RectTransform)_choiceButtons[i].transform.parent;
            StoryUiStyle.SetAnchors(slot, 0f, 1f - (i + 1) * rowH, 1f, 1f - i * rowH);

            Text main = _choiceMainLabels[i], sub = _choiceSubLabels[i];
            main.verticalOverflow = VerticalWrapMode.Overflow;
            sub.verticalOverflow = VerticalWrapMode.Overflow;
            float rowPx = ((RectTransform)_choicesContainer.transform).rect.height * rowH;
            bool twoLines = rowPx >= main.fontSize + sub.fontSize + 5f;

            // The consequence stays on one line; it may run under the badge column when there is no badge.
            bool badge = !string.IsNullOrEmpty(_choiceBadgeLabels[i].text);
            sub.horizontalOverflow = HorizontalWrapMode.Overflow;
            float subRight = badge ? 0.72f : 0.99f;
            if (string.IsNullOrEmpty(sub.text))
                StoryUiStyle.SetAnchors(main.rectTransform, 0.015f, 0f, 0.72f, 1f);
            else if (twoLines)
            {
                StoryUiStyle.SetAnchors(main.rectTransform, 0.015f, 0.5f, 0.72f, 1f);
                StoryUiStyle.SetAnchors(sub.rectTransform, 0.015f, 0f, subRight, 0.5f);
            }
            else
            {
                // One line: "1. Choice   consequence", the consequence smaller and muted.
                StoryUiStyle.SetAnchors(main.rectTransform, 0.015f, 0f, 0.72f, 1f);
                main.supportRichText = true;
                main.text += "   <size=" + sub.fontSize + "><color=#" + ColorUtility.ToHtmlStringRGBA(sub.color) + ">" + sub.text + "</color></size>";
                sub.text = string.Empty;
            }
        }

        /// <summary>One short line under a choice: the chapter's own hint, else what its effects change.</summary>
        private static string ChoiceConsequences(EvaluatedStoryChoice ev)
        {
            StoryChoice c = ev.Choice;
            if (!string.IsNullOrEmpty(c.Hint)) return c.Hint;

            var parts = new System.Collections.Generic.List<string>();
            if (c.Effects != null)
                foreach (StoryEffect e in c.Effects)
                {
                    string part = EffectRu(e);
                    if (!string.IsNullOrEmpty(part) && !parts.Contains(part)) parts.Add(part);
                }
            if (ev.HasRoll) parts.Add("исход решит бросок D20");
            return string.Join(" · ", parts);
        }

        private static string EffectRu(StoryEffect e)
        {
            switch (e.Type)
            {
                case StoryEffectType.Madness:
                    if (e.Delta == 0) return null;
                    return WhoRu(e.Hero, "безумие") + " " + Signed(e.Delta);
                case StoryEffectType.Unity:
                    return e.Delta == 0 ? null : "сплочённость " + Signed(e.Delta) + "%";
                case StoryEffectType.Coins:
                    return e.Delta == 0 ? null : "монеты " + Signed(e.Delta);
                case StoryEffectType.AddClue:
                    return string.IsNullOrEmpty(e.Title) ? "новая улика" : "улика «" + e.Title + "»";
                case StoryEffectType.RemoveClue:
                    return "улика пропадёт";
                case StoryEffectType.AddTestimony:
                    return "новое показание";
                case StoryEffectType.ShareTestimony:
                    return "показание станет общим";
                case StoryEffectType.Liberate:
                    return "герой освободится";
                case StoryEffectType.EyeAlert:
                    return "Глаз насторожится";
                default:
                    return null;
            }
        }

        private static string WhoRu(string hero, string what)
        {
            if (string.IsNullOrEmpty(hero) || hero == "Captain") return what + " капитана";
            if (hero == "All") return what + " команды";
            return System.Enum.TryParse(hero, out HeroClass h) ? HeroCatalog.NameRu(h) + ": " + what : what + " героя";
        }

        private static string Signed(int v) => v > 0 ? "+" + v : "−" + (-v);

        // ------------------------------------------------------------------ Анимация

        private void Animate(float dt)
        {
            _clock += dt;

            // Screen entrance: the band rises from below, the world above it stays visible.
            _entrance = Mathf.Min(1f, _entrance + dt / .7f);
            float rise = 1f - Mathf.Pow(1f - _entrance, 5f);
            _band.anchoredPosition = new Vector2(0f, -90f * (1f - rise));
            _bandGroup.alpha = Mathf.Clamp01(_entrance * 2.2f);

            // The speaker steps in from the left, then breathes; a new line makes them hop, a click makes them start.
            _speakerIn = Mathf.Min(1f, _speakerIn + dt / .6f);
            float step = 1f - Mathf.Pow(1f - _speakerIn, 4f);
            _hop = Mathf.Max(0f, _hop - dt * 2.2f);
            _poke = Mathf.Max(0f, _poke - dt * 1.8f);
            float delay = Mathf.Clamp01((_entrance - .25f) / .75f);
            float enter = step * (1f - Mathf.Pow(1f - delay, 3f));
            float breathe = Mathf.Sin(_clock * 1.6f);
            float hop = Mathf.SmoothStep(0f, 1f, Mathf.Sin(Mathf.PI * (1f - _hop))) * _hop;
            float poke = Mathf.Sin(_poke * 9f) * _poke * _poke;
            // Alive but standing: the feet stay on the ground (the rig pivots at them). It breathes, sways and
            // squashes while it speaks; only a new line makes it hop briefly, and it lands again.
            float talk = TextDone ? 0f : Mathf.Abs(Mathf.Sin(_clock * 11f));
            _speakerRig.anchoredPosition = new Vector2(-80f * (1f - enter), 8f * hop);
            float squash = .035f * talk;
            _speakerRig.localScale = new Vector3(1f + .02f * breathe - .05f * hop + .04f * poke + squash * .6f,
                                                 1f - .02f * breathe + .07f * hop - .05f * poke - squash, 1f);
            _speakerRig.localRotation = Quaternion.Euler(0f, 0f, 5f * poke + 2.5f * Mathf.Sin(_clock * .9f) + 1.5f * Mathf.Sin(_clock * 11f) * talk);
            _portraitImg.color = new Color(1f, 1f, 1f, enter);

            // The text is told letter by letter once the band is up.
            if (!TextDone && _entrance > .6f)
            {
                int before = (int)_typed;
                _typed = Mathf.Min(_fullText.Length, _typed + dt * LettersPerSecond);
                int now = (int)_typed;
                if (now != before) _bodyText.text = _fullText.Substring(0, now);
            }

            // Choices come in one after another when the line has been told.
            if (_choicesContainer.activeSelf)
            {
                if (TextDone && _choicesShownAt < 0f) _choicesShownAt = _clock;
                for (int i = 0; i < MaxChoiceButtons; i++)
                {
                    if (!_choiceButtons[i].gameObject.activeSelf) continue;
                    float t = _choicesShownAt < 0f ? 0f : Mathf.Clamp01((_clock - _choicesShownAt - i * .07f) / .4f);
                    float e = 1f - Mathf.Pow(1f - t, 4f);
                    _choiceGroups[i].alpha = e;
                    _choiceGroups[i].blocksRaycasts = t > .3f;
                    var row = (RectTransform)_choiceButtons[i].transform;
                    row.anchoredPosition = new Vector2(16f * (1f - e), 0f);
                }
            }
            if (_linearContinueBtn.gameObject.activeSelf)
            {
                var group = _linearContinueBtn.GetComponent<CanvasGroup>();
                group.alpha = Mathf.MoveTowards(group.alpha, TextDone ? 1f : .35f, dt * 4f);
            }

            // An aside from the speaker fades out on its own.
            if (_asideLeft > 0f)
            {
                _asideLeft -= dt;
                Color c = _asideText.color;
                _asideText.color = new Color(c.r, c.g, c.b, Mathf.Clamp01(_asideLeft / .6f) * Mathf.Clamp01((3.2f - _asideLeft) / .25f));
            }
            else if (_asideText.color.a > 0f) _asideText.color = new Color(1f, 1f, 1f, 0f);
        }

        // Short asides when the player clicks the speaker. Flavour only: they never change the story state.
        private static readonly string[] NarratorAsides =
        {
            "Слушайте внимательно. Здесь даже эхо запоминает.",
            "Я рассказываю это не в первый раз. Но вы впервые слушаете иначе.",
            "Не торопитесь. Глаз любит тех, кто спешит.",
            "Каждый спуск начинается с этих ступеней. Каждый.",
        };

        private static readonly string[] ClinkAsides =
        {
            "Смотреть бесплатно. Пока что.",
            "У каждой вещи здесь была хозяйка. Или хозяин. Или оба.",
            "Торгуюсь со всеми. С Глазом тоже.",
        };

        private static readonly string[] EyeAsides =
        {
            "Ты коснулся меня. Я это запомню.",
            "Я знал, что ты нажмёшь сюда.",
            "Смотри дольше, и я посмотрю в ответ.",
        };

        private static readonly string[] HeroAsides =
        {
            "Держимся вместе. Иначе нас пересчитают поодиночке.",
            "Я слышу шаги. Наши ли?",
            "Ещё немного, и я вспомню, где мы уже были.",
            "Бросай. Я прикрою.",
        };

        private void OnSpeakerClicked()
        {
            if (_currentView == null || IsRollOverlayOpen) return;
            string name = _speakerNameText.text ?? string.Empty;
            string[] pool = name.IndexOf("Рассказ", StringComparison.OrdinalIgnoreCase) >= 0 ? NarratorAsides
                : name.IndexOf("Клинк", StringComparison.OrdinalIgnoreCase) >= 0 ? ClinkAsides
                : name.IndexOf("Глаз", StringComparison.OrdinalIgnoreCase) >= 0 ? EyeAsides
                : HeroAsides;
            _asideText.text = "«" + pool[_asideIndex++ % pool.Length] + "»";
            _asideLeft = 3.2f;
            _poke = 1f;
            StoryAmbience.Murmur(name, 1f);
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
            sb.Append("Показания для Свидетеля, открыто ").Append(_state.SharedTestimonyCount).Append(" из 4\n");
            if (_state.TestimonyCards.Count == 0)
            {
                sb.Append("Пока ни одного.\n");
            }
            else
            {
                for (int i = 0; i < _state.TestimonyCards.Count; i++)
                {
                    TestimonyCard c = _state.TestimonyCards[i];
                    sb.Append(HeroCatalog.NameRu(c.Hero)).Append(": ")
                      .Append(c.Title).Append(c.SharedWithParty ? " (открыто)" : " (скрыто)")
                      .Append(". ").Append(c.Claim).Append('\n');
                }
            }

            sb.Append("\nУлики, ").Append(_state.Clues.Count).Append('\n');
            if (_state.Clues.Count == 0)
            {
                sb.Append("Улик пока нет.\n");
            }
            else
            {
                for (int i = 0; i < _state.Clues.Count; i++)
                {
                    StoryClue cl = _state.Clues[i];
                    sb.Append(cl.Title).Append(". ").Append(cl.Description).Append('\n');
                }
            }

            sb.Append("\nЛоты Аукциона, ").Append(_state.WonLots.Count).Append('\n');
            if (_state.WonLots.Count == 0)
                sb.Append("Лоты ещё не выиграны.\n");
            else
                for (int i = 0; i < _state.WonLots.Count; i++)
                    sb.Append(_state.WonLots[i].Title).Append('\n');

            _evidenceListText.text = sb.ToString();

            if (_state.AlibiContradictionFound)
            {
                string detail = _state.Contradictions.Count > 0 ? _state.Contradictions[0].Explanation : "Противоречие доказано.";
                _alibiStatusDetailText.text = "Алиби вскрыто. " + detail;
                _alibiStatusDetailText.color = StoryUiStyle.MintAccent;
            }
            else
            {
                _alibiStatusDetailText.text = "Алиби: записано версий " + _state.Alibis.Count + ". Сопоставьте их, чтобы найти несовпадения.";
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
                : ("Бросок D20, " + HeroCatalog.NameRu(r.Hero));
            _rollPromptText.text = prompt.TrimEnd('.');
            _rollBigNumberText.text = "?";
            _rollBigNumberText.color = StoryUiStyle.PrimaryAccent;
            _rollFormulaText.text = "Кость катится по каменным плитам";
            _rollBandBadgeText.text = string.Empty;
            _rollBandBadgeBg.color = StoryUiStyle.CardInnerBg;
            _rollOutcomeText.text = string.Empty;
            _rollContinueLabel.text = "Пропустить";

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
                "Грань " + r.NaturalRoll +
                ", Алгоритм " + FormatSigned(m.AlgorithmTotal) +
                ", " + HeroCatalog.NameRu(r.Hero) + " " + FormatSigned(m.ClassBonus) +
                (m.SupportBonus != 0 ? ", поддержка " + FormatSigned(m.SupportBonus) : "") +
                (m.MadnessPenalty != 0 ? ", безумие " + FormatSigned(m.MadnessPenalty) : "") +
                ". Итог " + r.ClampedTotal;

            _rollBandBadgeText.text = r.BandTitleRu + " (" + r.BandRangeLabel + ")";
            _rollBandBadgeBg.color = new Color(bandColor.r * 0.28f, bandColor.g * 0.28f, bandColor.b * 0.28f, 0.96f);
            _rollBandBadgeText.color = bandColor;

            string extra = res.AlibiContradictionNewlyFound
                ? "\n\nАлиби: в версии Глаза нашлось противоречие."
                : string.Empty;
            _rollOutcomeText.text = (res.OutcomeText ?? string.Empty) + extra;
            _rollContinueLabel.text = "Продолжить";
            StoryAmbience.Tick(1f);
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

            // A light veil only: the shaft, its torches and the Eye stay visible above the dialogue.
            Image dim = StoryUiStyle.CreatePanel(root, "Backdrop", NordPalette.WithAlpha(NordPalette.Step(NordPalette.DawnstarNight, .1f), .42f), raycast: true);
            StoryUiStyle.Stretch(dim.rectTransform);

            // 1. Top line: chapter and the four secret words, plain text over the world.
            _chapterTitleText = StoryUiStyle.CreateText(root, "ChapterTitle", "", 26, StoryUiStyle.PrimaryAccent, TextAnchor.MiddleLeft);
            StoryUiStyle.SetAnchors(_chapterTitleText.rectTransform, 0.03f, 0.9f, 0.6f, 0.975f);
            AddShade(_chapterTitleText);

            _statusLineText = StatusText(root, "StatusLine", StoryUiStyle.IvoryText, 0.03f, 0.86f, 0.70f, 0.905f);
            _statusLineText.supportRichText = true;
            _statusLineText.horizontalOverflow = HorizontalWrapMode.Overflow;

            _evidenceToggleBtn = StoryUiStyle.CreateButton(root, "BtnEvidence", "Журнал", 17,
                StoryUiStyle.ButtonBg, StoryUiStyle.MintAccent, StoryUiStyle.MintAccent,
                ToggleEvidenceDrawer, out _, out Text journalLabel);
            StoneSkin.Button(_evidenceToggleBtn, journalLabel);
            // Left of the depth meter ("−590 м"), which owns the top-right corner.
            StoryUiStyle.SetAnchors(_evidenceToggleBtn.GetComponent<RectTransform>(), 0.71f, 0.915f, 0.82f, 0.97f);

            // 2. The speaker stands at the left of the band, no frame around them.
            _speakerRig = StoryUiStyle.CreateRect("Speaker", root);
            StoryUiStyle.SetAnchors(_speakerRig, 0.13f, 0.05f, 0.33f, 0.7f);
            _speakerRig.pivot = new Vector2(.5f, 0f);
            RectTransform pRt = StoryUiStyle.CreateRect("PortraitImage", _speakerRig);
            // The picture stands on its feet line (16 % up the rig), not centred in the box: no floating.
            pRt.anchorMin = new Vector2(0f, SpeakerFeet);
            pRt.anchorMax = new Vector2(1f, SpeakerFeet);
            pRt.pivot = new Vector2(.5f, 0f);
            pRt.offsetMin = pRt.offsetMax = Vector2.zero;
            _portraitFitter = pRt.gameObject.AddComponent<AspectRatioFitter>();
            _portraitFitter.aspectMode = AspectRatioFitter.AspectMode.WidthControlsHeight;
            _portraitFitter.aspectRatio = 1f;
            _speakerRig.pivot = new Vector2(.5f, SpeakerFeet);
            _portraitImg = pRt.gameObject.AddComponent<Image>();
            _portraitImg.preserveAspect = true;
            _portraitImg.raycastTarget = true;
            var poke = pRt.gameObject.AddComponent<Button>();
            poke.transition = Selectable.Transition.None;
            poke.onClick.AddListener(OnSpeakerClicked);

            _asideText = StoryUiStyle.CreateText(root, "Aside", "", 16, StoryUiStyle.IvoryText, TextAnchor.LowerLeft);
            StoryUiStyle.SetAnchors(_asideText.rectTransform, 0.28f, 0.58f, 0.62f, 0.74f);
            _asideText.color = new Color(1f, 1f, 1f, 0f);
            AddShade(_asideText);

            // 3. The dialogue band: one flat panel along the bottom, the only framed box on the screen.
            Image band = StoryUiStyle.CreatePanel(root, "DialogueBand", NordPalette.WithAlpha(StoryUiStyle.CardBg, .94f), raycast: true);
            StoryUiStyle.SetAnchors(band.rectTransform, 0.15f, 0.03f, 0.85f, 0.43f);
            StoryUiStyle.AddBorder(band, StoryUiStyle.DividerGold, 2f);
            _band = band.rectTransform;
            // Carved stone with a breathing ember seam, the D20 on its top edge and the compass star in the corner.
            if (StoneSkin.Frame(band))
            {
                StoneSkin.Emblem(_band, "20", 66f);
                StoneSkin.Star(_band, 38f);
            }
            _bandGroup = band.gameObject.AddComponent<CanvasGroup>();
            // Clicking anywhere on the band tells the line to the end, then moves on.
            var bandClick = band.gameObject.AddComponent<Button>();
            bandClick.transition = Selectable.Transition.None;
            bandClick.onClick.AddListener(() => { if (HasMoreLines() || !TextDone) UserAdvance(); });
            // The speaker stands in front of the band (drawn after it).
            _speakerRig.SetAsLastSibling();

            RectTransform textCol = StoryUiStyle.CreateRect("DialogueColumn", band.transform);
            StoryUiStyle.SetAnchors(textCol, 0.27f, 0.1f, 0.95f, 0.88f);

            _speakerNameText = StoryUiStyle.CreateText(textCol, "SpeakerName", "", 22, StoryUiStyle.PrimaryAccent, TextAnchor.MiddleLeft, FontStyle.Bold);
            _speakerNameText.font = StoryUiStyle.TitleFont;
            StoryUiStyle.SetAnchors(_speakerNameText.rectTransform, 0f, 0.84f, 0.5f, 1f);

            _sceneTitleText = StoryUiStyle.CreateText(textCol, "SceneTitle", "", 14, StoryUiStyle.MutedText, TextAnchor.MiddleRight);
            StoryUiStyle.SetAnchors(_sceneTitleText.rectTransform, 0.5f, 0.84f, 1f, 1f);
            // The scene tag ("Забег", "Архив") only repeated the chapter: the band keeps the speaker and the line.
            _sceneTitleText.gameObject.SetActive(false);

            _bodyText = StoryUiStyle.CreateText(textCol, "BodyText", "", 20, StoryUiStyle.IvoryText, TextAnchor.UpperLeft);
            StoryUiStyle.SetAnchors(_bodyText.rectTransform, 0f, 0.52f, 1f, 0.84f);
            _bodyText.lineSpacing = 1.1f;

            _nextLineBtn = StoryUiStyle.CreateButton(textCol, "BtnNextLine", "Дальше", 16,
                StoryUiStyle.PrimaryAccent, StoryUiStyle.DarkInk, Color.white,
                UserAdvance, out _, out _nextLineBtnLabel);
            StoryUiStyle.SetAnchors(_nextLineBtn.GetComponent<RectTransform>(), 0.76f, 0f, 1f, 0.2f);
            StoneSkin.Button(_nextLineBtn, _nextLineBtnLabel);

            // Under the band, left: the speaker's name plate and madness.
            _heroMadnessText = StoryUiStyle.CreateText(band.transform, "MadnessLbl", "", 13, StoryUiStyle.MintAccent, TextAnchor.MiddleCenter);
            StoryUiStyle.SetAnchors(_heroMadnessText.rectTransform, 0.03f, 0.12f, 0.255f, 0.21f);
            Image madTrack = StoryUiStyle.CreatePanel(band.transform, "MadTrack", NordPalette.WithAlpha(NordPalette.Step(NordPalette.MorthalSoot, 0.7f), 0.9f));
            StoryUiStyle.SetAnchors(madTrack.rectTransform, 0.05f, 0.095f, 0.235f, 0.115f);
            _heroMadnessFill = StoryUiStyle.CreatePanel(madTrack.transform, "MadFill", StoryUiStyle.MintAccent);
            StoryUiStyle.SetAnchors(_heroMadnessFill.rectTransform, 0f, 0f, 0f, 1f);

            // 4. Auction lot: its own panel above the band, on the right, over the world.
            Image aucPanel = StoryUiStyle.CreatePanel(root, "AuctionLot", NordPalette.WithAlpha(NordPalette.Step(NordPalette.MarkarthLeather, 0.55f), 0.95f));
            StoryUiStyle.SetAnchors(aucPanel.rectTransform, 0.6f, 0.47f, 0.85f, 0.78f);
            StoryUiStyle.AddBorder(aucPanel, StoryUiStyle.AmberAccent, 1.5f);
            _auctionBannerRoot = aucPanel.gameObject;
            _auctionTitleText = StoryUiStyle.CreateText(aucPanel.transform, "AucTitle", "", 18, StoryUiStyle.PrimaryAccent, TextAnchor.MiddleLeft, FontStyle.Bold);
            StoryUiStyle.SetAnchors(_auctionTitleText.rectTransform, 0.05f, 0.7f, 0.95f, 0.94f);
            _auctionDescText = StoryUiStyle.CreateText(aucPanel.transform, "AucDesc", "", 15, StoryUiStyle.IvoryText, TextAnchor.UpperLeft);
            StoryUiStyle.SetAnchors(_auctionDescText.rectTransform, 0.05f, 0.3f, 0.95f, 0.7f);
            _auctionCostsText = StoryUiStyle.CreateText(aucPanel.transform, "AucCosts", "", 14, StoryUiStyle.AmberAccent, TextAnchor.MiddleLeft);
            StoryUiStyle.SetAnchors(_auctionCostsText.rectTransform, 0.05f, 0.05f, 0.95f, 0.3f);
            _auctionBannerRoot.SetActive(false);

            // 5. Choices: plain lines inside the band, lit from behind only under the pointer.
            RectTransform choicesRt = StoryUiStyle.CreateRect("ChoicesContainer", textCol);
            StoryUiStyle.SetAnchors(choicesRt, 0f, 0f, 1f, 0.5f);
            _choicesContainer = choicesRt.gameObject;

            float rowH = 1f / MaxChoiceButtons;
            for (int i = 0; i < MaxChoiceButtons; i++)
            {
                int idx = i;
                float top = 1f - i * rowH;
                float bot = top - rowH;

                RectTransform slot = StoryUiStyle.CreateRect("ChoiceSlot_" + i, choicesRt);
                StoryUiStyle.SetAnchors(slot, 0f, bot, 1f, top);
                Image bg = StoryUiStyle.CreatePanel(slot, "Choice_" + i, NordPalette.WithAlpha(StoryUiStyle.ButtonHoverBg, .9f), raycast: true);
                StoryUiStyle.Stretch(bg.rectTransform, 0f, 1f);

                var btn = bg.gameObject.AddComponent<Button>();
                btn.targetGraphic = bg;
                ColorBlock colors = btn.colors;
                colors.normalColor = new Color(1f, 1f, 1f, 0f);
                colors.highlightedColor = Color.white;
                colors.selectedColor = new Color(1f, 1f, 1f, 0f);
                colors.pressedColor = new Color(.8f, .8f, .8f, 1f);
                colors.disabledColor = new Color(1f, 1f, 1f, 0f);
                colors.fadeDuration = .08f;
                btn.colors = colors;
                btn.onClick.AddListener(() => SelectChoice(idx));
                bg.gameObject.AddComponent<UiPress>();
                _choiceGroups[i] = bg.gameObject.AddComponent<CanvasGroup>();

                Text mainLbl = StoryUiStyle.CreateText(bg.transform, "Main", "", 17, StoryUiStyle.IvoryText, TextAnchor.MiddleLeft, FontStyle.Bold);
                StoryUiStyle.SetAnchors(mainLbl.rectTransform, 0.015f, 0.45f, 0.72f, 1f);
                Text subLbl = StoryUiStyle.CreateText(bg.transform, "Sub", "", 13, StoryUiStyle.MutedText, TextAnchor.MiddleLeft);
                StoryUiStyle.SetAnchors(subLbl.rectTransform, 0.015f, 0f, 0.72f, 0.48f);
                Text badge = StoryUiStyle.CreateText(bg.transform, "Badge", "", 13, StoryUiStyle.PrimaryAccent, TextAnchor.MiddleRight);
                StoryUiStyle.SetAnchors(badge.rectTransform, 0.72f, 0f, 0.99f, 1f);

                _choiceButtons[i] = btn;
                _choiceMainLabels[i] = mainLbl;
                _choiceSubLabels[i] = subLbl;
                _choiceBadgeLabels[i] = badge;
            }

            _linearContinueBtn = StoryUiStyle.CreateButton(textCol, "BtnLinearContinue", "Продолжить", 18,
                StoryUiStyle.PrimaryAccent, StoryUiStyle.DarkInk, Color.white,
                UserAdvance, out _, out _linearContinueLabel);
            StoryUiStyle.SetAnchors(_linearContinueBtn.GetComponent<RectTransform>(), 0.62f, 0f, 1f, 0.22f);
            StoneSkin.Button(_linearContinueBtn, _linearContinueLabel);
            _linearContinueBtn.gameObject.AddComponent<CanvasGroup>();

            // 6. Панель «Свидетель и Алиби»
            BuildEvidenceDrawer(root);

            // 7. Модальное окно 3D-броска D20 (DiceHero_D20 катится)
            BuildD20RollOverlay(root);
        }

        private static Text StatusText(Transform parent, string name, Color color, float x0, float y0, float x1, float y1)
        {
            Text t = StoryUiStyle.CreateText(parent, name, "", 14, color, TextAnchor.MiddleLeft, FontStyle.Bold);
            StoryUiStyle.SetAnchors(t.rectTransform, x0, y0, x1, y1);
            AddShade(t);
            return t;
        }

        /// <summary>A hard one-pixel shadow so text over the moving shaft stays readable (not a glow).</summary>
        private static void AddShade(Text t)
        {
            var shade = t.gameObject.AddComponent<Shadow>();
            shade.effectColor = new Color(0f, 0f, 0f, .85f);
            shade.effectDistance = new Vector2(1f, -1f);
        }

        private void BuildEvidenceDrawer(RectTransform root)
        {
            Image dim = StoryUiStyle.CreatePanel(root, "EvidenceOverlay", NordPalette.WithAlpha(NordPalette.Step(NordPalette.DawnstarNight, 0.08f), 0.82f), raycast: true);
            StoryUiStyle.Stretch(dim.rectTransform);
            _evidenceDrawerRoot = dim.gameObject;

            Image card = StoryUiStyle.CreatePanel(dim.transform, "EvidenceCard", StoryUiStyle.CardBg);
            UiWindow.Make(card.rectTransform, 780f, 520f);
            StoryUiStyle.AddBorder(card, StoryUiStyle.MintAccent, 2f);
            StoneSkin.Frame(card);

            Text title = StoryUiStyle.CreateText(card.transform, "Title", "Журнал: Свидетель, улики и Алиби", 26, StoryUiStyle.PrimaryAccent, TextAnchor.MiddleLeft);
            title.font = StoryUiStyle.TitleFont;
            StoryUiStyle.SetAnchors(title.rectTransform, 0.06f, 0.84f, 0.94f, 0.93f);

            _evidenceListText = StoryUiStyle.CreateText(card.transform, "List", "", 15, StoryUiStyle.IvoryText, TextAnchor.UpperLeft);
            StoryUiStyle.SetAnchors(_evidenceListText.rectTransform, 0.06f, 0.27f, 0.94f, 0.83f);

            _alibiStatusDetailText = StoryUiStyle.CreateText(card.transform, "AlibiDetail", "", 15, StoryUiStyle.AmberAccent, TextAnchor.MiddleLeft, FontStyle.Bold);
            StoryUiStyle.SetAnchors(_alibiStatusDetailText.rectTransform, 0.06f, 0.17f, 0.94f, 0.26f);

            // Both actions in stone, clear of the rim at the bottom.
            _checkAlibiNowBtn = StoryUiStyle.CreateButton(card.transform, "BtnCheckAlibi", "Сопоставить Алиби", 17,
                StoryUiStyle.PrimaryAccent, StoryUiStyle.DarkInk, Color.white,
                OnManualCheckAlibiClicked, out _, out Text checkLabel);
            StoryUiStyle.SetAnchors(_checkAlibiNowBtn.GetComponent<RectTransform>(), 0.06f, 0.06f, 0.48f, 0.155f);
            StoneSkin.Button(_checkAlibiNowBtn, checkLabel);

            Button closeBtn = StoryUiStyle.CreateButton(card.transform, "BtnCloseEvidence", "Закрыть", 17,
                StoryUiStyle.ButtonBg, StoryUiStyle.IvoryText, StoryUiStyle.DividerGold,
                () => _evidenceDrawerRoot.SetActive(false), out _, out Text closeLabel);
            StoryUiStyle.SetAnchors(closeBtn.GetComponent<RectTransform>(), 0.52f, 0.06f, 0.94f, 0.155f);
            StoneSkin.Button(closeBtn, closeLabel);

            _evidenceDrawerRoot.SetActive(false);
        }

        private void BuildD20RollOverlay(RectTransform root)
        {
            _d20Stage = new D20RollVisualStage(transform, diceHeroD20Prefab);

            Image dim = StoryUiStyle.CreatePanel(root, "D20RollOverlay", NordPalette.WithAlpha(NordPalette.Step(NordPalette.DawnstarNight, 0.08f), 0.86f), raycast: true);
            StoryUiStyle.Stretch(dim.rectTransform);
            _rollOverlayRoot = dim.gameObject;

            Image card = StoryUiStyle.CreatePanel(dim.transform, "D20RollCard", StoryUiStyle.CardBg);
            UiWindow.Make(card.rectTransform, 820f, 560f);
            StoryUiStyle.AddBorder(card, StoryUiStyle.PrimaryAccent, 2f);
            if (StoneSkin.Frame(card)) StoneSkin.Star(card.rectTransform, 40f);

            _rollPromptText = StoryUiStyle.CreateText(card.transform, "Prompt", "Бросок D20", 26, StoryUiStyle.PrimaryAccent, TextAnchor.MiddleCenter);
            StoryUiStyle.SetAnchors(_rollPromptText.rectTransform, 0.06f, 0.85f, 0.94f, 0.94f);

            // 3D-окно модели DiceHero_D20 (слева), без рамки
            Image vpFrame = StoryUiStyle.CreatePanel(card.transform, "D20Viewport", StoryUiStyle.CardInnerBg);
            StoryUiStyle.SetAnchors(vpFrame.rectTransform, 0.04f, 0.34f, 0.46f, 0.86f);

            RectTransform rawRt = StoryUiStyle.CreateRect("D20RawImage", vpFrame.transform);
            StoryUiStyle.Stretch(rawRt, 6f, 6f);
            _d20ViewportImg = rawRt.gameObject.AddComponent<RawImage>();
            _d20ViewportImg.texture = _d20Stage.OutputTexture;
            _d20ViewportImg.raycastTarget = false;

            // Справа: выпавшее число, из чего оно сложилось, диапазон README
            _rollBigNumberText = StoryUiStyle.CreateText(card.transform, "BigRoll", "20", 72, StoryUiStyle.PrimaryAccent, TextAnchor.MiddleCenter, FontStyle.Bold);
            StoryUiStyle.SetAnchors(_rollBigNumberText.rectTransform, 0.49f, 0.56f, 0.96f, 0.86f);

            _rollBandBadgeBg = StoryUiStyle.CreatePanel(card.transform, "BandResult", StoryUiStyle.CardInnerBg);
            StoryUiStyle.SetAnchors(_rollBandBadgeBg.rectTransform, 0.50f, 0.44f, 0.95f, 0.55f);
            _rollBandBadgeText = StoryUiStyle.CreateText(_rollBandBadgeBg.transform, "BandTxt", "", 17, StoryUiStyle.IvoryText, TextAnchor.MiddleCenter, FontStyle.Bold);
            StoryUiStyle.Stretch(_rollBandBadgeText.rectTransform, 8f, 4f);

            _rollFormulaText = StoryUiStyle.CreateText(card.transform, "Formula", "", 14, StoryUiStyle.MutedText, TextAnchor.MiddleCenter);
            StoryUiStyle.SetAnchors(_rollFormulaText.rectTransform, 0.48f, 0.33f, 0.96f, 0.43f);

            // Сюжетный исход внизу, просто текстом
            _rollOutcomeText = StoryUiStyle.CreateText(card.transform, "OutcomeTxt", "", 17, StoryUiStyle.IvoryText, TextAnchor.MiddleCenter);
            StoryUiStyle.SetAnchors(_rollOutcomeText.rectTransform, 0.05f, 0.14f, 0.95f, 0.31f);

            _rollContinueBtn = StoryUiStyle.CreateButton(card.transform, "BtnRollContinue", "Продолжить", 17,
                StoryUiStyle.PrimaryAccent, StoryUiStyle.DarkInk, Color.white,
                OnRollContinueClicked, out _, out _rollContinueLabel);
            StoryUiStyle.SetAnchors(_rollContinueBtn.GetComponent<RectTransform>(), 0.28f, 0.06f, 0.72f, 0.16f);
            StoneSkin.Button(_rollContinueBtn, _rollContinueLabel);

            _rollOverlayRoot.SetActive(false);
        }
    }
}
