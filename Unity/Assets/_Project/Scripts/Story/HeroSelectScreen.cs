using System;
using Horse.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Horse.Gameplay.Story
{
    /// <summary>
    /// Самостоятельный экран выбора капитана из 7 героев-D20 (портреты из Art/DiceHeroes/Portraits,
    /// канонические арки и механические пассивки).
    /// Подключается Ролью 1 в HorseGame через подписку на события OnCaptainConfirmed / OnBackRequested.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HeroSelectScreen : MonoBehaviour
    {
        [SerializeField] private int canvasSortingOrder = 110;
        [SerializeField] private bool showBackButton = true;

        public event Action<HeroClass> OnHeroHighlighted;
        public event Action<HeroClass> OnCaptainConfirmed;
        public event Action OnBackRequested;

        public HeroClass SelectedHero { get; private set; } = HeroClass.Fighter;
        public bool IsVisible => _canvas != null && _canvas.gameObject.activeSelf;

        private Canvas _canvas;
        private StoryState _boundState;

        // Карточка выбранного героя (центр)
        private Image _spotlightBorder;
        private Image _portraitImg;
        private Text _heroNameText;
        private Text _heroDieBadge;
        private Text _arcTitleText;
        private Text _arcSummaryText;
        private Text _passiveTitleText;
        private Text _passiveDescText;
        private Text _stateMetaText;
        private Button _confirmButton;
        private Text _confirmLabel;
        private Button _backButton;

        // Нижняя полоса из 7 героев
        private readonly Button[] _heroButtons = new Button[HeroCatalog.Count];
        private readonly Image[] _heroCardBgs = new Image[HeroCatalog.Count];
        private readonly Outline[] _heroOutlines = new Outline[HeroCatalog.Count];
        private readonly Image[] _heroThumbs = new Image[HeroCatalog.Count];
        private readonly Text[] _heroLabels = new Text[HeroCatalog.Count];
        private readonly Text[] _heroDies = new Text[HeroCatalog.Count];

        private bool _built;

        private void Awake()
        {
            BuildIfNeeded();
            Hide();
        }

        private void Update()
        {
            if (!IsVisible) return;
            AnimateDice(Time.unscaledDeltaTime);
            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            if (kb.digit1Key.wasPressedThisFrame) SelectHero(HeroClass.Fighter);
            else if (kb.digit2Key.wasPressedThisFrame) SelectHero(HeroClass.Bard);
            else if (kb.digit3Key.wasPressedThisFrame) SelectHero(HeroClass.Wizard);
            else if (kb.digit4Key.wasPressedThisFrame) SelectHero(HeroClass.Druid);
            else if (kb.digit5Key.wasPressedThisFrame) SelectHero(HeroClass.Warlock);
            else if (kb.digit6Key.wasPressedThisFrame) SelectHero(HeroClass.Ranger);
            else if (kb.digit7Key.wasPressedThisFrame) SelectHero(HeroClass.Sorcerer);
            else if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) ConfirmSelection();
            else if (kb.escapeKey.wasPressedThisFrame && showBackButton) RequestBack();
        }

        /// <summary>Открывает экран выбора героя (опционально привязываясь к StoryState).</summary>
        public void Show(StoryState state = null, HeroClass? initialSelection = null)
        {
            BuildIfNeeded();
            StoryUiStyle.EnsureEventSystem();
            _boundState = state;
            _canvas.gameObject.SetActive(true);
            if (_backButton != null) _backButton.gameObject.SetActive(showBackButton);

            HeroClass startHero = initialSelection ?? (state != null ? state.Captain : HeroClass.Fighter);
            SelectHero(startHero);
        }

        public void Hide()
        {
            if (_canvas != null) _canvas.gameObject.SetActive(false);
        }

        public void SelectHero(HeroClass hero)
        {
            BuildIfNeeded();
            if (hero != SelectedHero) _selectHop = 0f;
            SelectedHero = hero;
            HeroDefinition def = HeroCatalog.Get(hero);
            Color accent = StoryUiStyle.HeroAccentColor(hero);

            if (_spotlightBorder != null) _spotlightBorder.color = accent;
            if (_portraitImg != null)
            {
                _portraitImg.sprite = StoryPortraitLoader.LoadForHero(hero);
                _portraitImg.preserveAspect = true;
            }
            if (_heroNameText != null)
            {
                _heroNameText.text = def.NameRu;
                _heroNameText.color = accent;
            }
            if (_heroDieBadge != null) _heroDieBadge.text = "Кость " + def.DieLabel;
            if (_arcTitleText != null) _arcTitleText.text = "Личная история: «" + def.ArcTitleRu + "»";
            if (_arcSummaryText != null) _arcSummaryText.text = def.ArcSummaryRu;
            if (_passiveTitleText != null) _passiveTitleText.text = "Умение: " + def.PassiveTitleRu;
            if (_passiveDescText != null) _passiveDescText.text = def.PassiveDescriptionRu;

            if (_stateMetaText != null)
            {
                if (_boundState != null)
                {
                    int mad = _boundState.GetMadness(hero);
                    string capNote = _boundState.IsCapturedByEye(hero) ? ", во власти Глаза" : "";
                    _stateMetaText.text = "Безумие " + mad + " из 100" + capNote + ", этап истории " + _boundState.GetArcStage(hero);
                    _stateMetaText.color = StoryUiStyle.MadnessColor(mad);
                }
                else
                {
                    _stateMetaText.text = string.Empty;
                    _stateMetaText.color = StoryUiStyle.MutedText;
                }
            }

            if (_confirmLabel != null)
                _confirmLabel.text = "Назначить капитаном: " + def.NameRu;

            for (int i = 0; i < HeroCatalog.Count; i++)
            {
                bool active = i == (int)hero;
                Color c = StoryUiStyle.HeroAccentColor((HeroClass)i);
                if (_heroCardBgs[i] != null)
                    _heroCardBgs[i].color = active ? NordPalette.WithAlpha(NordPalette.Step(NordPalette.MarkarthBronze, 0.35f), 0.98f) : StoryUiStyle.CardInnerBg;
                if (_heroOutlines[i] != null)
                {
                    _heroOutlines[i].effectColor = active ? c : NordPalette.WithAlpha(NordPalette.DawnstarIron, 0.45f);
                    _heroOutlines[i].effectDistance = active ? new Vector2(2.5f, -2.5f) : new Vector2(1.2f, -1.2f);
                }
                if (_heroLabels[i] != null)
                    _heroLabels[i].color = active ? c : StoryUiStyle.IvoryText;
            }

            OnHeroHighlighted?.Invoke(hero);
        }

        public void ConfirmSelection()
        {
            if (_boundState != null)
                _boundState.SelectCaptain(SelectedHero);
            Hide();
            OnCaptainConfirmed?.Invoke(SelectedHero);
        }

        private void RequestBack()
        {
            Hide();
            OnBackRequested?.Invoke();
        }

        // ---------------------------------------------------------------- living dice
        private float _clock, _selectHop = 1f;
        private RectTransform _portraitRt;
        private Vector2 _portraitBase;

        /// <summary>
        /// The seven dice are alive, not pictures: each bobs and sways on its own beat, the chosen one stands taller
        /// and bounces, and the big portrait breathes and hops when a new captain is picked.
        /// </summary>
        private void AnimateDice(float dt)
        {
            _clock += dt;
            _selectHop = Mathf.Min(1f, _selectHop + dt / .55f);
            float hop = Mathf.Sin(_selectHop * Mathf.PI) * (1f - _selectHop * .3f);

            if (_portraitRt)
            {
                // Standing: it breathes in place and only hops once when picked, then lands.
                float breathe = Mathf.Sin(_clock * 1.7f);
                _portraitRt.anchoredPosition = _portraitBase + new Vector2(0f, 18f * hop);
                _portraitRt.localRotation = Quaternion.Euler(0f, 0f, 2f * Mathf.Sin(_clock * .9f) - 5f * hop * Mathf.Sin(_selectHop * 9f));
                float sq = .025f * breathe;
                _portraitRt.localScale = new Vector3(1f - sq * .6f + .04f * hop, 1f + sq - .02f * hop, 1f);
            }

            for (int i = 0; i < HeroCatalog.Count; i++)
            {
                Image thumb = _heroThumbs[i];
                if (!thumb) continue;
                RectTransform rt = thumb.rectTransform;
                bool active = i == (int)SelectedHero;
                float phase = i * 1.37f;
                float bob = Mathf.Sin(_clock * (2f + i * .13f) + phase);
                // On the ground: no drifting up and down; they sway on their feet, the chosen one hops once when picked.
                rt.anchoredPosition = new Vector2(0f, active ? 10f * hop : 0f);
                rt.localRotation = Quaternion.Euler(0f, 0f, (active ? 4f : 2.5f) * Mathf.Sin(_clock * 1.3f + phase));
                float s = active ? 1.08f + .02f * bob : 1f + .01f * bob;
                rt.localScale = Vector3.Lerp(rt.localScale, new Vector3(s, s, 1f), Mathf.Clamp01(dt * 10f));
            }
        }

        private void BuildIfNeeded()
        {
            if (_built) return;
            _built = true;

            _canvas = StoryUiStyle.CreateOverlayCanvas(transform, "HeroSelectCanvas", canvasSortingOrder);
            RectTransform root = _canvas.GetComponent<RectTransform>();

            // Затемнение фона
            Image dim = StoryUiStyle.CreatePanel(root, "Backdrop", StoryUiStyle.BackdropDim, raycast: true);
            StoryUiStyle.Stretch(dim.rectTransform);

            // Главный контейнер (адаптивно с отступами)
            Image frame = StoryUiStyle.CreatePanel(root, "HeroSelectFrame", StoryUiStyle.CardBg, raycast: false);
            UiWindow.Make(frame.rectTransform, 1060f, 630f);
            StoryUiStyle.AddBorder(frame, StoryUiStyle.DividerGold, 2f);
            bool stone = StoneSkin.Frame(frame);
            if (stone)
            {
                StoneSkin.Emblem(frame.rectTransform, "20", 70f);
                StoneSkin.Star(frame.rectTransform, 40f);
            }

            // Верхний заголовок
            Image header = StoryUiStyle.CreatePanel(frame.transform, "Header", StoryUiStyle.TopBarBg);
            StoryUiStyle.SetAnchors(header.rectTransform, 0f, 0.87f, 1f, 1f);
            if (stone)
            {
                // The stone rim is the window's top: the header bar steps inside it and keeps no fill of its own.
                StoryUiStyle.SetAnchors(header.rectTransform, 0.03f, 0.855f, 0.97f, 0.955f);
                header.color = new Color(0f, 0f, 0f, 0f);
                Transform hf = header.transform.Find("Frame");
                if (hf) hf.gameObject.SetActive(false);
            }

            Text title = StoryUiStyle.CreateText(header.transform, "Title", "Выбор капитана экспедиции", 26, StoryUiStyle.PrimaryAccent, TextAnchor.MiddleCenter, FontStyle.Bold);
            StoryUiStyle.SetAnchors(title.rectTransform, 0.14f, 0.36f, 0.86f, 0.94f);

            Text sub = StoryUiStyle.CreateText(header.transform, "Subtitle",
                string.Empty,
                14, StoryUiStyle.MutedText, TextAnchor.MiddleCenter);
            StoryUiStyle.SetAnchors(sub.rectTransform, 0.12f, 0.06f, 0.88f, 0.42f);

            _backButton = StoryUiStyle.CreateButton(header.transform, "BtnBack", "Назад", 15,
                StoryUiStyle.ButtonBg, StoryUiStyle.IvoryText, StoryUiStyle.DividerGold,
                RequestBack, out _, out _);
            StoryUiStyle.SetAnchors(_backButton.GetComponent<RectTransform>(), 0.018f, 0.22f, 0.12f, 0.78f);

            // Центральная карточка выбранного героя
            Image spotlight = StoryUiStyle.CreatePanel(frame.transform, "Spotlight", StoryUiStyle.CardInnerBg);
            StoryUiStyle.SetAnchors(spotlight.rectTransform, 0.04f, 0.33f, 0.96f, 0.84f);
            _spotlightBorder = StoryUiStyle.CreatePanel(spotlight.transform, "AccentTopLine", StoryUiStyle.PrimaryAccent);
            StoryUiStyle.SetAnchors(_spotlightBorder.rectTransform, 0f, 0.985f, 1f, 1f);

            // Левая часть: портрет героя
            Image portraitBox = StoryUiStyle.CreatePanel(spotlight.transform, "PortraitFrame", NordPalette.WithAlpha(NordPalette.Step(NordPalette.DawnstarNight, 0.22f), 0.9f));
            StoryUiStyle.SetAnchors(portraitBox.rectTransform, 0.025f, 0.07f, 0.34f, 0.92f);
            StoryUiStyle.AddBorder(portraitBox, StoryUiStyle.DividerGold, 1.5f);

            var portraitRt = StoryUiStyle.CreateRect("Portrait", portraitBox.transform);
            StoryUiStyle.Stretch(portraitRt, 12f, 12f);
            _portraitImg = portraitRt.gameObject.AddComponent<Image>();
            _portraitImg.preserveAspect = true;
            _portraitImg.raycastTarget = false;
            _portraitRt = portraitRt;
            _portraitBase = portraitRt.anchoredPosition;

            // Правая часть: описание класса, арки и пассивки
            RectTransform info = StoryUiStyle.CreateRect("HeroInfo", spotlight.transform);
            StoryUiStyle.SetAnchors(info, 0.37f, 0.06f, 0.97f, 0.93f);

            _heroNameText = StoryUiStyle.CreateText(info, "HeroName", "Воин", 32, StoryUiStyle.PrimaryAccent, TextAnchor.MiddleLeft, FontStyle.Bold);
            StoryUiStyle.SetAnchors(_heroNameText.rectTransform, 0f, 0.80f, 0.65f, 1f);

            _heroDieBadge = StoryUiStyle.CreateText(info, "DieBadge", "Кость D10", 15, StoryUiStyle.MintAccent, TextAnchor.MiddleRight, FontStyle.Bold);
            StoryUiStyle.SetAnchors(_heroDieBadge.rectTransform, 0.65f, 0.82f, 1f, 0.98f);

            _arcTitleText = StoryUiStyle.CreateText(info, "ArcTitle", "", 16, StoryUiStyle.IvoryText, TextAnchor.MiddleLeft, FontStyle.Bold);
            StoryUiStyle.SetAnchors(_arcTitleText.rectTransform, 0f, 0.66f, 1f, 0.79f);

            _arcSummaryText = StoryUiStyle.CreateText(info, "ArcSummary", "", 15, StoryUiStyle.MutedText, TextAnchor.UpperLeft);
            StoryUiStyle.SetAnchors(_arcSummaryText.rectTransform, 0f, 0.45f, 1f, 0.65f);

            // Выделенный блок пассивной способности
            Image passiveCard = StoryUiStyle.CreatePanel(info, "PassiveBox", NordPalette.WithAlpha(NordPalette.Step(NordPalette.DawnstarNight, 0.55f), 0.92f));
            StoryUiStyle.SetAnchors(passiveCard.rectTransform, 0f, 0.15f, 1f, 0.43f);
            StoryUiStyle.AddBorder(passiveCard, StoryUiStyle.MintAccent, 1.2f);

            _passiveTitleText = StoryUiStyle.CreateText(passiveCard.transform, "PassiveTitle", "", 14, StoryUiStyle.MintAccent, TextAnchor.MiddleLeft, FontStyle.Bold);
            StoryUiStyle.SetAnchors(_passiveTitleText.rectTransform, 0.025f, 0.56f, 0.975f, 0.94f);

            _passiveDescText = StoryUiStyle.CreateText(passiveCard.transform, "PassiveDesc", "", 15, StoryUiStyle.IvoryText, TextAnchor.UpperLeft);
            StoryUiStyle.SetAnchors(_passiveDescText.rectTransform, 0.025f, 0.08f, 0.975f, 0.56f);

            _stateMetaText = StoryUiStyle.CreateText(info, "StateMeta", "", 13, StoryUiStyle.MutedText, TextAnchor.MiddleLeft);
            StoryUiStyle.SetAnchors(_stateMetaText.rectTransform, 0f, 0f, 0.60f, 0.13f);

            _confirmButton = StoryUiStyle.CreateButton(info, "BtnConfirm", "Назначить капитаном", 16,
                StoryUiStyle.PrimaryAccent, StoryUiStyle.DarkInk, Color.white,
                ConfirmSelection, out _, out _confirmLabel);
            StoryUiStyle.SetAnchors(_confirmButton.GetComponent<RectTransform>(), 0.52f, 0.0f, 1f, 0.15f);
            // The whole "Назначить капитаном: Волшебник" must fit: it shrinks instead of being cut.
            _confirmLabel.resizeTextForBestFit = true;
            _confirmLabel.resizeTextMinSize = 10;
            _confirmLabel.resizeTextMaxSize = 16;
            _confirmLabel.horizontalOverflow = HorizontalWrapMode.Wrap;
            StoneSkin.Button(_confirmButton, _confirmLabel, chevron: false);

            // Нижняя линейка всех 7 героев
            RectTransform roster = StoryUiStyle.CreateRect("HeroRoster7", frame.transform);
            StoryUiStyle.SetAnchors(roster, 0.04f, 0.06f, 0.96f, 0.31f);

            float step = 1f / HeroCatalog.Count;
            for (int i = 0; i < HeroCatalog.Count; i++)
            {
                HeroClass hc = (HeroClass)i;
                HeroDefinition def = HeroCatalog.Get(hc);
                Color accent = StoryUiStyle.HeroAccentColor(hc);

                Image cardBg = StoryUiStyle.CreatePanel(roster, "HeroCard_" + def.Id, StoryUiStyle.CardInnerBg, raycast: true);
                StoryUiStyle.SetAnchors(cardBg.rectTransform, i * step + 0.005f, 0f, (i + 1) * step - 0.005f, 1f);
                Outline outline = StoryUiStyle.AddBorder(cardBg, StoryUiStyle.DividerGold, 1.2f);

                var btn = cardBg.gameObject.AddComponent<Button>();
                btn.targetGraphic = cardBg;
                HeroClass captured = hc;
                btn.onClick.AddListener(() => SelectHero(captured));

                RectTransform thumbRt = StoryUiStyle.CreateRect("Thumb", cardBg.transform);
                StoryUiStyle.SetAnchors(thumbRt, 0.08f, 0.28f, 0.92f, 0.94f);
                Image thumb = thumbRt.gameObject.AddComponent<Image>();
                thumb.sprite = StoryPortraitLoader.LoadForHero(hc);
                thumb.preserveAspect = true;
                thumb.raycastTarget = false;

                Text lbl = StoryUiStyle.CreateText(cardBg.transform, "Name", def.NameRu, 15, StoryUiStyle.IvoryText, TextAnchor.MiddleCenter, FontStyle.Bold);
                StoryUiStyle.SetAnchors(lbl.rectTransform, 0.04f, 0.11f, 0.96f, 0.28f);

                Text die = StoryUiStyle.CreateText(cardBg.transform, "Die", (i + 1) + ", " + def.DieLabel, 12, accent, TextAnchor.MiddleCenter);
                StoryUiStyle.SetAnchors(die.rectTransform, 0.04f, 0.01f, 0.96f, 0.12f);

                _heroButtons[i] = btn;
                _heroCardBgs[i] = cardBg;
                _heroOutlines[i] = outline;
                _heroThumbs[i] = thumb;
                _heroLabels[i] = lbl;
                _heroDies[i] = die;
            }
        }
    }
}
