using System;
using Horse.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Horse.Gameplay.Story
{
    /// <summary>
    /// Самостоятельный экран «Досье Алгоритма» после главы / забега по доске.
    /// Строится из RunSummary (или AlgorithmSnapshot) и показывает:
    /// «Глаз угадал тебя на 68%», стиль игры, блефы, прямой вклад Алгоритма в будущие броски D20
    /// и сводку по безумию 7 героев, Свидетелю и Алиби.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AlgorithmDossierScreen : MonoBehaviour
    {
        [SerializeField] private int canvasSortingOrder = 115;

        public event Action OnContinueRequested;
        public event Action OnRetryRunRequested;

        public bool IsVisible => _canvas != null && _canvas.gameObject.activeSelf;
        public string LastHeadline { get; private set; } = string.Empty;

        private Canvas _canvas;
        private bool _built;

        private Text _chapterSubText;
        private Text _headlineText;
        private Text _styleVerdictText;
        private Text _metricGuessedVal;
        private Text _metricGuessedSub;
        private Text _metricBluffsVal;
        private Text _metricStreakVal;
        private Text _metricScoreVal;
        private Text _metricScoreSub;

        private Text _algoEffectTitle;
        private Text _algoEffectBody;

        private Text _partySummaryHeader;
        private readonly Text[] _heroMadnessLabels = new Text[HeroCatalog.Count];
        private readonly Image[] _heroMadnessFills = new Image[HeroCatalog.Count];

        private Button _continueBtn;
        private Button _retryBtn;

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
            if (kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame)
                Continue();
        }

        /// <summary>Показывает «Досье Алгоритма» напрямую из RunSummary завершённого забега.</summary>
        public void Show(RunSummary summary, StoryState state = null, string chapterTitle = null, bool showRetry = false)
        {
            if (summary == null) throw new ArgumentNullException(nameof(summary));
            AlgorithmSnapshot snap = AlgorithmSnapshot.FromRunSummary(summary);
            ShowSnapshot(snap, state, chapterTitle, showRetry);
        }

        /// <summary>Показывает «Досье Алгоритма» из сохранённого AlgorithmSnapshot.</summary>
        public void ShowSnapshot(AlgorithmSnapshot snapshot, StoryState state = null, string chapterTitle = null, bool showRetry = false)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            BuildIfNeeded();
            StoryUiStyle.EnsureEventSystem();

            _canvas.gameObject.SetActive(true);
            if (_retryBtn != null) _retryBtn.gameObject.SetActive(showRetry);

            int guessed = Mathf.Clamp(snapshot.GuessedPercent, 0, 100);
            int totalForks = snapshot.ReadCount + snapshot.FooledCount;

            _chapterSubText.text = string.IsNullOrEmpty(chapterTitle)
                ? (string.IsNullOrEmpty(snapshot.LevelId) ? "Отчёт после забега" : "Уровень " + snapshot.LevelId)
                : chapterTitle;

            // Главная фраза «Досье Алгоритма»
            LastHeadline = "Глаз угадал тебя на " + guessed + "%";
            _headlineText.text = LastHeadline;
            _headlineText.color = guessed >= 70
                ? StoryUiStyle.DangerAccent
                : (guessed >= 45 ? StoryUiStyle.AmberAccent : StoryUiStyle.MintAccent);

            _styleVerdictText.text = "Стиль: " + snapshot.StyleTitleRu;

            _metricGuessedVal.text = totalForks > 0 ? guessed + "%" : "—";
            _metricGuessedVal.color = _headlineText.color;
            _metricGuessedSub.text = totalForks > 0 ? snapshot.ReadCount + " из " + totalForks : string.Empty;

            _metricBluffsVal.text = snapshot.BluffCount.ToString();
            _metricBluffsVal.color = snapshot.BluffCount > 0 ? StoryUiStyle.EyeViolet : StoryUiStyle.IvoryText;

            _metricStreakVal.text = snapshot.BestFooledStreak.ToString();
            _metricScoreVal.text = snapshot.Score.ToString();
            _metricScoreSub.text = string.Empty;

            // Прямой механический расчёт влияния Алгоритма на броски D20 в следующей сюжетной сцене
            int guessedMod = D20Roll.AlgorithmGuessedModifier(guessed, true);
            int bluffMod = D20Roll.AlgorithmBluffModifier(snapshot.BluffCount, true);
            int algoTotal = guessedMod + bluffMod;

            _algoEffectTitle.text = "Следующие броски D20: " + FormatSigned(algoTotal);
            _algoEffectTitle.color = algoTotal > 0 ? StoryUiStyle.MintAccent : (algoTotal < 0 ? StoryUiStyle.DangerAccent : StoryUiStyle.PrimaryAccent);

            string captainNote = string.Empty;
            if (state != null)
            {
                if (state.Captain == HeroClass.Wizard && guessedMod < 0)
                    captainNote = ", капитан +1";
                else if (state.Captain == HeroClass.Sorcerer && snapshot.BluffCount >= 1)
                    captainNote = ", капитан +1";
            }

            _algoEffectBody.text = "Прогноз " + FormatSigned(guessedMod) + ", блефы " + FormatSigned(bluffMod) + captainNote;

            // Нижняя строка состояния партии (7 героев, Свидетель, Алиби, Аукцион)
            if (state != null)
            {
                string alibiState = state.AlibiContradictionFound ? "Алиби: противоречие найдено" : "Алиби: проверка не завершена";
                _partySummaryHeader.text =
                    "Капитан " + HeroCatalog.NameRu(state.Captain) +
                    ", Свидетель " + state.SharedTestimonyCount + " из 4" +
                    "   |   " + alibiState +
                    ", сплочённость " + state.TeamUnity + "%" +
                    ", монет " + state.Coins;

                for (int i = 0; i < HeroCatalog.Count; i++)
                {
                    HeroClass hc = (HeroClass)i;
                    int mad = state.GetMadness(hc);
                    bool cap = state.IsCapturedByEye(hc);
                    _heroMadnessLabels[i].text = HeroCatalog.NameRu(hc) + "\n" + (cap ? "во власти Глаза" : mad + "%");
                    _heroMadnessLabels[i].color = cap ? StoryUiStyle.DangerAccent : StoryUiStyle.IvoryText;
                    _heroMadnessFills[i].color = StoryUiStyle.MadnessColor(mad);
                    _heroMadnessFills[i].rectTransform.anchorMax = new Vector2(Mathf.Clamp01(mad / 100f), 1f);
                }
            }
            else
            {
                _partySummaryHeader.text = string.Empty;
                for (int i = 0; i < HeroCatalog.Count; i++)
                {
                    _heroMadnessLabels[i].text = HeroCatalog.NameRu((HeroClass)i) + "\n0%";
                    _heroMadnessFills[i].rectTransform.anchorMax = new Vector2(0f, 1f);
                }
            }
        }

        public void Continue()
        {
            Hide();
            OnContinueRequested?.Invoke();
        }

        public void RetryRun()
        {
            Hide();
            OnRetryRunRequested?.Invoke();
        }

        public void Hide()
        {
            if (_canvas != null) _canvas.gameObject.SetActive(false);
        }

        private static string FormatSigned(int v) => v > 0 ? "+" + v : v.ToString();

        private void BuildIfNeeded()
        {
            if (_built) return;
            _built = true;

            _canvas = StoryUiStyle.CreateOverlayCanvas(transform, "AlgorithmDossierCanvas", canvasSortingOrder);
            RectTransform root = _canvas.GetComponent<RectTransform>();

            Image dim = StoryUiStyle.CreatePanel(root, "Backdrop", StoryUiStyle.BackdropDim, raycast: true);
            StoryUiStyle.Stretch(dim.rectTransform);

            Image card = StoryUiStyle.CreatePanel(root, "DossierCard", StoryUiStyle.CardBg);
            // Lifted and a little shorter: the Eye's subtitle (.115-.205 of the screen) stays readable under it.
            UiWindow.Make(card.rectTransform, 820f, 520f, 62f);
            StoryUiStyle.AddBorder(card, StoryUiStyle.EyeViolet, 2f);
            // The carved stone rim with its ember seam, like the story windows; everything steps inside the rim.
            bool stone = StoneSkin.Frame(card);
            if (stone)
            {
                StoneSkin.Emblem(card.rectTransform, "20", 66f);
                StoneSkin.Star(card.rectTransform, 38f);
            }
            float x0 = stone ? 0.05f : 0.03f, x1 = 1f - x0;

            // Верхняя полоса заголовка
            Image top = StoryUiStyle.CreatePanel(card.transform, "TopHeader", StoryUiStyle.TopBarBg);
            StoryUiStyle.SetAnchors(top.rectTransform, 0f, 0.87f, 1f, 1f);
            if (stone)
            {
                StoryUiStyle.SetAnchors(top.rectTransform, x0, 0.855f, x1, 0.95f);
                top.color = new Color(0f, 0f, 0f, 0f);
                Transform tf = top.transform.Find("Frame");
                if (tf) tf.gameObject.SetActive(false);
            }

            Text title = StoryUiStyle.CreateText(top.transform, "Title", "Досье Алгоритма", 26, stone ? StoryUiStyle.PrimaryAccent : StoryUiStyle.EyeViolet, TextAnchor.MiddleCenter, FontStyle.Bold);
            StoryUiStyle.SetAnchors(title.rectTransform, 0.1f, 0.36f, 0.9f, 0.94f);

            _chapterSubText = StoryUiStyle.CreateText(top.transform, "Sub", "", 13, StoryUiStyle.MutedText, TextAnchor.MiddleCenter);
            StoryUiStyle.SetAnchors(_chapterSubText.rectTransform, 0.1f, 0.06f, 0.9f, 0.40f);

            // Баннер главного вердикта («Глаз угадал тебя на 68%»)
            Image banner = StoryUiStyle.CreatePanel(card.transform, "HeadlineBanner", StoryUiStyle.CardInnerBg);
            StoryUiStyle.SetAnchors(banner.rectTransform, x0, stone ? 0.685f : 0.69f, x1, stone ? 0.845f : 0.85f);
            StoryUiStyle.AddBorder(banner, StoryUiStyle.DividerGold, 1.2f);

            _headlineText = StoryUiStyle.CreateText(banner.transform, "Headline", "Глаз угадал тебя на 0%", 34, StoryUiStyle.PrimaryAccent, TextAnchor.MiddleCenter, FontStyle.Bold);
            StoryUiStyle.SetAnchors(_headlineText.rectTransform, 0.03f, 0.36f, 0.97f, 0.95f);

            _styleVerdictText = StoryUiStyle.CreateText(banner.transform, "Verdict", "", 15, StoryUiStyle.IvoryText, TextAnchor.MiddleCenter);
            StoryUiStyle.SetAnchors(_styleVerdictText.rectTransform, 0.04f, 0.06f, 0.96f, 0.38f);

            // 4 карточки метрик
            RectTransform metricsRow = StoryUiStyle.CreateRect("MetricsRow", card.transform);
            StoryUiStyle.SetAnchors(metricsRow, x0, stone ? 0.52f : 0.51f, x1, 0.67f);

            _metricGuessedVal = BuildMetricTile(metricsRow, 0, "Угадано Глазом", out _metricGuessedSub);
            _metricBluffsVal = BuildMetricTile(metricsRow, 1, "Блефы против Глаза", out Text bluffsSub);
            bluffsSub.text = string.Empty;
            _metricStreakVal = BuildMetricTile(metricsRow, 2, "Лучшая серия", out Text streakSub);
            streakSub.text = string.Empty;
            _metricScoreVal = BuildMetricTile(metricsRow, 3, "Счёт забега", out _metricScoreSub);

            // Блок механики «Алгоритм → D20»
            Image algoBox = StoryUiStyle.CreatePanel(card.transform, "AlgoImpactBox", NordPalette.WithAlpha(NordPalette.Step(NordPalette.DawnstarNight, 0.45f), 0.94f));
            StoryUiStyle.SetAnchors(algoBox.rectTransform, x0, stone ? 0.35f : 0.32f, x1, stone ? 0.50f : 0.49f);
            StoryUiStyle.AddBorder(algoBox, stone ? NordPalette.WithAlpha(StoryUiStyle.DividerGold, .7f) : StoryUiStyle.EyeViolet, 1.4f);

            _algoEffectTitle = StoryUiStyle.CreateText(algoBox.transform, "AlgoTitle", "", 15, StoryUiStyle.MintAccent, TextAnchor.MiddleLeft, FontStyle.Bold);
            StoryUiStyle.SetAnchors(_algoEffectTitle.rectTransform, 0.025f, 0.66f, 0.975f, 0.94f);

            _algoEffectBody = StoryUiStyle.CreateText(algoBox.transform, "AlgoBody", "", 15, StoryUiStyle.IvoryText, TextAnchor.UpperLeft);
            StoryUiStyle.SetAnchors(_algoEffectBody.rectTransform, 0.025f, 0.08f, 0.975f, 0.65f);

            // Состояние партии (7 героев)
            Image partyBox = StoryUiStyle.CreatePanel(card.transform, "PartyBox", StoryUiStyle.CardInnerBg);
            StoryUiStyle.SetAnchors(partyBox.rectTransform, x0, stone ? 0.185f : 0.14f, x1, stone ? 0.33f : 0.30f);

            _partySummaryHeader = StoryUiStyle.CreateText(partyBox.transform, "PartyHdr", "", 13, StoryUiStyle.PrimaryAccent, TextAnchor.MiddleLeft, FontStyle.Bold);
            StoryUiStyle.SetAnchors(_partySummaryHeader.rectTransform, 0.02f, 0.68f, 0.98f, 0.95f);

            RectTransform heroStrip = StoryUiStyle.CreateRect("HeroMadnessStrip", partyBox.transform);
            StoryUiStyle.SetAnchors(heroStrip, 0.02f, 0.10f, 0.98f, 0.65f);
            float step = 1f / HeroCatalog.Count;
            for (int i = 0; i < HeroCatalog.Count; i++)
            {
                RectTransform cell = StoryUiStyle.CreateRect("Mad_" + i, heroStrip);
                StoryUiStyle.SetAnchors(cell, i * step + 0.005f, 0f, (i + 1) * step - 0.005f, 1f);

                _heroMadnessLabels[i] = StoryUiStyle.CreateText(cell, "Lbl", HeroCatalog.NameRu((HeroClass)i) + "\n0%", 12, StoryUiStyle.IvoryText, TextAnchor.MiddleCenter);
                StoryUiStyle.SetAnchors(_heroMadnessLabels[i].rectTransform, 0f, 0.28f, 1f, 1f);

                Image track = StoryUiStyle.CreatePanel(cell, "Track", NordPalette.WithAlpha(NordPalette.Step(NordPalette.MorthalSoot, 0.7f), 0.9f));
                StoryUiStyle.SetAnchors(track.rectTransform, 0.06f, 0.05f, 0.94f, 0.24f);
                _heroMadnessFills[i] = StoryUiStyle.CreatePanel(track.transform, "Fill", StoryUiStyle.MintAccent);
                StoryUiStyle.SetAnchors(_heroMadnessFills[i].rectTransform, 0f, 0f, 0f, 1f);
            }

            // Нижние кнопки действий
            _continueBtn = StoryUiStyle.CreateButton(card.transform, "BtnContinue", "Продолжить кампанию", 18,
                StoryUiStyle.PrimaryAccent, StoryUiStyle.DarkInk, Color.white,
                Continue, out _, out Text continueLabel);
            StoryUiStyle.SetAnchors(_continueBtn.GetComponent<RectTransform>(), 0.30f, stone ? 0.065f : 0.03f, 0.70f, stone ? 0.165f : 0.115f);

            _retryBtn = StoryUiStyle.CreateButton(card.transform, "BtnRetry", "Переиграть забег", 14,
                StoryUiStyle.ButtonBg, StoryUiStyle.IvoryText, StoryUiStyle.DividerGold,
                RetryRun, out _, out Text retryLabel);
            StoryUiStyle.SetAnchors(_retryBtn.GetComponent<RectTransform>(), 0.73f, stone ? 0.07f : 0.035f, stone ? x1 : 0.97f, stone ? 0.16f : 0.11f);
            if (stone)
            {
                StoneSkin.Button(_continueBtn, continueLabel);
                StoneSkin.Button(_retryBtn, retryLabel);
            }
        }

        private static Text BuildMetricTile(Transform parent, int colIndex, string title, out Text subLabel)
        {
            float w = 0.25f;
            Image tile = StoryUiStyle.CreatePanel(parent, "Metric_" + colIndex, StoryUiStyle.CardInnerBg);
            StoryUiStyle.SetAnchors(tile.rectTransform, colIndex * w + 0.006f, 0f, (colIndex + 1) * w - 0.006f, 1f);
            StoryUiStyle.AddBorder(tile, NordPalette.WithAlpha(NordPalette.DawnstarIron, 0.5f), 1.1f);

            Text hdr = StoryUiStyle.CreateText(tile.transform, "Hdr", title, 12, StoryUiStyle.MutedText, TextAnchor.MiddleCenter, FontStyle.Bold);
            StoryUiStyle.SetAnchors(hdr.rectTransform, 0.04f, 0.72f, 0.96f, 0.95f);

            Text val = StoryUiStyle.CreateText(tile.transform, "Val", "0", 30, StoryUiStyle.IvoryText, TextAnchor.MiddleCenter, FontStyle.Bold);
            StoryUiStyle.SetAnchors(val.rectTransform, 0.04f, 0.24f, 0.96f, 0.74f);

            subLabel = StoryUiStyle.CreateText(tile.transform, "Sub", "", 11, StoryUiStyle.MutedText, TextAnchor.MiddleCenter);
            StoryUiStyle.SetAnchors(subLabel.rectTransform, 0.04f, 0.04f, 0.96f, 0.26f);
            return val;
        }
    }
}
