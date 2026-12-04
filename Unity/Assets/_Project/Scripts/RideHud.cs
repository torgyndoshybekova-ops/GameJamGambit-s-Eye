using System;
using System.Collections.Generic;
using Horse.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Horse.Gameplay
{
    internal enum SettingsAction
    {
        None = 0,
        Close,
        ThemeDream,
        ThemeDungeon,
        PresetJelly,
        PresetHoney,
        BackgroundNext,
        QualityHigh,
        QualityFast,
        IntroOn,
        IntroOff,
        Width3,
        Width5,
        Width7
    }

    internal sealed class RideHud : IDisposable
    {
        const float ReferenceWidth = 390, ReferenceHeight = 844, HeaderBottom = 92, EyeDeckHeight = 52;
        const float TopZoneHeight = HeaderBottom + EyeDeckHeight + 8;
        const float FeedbackSeconds = .66f;

        readonly RectTransform canvasRect, safe, topBackdrop, track, fill, exportButton, endlessMenuButton, settingsButton, tutorial;
        readonly GameObject gameplayHudGroup;
        readonly MenuScreensUi menus;
        readonly RectTransform[] sparks = new RectTransform[8];
        readonly Image[] eyeSegments = new Image[5];
        readonly Image[] gearIconParts = new Image[6];
        readonly Image topBackdropImg, headerImg, trackImg, fillImg, eyeFrameImg, eyeRecess, eyeDivider;
        readonly Image settingsBtnBg, gearInnerHole, tutorialBg, cardBg, cardDivider, exportBg, endlessMenuBg, flash;
        readonly Text energyLabel, scoreLabel, counter, streak, tutorialLabel;
        readonly Text titleLabel, guessedHeading, bluffsHeading, exportLabel, endlessMenuLabel;
        readonly Text eyeLabel, enemyLabel;
        string enemyEvent = "", enemyStatus = "";
        float enemyEventTime;
        int displayedEye = -1;
        readonly Text result, total, guessed, bluffs, style, exportStatus;
        readonly GameObject card;

        // Settings modal overlay (Gear icon -> Theme, Tile Preset, Background, FX, + Debug 3/5/7 Width)
        readonly GameObject settingsOverlay;
        readonly RectTransform settingsCardRect, settingsCloseBtn;
        readonly Image settingsCardBg, settingsDivider, settingsCloseBg;
        readonly Text settingsTitle, settingsCloseLabel;
        readonly Text[] settingsRowLabels = new Text[6];
        readonly RectTransform btnThemeDream, btnThemeDungeon;
        readonly Image imgThemeDream, imgThemeDungeon;
        readonly Text lblThemeDream, lblThemeDungeon;
        readonly RectTransform btnPresetJelly, btnPresetHoney;
        readonly Image imgPresetJelly, imgPresetHoney;
        readonly Text lblPresetJelly, lblPresetHoney;
        readonly RectTransform btnBackground;
        readonly Image imgBackground;
        readonly Text lblBackground;
        readonly RectTransform btnFxHigh, btnFxFast;
        readonly Image imgFxHigh, imgFxFast;
        readonly Text lblFxHigh, lblFxFast;
        readonly RectTransform btnIntroOn, btnIntroOff;
        readonly Image imgIntroOn, imgIntroOff;
        readonly Text lblIntroOn, lblIntroOff;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        readonly RectTransform btnWidth3, btnWidth5, btnWidth7;
        readonly Image imgWidth3, imgWidth5, imgWidth7;
        readonly Text lblWidth3, lblWidth5, lblWidth7;
#endif

        readonly Font font;
        ThemeData theme;
        Color eyeIdleColor, eyeBrightColor, eyeMimicAccent;
#if DEVELOPMENT_BUILD
        readonly Image fpsBg;
        readonly Text fpsLabel;
        float fpsSeconds;
        int fpsFrames;
        string fpsPhase;
#endif
        Rect cachedSafe;
        Vector2Int screenSize;
        Vector2 burstOrigin;
        readonly int courageThreshold;
        float burstTime = 1, feedbackTime, flashStrength;
        float courageFlashRemaining, courageFlashDuration, courageFlashAlpha;
        int activeSparkCount = 8;
        bool doubleFlash, displayedCourage;
        int displayedScore = -1, displayedStreak = -1;
        float displayedEnergy = -1;

        // Cached Settings state for live theme re-tinting
        bool stIsDream = true, stFastMode, stShowIntro = true;
        int stPresetIdx, stBoardWidth = 5;
        string stBgName = GameStrings.OptBgParrish;
        int displayedGoalTarget = -1, displayedGoalProgress = -1;
        LevelGoalType displayedGoalType = LevelGoalType.ReachRow;
        bool displayedEnergyEnabled = true;
        GameScreen currentScreen = GameScreen.MainMenu;

        public bool IsSettingsOpen => settingsOverlay && settingsOverlay.activeSelf;
        public GameScreen CurrentScreen => currentScreen;

        public RideHud(Transform parent, ThemeData theme, int courageThreshold, Action<int> onStarPopped = null)
        {
            this.theme = theme;
            this.courageThreshold = courageThreshold;
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            canvasRect = Rect("HUD", parent);
            var canvas = canvasRect.gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasRect.gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(ReferenceWidth, ReferenceHeight);
            // Portrait fits the width, landscape (Windows 16:9) fits the height.
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

            flash = Panel(canvasRect, "Impact", theme.danger);
            Stretch(flash.rectTransform);
            flash.enabled = false;

            // Top zone covering status bar + HUD + Mimic eye deck
            topBackdropImg = Panel(canvasRect, "Top backdrop", theme.hudTopBackdrop);
            topBackdrop = topBackdropImg.rectTransform;
            topBackdrop.anchorMin = new Vector2(0, .8f);
            topBackdrop.anchorMax = Vector2.one;
            topBackdrop.offsetMin = topBackdrop.offsetMax = Vector2.zero;

            eyeDivider = Panel(topBackdrop, "Board divider", theme.hudDividerColor);
            eyeDivider.rectTransform.anchorMin = Vector2.zero;
            eyeDivider.rectTransform.anchorMax = new Vector2(1, 0);
            eyeDivider.rectTransform.pivot = new Vector2(.5f, 0);
            eyeDivider.rectTransform.sizeDelta = new Vector2(0, 2);
            eyeDivider.rectTransform.anchoredPosition = Vector2.zero;

            safe = Rect("Safe area", canvasRect);
            Layout();

            var hudGroupRect = Rect("GameplayHudGroup", safe);
            Stretch(hudGroupRect);
            gameplayHudGroup = hudGroupRect.gameObject;

            headerImg = Panel(hudGroupRect, "Status", theme.hudPanelColor);
            var header = headerImg.rectTransform;
            header.anchorMin = new Vector2(0, 1);
            header.anchorMax = Vector2.one;
            header.offsetMin = new Vector2(12, -HeaderBottom);
            header.offsetMax = new Vector2(-12, -8);
            energyLabel = Label(header, GameStrings.HudEnergy, 12, theme.mint, TextAnchor.MiddleLeft);
            Place(energyLabel.rectTransform, new Vector2(0, 1), new Vector2(14, -20), new Vector2(210, 24), new Vector2(0, .5f));
            trackImg = Panel(header, "Reserve", theme.hudTrackColor);
            track = trackImg.rectTransform;
            Place(track, new Vector2(0, 0), new Vector2(14, 41), new Vector2(180, 8), new Vector2(0, .5f));
            fillImg = Panel(track, "Energy", theme.mint);
            fill = fillImg.rectTransform;
            Stretch(fill);
            scoreLabel = Label(header, GameStrings.HudScore, 11, theme.ivory, TextAnchor.MiddleRight);
            Place(scoreLabel.rectTransform, Vector2.one, new Vector2(-14, -15), new Vector2(105, 20), new Vector2(1, .5f));
            counter = Label(header, "0", 28, Color.white, TextAnchor.MiddleRight);
            Place(counter.rectTransform, Vector2.one, new Vector2(-14, -44), new Vector2(120, 34), new Vector2(1, .5f));
            streak = Label(header, "", 11, theme.ivory, TextAnchor.MiddleLeft);
            Place(streak.rectTransform, Vector2.zero, new Vector2(14, 15), new Vector2(248, 19), new Vector2(0, .5f));

            // Dedicated Mimic Eye docked cleanly above the board
            eyeFrameImg = Panel(hudGroupRect, "Mimic eye frame", theme.hudPanelColor);
            var eyeFrame = eyeFrameImg.rectTransform;
            Place(eyeFrame, new Vector2(.5f, 1), new Vector2(0, -(HeaderBottom + 4 + EyeDeckHeight * .5f)),
                new Vector2(142, 42), new Vector2(.5f, .5f));
            eyeRecess = Panel(eyeFrame, "Eye recess", Color.Lerp(theme.background, Color.black, .35f));
            Place(eyeRecess.rectTransform, Vector2.one * .5f, Vector2.zero, new Vector2(128, 32), Vector2.one * .5f);
            int seg = 0;
            for (int side = -1; side <= 1; side += 2)
            {
                for (int half = -1; half <= 1; half += 2)
                {
                    var stroke = Panel(eyeRecess.rectTransform, "Eye outline", theme.hudDividerColor);
                    Place(stroke.rectTransform, Vector2.one * .5f,
                        new Vector2(side * 24f, half * 6.5f), new Vector2(52f, 3.2f), Vector2.one * .5f);
                    stroke.rectTransform.localRotation = Quaternion.Euler(0, 0, -side * half * 18f);
                    eyeSegments[seg++] = stroke;
                }
            }
            var pupil = Panel(eyeRecess.rectTransform, "Eye pupil", theme.hudDividerColor);
            Place(pupil.rectTransform, Vector2.one * .5f, Vector2.zero, new Vector2(14f, 14f), Vector2.one * .5f);
            pupil.rectTransform.localRotation = Quaternion.Euler(0, 0, 45f);
            eyeSegments[seg] = pupil;

            // In-game Gear-Pause icon button
            settingsBtnBg = Panel(hudGroupRect, "Pause gear button", theme.hudButtonBg);
            settingsButton = settingsBtnBg.rectTransform;
            Place(settingsButton, new Vector2(1, 1), new Vector2(-12, -(HeaderBottom + 4 + EyeDeckHeight * .5f)),
                new Vector2(38, 38), new Vector2(1, .5f));
            BuildGearIcon(settingsButton, theme.mint, theme.hudButtonBg, gearIconParts, out gearInnerHole);

            tutorialBg = Panel(canvasRect, "First moves", theme.hudTutorialBg);
            tutorial = tutorialBg.rectTransform;
            Place(tutorial, new Vector2(.5f, .60f), Vector2.zero, new Vector2(354, 46), Vector2.one * .5f);
            tutorialLabel = Label(tutorial, GameStrings.HudTutorial, 20, Color.white, TextAnchor.MiddleCenter);
            tutorialLabel.fontStyle = FontStyle.Bold;
            Stretch(tutorialLabel.rectTransform);

            // Endless mode End-of-run Dossier card
            cardBg = Panel(safe, "Dossier", theme.hudPanelColor);
            card = cardBg.gameObject;
            Place((RectTransform)card.transform, Vector2.one * .5f, Vector2.zero, new Vector2(316, 304), Vector2.one * .5f);
            titleLabel = Label(card.transform, GameStrings.DossierTitle, 17, theme.mint, TextAnchor.MiddleCenter);
            titleLabel.fontStyle = FontStyle.Bold;
            Center(titleLabel.rectTransform, 124, 25);
            total = Label(card.transform, "", 28, theme.ivory, TextAnchor.MiddleCenter);
            Center(total.rectTransform, 88, 36);
            guessed = Metric(GameStrings.MetricGuessed, -70, out guessedHeading);
            bluffs = Metric(GameStrings.MetricBluffs, 70, out bluffsHeading);
            style = Label(card.transform, "", 15, theme.ivory, TextAnchor.MiddleCenter);
            Center(style.rectTransform, -10, 24);
            cardDivider = Panel(card.transform, "Divider", theme.hudTrackColor);
            Center(cardDivider.rectTransform, -30, 1);
            var prompt = Label(card.transform, GameStrings.EndlessRestartHint, 13, Color.white, TextAnchor.MiddleCenter);
            Place(prompt.rectTransform, Vector2.one * .5f, new Vector2(-70, -64), new Vector2(134, 40), Vector2.one * .5f);
            exportBg = Panel(card.transform, "Export", theme.mint);
            exportButton = exportBg.rectTransform;
            Place(exportButton, Vector2.one * .5f, new Vector2(70, -64), new Vector2(132, 40), Vector2.one * .5f);
            exportLabel = Label(exportButton, GameStrings.BtnExport, 14, theme.background, TextAnchor.MiddleCenter);
            exportLabel.fontStyle = FontStyle.Bold;
            Stretch(exportLabel.rectTransform);
            endlessMenuBg = Panel(card.transform, "EndlessBackMenu", theme.hudButtonBg);
            endlessMenuButton = endlessMenuBg.rectTransform;
            Place(endlessMenuButton, Vector2.one * .5f, new Vector2(0, -112), new Vector2(272, 36), Vector2.one * .5f);
            endlessMenuLabel = Label(endlessMenuButton, GameStrings.BtnMainMenu, 14, theme.ivory, TextAnchor.MiddleCenter);
            endlessMenuLabel.fontStyle = FontStyle.Bold;
            Stretch(endlessMenuLabel.rectTransform);
            exportStatus = Label(card.transform, "", 12, theme.ivory, TextAnchor.MiddleCenter);
            Center(exportStatus.rectTransform, -140, 20);

            eyeLabel = Label(hudGroupRect, "", 12, theme.amber, TextAnchor.MiddleLeft);
            eyeLabel.fontStyle = FontStyle.Bold;
            AddShadow(eyeLabel);
            Place(eyeLabel.rectTransform, new Vector2(0, 1), new Vector2(14, -(HeaderBottom + 4 + EyeDeckHeight * .5f)),
                new Vector2(110, 40), new Vector2(0, .5f));
            enemyLabel = Label(hudGroupRect, "", 24, theme.danger, TextAnchor.MiddleCenter);
            enemyLabel.fontStyle = FontStyle.Bold;
            AddShadow(enemyLabel);
            Place(enemyLabel.rectTransform, new Vector2(.5f, 0), new Vector2(0, 40), new Vector2(380, 64), Vector2.one * .5f);

            result = Label(hudGroupRect, "", 28, theme.amber, TextAnchor.MiddleCenter);
            Place(result.rectTransform, new Vector2(.5f, .44f), Vector2.zero, new Vector2(340, 44), Vector2.one * .5f);

            for (int i = 0; i < sparks.Length; i++)
            {
                var spark = sparks[i] = Panel(canvasRect, "Energy spark", i % 2 == 0 ? theme.amber : theme.mint).rectTransform;
                Place(spark, Vector2.one * .5f, Vector2.zero, new Vector2(6, 10), Vector2.one * .5f);
                spark.localRotation = Quaternion.Euler(0, 0, 35 + 12 * i);
            }

            // 0.7.0 Screen overlays (Main Menu, Level Map, Pause, Level Complete, Level Failed)
            menus = new MenuScreensUi(safe, font, theme, onStarPopped);

            // Settings Modal Overlay (opened from Main Menu -> "Настройки"; renders on top of all screens!)
            var dimBg = Panel(canvasRect, "Settings overlay", new Color(0.02f, 0.04f, 0.12f, 0.68f));
            Stretch(dimBg.rectTransform);
            settingsOverlay = dimBg.gameObject;

#if DEVELOPMENT_BUILD || UNITY_EDITOR
            const float modalH = 428f;
#else
            const float modalH = 380f;
#endif
            settingsCardBg = Panel(settingsOverlay.transform, "Settings card", theme.hudPanelColor);
            settingsCardRect = settingsCardBg.rectTransform;
            Place(settingsCardRect, Vector2.one * .5f, new Vector2(0f, -8f), new Vector2(342f, modalH), Vector2.one * .5f);

            float topY = modalH * .5f - 26f;
            settingsTitle = Label(settingsCardRect, GameStrings.SettingsTitle, 17, theme.mint, TextAnchor.MiddleCenter);
            settingsTitle.fontStyle = FontStyle.Bold;
            Place(settingsTitle.rectTransform, Vector2.one * .5f, new Vector2(0f, topY), new Vector2(240f, 28f), Vector2.one * .5f);

            settingsDivider = Panel(settingsCardRect, "Settings divider", theme.hudDividerColor);
            Place(settingsDivider.rectTransform, Vector2.one * .5f, new Vector2(0f, topY - 22f), new Vector2(306f, 1.5f), Vector2.one * .5f);

            float rowY = topY - 52f;
            const float rowStep = 48f;

            settingsRowLabels[0] = MakeSettingsRowLabel(settingsCardRect, GameStrings.SettingsRowTheme, rowY);
            btnThemeDream = MakeSettingsOption(settingsCardRect, GameStrings.OptThemeDream, 34f, rowY, 78f, out imgThemeDream, out lblThemeDream);
            btnThemeDungeon = MakeSettingsOption(settingsCardRect, GameStrings.OptThemeDungeon, 118f, rowY, 78f, out imgThemeDungeon, out lblThemeDungeon);
            rowY -= rowStep;

            settingsRowLabels[1] = MakeSettingsRowLabel(settingsCardRect, GameStrings.SettingsRowTiles, rowY);
            btnPresetJelly = MakeSettingsOption(settingsCardRect, GameStrings.OptTileJelly, 34f, rowY, 78f, out imgPresetJelly, out lblPresetJelly);
            btnPresetHoney = MakeSettingsOption(settingsCardRect, GameStrings.OptTileHoney, 118f, rowY, 78f, out imgPresetHoney, out lblPresetHoney);
            rowY -= rowStep;

            settingsRowLabels[2] = MakeSettingsRowLabel(settingsCardRect, GameStrings.SettingsRowBackground, rowY);
            btnBackground = MakeSettingsOption(settingsCardRect, GameStrings.OptBgParrish, 76f, rowY, 162f, out imgBackground, out lblBackground);
            rowY -= rowStep;

            settingsRowLabels[3] = MakeSettingsRowLabel(settingsCardRect, GameStrings.SettingsRowGraphics, rowY);
            btnFxHigh = MakeSettingsOption(settingsCardRect, GameStrings.OptQualityHigh, 34f, rowY, 78f, out imgFxHigh, out lblFxHigh);
            btnFxFast = MakeSettingsOption(settingsCardRect, GameStrings.OptQualityFast, 118f, rowY, 78f, out imgFxFast, out lblFxFast);
            rowY -= rowStep;

            settingsRowLabels[4] = MakeSettingsRowLabel(settingsCardRect, GameStrings.SettingsRowIntro, rowY, fontSize: 11);
            btnIntroOn = MakeSettingsOption(settingsCardRect, GameStrings.OptOn, 34f, rowY, 78f, out imgIntroOn, out lblIntroOn);
            btnIntroOff = MakeSettingsOption(settingsCardRect, GameStrings.OptOff, 118f, rowY, 78f, out imgIntroOff, out lblIntroOff);
            rowY -= rowStep;

#if DEVELOPMENT_BUILD || UNITY_EDITOR
            settingsRowLabels[5] = MakeSettingsRowLabel(settingsCardRect, GameStrings.SettingsRowWidth, rowY);
            btnWidth3 = MakeSettingsOption(settingsCardRect, "3", 20f, rowY, 48f, out imgWidth3, out lblWidth3);
            btnWidth5 = MakeSettingsOption(settingsCardRect, "5", 76f, rowY, 48f, out imgWidth5, out lblWidth5);
            btnWidth7 = MakeSettingsOption(settingsCardRect, "7", 132f, rowY, 48f, out imgWidth7, out lblWidth7);
            rowY -= rowStep;
#endif

            settingsCloseBg = Panel(settingsCardRect, "Close settings", theme.mint);
            settingsCloseBtn = settingsCloseBg.rectTransform;
            Place(settingsCloseBtn, Vector2.one * .5f, new Vector2(0f, -modalH * .5f + 32f), new Vector2(156f, 36f), Vector2.one * .5f);
            settingsCloseLabel = Label(settingsCloseBtn, GameStrings.BtnClose, 14, theme.background, TextAnchor.MiddleCenter);
            settingsCloseLabel.fontStyle = FontStyle.Bold;
            Stretch(settingsCloseLabel.rectTransform);
            settingsOverlay.SetActive(false);

#if DEVELOPMENT_BUILD
            fpsBg = Panel(safe, "FPS counter", theme.hudTutorialBg);
            var meter = fpsBg.rectTransform;
            Place(meter, new Vector2(1, 0), new Vector2(-12, 12), new Vector2(94, 31), new Vector2(1, 0));
            fpsLabel = Label(meter, "FPS", 17, Color.white, TextAnchor.MiddleCenter);
            Stretch(fpsLabel.rectTransform);
#endif
            ApplyTheme(theme);
            Reset();
            SetScreen(GameScreen.MainMenu);
        }

        static void BuildGearIcon(RectTransform parent, Color gearColor, Color holeColor, Image[] parts, out Image innerHole)
        {
            // 4 rotated spokes (8 crisp gear teeth) + solid outer ring + dark center cutout
            for (int i = 0; i < 4; i++)
            {
                var spoke = Panel(parent, $"GearSpoke_{i}", gearColor);
                Place(spoke.rectTransform, Vector2.one * .5f, Vector2.zero, new Vector2(22f, 4.4f), Vector2.one * .5f);
                spoke.rectTransform.localRotation = Quaternion.Euler(0f, 0f, i * 45f);
                parts[i] = spoke;
            }
            var body = Panel(parent, "GearBody", gearColor);
            Place(body.rectTransform, Vector2.one * .5f, Vector2.zero, new Vector2(14.5f, 14.5f), Vector2.one * .5f);
            parts[4] = body;
            var bodyDiag = Panel(parent, "GearBodyDiag", gearColor);
            Place(bodyDiag.rectTransform, Vector2.one * .5f, Vector2.zero, new Vector2(14.5f, 14.5f), Vector2.one * .5f);
            bodyDiag.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            parts[5] = bodyDiag;

            innerHole = Panel(parent, "GearHole", holeColor);
            Place(innerHole.rectTransform, Vector2.one * .5f, Vector2.zero, new Vector2(7.5f, 7.5f), Vector2.one * .5f);
            innerHole.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
        }

        Text MakeSettingsRowLabel(RectTransform cardRoot, string text, float y, int fontSize = 12)
        {
            var lbl = Label(cardRoot, text, fontSize, theme.ivory, TextAnchor.MiddleLeft);
            lbl.fontStyle = FontStyle.Bold;
            Place(lbl.rectTransform, Vector2.one * .5f, new Vector2(-86f, y), new Vector2(142f, 32f), Vector2.one * .5f);
            return lbl;
        }

        RectTransform MakeSettingsOption(RectTransform cardRoot, string caption, float x, float y, float width,
            out Image bgImg, out Text label)
        {
            bgImg = Panel(cardRoot, $"Opt_{caption}", theme.hudButtonBg);
            var rt = bgImg.rectTransform;
            Place(rt, Vector2.one * .5f, new Vector2(x, y), new Vector2(width, 32f), Vector2.one * .5f);
            label = Label(rt, caption, 13, Color.white, TextAnchor.MiddleCenter);
            label.fontStyle = FontStyle.Bold;
            Stretch(label.rectTransform);
            return rt;
        }

        public void ApplyTheme(ThemeData newTheme)
        {
            if (!newTheme) return;
            theme = newTheme;

            Color topCol = theme.hudTopBackdrop.a > .01f ? theme.hudTopBackdrop : theme.background;
            Color panelCol = theme.hudPanelColor.a > .01f ? theme.hudPanelColor : new Color(.054f, .11f, .14f, 1f);
            Color trackCol = theme.hudTrackColor.a > .01f ? theme.hudTrackColor : new Color(.17f, .28f, .31f, 1f);
            Color btnCol = theme.hudButtonBg.a > .01f ? theme.hudButtonBg : new Color(.065f, .14f, .175f, 1f);
            Color divCol = theme.hudDividerColor.a > .01f ? theme.hudDividerColor : Color.Lerp(theme.dark, theme.lightTile, .4f);
            Color tutCol = theme.hudTutorialBg.a > .01f ? theme.hudTutorialBg : new Color(.035f, .09f, .13f, 1f);

            eyeIdleColor = theme.floatingBoard
                ? Color.Lerp(theme.hudTrackColor, theme.amber, .38f)
                : Color.Lerp(theme.dark, theme.lightTile, .35f);
            eyeBrightColor = Color.Lerp(theme.amber, theme.ivory, .42f);
            eyeMimicAccent = Color.Lerp(theme.danger, theme.amber, .45f);

            topBackdropImg.color = topCol;
            eyeDivider.color = divCol;
            headerImg.color = panelCol;
            energyLabel.color = theme.mint;
            trackImg.color = trackCol;
            fillImg.color = theme.mint;
            scoreLabel.color = theme.ivory;
            streak.color = displayedCourage ? theme.amber : theme.ivory;
            eyeFrameImg.color = Color.Lerp(panelCol, topCol, .35f);
            eyeRecess.color = Color.Lerp(theme.background, Color.black, .38f);
            settingsBtnBg.color = btnCol;
            for (int i = 0; i < gearIconParts.Length; i++)
                if (gearIconParts[i]) gearIconParts[i].color = theme.mint;
            if (gearInnerHole) gearInnerHole.color = btnCol;

            tutorialBg.color = tutCol;
            cardBg.color = new Color(panelCol.r, panelCol.g, panelCol.b, .96f);
            titleLabel.color = theme.mint;
            total.color = theme.ivory;
            guessedHeading.color = theme.mint;
            bluffsHeading.color = theme.mint;
            style.color = theme.ivory;
            cardDivider.color = trackCol;
            exportBg.color = theme.mint;
            exportLabel.color = theme.background;
            exportStatus.color = theme.ivory;
            if (endlessMenuBg) endlessMenuBg.color = btnCol;
            if (endlessMenuLabel) endlessMenuLabel.color = theme.ivory;

            settingsCardBg.color = new Color(panelCol.r, panelCol.g, panelCol.b, .95f);
            settingsTitle.color = theme.mint;
            settingsDivider.color = divCol;
            settingsCloseBg.color = theme.mint;
            settingsCloseLabel.color = theme.background;
            for (int i = 0; i < settingsRowLabels.Length; i++)
                if (settingsRowLabels[i]) settingsRowLabels[i].color = theme.ivory;

            menus?.ApplyTheme(theme);

#if DEVELOPMENT_BUILD
            if (fpsBg) fpsBg.color = new Color(tutCol.r, tutCol.g, tutCol.b, .88f);
#endif
            RefreshSettingsVisuals();
        }

        public void SetScreen(GameScreen screen)
        {
            currentScreen = screen;
            bool showPlayHud = screen == GameScreen.Playing || screen == GameScreen.Paused
                || screen == GameScreen.LevelComplete || screen == GameScreen.LevelFailed
                || screen == GameScreen.EndlessSummary;
            if (topBackdrop) topBackdrop.gameObject.SetActive(showPlayHud);
            if (gameplayHudGroup) gameplayHudGroup.SetActive(showPlayHud);
            if (card) card.SetActive(screen == GameScreen.EndlessSummary);
            if (!showPlayHud)
            {
                ShowTutorial(false);
                if (result) result.enabled = false;
                if (flash) flash.enabled = false;
            }
            menus?.SetScreen(screen);
        }

        public void SyncMainMenu(PlayerProgress progress, int totalLevels) => menus?.SyncMainMenu(progress, totalLevels);
        public void SetHeroName(string heroName) => menus?.SetHeroName(heroName);
        public void SyncLevelMap(IReadOnlyList<LevelDefinition> chapter, PlayerProgress progress, int selectedIdx, int frontierIdx) =>
            menus?.SyncLevelMap(chapter, progress, selectedIdx, frontierIdx);
        public void SyncPause(LevelDefinition activeLevel, bool storyRun = false) => menus?.SyncPause(activeLevel, storyRun);
        public void ShowLevelComplete(LevelDefinition level, int levelIndex, LevelResult res, bool isNewRecord, bool hasNextLevel)
        {
            OpenSettings(false);
            feedbackTime = 0;
            result.enabled = flash.enabled = false;
            currentScreen = GameScreen.LevelComplete;
            menus?.ShowLevelComplete(level, levelIndex, res, isNewRecord, hasNextLevel);
        }

        public void ShowLevelCompletePreview(LevelDefinition level, int levelIndex, int stars, int score, int bluffs,
            int guessedPercent, bool isNewRecord, bool hasNextLevel)
        {
            OpenSettings(false);
            feedbackTime = 0;
            result.enabled = flash.enabled = false;
            SetScreen(GameScreen.LevelComplete);
            menus?.ShowLevelCompleteValues(level, levelIndex, stars, score, bluffs, guessedPercent, isNewRecord, hasNextLevel);
        }

        public void ShowLevelFailed(LevelDefinition level, int levelIndex, LevelResult res, RunSummary run)
        {
            OpenSettings(false);
            feedbackTime = 0;
            result.enabled = flash.enabled = false;
            currentScreen = GameScreen.LevelFailed;
            menus?.ShowLevelFailed(level, levelIndex, res, run);
        }

        public void ShowLevelFailedPreview(LevelDefinition level, int levelIndex, GameOverReason reason,
            LevelGoalType goalType, int goalProgress, int goalTarget, int score, int guessedPercent, int bluffs, string styleTitle)
        {
            OpenSettings(false);
            feedbackTime = 0;
            result.enabled = flash.enabled = false;
            SetScreen(GameScreen.LevelFailed);
            menus?.ShowLevelFailedValues(level, levelIndex, reason, goalType, goalProgress, goalTarget, score, guessedPercent, bluffs, styleTitle);
        }

        public void UpdateLevelMapBadges(LevelMapView mapView, Camera cam) => menus?.UpdateLevelMapBadges(mapView, cam);
        public MenuAction HandleMenuTap(Vector2 screenPos) => menus != null ? menus.HandleTap(screenPos) : MenuAction.None;
        public bool IsPointOnMapChrome(Vector2 screenPos) => menus != null && menus.IsPointOnMapChrome(screenPos);
        public bool TryPickMapBadge(Vector2 screenPos, out int levelIndex)
        {
            if (menus != null) return menus.TryPickMapBadge(screenPos, out levelIndex);
            levelIndex = -1;
            return false;
        }
        public bool IsEndlessMenuTap(Vector2 position) =>
            endlessMenuButton && endlessMenuButton.gameObject.activeInHierarchy &&
            RectTransformUtility.RectangleContainsScreenPoint(endlessMenuButton, position);

        public void OpenSettings(bool open)
        {
            if (!settingsOverlay) return;
            settingsOverlay.SetActive(open);
            if (open) RefreshSettingsVisuals();
        }

        public void SyncSettingsState(bool isDream, int presetIdx, string bgName, bool fastMode, bool showIntro, int boardWidth)
        {
            stIsDream = isDream;
            stPresetIdx = presetIdx;
            stBgName = string.IsNullOrEmpty(bgName) ? "—" : bgName;
            stFastMode = fastMode;
            stShowIntro = showIntro;
            stBoardWidth = boardWidth;
            RefreshSettingsVisuals();
        }

        void RefreshSettingsVisuals()
        {
            if (!settingsOverlay) return;
            StyleToggle(imgThemeDream, lblThemeDream, active: stIsDream, enabled: true);
            StyleToggle(imgThemeDungeon, lblThemeDungeon, active: !stIsDream, enabled: true);

            StyleToggle(imgPresetJelly, lblPresetJelly, active: stIsDream && stPresetIdx == 0, enabled: stIsDream);
            StyleToggle(imgPresetHoney, lblPresetHoney, active: stIsDream && stPresetIdx != 0, enabled: stIsDream);

            if (lblBackground) lblBackground.text = stIsDream ? stBgName : GameStrings.OptBgDungeon;
            StyleToggle(imgBackground, lblBackground, active: stIsDream, enabled: stIsDream);

            StyleToggle(imgFxHigh, lblFxHigh, active: !stFastMode, enabled: true);
            StyleToggle(imgFxFast, lblFxFast, active: stFastMode, enabled: true);

            StyleToggle(imgIntroOn, lblIntroOn, active: stShowIntro, enabled: true);
            StyleToggle(imgIntroOff, lblIntroOff, active: !stShowIntro, enabled: true);

#if DEVELOPMENT_BUILD || UNITY_EDITOR
            StyleToggle(imgWidth3, lblWidth3, active: stBoardWidth == 3, enabled: true);
            StyleToggle(imgWidth5, lblWidth5, active: stBoardWidth == 5, enabled: true);
            StyleToggle(imgWidth7, lblWidth7, active: stBoardWidth == 7, enabled: true);
#endif
        }

        void StyleToggle(Image bg, Text lbl, bool active, bool enabled)
        {
            if (!bg || !lbl) return;
            Color inactiveBg = theme.hudButtonBg.a > .01f ? theme.hudButtonBg : new Color(.08f, .16f, .36f, .92f);
            Color activeBg = theme.mint;
            if (!enabled)
            {
                bg.color = new Color(inactiveBg.r, inactiveBg.g, inactiveBg.b, .38f);
                lbl.color = new Color(theme.ivory.r, theme.ivory.g, theme.ivory.b, .42f);
            }
            else if (active)
            {
                bg.color = activeBg;
                lbl.color = theme.background;
            }
            else
            {
                bg.color = inactiveBg;
                lbl.color = theme.ivory;
            }
        }

        public bool IsSettingsButtonTap(Vector2 position) =>
            settingsButton.gameObject.activeInHierarchy &&
            RectTransformUtility.RectangleContainsScreenPoint(settingsButton, position);

        public SettingsAction HandleSettingsTap(Vector2 position)
        {
            if (!IsSettingsOpen) return SettingsAction.None;
            if (Hit(settingsCloseBtn, position)) return SettingsAction.Close;
            if (Hit(btnThemeDream, position)) return SettingsAction.ThemeDream;
            if (Hit(btnThemeDungeon, position)) return SettingsAction.ThemeDungeon;
            if (Hit(btnPresetJelly, position)) return SettingsAction.PresetJelly;
            if (Hit(btnPresetHoney, position)) return SettingsAction.PresetHoney;
            if (Hit(btnBackground, position)) return SettingsAction.BackgroundNext;
            if (Hit(btnFxHigh, position)) return SettingsAction.QualityHigh;
            if (Hit(btnFxFast, position)) return SettingsAction.QualityFast;
            if (Hit(btnIntroOn, position)) return SettingsAction.IntroOn;
            if (Hit(btnIntroOff, position)) return SettingsAction.IntroOff;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            if (Hit(btnWidth3, position)) return SettingsAction.Width3;
            if (Hit(btnWidth5, position)) return SettingsAction.Width5;
            if (Hit(btnWidth7, position)) return SettingsAction.Width7;
#endif
            // Tapping outside the Settings card closes Settings cleanly
            if (!Hit(settingsCardRect, position)) return SettingsAction.Close;
            return SettingsAction.None;
        }

        static bool Hit(RectTransform rt, Vector2 screenPos) =>
            rt && rt.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(rt, screenPos);

#if DEVELOPMENT_BUILD
        public void SampleFps(float dt, string phase)
        {
            if (phase != fpsPhase)
            {
                fpsPhase = phase;
                fpsSeconds = 0;
                fpsFrames = 0;
            }
            fpsSeconds += dt;
            fpsFrames++;
            if (fpsSeconds < 1) return;

            var culture = System.Globalization.CultureInfo.InvariantCulture;
            string fps = (fpsFrames / fpsSeconds).ToString("0.0", culture);
            fpsLabel.text = $"FPS {fps}";
            Debug.Log($"RideFPS phase={phase} frames={fpsFrames} seconds={fpsSeconds.ToString("0.000", culture)} fps={fps}");
            fpsSeconds = 0;
            fpsFrames = 0;
        }

        public Vector2 SettingsButtonScreenCenter()
        {
            Vector3 world = settingsButton.TransformPoint(settingsButton.rect.center);
            return new Vector2(world.x, Screen.height - world.y);
        }
#endif

        Text Metric(string label, float x, out Text heading)
        {
            heading = Label(card.transform, label, 12, theme.mint, TextAnchor.MiddleCenter);
            Place(heading.rectTransform, Vector2.one * .5f, new Vector2(x, 36), new Vector2(132, 20), Vector2.one * .5f);
            var value = Label(card.transform, "", 24, Color.white, TextAnchor.MiddleCenter);
            Place(value.rectTransform, Vector2.one * .5f, new Vector2(x, 9), new Vector2(132, 30), Vector2.one * .5f);
            return value;
        }

        static RectTransform Rect(string name, Transform parent)
        {
            var t = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            t.SetParent(parent, false);
            return t;
        }

        static Image Panel(Transform parent, string name, Color color)
        {
            var image = Rect(name, parent).gameObject.AddComponent<Image>();
            image.raycastTarget = false;
            image.color = color;
            return image;
        }

        Text Label(Transform parent, string value, int size, Color color, TextAnchor align)
        {
            var text = Rect("Label", parent).gameObject.AddComponent<Text>();
            text.font = font;
            text.text = value;
            text.fontSize = size;
            text.color = color;
            text.alignment = align;
            text.raycastTarget = false;
            return text;
        }

        static void Stretch(RectTransform t)
        {
            t.anchorMin = t.offsetMin = t.offsetMax = Vector2.zero;
            t.anchorMax = Vector2.one;
            t.offsetMax = Vector2.zero;
        }

        static void Place(RectTransform t, Vector2 anchor, Vector2 pos, Vector2 size, Vector2 pivot)
        {
            t.anchorMin = t.anchorMax = anchor;
            t.pivot = pivot;
            t.sizeDelta = size;
            t.anchoredPosition = pos;
        }

        static void AddShadow(Text text)
        {
            var shadow = text.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0, 0, 0, .8f);
            shadow.effectDistance = new Vector2(1, -1);
        }

        public void EnemyEvent(string text)
        {
            enemyEvent = text;
            enemyEventTime = 1.2f;
        }

        public void EnemyStatus(string text) => enemyStatus = text;

        static void Center(RectTransform t, float y, float height) =>
            Place(t, Vector2.one * .5f, new Vector2(0, y), new Vector2(280, height), Vector2.one * .5f);

        void Layout()
        {
            var size = new Vector2Int(Screen.width, Screen.height);
            var area = Screen.safeArea;
            if (cachedSafe == area && screenSize == size) return;
            screenSize = size;
            cachedSafe = area;
            safe.anchorMin = new Vector2(area.xMin / size.x, area.yMin / size.y);
            safe.anchorMax = new Vector2(area.xMax / size.x, area.yMax / size.y);
            safe.offsetMin = safe.offsetMax = Vector2.zero;

            float boardTop = BoardTopViewportY;
            topBackdrop.anchorMin = new Vector2(0, boardTop);
            topBackdrop.anchorMax = Vector2.one;
            topBackdrop.offsetMin = topBackdrop.offsetMax = Vector2.zero;
        }

        public float BoardTopViewportY => Mathf.Clamp(
            (Screen.safeArea.yMax - TopZoneHeight * Mathf.Min(Screen.width / ReferenceWidth, Screen.height / ReferenceHeight)) / Mathf.Max(1, Screen.height),
            .68f, .86f);

        public void SetMimicEye(int confidencePercent, bool mimicPhase, Color backdropColor)
        {
            if (confidencePercent != displayedEye)
            {
                displayedEye = confidencePercent;
                eyeLabel.text = confidencePercent > 0 ? string.Format(GameStrings.HudEyeFormat, confidencePercent) : "";
            }
            float topAlpha = theme.hudTopBackdrop.a > .01f ? theme.hudTopBackdrop.a : 1f;
            topBackdropImg.color = new Color(backdropColor.r, backdropColor.g, backdropColor.b, topAlpha);
            float intensity = confidencePercent > 0
                ? Mathf.Lerp(.35f, 1f, Mathf.InverseLerp(50, 100, confidencePercent))
                : (mimicPhase ? .22f : 0f);
            Color glowTarget = confidencePercent >= 70 ? eyeMimicAccent : eyeBrightColor;
            Color segColor = Color.Lerp(eyeIdleColor, glowTarget, intensity);
            for (int i = 0; i < eyeSegments.Length; i++)
                eyeSegments[i].color = segColor;
            Color calmDiv = theme.hudDividerColor.a > .01f ? theme.hudDividerColor : Color.Lerp(theme.dark, theme.lightTile, .4f);
            eyeDivider.color = mimicPhase ? Color.Lerp(calmDiv, theme.danger, .48f) : calmDiv;
        }

        public void Reset()
        {
            card.SetActive(false);
            ShowTutorial(true);
            exportStatus.text = "";
            result.enabled = flash.enabled = false;
            feedbackTime = 0;
            courageFlashRemaining = 0;
            burstTime = 1;
            displayedGoalTarget = -1;
            displayedGoalProgress = -1;
            displayedEnergyEnabled = true;
            displayedEnergy = -1;
            enemyEvent = enemyStatus = enemyLabel.text = "";
            enemyEventTime = 0;
            foreach (var spark in sparks) spark.gameObject.SetActive(false);
            SetMimicEye(0, false, theme.hudTopBackdrop.a > .01f ? theme.hudTopBackdrop : theme.background);
        }

        public void ShowTutorial(bool visible) => tutorial.gameObject.SetActive(visible);

        public void PlaceTutorial(float viewportY) =>
            tutorial.anchorMin = tutorial.anchorMax = new Vector2(.5f, viewportY);

        public void Status(int score, float energy, int fooledStreak, bool courage, bool energyEnabled = true,
            LevelGoalType goalType = LevelGoalType.ReachRow, int goalProgress = 0, int goalTarget = 0)
        {
            if (score != displayedScore)
            {
                displayedScore = score;
                counter.text = score.ToString();
            }

            // On levels without energy (e.g. Chapter 1 Levels 1-3 CollectMarks), turn the top-left bar into a live Goal bar!
            bool goalBarMode = !energyEnabled && goalTarget > 0;
            if (goalTarget > 0)
            {
                int clamped = Mathf.Clamp(goalProgress, 0, goalTarget);
                bool dirty = goalTarget != displayedGoalTarget || clamped != displayedGoalProgress
                    || goalType != displayedGoalType || courage != displayedCourage
                    || energyEnabled != displayedEnergyEnabled;
                if (dirty)
                {
                    displayedGoalTarget = goalTarget;
                    displayedGoalProgress = clamped;
                    displayedGoalType = goalType;
                    displayedCourage = courage;
                    displayedEnergyEnabled = energyEnabled;

                    if (goalBarMode)
                    {
                        energyLabel.text = GameStrings.FormatHudGoalTitle(goalType, goalTarget);
                        energyLabel.color = theme.amber;
                        fillImg.color = theme.amber;
                        streak.text = string.Format(GameStrings.HudGoalMarksProgressFormat, clamped, goalTarget);
                        streak.color = theme.ivory;
                    }
                    else
                    {
                        energyLabel.text = GameStrings.HudEnergy;
                        energyLabel.color = theme.mint;
                        fillImg.color = theme.mint;
                        streak.text = courage
                            ? string.Format(GameStrings.HudCourageFormat, fooledStreak)
                            : GameStrings.FormatHudGoalInline(goalType, clamped, goalTarget);
                        streak.color = courage ? theme.amber : theme.ivory;
                    }
                }
            }
            else if (fooledStreak != displayedStreak || courage != displayedCourage || displayedGoalTarget > 0 || !displayedEnergyEnabled)
            {
                displayedGoalTarget = 0;
                displayedGoalProgress = 0;
                displayedEnergyEnabled = true;
                displayedStreak = fooledStreak;
                displayedCourage = courage;
                energyLabel.text = GameStrings.HudEnergy;
                energyLabel.color = theme.mint;
                fillImg.color = theme.mint;
                streak.text = courage
                    ? string.Format(GameStrings.HudCourageFormat, fooledStreak)
                    : string.Format(GameStrings.HudStreakFormat, fooledStreak, courageThreshold);
                streak.color = courage ? theme.amber : theme.ivory;
            }

            float barValue = goalBarMode ? Mathf.Clamp01(goalProgress / (float)Mathf.Max(1, goalTarget)) : energy;
            float level = Mathf.Round(Mathf.Clamp01(barValue) * 180f) / 180f;
            if (level == displayedEnergy) return;
            displayedEnergy = level;
            fill.anchorMax = new Vector2(level, 1);
        }

        public void TriggerCourageFlash(float duration, float alpha)
        {
            courageFlashDuration = Mathf.Max(.05f, duration);
            courageFlashRemaining = courageFlashDuration;
            courageFlashAlpha = Mathf.Clamp01(alpha);
        }

        public void Feedback(MoveResult move, Vector2 screen)
        {
            if (move.Hit && !move.Predicted)
            {
                Color sparkPrimary = move.IsBluff ? theme.bluffGlow : move.Fooled ? theme.amber : theme.mint;
                Color sparkSecondary = move.Fooled ? theme.ivory : theme.amber;
                int count = move.Fooled ? sparks.Length : 5;
                LaunchSparks(screen, sparkPrimary, sparkSecondary, count);
            }

            if (!move.Predicted && !move.Fooled) return;
            result.text = move.IsBluff ? GameStrings.FeedbackBluff : move.Predicted ? GameStrings.FeedbackPredicted : GameStrings.FeedbackFooled;
            result.color = move.IsBluff ? theme.bluffGlow : move.Predicted ? theme.danger : theme.amber;
            result.enabled = true;
            feedbackTime = FeedbackSeconds;
            doubleFlash = move.IsBluff;
            flashStrength = move.Predicted ? .32f : move.IsBluff ? .24f : .14f;
        }

        void LaunchSparks(Vector2 screen, Color primary, Color secondary, int count)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screen, null, out burstOrigin);
            burstTime = 0;
            activeSparkCount = Mathf.Clamp(count, 1, sparks.Length);
            for (int i = 0; i < sparks.Length; i++)
            {
                bool active = i < activeSparkCount;
                sparks[i].gameObject.SetActive(active);
                if (active)
                    sparks[i].GetComponent<Image>().color = i % 2 == 0 ? primary : secondary;
            }
        }

        public void End(RunSummary run)
        {
            OpenSettings(false);
            feedbackTime = 0;
            result.enabled = flash.enabled = false;
            total.text = string.Format(GameStrings.TotalScoreFormat, run.Score);
            guessed.text = run.ReadCount + run.FooledCount == 0 ? GameStrings.MetricDash : $"{run.GuessedPercent}%";
            bluffs.text = run.BluffCount.ToString();
            style.text = string.Format(GameStrings.StyleFormat, run.StyleTitle);
            SetScreen(GameScreen.EndlessSummary);
        }

        public bool IsExportTap(Vector2 position) =>
            exportButton.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(exportButton, position);

        public void ShowStatsSaveError() => exportStatus.text = GameStrings.StatsSaveError;

        public void ShowExportResult(bool exported)
        {
            if (!exported)
            {
                exportStatus.text = GameStrings.StatsExportError;
                return;
            }
#if UNITY_ANDROID && !UNITY_EDITOR
            exportStatus.text = "";
#else
            exportStatus.text = GameStrings.StatsJsonCopied;
#endif
        }

        public void Animate(float dt)
        {
            Layout();
            menus?.Animate(dt);
            enemyEventTime = Mathf.Max(0, enemyEventTime - dt);
            string enemyText = enemyEventTime > 0 ? enemyEvent : enemyStatus;
            if (enemyLabel.text != enemyText) enemyLabel.text = enemyText;
            float flashAlpha = 0f;
            Color flashColor = result.color;
            if (feedbackTime > 0)
            {
                feedbackTime = Mathf.Max(0, feedbackTime - dt);
                float age = FeedbackSeconds - feedbackTime;
                float pulse = Mathf.Clamp01(1 - age / (doubleFlash ? .13f : .21f));
                if (doubleFlash)
                    pulse = Mathf.Max(pulse, .65f * Mathf.Clamp01(1 - Mathf.Abs(age - .19f) / .065f));
                flashAlpha = pulse * flashStrength;
                result.enabled = feedbackTime > 0;
            }
            if (courageFlashRemaining > 0)
            {
                courageFlashRemaining = Mathf.Max(0, courageFlashRemaining - dt);
                float ct = courageFlashRemaining / Mathf.Max(.01f, courageFlashDuration);
                float ca = ct * ct * courageFlashAlpha;
                if (ca > flashAlpha)
                {
                    flashAlpha = ca;
                    flashColor = Color.Lerp(theme.amber, theme.mint, .45f);
                }
            }
            flash.enabled = flashAlpha > .005f;
            if (flash.enabled)
            {
                flashColor.a = flashAlpha;
                flash.color = flashColor;
            }
            if (burstTime >= 1) return;
            burstTime = Mathf.Min(1, burstTime + dt / .48f);
            Vector2 end = canvasRect.InverseTransformPoint(track.TransformPoint(
                new Vector3(track.rect.xMin + displayedEnergy * track.rect.width, 0)));
            for (int i = 0; i < activeSparkCount; i++)
            {
                float t = Mathf.Clamp01((burstTime - .025f * i) / .80f);
                float arc = 4 * t * (1 - t);
                float spread = (i - (activeSparkCount - 1) * .5f) * 16f;
                sparks[i].anchoredPosition = Vector2.Lerp(burstOrigin, end, t) + new Vector2(spread, 56f) * arc;
                sparks[i].gameObject.SetActive(t < 1);
            }
        }

        public void Dispose()
        {
            menus?.Dispose();
        }
    }
}
