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
        private Text _verdictText;
        private float _reveal = 1f;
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
            _reveal = Mathf.Min(1f, _reveal + Mathf.Min(Time.unscaledDeltaTime, .05f) / .8f);
            float eased = 1f - (1f - _reveal) * (1f - _reveal);
            _slideBodyText.color = NordPalette.WithAlpha(StoryUiStyle.IvoryText, eased);
            _verdictText.transform.localScale = Vector3.one * (1f + .08f * (1f - eased));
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
            // The ending happens to the Eye itself: it calms and watches, shatters, is caged by the seven rings, or wins.
            Backdrop()?.PlayEnding(EyeEndingFor(evaluation.Ending));
            StoryAmbience.SetDialogue(true);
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
            if (_canvas != null && _canvas.gameObject.activeSelf)
            {
                Backdrop()?.PlayEnding(Horse.Gameplay.Descent.EyeEnding.None);
                StoryAmbience.SetDialogue(false);
            }
            if (_canvas != null) _canvas.gameObject.SetActive(false);
        }

        private static Horse.Gameplay.Descent.DungeonDescentBackdrop Backdrop() =>
            Application.isPlaying ? FindFirstObjectByType<Horse.Gameplay.Descent.DungeonDescentBackdrop>() : null;

        public static Horse.Gameplay.Descent.EyeEnding EyeEndingFor(StoryEnding ending)
        {
            switch (ending)
            {
                case StoryEnding.Witness: return Horse.Gameplay.Descent.EyeEnding.Watch;
                case StoryEnding.FreeFall: return Horse.Gameplay.Descent.EyeEnding.Shatter;
                case StoryEnding.PerfectRoll: return Horse.Gameplay.Descent.EyeEnding.Triumph;
                default: return Horse.Gameplay.Descent.EyeEnding.Cage;
            }
        }

        private void RefreshSlide()
        {
            if (CurrentEvaluation == null || _slides == null || _slides.Count == 0) return;

            int idx = Mathf.Clamp(CurrentSlideIndex, 0, _slides.Count - 1);
            EndingSlideData slide = _slides[idx];
            bool isLast = idx + 1 >= _slides.Count;

            Color accent = EndingAccent(CurrentEvaluation.Ending);
            if (_cardBorder) _cardBorder.color = accent;
            _verdictText.text = Verdict(CurrentEvaluation.Ending);
            _verdictText.color = accent;
            _titleText.text = "Финал «" + CurrentEvaluation.TitleRu + "»";
            _subtitleText.text = CurrentEvaluation.SubtitleRu;
            _counterText.text = (idx + 1) + " из " + _slides.Count;

            // The illustration stays loaded for the save and the checks; the ending itself plays on the Eye in the shaft.
            _slideImage.sprite = StoryCatalogLoader.LoadEndingSlideSprite(slide.ImagePath, CurrentEvaluation.Ending);
            _slideImage.preserveAspect = true;
            _slideBodyText.text = slide.Text;
            _reveal = 0f;

            _verdictStatsText.gameObject.SetActive(isLast);
            if (isLast)
            {
                string alibiStr = CurrentEvaluation.AlibiContradictionFound ? "Алиби вскрыто" : "Алиби не вскрыто";
                _verdictStatsText.text =
                    "Свидетель " + CurrentEvaluation.SharedTestimonyCards + " из 4, " +
                    alibiStr.ToLowerInvariant() + ", улик " + CurrentEvaluation.ClueCount;
            }

            _prevBtn.gameObject.SetActive(idx > 0);
            _restartBtn.gameObject.SetActive(isLast);
            _nextBtnLabel.text = isLast ? "Завершить кампанию" : "Дальше";
        }

        /// <summary>Who won. Two endings beat the Eye, two are its victory (the Seventh Turn repeats the old seal).</summary>
        public static bool IsVictory(StoryEnding ending) => ending == StoryEnding.Witness || ending == StoryEnding.FreeFall;

        public static string Verdict(StoryEnding ending)
        {
            switch (ending)
            {
                case StoryEnding.Witness: return "Победа. Глаз больше не решает за вас";
                case StoryEnding.FreeFall: return "Победа, но дорогой ценой";
                case StoryEnding.PerfectRoll: return "Поражение. Глаз победил";
                default: return "Поражение. Петля замкнулась снова";
            }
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

            // A light veil: the ending plays on the Eye in the shaft behind the text.
            Image dim = StoryUiStyle.CreatePanel(root, "Backdrop", new Color(0.01f, 0.018f, 0.05f, 0.3f), raycast: true);
            StoryUiStyle.Stretch(dim.rectTransform);

            _verdictText = StoryUiStyle.CreateText(root, "Verdict", "", 40, StoryUiStyle.PrimaryAccent, TextAnchor.MiddleCenter);
            StoryUiStyle.SetAnchors(_verdictText.rectTransform, 0.05f, 0.84f, 0.95f, 0.95f);
            Shade(_verdictText);
            _titleText = StoryUiStyle.CreateText(root, "Title", "", 20, StoryUiStyle.IvoryText, TextAnchor.MiddleCenter, FontStyle.Bold);
            StoryUiStyle.SetAnchors(_titleText.rectTransform, 0.05f, 0.78f, 0.95f, 0.84f);
            Shade(_titleText);
            _subtitleText = StoryUiStyle.CreateText(root, "Sub", "", 15, StoryUiStyle.MutedText, TextAnchor.MiddleCenter);
            StoryUiStyle.SetAnchors(_subtitleText.rectTransform, 0.05f, 0.74f, 0.95f, 0.78f);
            Shade(_subtitleText);
            // Between the verdict and the ending's name, above the Eye.
            StoneSkin.Divider(root, .38f, .62f, .845f, NordPalette.WithAlpha(StoryUiStyle.PrimaryAccent, .8f), 24f);

            // Иллюстрация из Art/Story/*.png: загружается, но не показывается (финал играет Глаз в шахте)
            RectTransform imgRt = StoryUiStyle.CreateRect("SlideImage", root);
            StoryUiStyle.SetAnchors(imgRt, 0f, 0f, 0f, 0f);
            _slideImage = imgRt.gameObject.AddComponent<Image>();
            _slideImage.preserveAspect = true;
            _slideImage.raycastTarget = false;
            _slideImage.enabled = false;

            // Epilogue text: one band along the bottom, like the dialogue.
            Image frame = StoryUiStyle.CreatePanel(root, "EndingFrame", NordPalette.WithAlpha(StoryUiStyle.CardBg, .94f));
            frame.gameObject.AddComponent<UiWindow>();
            StoryUiStyle.AddBorder(frame, StoryUiStyle.DividerGold, 2f);
            Image line = StoryUiStyle.FrameOf(frame);
            // The epilogue sits in the same carved stone as the story windows; its rim takes ~24 units on each side.
            bool stone = StoneSkin.Frame(frame);
            _cardBorder = stone ? null : line ? line : frame;
            StoryUiStyle.SetAnchors(frame.rectTransform, stone ? 0.16f : 0.17f, stone ? 0.03f : 0.04f, stone ? 0.84f : 0.83f, stone ? 0.36f : 0.34f);
            if (stone) StoneSkin.Star(frame.rectTransform, 34f);
            float x0 = stone ? .045f : .03f, x1 = stone ? .955f : .97f, y0 = stone ? .12f : .05f, top = stone ? .86f : .94f;

            _slideBodyText = StoryUiStyle.CreateText(frame.transform, "Caption", "", 21, StoryUiStyle.IvoryText, TextAnchor.MiddleLeft);
            StoryUiStyle.SetAnchors(_slideBodyText.rectTransform, x0, stone ? 0.43f : 0.36f, 0.86f, top);
            _slideBodyText.lineSpacing = 1.1f;
            _counterText = StoryUiStyle.CreateText(frame.transform, "Counter", "", 14, StoryUiStyle.MutedText, TextAnchor.UpperRight);
            StoryUiStyle.SetAnchors(_counterText.rectTransform, 0.86f, stone ? 0.72f : 0.7f, x1, top);

            _verdictStatsText = StoryUiStyle.CreateText(frame.transform, "VerdictStats", "", 13, StoryUiStyle.PrimaryAccent, TextAnchor.MiddleLeft, FontStyle.Bold);
            StoryUiStyle.SetAnchors(_verdictStatsText.rectTransform, x0, stone ? 0.31f : 0.24f, x1, stone ? 0.42f : 0.36f);

            // Навигация
            float h = stone ? .18f : .16f;
            _prevBtn = StoryUiStyle.CreateButton(frame.transform, "BtnPrev", "Назад", 15,
                StoryUiStyle.ButtonBg, StoryUiStyle.IvoryText, StoryUiStyle.DividerGold,
                PreviousSlide, out _, out Text prevLabel);
            StoryUiStyle.SetAnchors(_prevBtn.GetComponent<RectTransform>(), x0, y0, x0 + .16f, y0 + h);

            _restartBtn = StoryUiStyle.CreateButton(frame.transform, "BtnRestart", "Новый виток", 15,
                StoryUiStyle.ButtonBg, StoryUiStyle.AmberAccent, StoryUiStyle.AmberAccent,
                RequestRestart, out _, out Text restartLabel);
            StoryUiStyle.SetAnchors(_restartBtn.GetComponent<RectTransform>(), x0 + .175f, y0, x0 + .375f, y0 + h);

            _nextBtn = StoryUiStyle.CreateButton(frame.transform, "BtnNext", "Дальше", 17,
                StoryUiStyle.PrimaryAccent, StoryUiStyle.DarkInk, Color.white,
                NextOrFinish, out _, out _nextBtnLabel);
            StoryUiStyle.SetAnchors(_nextBtn.GetComponent<RectTransform>(), x1 - .27f, y0, x1, y0 + h);
            if (stone)
            {
                StoneSkin.Button(_prevBtn, prevLabel);
                StoneSkin.Button(_restartBtn, restartLabel);
                StoneSkin.Button(_nextBtn, _nextBtnLabel, chevron: true);
            }
        }

        private static void Shade(Text t)
        {
            var shade = t.gameObject.AddComponent<Shadow>();
            shade.effectColor = new Color(0f, 0f, 0f, .85f);
            shade.effectDistance = new Vector2(1.5f, -1.5f);
        }
    }
}
