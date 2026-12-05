using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Horse.Gameplay.Story
{
    /// <summary>
    /// Start screen of the standalone story campaign (StoryCampaign.unity is the game's first scene):
    /// GAMBIT'S EYE over the descent shaft, «Играть» and «Выход», the version in the corner.
    /// Also the Esc pause during the campaign: «Продолжить», «Главное меню», «Выход».
    /// </summary>
    public sealed class StoryStartScreen : MonoBehaviour
    {
        public event Action PlayRequested;
        public event Action MenuRequested;

        /// <summary>When true, Esc does nothing (cutscene, intro, hero select or a drawer owns the key).</summary>
        public Func<bool> PauseBlocked;
        /// <summary>When false, Esc does not pause (the campaign is not running).</summary>
        public Func<bool> CampaignActive;

        Canvas startCanvas, pauseCanvas;
        float timeScaleBeforePause = 1f;

        public bool IsVisible => startCanvas && startCanvas.gameObject.activeSelf;
        public bool IsPaused => pauseCanvas && pauseCanvas.gameObject.activeSelf;

        public void Show()
        {
            if (!startCanvas) BuildStart();
            startCanvas.gameObject.SetActive(true);
        }

        public void Hide()
        {
            if (startCanvas) startCanvas.gameObject.SetActive(false);
        }

        /// <summary>The same as pressing «Играть».</summary>
        public void Play()
        {
            Hide();
            PlayRequested?.Invoke();
        }

        void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null) return;
            if (IsVisible)
            {
                if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) Play();
                return;
            }
            if (!kb.escapeKey.wasPressedThisFrame) return;
            if (IsPaused) { Resume(); return; }
            if (CampaignActive != null && !CampaignActive()) return;
            if (PauseBlocked != null && PauseBlocked()) return;
            Pause();
        }

        public void Pause()
        {
            if (!pauseCanvas) BuildPause();
            timeScaleBeforePause = Time.timeScale > 0f ? Time.timeScale : 1f;
            Time.timeScale = 0f;
            pauseCanvas.gameObject.SetActive(true);
        }

        public void Resume()
        {
            if (pauseCanvas) pauseCanvas.gameObject.SetActive(false);
            Time.timeScale = timeScaleBeforePause;
        }

        void OnDestroy()
        {
            if (IsPaused) Time.timeScale = timeScaleBeforePause;
        }

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        void BuildStart()
        {
            startCanvas = StoryUiStyle.CreateOverlayCanvas(transform, "Start screen", 145);
            // A light veil only: the shaft and the Eye stay visible behind the title.
            Image veil = StoryUiStyle.CreatePanel(startCanvas.transform, "Veil",
                NordPalette.WithAlpha(NordPalette.Step(NordPalette.DawnstarNight, .12f), .45f), true);
            StoryUiStyle.Stretch(veil.rectTransform);

            Text title = StoryUiStyle.CreateText(veil.transform, "Title", "GAMBIT'S EYE", 92, StoryUiStyle.PrimaryAccent, TextAnchor.MiddleCenter);
            StoryUiStyle.SetAnchors(title.rectTransform, .1f, .68f, .9f, .88f);
            title.horizontalOverflow = HorizontalWrapMode.Overflow;
            var shade = title.gameObject.AddComponent<Shadow>();
            shade.effectColor = new Color(0f, 0f, 0f, .8f);
            shade.effectDistance = new Vector2(2f, -2f);
            StoneSkin.Breathe(title, new Color(1f, .87f, .58f));
            StoneSkin.Divider(veil.transform, .33f, .67f, .705f, NordPalette.WithAlpha(StoryUiStyle.PrimaryAccent, .9f), 34f);

            // The title above the Eye in the shaft, the stone buttons below it (no motto: the Eye says enough).
            Button play = StoryUiStyle.CreateButton(veil.transform, "Play", "Играть", 30, StoryUiStyle.ButtonBg,
                StoryUiStyle.IvoryText, StoryUiStyle.PrimaryAccent, Play, out _, out Text playLabel);
            StoryUiStyle.SetAnchors(play.GetComponent<RectTransform>(), .385f, .33f, .615f, .425f);
            StoneSkin.Button(play, playLabel, chevron: true);
            Button quit = StoryUiStyle.CreateButton(veil.transform, "Quit", "Выход", 24, StoryUiStyle.ButtonBg,
                StoryUiStyle.IvoryText, StoryUiStyle.DividerGold, Quit, out _, out Text quitLabel);
            StoryUiStyle.SetAnchors(quit.GetComponent<RectTransform>(), .42f, .23f, .58f, .305f);
            StoneSkin.Button(quit, quitLabel);

            Text version = StoryUiStyle.CreateText(veil.transform, "Version", "v" + Application.version, 14, StoryUiStyle.MutedText, TextAnchor.LowerRight);
            StoryUiStyle.SetAnchors(version.rectTransform, .7f, .01f, .99f, .05f);
        }

        void BuildPause()
        {
            pauseCanvas = StoryUiStyle.CreateOverlayCanvas(transform, "Pause", 300);
            Image dim = StoryUiStyle.CreatePanel(pauseCanvas.transform, "Dim", StoryUiStyle.BackdropDim, true);
            StoryUiStyle.Stretch(dim.rectTransform);
            Image card = StoryUiStyle.CreatePanel(dim.transform, "Card", StoryUiStyle.CardBg, true);
            StoryUiStyle.SetAnchors(card.rectTransform, .36f, .28f, .64f, .72f);
            card.gameObject.AddComponent<UiWindow>();
            StoryUiStyle.AddBorder(card, StoryUiStyle.PrimaryAccent, 2f);
            bool stone = StoneSkin.Frame(card);
            if (stone) StoneSkin.Star(card.rectTransform, 34f);

            Text title = StoryUiStyle.CreateText(card.transform, "Title", "Пауза", 34, StoryUiStyle.PrimaryAccent, TextAnchor.MiddleCenter);
            StoryUiStyle.SetAnchors(title.rectTransform, .05f, .75f, .95f, .91f);
            if (stone) StoneSkin.Divider(card.transform, .3f, .7f, .74f, NordPalette.WithAlpha(StoryUiStyle.PrimaryAccent, .7f), 0f);
            Item("Resume", "Продолжить", .52f, StoryUiStyle.PrimaryAccent, Resume);
            Item("Menu", "Главное меню", .33f, StoryUiStyle.DividerGold, () => { Resume(); MenuRequested?.Invoke(); });
            Item("Quit", "Выход", .14f, StoryUiStyle.DividerGold, Quit);

            void Item(string name, string caption, float y, Color border, Action click)
            {
                Button b = StoryUiStyle.CreateButton(card.transform, name, caption, 22, StoryUiStyle.ButtonBg,
                    StoryUiStyle.IvoryText, border, click, out _, out Text label);
                StoryUiStyle.SetAnchors(b.GetComponent<RectTransform>(), .15f, y, .85f, y + .15f);
                StoneSkin.Button(b, label);
            }
            pauseCanvas.gameObject.SetActive(false);
        }
    }
}
