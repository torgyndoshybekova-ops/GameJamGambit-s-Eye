using System;
using System.Collections.Generic;
using Horse.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Horse.Gameplay.Story
{
    /// <summary>
    /// Экран иллюстрированных финальных слайдов Gambit's Eye (endings.slides.json + Art/Story/*.png).
    /// Показывает слайды выбранного EndingResolver финала (Седьмой виток / Свободное падение / Свидетель / Идеальный бросок).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EndingSlidesScreen : MonoBehaviour
    {
        [SerializeField] private int canvasSortingOrder = 160;

        public event Action<EndingEvaluation> OnFinished;
        public event Action OnRestartRequested;

        public bool IsVisible => _canvas != null && _canvas.gameObject.activeSelf;
        public EndingEvaluation CurrentEvaluation { get; private set; }
        public int CurrentSlideIndex { get; private set; }
        public int SlideCount => _slides != null ? _slides.Count : 0;
        public Sprite CurrentSlideSprite => _slideImage != null ? _slideImage.sprite : null;

        private Canvas _canvas;
        private bool _built;
        private IReadOnlyList<EndingSlideData> _slides;

        private Image _cardBorder;
        private Text _titleText;
        private Text _subtitleText;
        private Text _counterText;
        private Image _slideImage;
        private Text _slideBodyText;
        private Text _verdictStatsText;
        private Button _prevBtn;
        private Button _nextBtn;
        private Text _nextBtnLabel;
        private Button _restartBtn;

        private void Awake()
        {
            BuildIfNeeded();
            Hide();
        }

        private void Update()
        {
            if (!IsVisible) return;
            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            if (kb.rightArrowKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame)
                NextOrFinish();
            else if (kb.leftArrowKey.wasPressedThisFrame)
                PreviousSlide();
        }

        public void Show(EndingEvaluation evaluation, EndingSlideDeck deck = null)
        {
            if (evaluation == null) throw new ArgumentNullException(nameof(evaluation));
            BuildIfNeeded();
            StoryUiStyle.EnsureEventSystem();

            CurrentEvaluation = evaluation;
            if (deck == null)
            {
                try
                {
                    EndingSlidesCatalog catalog = StoryCatalogLoader.LoadEndingSlides();
                    deck = catalog.Get(evaluation.Ending);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("EndingSlidesScreen: could not load endings.slides.json: " + ex.Message);
                }
            }

            if (deck != null && deck.Slides != null && deck.Slides.Count > 0)
            {
                _slides = deck.Slides;
            }
            else
            {
                _slides = new[] { new EndingSlideData(string.Empty, evaluation.SummaryRu, evaluation.TitleRu) };
            }

            CurrentSlideIndex = 0;
            _canvas.gameObject.SetActive(true);
            RefreshSlide();
        }

        public void NextOrFinish()
        {
            if (_slides == null || _slides.Count == 0)
            {
                Finish();
                return;
            }
            if (CurrentSlideIndex + 1 < _slides.Count)
            {
                CurrentSlideIndex++;
                RefreshSlide();
            }
            else
            {
                Finish();
            }
        }

        public void PreviousSlide()
        {
            if (CurrentSlideIndex <= 0) return;
            CurrentSlideIndex--;
            RefreshSlide();
        }

        public void Finish()
        {
            EndingEvaluation ev = CurrentEvaluation;
            Hide();
            if (ev != null) OnFinished?.Invoke(ev);
        }

        public void RequestRestart()
        {
            Hide();
            OnRestartRequested?.Invoke();
        }

        public void Hide()
        {
            if (_canvas != null) _canvas.gameObject.SetActive(false);
        }

        private void RefreshSlide()
        {
            if (CurrentEvaluation == null || _slides == null || _slides.Count == 0) return;

            int idx = Mathf.Clamp(CurrentSlideIndex, 0, _slides.Count - 1);
            EndingSlideData slide = _slides[idx];
            bool isLast = idx + 1 >= _slides.Count;

            Color accent = EndingAccent(CurrentEvaluation.Ending);
            _cardBorder.color = accent;
            _titleText.text = "ФИНАЛ: «" + CurrentEvaluation.TitleRu.ToUpperInvariant() + "»";
            _titleText.color = accent;
            _subtitleText.text = CurrentEvaluation.SubtitleRu;
            _counterText.text = "Слайд " + (idx + 1) + " / " + _slides.Count;

            _slideImage.sprite = StoryCatalogLoader.LoadEndingSlideSprite(slide.ImagePath, CurrentEvaluation.Ending);
            _slideImage.preserveAspect = true;
            _slideBodyText.text = slide.Text;

            _verdictStatsText.gameObject.SetActive(isLast);
            if (isLast)
            {
                string alibiStr = CurrentEvaluation.AlibiContradictionFound ? "Алиби вскрыто ✓" : "Алиби не вскрыто";
                _verdictStatsText.text =
                    "Свидетель: " + CurrentEvaluation.SharedTestimonyCards + "/4 карт   •   " +
                    alibiStr + "   •   Улики: " + CurrentEvaluation.ClueCount +
                    "   •   Сплочённость: " + CurrentEvaluation.TeamUnity + "%" +
                    "   •   Ср. безумие: " + CurrentEvaluation.AverageMadness + "%";
            }

            _prevBtn.gameObject.SetActive(idx > 0);
            _restartBtn.gameObject.SetActive(isLast);
            _nextBtnLabel.text = isLast ? "ЗАВЕРШИТЬ КАМПАНИЮ" : "ДАЛЕЕ →";
        }

        private static Color EndingAccent(StoryEnding ending)
        {
            switch (ending)
            {
                case StoryEnding.Witness: return StoryUiStyle.MintAccent;
                case StoryEnding.FreeFall: return StoryUiStyle.PrimaryAccent;
                case StoryEnding.PerfectRoll: return StoryUiStyle.DangerAccent;
                default: return StoryUiStyle.EyeViolet;
            }
        }

        private void BuildIfNeeded()
        {
            if (_built) return;
            _built = true;

            _canvas = StoryUiStyle.CreateOverlayCanvas(transform, "EndingSlidesCanvas", canvasSortingOrder);
            RectTransform root = _canvas.GetComponent<RectTransform>();

            Image dim = StoryUiStyle.CreatePanel(root, "Backdrop", new Color(0.01f, 0.018f, 0.05f, 0.94f), raycast: true);
            StoryUiStyle.Stretch(dim.rectTransform);

            Image frame = StoryUiStyle.CreatePanel(root, "EndingFrame", StoryUiStyle.CardBg);
            StoryUiStyle.SetAnchors(frame.rectTransform, 0.05f, 0.04f, 0.95f, 0.96f);
            StoryUiStyle.AddBorder(frame, StoryUiStyle.DividerGold, 2f);

            _cardBorder = StoryUiStyle.CreatePanel(frame.transform, "TopAccent", StoryUiStyle.PrimaryAccent);
            StoryUiStyle.SetAnchors(_cardBorder.rectTransform, 0f, 0.988f, 1f, 1f);

            // Заголовок финала
            Image topBar = StoryUiStyle.CreatePanel(frame.transform, "Header", StoryUiStyle.TopBarBg);
            StoryUiStyle.SetAnchors(topBar.rectTransform, 0f, 0.88f, 1f, 0.988f);

            _titleText = StoryUiStyle.CreateText(topBar.transform, "Title", "", 26, StoryUiStyle.PrimaryAccent, TextAnchor.MiddleLeft, FontStyle.Bold);
            StoryUiStyle.SetAnchors(_titleText.rectTransform, 0.025f, 0.32f, 0.78f, 0.96f);

            _subtitleText = StoryUiStyle.CreateText(topBar.transform, "Sub", "", 14, StoryUiStyle.MutedText, TextAnchor.MiddleLeft);
            StoryUiStyle.SetAnchors(_subtitleText.rectTransform, 0.025f, 0.05f, 0.78f, 0.38f);

            _counterText = StoryUiStyle.CreateText(topBar.transform, "Counter", "Слайд 1 / 2", 15, StoryUiStyle.IvoryText, TextAnchor.MiddleRight, FontStyle.Bold);
            StoryUiStyle.SetAnchors(_counterText.rectTransform, 0.78f, 0.12f, 0.975f, 0.88f);

            // Иллюстрация из Art/Story/*.png
            Image artFrame = StoryUiStyle.CreatePanel(frame.transform, "SlideArtFrame", new Color(0.015f, 0.022f, 0.06f, 0.98f));
            StoryUiStyle.SetAnchors(artFrame.rectTransform, 0.03f, 0.33f, 0.97f, 0.86f);
            StoryUiStyle.AddBorder(artFrame, StoryUiStyle.DividerGold, 1.4f);

            RectTransform imgRt = StoryUiStyle.CreateRect("SlideImage", artFrame.transform);
            StoryUiStyle.Stretch(imgRt, 8f, 8f);
            _slideImage = imgRt.gameObject.AddComponent<Image>();
            _slideImage.preserveAspect = true;
            _slideImage.raycastTarget = false;

            // Текст эпилога
            Image captionBox = StoryUiStyle.CreatePanel(frame.transform, "CaptionBox", StoryUiStyle.CardInnerBg);
            StoryUiStyle.SetAnchors(captionBox.rectTransform, 0.03f, 0.14f, 0.97f, 0.31f);
            StoryUiStyle.AddBorder(captionBox, new Color(0.32f, 0.38f, 0.56f, 0.5f), 1.1f);

            _slideBodyText = StoryUiStyle.CreateText(captionBox.transform, "Caption", "", 20, StoryUiStyle.IvoryText, TextAnchor.MiddleCenter);
            StoryUiStyle.Stretch(_slideBodyText.rectTransform, 20f, 10f);

            _verdictStatsText = StoryUiStyle.CreateText(frame.transform, "VerdictStats", "", 13, StoryUiStyle.MintAccent, TextAnchor.MiddleCenter, FontStyle.Bold);
            StoryUiStyle.SetAnchors(_verdictStatsText.rectTransform, 0.03f, 0.095f, 0.97f, 0.138f);

            // Навигация
            _prevBtn = StoryUiStyle.CreateButton(frame.transform, "BtnPrev", "← НАЗАД", 15,
                StoryUiStyle.ButtonBg, StoryUiStyle.IvoryText, StoryUiStyle.DividerGold,
                PreviousSlide, out _, out _);
            StoryUiStyle.SetAnchors(_prevBtn.GetComponent<RectTransform>(), 0.03f, 0.022f, 0.22f, 0.09f);

            _restartBtn = StoryUiStyle.CreateButton(frame.transform, "BtnRestart", "НОВЫЙ ВИТОК", 15,
                StoryUiStyle.ButtonBg, StoryUiStyle.AmberAccent, StoryUiStyle.AmberAccent,
                RequestRestart, out _, out _);
            StoryUiStyle.SetAnchors(_restartBtn.GetComponent<RectTransform>(), 0.24f, 0.022f, 0.46f, 0.09f);

            _nextBtn = StoryUiStyle.CreateButton(frame.transform, "BtnNext", "ДАЛЕЕ →", 17,
                StoryUiStyle.PrimaryAccent, StoryUiStyle.DarkInk, Color.white,
                NextOrFinish, out _, out _nextBtnLabel);
            StoryUiStyle.SetAnchors(_nextBtn.GetComponent<RectTransform>(), 0.56f, 0.022f, 0.97f, 0.09f);
        }
    }
}
