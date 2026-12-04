using System;
using System.Collections.Generic;
using Horse.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Horse.Gameplay
{
    public enum GameScreen
    {
        MainMenu = 0,
        LevelMap,
        Playing,
        Paused,
        LevelComplete,
        LevelFailed,
        EndlessSummary,
        Campaign
    }

    internal enum MenuAction
    {
        None = 0,
        PlayCampaign,
        PlayEndless,
        OpenSettings,
        BackToMenu,
        StartSelectedLevel,
        ResumeGame,
        RetryRun,
        OpenLevelMap,
        NextLevel,
        ExportStats,
        QuitGame,
        ChooseHero
    }

    /// <summary>
    /// Procedural Parrish-styled UI overlays for 0.7.0 screens:
    /// Main Menu, Level Map HUD (header, 20 projected island badges, bottom launch card),
    /// Pause modal, Level Complete (animated 1-by-1 stars + spark burst + chime callback),
    /// and Level Failed (progress bar + brief Dossier).
    /// All strings come strictly from GameStrings.cs.
    /// </summary>
    internal sealed class MenuScreensUi : IDisposable
    {
        const int MapNodeCount = 20;
        const int StarSparkCount = 12;

        readonly RectTransform root;
        readonly Font font;
        readonly Texture2D starTex;
        readonly Sprite starSprite;
        readonly Texture2D haloTex;
        readonly Sprite haloSprite;
        ThemeData theme;

        // ---- Main Menu
        readonly GameObject mainMenuRoot;
        readonly Image menuTitleDiamond, menuDivider, menuStarIcon, menuStarsBg;
        readonly Image menuPlayBg, menuEndlessBg, menuSettingsBg, menuEndlessBorder, menuSettingsBorder, menuQuitBg, menuQuitBorder;
        readonly Text menuTitle, menuSubtitle, menuStarsText, menuEndlessRecordText;
        readonly Text menuPlayLabel, menuEndlessLabel, menuSettingsLabel, menuQuitLabel;
        readonly RectTransform menuPlayBtn, menuEndlessBtn, menuSettingsBtn, menuQuitBtn;
        readonly Image menuMapBg, menuMapBorder, menuHeroBg, menuHeroBorder;
        readonly Text menuMapLabel, menuHeroLabel;
        readonly RectTransform menuMapBtn, menuHeroBtn;

        // ---- Level Map Overlay
        readonly GameObject mapRoot;
        readonly Image mapTopBg, mapBackBg, mapStarsBg, mapStarsIcon;
        readonly Text mapChapterTitle, mapChapterSub, mapBackLabel, mapStarsText, mapHintText;
        readonly RectTransform mapBackBtn;
        readonly Image mapCardBg, mapCardDivider, mapLaunchBg;
        readonly Text mapCardTitle, mapCardSub, mapCardBest, mapLaunchLabel;
        readonly RectTransform mapCardRect, mapLaunchBtn;
        readonly Image[] mapCardStars = new Image[3];
        readonly RectTransform[] nodeBadgeRects = new RectTransform[MapNodeCount];
        readonly Image[] nodeBadgeBgs = new Image[MapNodeCount];
        readonly Image[] nodeBadgeBorders = new Image[MapNodeCount];
        readonly Text[] nodeBadgeNums = new Text[MapNodeCount];
        readonly Image[,] nodeBadgeStars = new Image[MapNodeCount, 3];
        readonly Vector2[] projectedPoints = new Vector2[MapNodeCount];
        readonly bool[] projectedVisible = new bool[MapNodeCount];

        // ---- Pause Modal (opened via in-game Gear icon)
        readonly GameObject pauseRoot;
        readonly Image pauseCardBg, pauseDivider, pauseResumeBg, pauseRetryBg, pauseMapBg, pauseMenuBg;
        readonly Text pauseTitle, pauseSub, pauseResumeLbl, pauseRetryLbl, pauseMapLbl, pauseMenuLbl;
        readonly RectTransform pauseCardRect, pauseResumeBtn, pauseRetryBtn, pauseMapBtn, pauseMenuBtn;

        // ---- Level Complete Screen ("Уровень пройден")
        readonly GameObject winRoot;
        readonly Image winCardBg, winTopBar, winDivider, winNextBg, winRetryBg, winMapBg;
        readonly Text winTitle, winLevelSub, winRecordBadge, winScoreVal, winGuessedVal, winBluffsVal;
        readonly Text winScoreHdr, winGuessedHdr, winBluffsHdr, winNextStarHint;
        readonly Text winNextLbl, winRetryLbl, winMapLbl;
        readonly RectTransform winNextBtn, winRetryBtn, winMapBtn;
        readonly RectTransform[] winStarRects = new RectTransform[3];
        readonly Image[] winStarImgs = new Image[3];
        readonly Image[] winStarHalos = new Image[3];
        readonly RectTransform[] starSparks = new RectTransform[StarSparkCount];
        readonly Image[] starSparkImgs = new Image[StarSparkCount];
        readonly Vector2[] starSparkOrigins = new Vector2[StarSparkCount];
        readonly Vector2[] starSparkDirs = new Vector2[StarSparkCount];
        readonly float[] starSparkTimes = new float[StarSparkCount];
        int winEarnedStars;
        int winRevealedStars;
        float winAnimTime;
        bool winHasNext;
        readonly float[] winStarPopTime = { -1f, -1f, -1f };
        Action<int> onStarPopped;

        // ---- Level Failed Screen ("Не вышло" + brief Dossier)
        readonly GameObject failRoot;
        readonly Image failCardBg, failTopBar, failDivider, failProgTrack, failProgFill, failRetryBg, failMapBg;
        readonly Text failTitle, failLevelSub, failReasonText, failProgText;
        readonly Text failDossierHdr, failScoreHdr, failGuessedHdr, failBluffsHdr;
        readonly Text failScoreVal, failGuessedVal, failBluffsVal, failStyleText;
        readonly Text failRetryLbl, failMapLbl;
        readonly RectTransform failRetryBtn, failMapBtn;

        GameScreen activeScreen = GameScreen.MainMenu;
        bool mapLaunchEnabled = true;

        public MenuScreensUi(RectTransform safeParent, Font uiFont, ThemeData initialTheme, Action<int> starPopCallback)
        {
            root = safeParent;
            font = uiFont;
            theme = initialTheme;
            onStarPopped = starPopCallback;

            starTex = BuildStarTexture(96);
            starSprite = Sprite.Create(starTex, new Rect(0, 0, starTex.width, starTex.height), new Vector2(.5f, .5f), 100f);
            haloTex = BuildRadialHaloTexture(64);
            haloSprite = Sprite.Create(haloTex, new Rect(0, 0, haloTex.width, haloTex.height), new Vector2(.5f, .5f), 100f);

            // =========================================================================
            // 1. MAIN MENU OVERLAY
            // =========================================================================
            var mm = Rect("MainMenuOverlay", root);
            Stretch(mm);
            mainMenuRoot = mm.gameObject;

            // Golden diamond emblem + Game Title floating in upper sky
            menuTitleDiamond = Panel(mm, "TitleCrest", theme.mint);
            Place(menuTitleDiamond.rectTransform, new Vector2(.5f, 1f), new Vector2(0f, -68f), new Vector2(22f, 22f), Vector2.one * .5f);
            menuTitleDiamond.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);

            menuTitle = Label(mm, GameStrings.GameTitle, 44, Color.white, TextAnchor.MiddleCenter);
            menuTitle.fontStyle = FontStyle.Bold;
            AddSoftShadow(menuTitle);
            Place(menuTitle.rectTransform, new Vector2(.5f, 1f), new Vector2(0f, -116f), new Vector2(320f, 56f), Vector2.one * .5f);

            menuDivider = Panel(mm, "MenuDivider", theme.hudDividerColor);
            Place(menuDivider.rectTransform, new Vector2(.5f, 1f), new Vector2(0f, -148f), new Vector2(146f, 2f), Vector2.one * .5f);

            menuSubtitle = Label(mm, GameStrings.MenuSubtitle, 14, theme.ivory, TextAnchor.MiddleCenter);
            AddSoftShadow(menuSubtitle);
            Place(menuSubtitle.rectTransform, new Vector2(.5f, 1f), new Vector2(0f, -168f), new Vector2(320f, 24f), Vector2.one * .5f);

            // Compact star progress pill beneath subtitle
            menuStarsBg = Panel(mm, "MenuStarsPill", new Color(.05f, .10f, .28f, .76f));
            Place(menuStarsBg.rectTransform, new Vector2(.5f, 1f), new Vector2(0f, -206f), new Vector2(146f, 30f), Vector2.one * .5f);
            menuStarIcon = MakeStarImage(menuStarsBg.rectTransform, "MenuStarIcon", new Vector2(-42f, 0f), 16f, theme.amber);
            menuStarsText = Label(menuStarsBg.rectTransform, "0 / 60", 13, theme.ivory, TextAnchor.MiddleCenter);
            menuStarsText.fontStyle = FontStyle.Bold;
            Place(menuStarsText.rectTransform, Vector2.one * .5f, new Vector2(10f, 0f), new Vector2(104f, 26f), Vector2.one * .5f);

            menuEndlessRecordText = Label(mm, "", 12, theme.ivory, TextAnchor.MiddleCenter);
            AddSoftShadow(menuEndlessRecordText);
            Place(menuEndlessRecordText.rectTransform, new Vector2(.5f, 1f), new Vector2(0f, -234f), new Vector2(240f, 20f), Vector2.one * .5f);

            // Build number, so playtesters can say which zip they are running
            var versionText = Label(mm, "v" + Application.version, 11, new Color(theme.ivory.r, theme.ivory.g, theme.ivory.b, .55f), TextAnchor.LowerRight);
            Place(versionText.rectTransform, new Vector2(1f, 0f), new Vector2(-10f, 8f), new Vector2(140f, 18f), new Vector2(1f, 0f));

            // Lower button stack: Играть (primary gold), Бесконечный режим, Настройки
            menuPlayBtn = MakeMenuButton(mm, "BtnPlay", GameStrings.BtnPlay, 184f, 266f, 52f, 18,
                out menuPlayBg, out _, out menuPlayLabel, withBorder: false);
            menuEndlessBtn = MakeMenuButton(mm, "BtnEndless", GameStrings.BtnEndless, 120f, 266f, 46f, 15,
                out menuEndlessBg, out menuEndlessBorder, out menuEndlessLabel, withBorder: true);
            menuSettingsBtn = MakeMenuButton(mm, "BtnSettings", GameStrings.BtnSettings, 62f, 266f, 42f, 14,
                out menuSettingsBg, out menuSettingsBorder, out menuSettingsLabel, withBorder: true);
            menuQuitBtn = MakeMenuButton(mm, "BtnQuit", GameStrings.BtnQuit, 20f, 266f, 32f, 13,
                out menuQuitBg, out menuQuitBorder, out menuQuitLabel, withBorder: true);
            menuQuitBtn.gameObject.SetActive(!Application.isMobilePlatform);
            menuMapBtn = MakeMenuButton(mm, "BtnLevelMap", GameStrings.BtnLevelMap, 244f, 266f, 46f, 16,
                out menuMapBg, out menuMapBorder, out menuMapLabel, withBorder: true);
            menuHeroBtn = MakeMenuButton(mm, "BtnHero", "", 294f, 266f, 36f, 14,
                out menuHeroBg, out menuHeroBorder, out menuHeroLabel, withBorder: true);

            // =========================================================================
            // 2. LEVEL MAP OVERLAY (header + 20 floating island badges + launch card)
            // =========================================================================
            var mp = Rect("LevelMapOverlay", root);
            Stretch(mp);
            mapRoot = mp.gameObject;

            // Floating projected island badges (created first so header & launch card render cleanly on top!)
            var badgesLayer = Rect("IslandBadges", mp);
            Stretch(badgesLayer);
            for (int i = 0; i < MapNodeCount; i++)
            {
                var borderImg = Panel(badgesLayer, $"NodeBorder_{i + 1}", Color.clear);
                var bRt = borderImg.rectTransform;
                Place(bRt, Vector2.zero, Vector2.zero, new Vector2(36f, 24f), Vector2.one * .5f);
                var bgImg = Panel(bRt, "Bg", Color.clear);
                bgImg.rectTransform.anchorMin = Vector2.zero;
                bgImg.rectTransform.anchorMax = Vector2.one;
                bgImg.rectTransform.offsetMin = new Vector2(1.5f, 1.5f);
                bgImg.rectTransform.offsetMax = new Vector2(-1.5f, -1.5f);

                var numLbl = Label(bRt, (i + 1).ToString(), 15, new Color(.08f, .14f, .36f, 1f), TextAnchor.MiddleCenter);
                numLbl.fontStyle = FontStyle.Bold;
                Place(numLbl.rectTransform, Vector2.one * .5f, Vector2.zero, new Vector2(36f, 24f), Vector2.one * .5f);

                for (int s = 0; s < 3; s++)
                {
                    nodeBadgeStars[i, s] = MakeStarImage(bRt, $"S{s}", Vector2.zero, 1f, Color.clear);
                    nodeBadgeStars[i, s].enabled = false;
                }

                nodeBadgeRects[i] = bRt;
                nodeBadgeBorders[i] = borderImg;
                nodeBadgeBgs[i] = bgImg;
                nodeBadgeNums[i] = numLbl;
                bRt.gameObject.SetActive(false);
            }

            // Top Map Header
            mapTopBg = Panel(mp, "MapHeader", new Color(.045f, .095f, .275f, .86f));
            Place(mapTopBg.rectTransform, new Vector2(.5f, 1f), new Vector2(0f, -34f), new Vector2(366f, 54f), Vector2.one * .5f);

            mapBackBg = Panel(mapTopBg.rectTransform, "BtnBack", theme.hudButtonBg);
            mapBackBtn = mapBackBg.rectTransform;
            Place(mapBackBtn, new Vector2(0f, .5f), new Vector2(10f, 0f), new Vector2(72f, 34f), new Vector2(0f, .5f));
            mapBackLabel = Label(mapBackBtn, GameStrings.BtnBackToMenu, 13, theme.ivory, TextAnchor.MiddleCenter);
            mapBackLabel.fontStyle = FontStyle.Bold;
            Stretch(mapBackLabel.rectTransform);

            mapChapterTitle = Label(mapTopBg.rectTransform, GameStrings.Chapter1Title, 17, theme.mint, TextAnchor.MiddleCenter);
            mapChapterTitle.fontStyle = FontStyle.Bold;
            Place(mapChapterTitle.rectTransform, Vector2.one * .5f, new Vector2(-4f, 8f), new Vector2(160f, 22f), Vector2.one * .5f);

            mapChapterSub = Label(mapTopBg.rectTransform, GameStrings.Chapter1Subtitle, 11, theme.ivory, TextAnchor.MiddleCenter);
            Place(mapChapterSub.rectTransform, Vector2.one * .5f, new Vector2(-4f, -10f), new Vector2(160f, 16f), Vector2.one * .5f);

            mapStarsBg = Panel(mapTopBg.rectTransform, "MapStarsPill", theme.hudButtonBg);
            Place(mapStarsBg.rectTransform, new Vector2(1f, .5f), new Vector2(-10f, 0f), new Vector2(82f, 34f), new Vector2(1f, .5f));
            mapStarsIcon = MakeStarImage(mapStarsBg.rectTransform, "Icon", new Vector2(-24f, 0f), 15f, theme.amber);
            mapStarsText = Label(mapStarsBg.rectTransform, "0/60", 12, theme.ivory, TextAnchor.MiddleCenter);
            mapStarsText.fontStyle = FontStyle.Bold;
            Place(mapStarsText.rectTransform, Vector2.one * .5f, new Vector2(9f, 0f), new Vector2(56f, 24f), Vector2.one * .5f);

            mapHintText = Label(mp, GameStrings.MapScrollHint, 11, new Color(1f, .96f, .86f, .78f), TextAnchor.MiddleCenter);
            AddSoftShadow(mapHintText);
            Place(mapHintText.rectTransform, new Vector2(.5f, 1f), new Vector2(0f, -74f), new Vector2(340f, 18f), Vector2.one * .5f);

            // Bottom Selected-Level Launch Card
            mapCardBg = Panel(mp, "MapLaunchCard", new Color(.050f, .105f, .295f, .94f));
            mapCardRect = mapCardBg.rectTransform;
            Place(mapCardRect, new Vector2(.5f, 0f), new Vector2(0f, 70f), new Vector2(366f, 112f), Vector2.one * .5f);

            mapCardDivider = Panel(mapCardRect, "CardTopLine", theme.mint);
            Place(mapCardDivider.rectTransform, new Vector2(.5f, 1f), new Vector2(0f, -1f), new Vector2(366f, 2f), new Vector2(.5f, 1f));

            mapCardTitle = Label(mapCardRect, "", 15, Color.white, TextAnchor.MiddleLeft);
            mapCardTitle.fontStyle = FontStyle.Bold;
            Place(mapCardTitle.rectTransform, new Vector2(0f, 1f), new Vector2(16f, -20f), new Vector2(334f, 22f), new Vector2(0f, .5f));

            mapCardSub = Label(mapCardRect, "", 12, theme.mint, TextAnchor.MiddleLeft);
            Place(mapCardSub.rectTransform, new Vector2(0f, 1f), new Vector2(16f, -44f), new Vector2(218f, 20f), new Vector2(0f, .5f));

            mapCardBest = Label(mapCardRect, "", 12, theme.ivory, TextAnchor.MiddleLeft);
            Place(mapCardBest.rectTransform, new Vector2(0f, 1f), new Vector2(16f, -66f), new Vector2(218f, 20f), new Vector2(0f, .5f));

            for (int s = 0; s < 3; s++)
                mapCardStars[s] = MakeStarImage(mapCardRect, $"CardStar_{s}", new Vector2(-152f + s * 22f, -38f), 17f, theme.amber);

            mapLaunchBg = Panel(mapCardRect, "BtnLaunchLevel", theme.mint);
            mapLaunchBtn = mapLaunchBg.rectTransform;
            Place(mapLaunchBtn, new Vector2(1f, .5f), new Vector2(-14f, -12f), new Vector2(106f, 44f), new Vector2(1f, .5f));
            mapLaunchLabel = Label(mapLaunchBtn, GameStrings.BtnStartLevel, 16, theme.background, TextAnchor.MiddleCenter);
            mapLaunchLabel.fontStyle = FontStyle.Bold;
            Stretch(mapLaunchLabel.rectTransform);

            // =========================================================================
            // 3. IN-GAME PAUSE MODAL (Gear icon in gameplay)
            // =========================================================================
            var pauseDim = Panel(root, "PauseOverlay", new Color(.02f, .04f, .12f, .64f));
            Stretch(pauseDim.rectTransform);
            pauseRoot = pauseDim.gameObject;

            pauseCardBg = Panel(pauseRoot.transform, "PauseCard", new Color(.055f, .115f, .315f, .96f));
            pauseCardRect = pauseCardBg.rectTransform;
            Place(pauseCardRect, Vector2.one * .5f, Vector2.zero, new Vector2(304f, 304f), Vector2.one * .5f);

            pauseTitle = Label(pauseCardRect, GameStrings.PauseTitle, 20, theme.mint, TextAnchor.MiddleCenter);
            pauseTitle.fontStyle = FontStyle.Bold;
            Place(pauseTitle.rectTransform, Vector2.one * .5f, new Vector2(0f, 118f), new Vector2(260f, 28f), Vector2.one * .5f);

            pauseSub = Label(pauseCardRect, "", 13, theme.ivory, TextAnchor.MiddleCenter);
            Place(pauseSub.rectTransform, Vector2.one * .5f, new Vector2(0f, 92f), new Vector2(260f, 22f), Vector2.one * .5f);

            pauseDivider = Panel(pauseCardRect, "PauseDiv", theme.hudDividerColor);
            Place(pauseDivider.rectTransform, Vector2.one * .5f, new Vector2(0f, 74f), new Vector2(256f, 1.5f), Vector2.one * .5f);

            pauseResumeBtn = MakeModalButton(pauseCardRect, "PauseResume", GameStrings.BtnResume, 0f, 32f, 232f, 44f, 16, out pauseResumeBg, out pauseResumeLbl);
            pauseRetryBtn = MakeModalButton(pauseCardRect, "PauseRetry", GameStrings.BtnRetry, 0f, -22f, 232f, 40f, 14, out pauseRetryBg, out pauseRetryLbl);
            pauseMapBtn = MakeModalButton(pauseCardRect, "PauseMap", GameStrings.BtnMap, 0f, -72f, 232f, 40f, 14, out pauseMapBg, out pauseMapLbl);
            pauseMenuBtn = MakeModalButton(pauseCardRect, "PauseMenu", GameStrings.BtnMainMenu, 0f, -120f, 232f, 36f, 13, out pauseMenuBg, out pauseMenuLbl);

            // =========================================================================
            // 4. LEVEL COMPLETE SCREEN ("УРОВЕНЬ ПРОЙДЕН" + 3 animated stars!)
            // =========================================================================
            var winDim = Panel(root, "LevelCompleteOverlay", new Color(.02f, .05f, .14f, .62f));
            Stretch(winDim.rectTransform);
            winRoot = winDim.gameObject;

            winCardBg = Panel(winRoot.transform, "WinCard", new Color(.055f, .115f, .315f, .96f));
            var winCard = winCardBg.rectTransform;
            Place(winCard, Vector2.one * .5f, new Vector2(0f, -6f), new Vector2(332f, 404f), Vector2.one * .5f);

            winTopBar = Panel(winCard, "WinTopAccent", theme.amber);
            Place(winTopBar.rectTransform, new Vector2(.5f, 1f), new Vector2(0f, -2f), new Vector2(332f, 4f), new Vector2(.5f, 1f));

            winTitle = Label(winCard, GameStrings.LevelCompleteTitle, 21, theme.mint, TextAnchor.MiddleCenter);
            winTitle.fontStyle = FontStyle.Bold;
            Place(winTitle.rectTransform, Vector2.one * .5f, new Vector2(0f, 166f), new Vector2(300f, 30f), Vector2.one * .5f);

            winLevelSub = Label(winCard, "", 13, theme.ivory, TextAnchor.MiddleCenter);
            Place(winLevelSub.rectTransform, Vector2.one * .5f, new Vector2(0f, 140f), new Vector2(300f, 22f), Vector2.one * .5f);

            // 3 large celebratory stars arranged in a crown arc
            for (int s = 0; s < 3; s++)
            {
                float sx = (s - 1) * 78f;
                float sy = 76f + (s == 1 ? 14f : 0f);
                float sz = s == 1 ? 66f : 56f;

                var halo = Panel(winCard, $"StarHalo_{s}", new Color(1f, .82f, .32f, 0f));
                halo.sprite = haloSprite;
                Place(halo.rectTransform, Vector2.one * .5f, new Vector2(sx, sy), new Vector2(sz * 1.65f, sz * 1.65f), Vector2.one * .5f);
                winStarHalos[s] = halo;

                var img = MakeStarImage(winCard, $"WinStar_{s}", new Vector2(sx, sy), sz, theme.hudTrackColor);
                winStarImgs[s] = img;
                winStarRects[s] = img.rectTransform;
            }

            // Pooled UI sparks bursting radially when each star lands!
            for (int i = 0; i < StarSparkCount; i++)
            {
                var sp = Panel(winCard, $"StarSpark_{i}", theme.amber);
                Place(sp.rectTransform, Vector2.one * .5f, Vector2.zero, new Vector2(7f, 7f), Vector2.one * .5f);
                sp.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
                sp.gameObject.SetActive(false);
                starSparks[i] = sp.rectTransform;
                starSparkImgs[i] = sp;
                starSparkTimes[i] = 1f;
            }

            winRecordBadge = Label(winCard, GameStrings.NewRecordBadge, 12, theme.amber, TextAnchor.MiddleCenter);
            winRecordBadge.fontStyle = FontStyle.Bold;
            Place(winRecordBadge.rectTransform, Vector2.one * .5f, new Vector2(0f, 22f), new Vector2(240f, 20f), Vector2.one * .5f);

            winDivider = Panel(winCard, "WinDiv", theme.hudDividerColor);
            Place(winDivider.rectTransform, Vector2.one * .5f, new Vector2(0f, 6f), new Vector2(288f, 1.5f), Vector2.one * .5f);

            winScoreVal = MakeMetricColumn(winCard, GameStrings.MetricScore, -94f, -26f, out winScoreHdr);
            winGuessedVal = MakeMetricColumn(winCard, GameStrings.MetricGuessed, 0f, -26f, out winGuessedHdr);
            winBluffsVal = MakeMetricColumn(winCard, GameStrings.MetricBluffs, 94f, -26f, out winBluffsHdr);

            winNextStarHint = Label(winCard, "", 12, theme.ivory, TextAnchor.MiddleCenter);
            Place(winNextStarHint.rectTransform, Vector2.one * .5f, new Vector2(0f, -72f), new Vector2(296f, 22f), Vector2.one * .5f);

            winNextBtn = MakeModalButton(winCard, "WinNext", GameStrings.BtnNext, 0f, -114f, 266f, 46f, 17, out winNextBg, out winNextLbl);
            winRetryBtn = MakeModalButton(winCard, "WinRetry", GameStrings.BtnRetry, -68f, -166f, 128f, 40f, 14, out winRetryBg, out winRetryLbl);
            winMapBtn = MakeModalButton(winCard, "WinMap", GameStrings.BtnMap, 68f, -166f, 128f, 40f, 14, out winMapBg, out winMapLbl);

            // =========================================================================
            // 5. LEVEL FAILED SCREEN ("НЕ ВЫШЛО" + brief Dossier)
            // =========================================================================
            var failDim = Panel(root, "LevelFailedOverlay", new Color(.03f, .04f, .12f, .68f));
            Stretch(failDim.rectTransform);
            failRoot = failDim.gameObject;

            failCardBg = Panel(failRoot.transform, "FailCard", new Color(.055f, .105f, .285f, .96f));
            var failCard = failCardBg.rectTransform;
            Place(failCard, Vector2.one * .5f, new Vector2(0f, -6f), new Vector2(332f, 384f), Vector2.one * .5f);

            failTopBar = Panel(failCard, "FailTopAccent", theme.danger);
            Place(failTopBar.rectTransform, new Vector2(.5f, 1f), new Vector2(0f, -2f), new Vector2(332f, 4f), new Vector2(.5f, 1f));

            failTitle = Label(failCard, GameStrings.LevelFailedTitle, 22, theme.danger, TextAnchor.MiddleCenter);
            failTitle.fontStyle = FontStyle.Bold;
            Place(failTitle.rectTransform, Vector2.one * .5f, new Vector2(0f, 156f), new Vector2(300f, 30f), Vector2.one * .5f);

            failLevelSub = Label(failCard, "", 13, theme.ivory, TextAnchor.MiddleCenter);
            Place(failLevelSub.rectTransform, Vector2.one * .5f, new Vector2(0f, 130f), new Vector2(300f, 22f), Vector2.one * .5f);

            failReasonText = Label(failCard, "", 13, theme.amber, TextAnchor.MiddleCenter);
            Place(failReasonText.rectTransform, Vector2.one * .5f, new Vector2(0f, 106f), new Vector2(300f, 20f), Vector2.one * .5f);

            failProgText = Label(failCard, "", 12, theme.ivory, TextAnchor.MiddleCenter);
            Place(failProgText.rectTransform, Vector2.one * .5f, new Vector2(0f, 80f), new Vector2(280f, 18f), Vector2.one * .5f);

            failProgTrack = Panel(failCard, "FailProgTrack", theme.hudTrackColor);
            Place(failProgTrack.rectTransform, Vector2.one * .5f, new Vector2(0f, 62f), new Vector2(268f, 9f), Vector2.one * .5f);
            failProgFill = Panel(failProgTrack.rectTransform, "FailProgFill", theme.amber);
            Stretch(failProgFill.rectTransform);

            failDivider = Panel(failCard, "FailDiv", theme.hudDividerColor);
            Place(failDivider.rectTransform, Vector2.one * .5f, new Vector2(0f, 40f), new Vector2(288f, 1.5f), Vector2.one * .5f);

            failDossierHdr = Label(failCard, GameStrings.DossierTitle, 13, theme.mint, TextAnchor.MiddleCenter);
            failDossierHdr.fontStyle = FontStyle.Bold;
            Place(failDossierHdr.rectTransform, Vector2.one * .5f, new Vector2(0f, 20f), new Vector2(200f, 20f), Vector2.one * .5f);

            failScoreVal = MakeMetricColumn(failCard, GameStrings.MetricScore, -94f, -16f, out failScoreHdr);
            failGuessedVal = MakeMetricColumn(failCard, GameStrings.MetricGuessed, 0f, -16f, out failGuessedHdr);
            failBluffsVal = MakeMetricColumn(failCard, GameStrings.MetricBluffs, 94f, -16f, out failBluffsHdr);

            failStyleText = Label(failCard, "", 14, theme.ivory, TextAnchor.MiddleCenter);
            Place(failStyleText.rectTransform, Vector2.one * .5f, new Vector2(0f, -66f), new Vector2(296f, 24f), Vector2.one * .5f);

            failRetryBtn = MakeModalButton(failCard, "FailRetry", GameStrings.BtnRetry, 0f, -112f, 266f, 46f, 17, out failRetryBg, out failRetryLbl);
            failMapBtn = MakeModalButton(failCard, "FailMap", GameStrings.BtnMap, 0f, -162f, 266f, 40f, 14, out failMapBg, out failMapLbl);

            ApplyTheme(theme);
            SetScreen(GameScreen.MainMenu);
        }

        public void ApplyTheme(ThemeData newTheme)
        {
            if (!newTheme) return;
            theme = newTheme;

            Color panelCol = theme.hudPanelColor.a > .01f ? theme.hudPanelColor : new Color(.055f, .115f, .315f, .94f);
            Color btnCol = theme.hudButtonBg.a > .01f ? theme.hudButtonBg : new Color(.085f, .165f, .40f, .92f);
            Color divCol = theme.hudDividerColor.a > .01f ? theme.hudDividerColor : new Color(.86f, .70f, .38f, .65f);
            Color trackCol = theme.hudTrackColor.a > .01f ? theme.hudTrackColor : new Color(.16f, .25f, .50f, .90f);

            // Main menu
            menuTitleDiamond.color = theme.mint;
            menuDivider.color = divCol;
            menuSubtitle.color = theme.ivory;
            menuStarsBg.color = new Color(panelCol.r, panelCol.g, panelCol.b, .78f);
            menuStarIcon.color = theme.amber;
            menuStarsText.color = theme.ivory;
            menuEndlessRecordText.color = theme.ivory;
            menuPlayBg.color = theme.mint;
            menuPlayLabel.color = theme.background;
            menuEndlessBg.color = new Color(panelCol.r, panelCol.g, panelCol.b, .84f);
            if (menuEndlessBorder) menuEndlessBorder.color = divCol;
            menuEndlessLabel.color = theme.ivory;
            menuSettingsBg.color = new Color(panelCol.r, panelCol.g, panelCol.b, .78f);
            if (menuSettingsBorder) menuSettingsBorder.color = new Color(divCol.r, divCol.g, divCol.b, .55f);
            menuSettingsLabel.color = theme.ivory;
            menuQuitBg.color = menuSettingsBg.color;
            if (menuQuitBorder) menuQuitBorder.color = new Color(divCol.r, divCol.g, divCol.b, .55f);
            menuQuitLabel.color = theme.ivory;
            menuHeroBg.color = menuSettingsBg.color;
            menuMapBg.color = new Color(panelCol.r, panelCol.g, panelCol.b, .97f);
            if (menuMapBorder) menuMapBorder.color = theme.mint;
            if (menuHeroBorder) menuHeroBorder.color = new Color(divCol.r, divCol.g, divCol.b, .55f);
            menuMapLabel.color = theme.mint;
            menuHeroLabel.color = theme.ivory;

            // Level map
            mapTopBg.color = new Color(panelCol.r, panelCol.g, panelCol.b, .88f);
            mapBackBg.color = btnCol;
            mapBackLabel.color = theme.ivory;
            mapChapterTitle.color = theme.mint;
            mapChapterSub.color = theme.ivory;
            mapStarsBg.color = btnCol;
            mapStarsIcon.color = theme.amber;
            mapStarsText.color = theme.ivory;
            mapCardBg.color = new Color(panelCol.r, panelCol.g, panelCol.b, .94f);
            mapCardDivider.color = theme.mint;
            mapCardSub.color = theme.mint;
            mapCardBest.color = theme.ivory;
            RefreshMapLaunchButtonColors();

            // Pause
            pauseCardBg.color = new Color(panelCol.r, panelCol.g, panelCol.b, .96f);
            pauseTitle.color = theme.mint;
            pauseSub.color = theme.ivory;
            pauseDivider.color = divCol;
            pauseResumeBg.color = theme.mint;
            pauseResumeLbl.color = theme.background;
            pauseRetryBg.color = btnCol;
            pauseRetryLbl.color = theme.ivory;
            pauseMapBg.color = btnCol;
            pauseMapLbl.color = theme.ivory;
            pauseMenuBg.color = new Color(btnCol.r, btnCol.g, btnCol.b, .72f);
            pauseMenuLbl.color = theme.ivory;

            // Level Complete
            winCardBg.color = new Color(panelCol.r, panelCol.g, panelCol.b, .96f);
            winTopBar.color = theme.amber;
            winTitle.color = theme.mint;
            winLevelSub.color = theme.ivory;
            winRecordBadge.color = theme.amber;
            winDivider.color = divCol;
            winScoreHdr.color = winGuessedHdr.color = winBluffsHdr.color = theme.mint;
            winNextStarHint.color = theme.ivory;
            winNextBg.color = theme.mint;
            winNextLbl.color = theme.background;
            winRetryBg.color = btnCol;
            winRetryLbl.color = theme.ivory;
            winMapBg.color = btnCol;
            winMapLbl.color = theme.ivory;

            // Level Failed
            failCardBg.color = new Color(panelCol.r, panelCol.g, panelCol.b, .96f);
            failTopBar.color = theme.danger;
            failTitle.color = theme.danger;
            failLevelSub.color = theme.ivory;
            failReasonText.color = theme.amber;
            failProgText.color = theme.ivory;
            failProgTrack.color = trackCol;
            failProgFill.color = theme.amber;
            failDivider.color = divCol;
            failDossierHdr.color = theme.mint;
            failScoreHdr.color = failGuessedHdr.color = failBluffsHdr.color = theme.mint;
            failStyleText.color = theme.ivory;
            failRetryBg.color = theme.mint;
            failRetryLbl.color = theme.background;
            failMapBg.color = btnCol;
            failMapLbl.color = theme.ivory;
        }

        public void SetScreen(GameScreen screen)
        {
            activeScreen = screen;
            mainMenuRoot.SetActive(screen == GameScreen.MainMenu);
            mapRoot.SetActive(screen == GameScreen.LevelMap);
            pauseRoot.SetActive(screen == GameScreen.Paused);
            winRoot.SetActive(screen == GameScreen.LevelComplete);
            failRoot.SetActive(screen == GameScreen.LevelFailed);
        }

        public void SyncMainMenu(PlayerProgress progress, int totalLevels)
        {
            if (progress == null) return;
            int maxStars = totalLevels * LevelDefinition.StarCount;
            menuStarsText.text = string.Format(GameStrings.MenuStarsFormat, progress.TotalStars, maxStars).Replace("★ ", "");
            menuEndlessRecordText.text = progress.EndlessBestScore > 0
                ? string.Format(GameStrings.MenuEndlessRecordFormat, progress.EndlessBestScore)
                : "";
        }

        public void SyncLevelMap(IReadOnlyList<LevelDefinition> chapter, PlayerProgress progress, int selectedIndex, int frontierIndex)
        {
            if (chapter == null || progress == null) return;
            int maxStars = chapter.Count * LevelDefinition.StarCount;
            mapStarsText.text = $"{progress.TotalStars}/{maxStars}";

            Color panelCol = theme.hudPanelColor.a > .01f ? theme.hudPanelColor : new Color(.055f, .115f, .315f, .94f);
            Color goldCol = theme.amber;
            Color dimStar = new Color(.22f, .28f, .46f, .72f);

            for (int i = 0; i < MapNodeCount && i < chapter.Count; i++)
            {
                LevelDefinition lvl = chapter[i];
                bool completed = progress.IsCompleted(lvl.Id);
                bool unlocked = progress.IsUnlocked(chapter, i);
                int stars = progress.StarsOf(lvl.Id);
                bool isSel = i == selectedIndex;
                bool isCur = i == frontierIndex;

                // Numbers sit directly on Blender's ivory _Socket_Number plate; current/selected gets a crisp pill for readability!
                bool showPill = isCur || isSel;
                nodeBadgeBorders[i].color = isSel ? Color.white
                    : isCur ? theme.mint
                    : Color.clear;

                nodeBadgeBgs[i].color = isCur ? new Color(.08f, .15f, .40f, .92f)
                    : isSel ? new Color(.08f, .14f, .36f, .86f)
                    : Color.clear;

                nodeBadgeNums[i].color = showPill ? Color.white
                    : completed ? new Color(.22f, .13f, .03f, .96f)
                    : unlocked ? new Color(.08f, .14f, .36f, .96f)
                    : new Color(.90f, .94f, 1f, .82f);

                for (int s = 0; s < 3; s++)
                    nodeBadgeStars[i, s].enabled = false;
            }

            // Update bottom selected-level launch card
            int sel = Mathf.Clamp(selectedIndex, 0, chapter.Count - 1);
            LevelDefinition selLvl = chapter[sel];
            bool selUnlocked = progress.IsUnlocked(chapter, sel);
            LevelProgress lp = progress.Get(selLvl.Id);
            int selStars = lp?.Stars ?? 0;

            mapCardTitle.text = string.Format(GameStrings.MapLevelHeaderFormat, sel + 1, selLvl.Title);
            mapCardSub.text = GameStrings.FormatMapGoal(selLvl.GoalType, selLvl.GoalTarget);
            if (!selUnlocked)
                mapCardBest.text = GameStrings.MapLockedHint;
            else if (lp != null && lp.Completed)
                mapCardBest.text = string.Format(GameStrings.MapBestScoreFormat, lp.BestScore);
            else
                mapCardBest.text = GameStrings.MapNotPlayedYet;

            for (int s = 0; s < 3; s++)
                mapCardStars[s].color = s < selStars ? goldCol : dimStar;

            mapLaunchEnabled = selUnlocked;
            RefreshMapLaunchButtonColors();
        }

        void RefreshMapLaunchButtonColors()
        {
            if (!mapLaunchBg || !mapLaunchLabel) return;
            if (mapLaunchEnabled)
            {
                mapLaunchBg.color = theme.mint;
                mapLaunchLabel.color = theme.background;
            }
            else
            {
                mapLaunchBg.color = new Color(.14f, .20f, .38f, .55f);
                mapLaunchLabel.color = new Color(.70f, .76f, .88f, .45f);
            }
        }

        public void SyncPause(LevelDefinition activeLevel, bool storyRun)
        {
            bool isLevel = activeLevel != null;
            pauseSub.text = isLevel
                ? string.Format(GameStrings.PauseLevelFormat, ParseLevelNumber(activeLevel.Id), activeLevel.Title)
                : GameStrings.PauseEndlessLabel;
            bool showMap = isLevel && !storyRun;
            pauseMapBtn.gameObject.SetActive(showMap);
            pauseMenuLbl.text = storyRun ? GameStrings.BtnFinishRun : GameStrings.BtnMainMenu;
            Place(pauseMenuBtn, Vector2.one * .5f, new Vector2(0f, showMap ? -120f : -72f), new Vector2(232f, 36f), Vector2.one * .5f);
        }

        public void ShowLevelComplete(LevelDefinition level, int levelIndex, LevelResult res, bool isNewRecord, bool hasNextLevel) =>
            ShowLevelCompleteValues(level, levelIndex, res.Stars, res.Score, res.BluffCount, res.GuessedPercent, isNewRecord, hasNextLevel);

        public void ShowLevelCompleteValues(LevelDefinition level, int levelIndex, int stars, int score, int bluffs,
            int guessedPercent, bool isNewRecord, bool hasNextLevel)
        {
            winHasNext = hasNextLevel;
            winEarnedStars = Mathf.Clamp(stars, 1, 3);
            winRevealedStars = 0;
            winAnimTime = 0f;
            for (int s = 0; s < 3; s++)
            {
                winStarPopTime[s] = -1f;
                winStarImgs[s].color = new Color(.18f, .24f, .42f, .70f);
                winStarRects[s].localScale = Vector3.one * .82f;
                winStarHalos[s].color = new Color(1f, .82f, .32f, 0f);
            }
            for (int i = 0; i < StarSparkCount; i++)
            {
                starSparkTimes[i] = 1f;
                starSparks[i].gameObject.SetActive(false);
            }

            winLevelSub.text = string.Format(GameStrings.MapLevelHeaderFormat, levelIndex + 1, level.Title);
            winRecordBadge.gameObject.SetActive(isNewRecord);
            winScoreVal.text = score.ToString();
            winGuessedVal.text = guessedPercent > 0 ? $"{guessedPercent}%" : GameStrings.MetricDash;
            winBluffsVal.text = bluffs.ToString();

            if (stars >= 3)
            {
                winNextStarHint.text = GameStrings.AllStarsEarned;
            }
            else
            {
                int nextIdx = Mathf.Clamp(stars, 1, 2);
                int reqScore = level.StarScores[nextIdx];
                int reqBluffs = level.StarBluffs[nextIdx];
                winNextStarHint.text = reqBluffs > 0
                    ? string.Format(GameStrings.NextStarScoreAndBluffsFormat, reqScore, reqBluffs)
                    : string.Format(GameStrings.NextStarScoreFormat, reqScore);
            }

            winNextBtn.gameObject.SetActive(hasNextLevel);
            if (hasNextLevel)
            {
                Place(winRetryBtn, Vector2.one * .5f, new Vector2(-68f, -166f), new Vector2(128f, 40f), Vector2.one * .5f);
                Place(winMapBtn, Vector2.one * .5f, new Vector2(68f, -166f), new Vector2(128f, 40f), Vector2.one * .5f);
            }
            else
            {
                Place(winRetryBtn, Vector2.one * .5f, new Vector2(0f, -114f), new Vector2(266f, 44f), Vector2.one * .5f);
                Place(winMapBtn, Vector2.one * .5f, new Vector2(0f, -164f), new Vector2(266f, 40f), Vector2.one * .5f);
            }

            SetScreen(GameScreen.LevelComplete);
        }

        public void ShowLevelFailed(LevelDefinition level, int levelIndex, LevelResult res, RunSummary summary) =>
            ShowLevelFailedValues(level, levelIndex, res.Reason, res.GoalType, res.GoalProgress, res.GoalTarget, summary.Score,
                summary.ReadCount + summary.FooledCount == 0 ? -1 : summary.GuessedPercent, summary.BluffCount, summary.StyleTitle);

        public void ShowLevelFailedValues(LevelDefinition level, int levelIndex, GameOverReason reason,
            LevelGoalType goalType, int goalProgress, int goalTarget, int score, int guessedPercent, int bluffs, string styleTitle)
        {
            failLevelSub.text = string.Format(GameStrings.MapLevelHeaderFormat, levelIndex + 1, level.Title);
            failReasonText.text = reason switch
            {
                GameOverReason.Exhausted => GameStrings.FailReasonEnergy,
                GameOverReason.Swept => GameStrings.FailReasonSwept,
                GameOverReason.Quit => GameStrings.FailReasonQuit,
                _ => GameStrings.FailReasonGeneric
            };
            int safeTarget = Mathf.Max(1, goalTarget);
            int clampedProg = Mathf.Clamp(goalProgress, 0, safeTarget);
            failProgText.text = GameStrings.FormatFailProgress(goalType, clampedProg, safeTarget);
            failProgFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(clampedProg / (float)safeTarget), 1f);

            failScoreVal.text = score.ToString();
            failGuessedVal.text = guessedPercent < 0 ? GameStrings.MetricDash : $"{guessedPercent}%";
            failBluffsVal.text = bluffs.ToString();
            failStyleText.text = string.Format(GameStrings.StyleFormat, string.IsNullOrEmpty(styleTitle) ? GameStrings.MetricDash : styleTitle);

            SetScreen(GameScreen.LevelFailed);
        }

        public void UpdateLevelMapBadges(LevelMapView mapView, Camera cam)
        {
            if (activeScreen != GameScreen.LevelMap || mapView == null || !cam) return;
            mapView.ProjectNodesToScreen(cam, projectedPoints, projectedVisible);
            for (int i = 0; i < MapNodeCount; i++)
            {
                bool vis = projectedVisible[i];
                if (nodeBadgeRects[i].gameObject.activeSelf != vis)
                    nodeBadgeRects[i].gameObject.SetActive(vis);
                if (!vis) continue;

                RectTransformUtility.ScreenPointToLocalPointInRectangle(root, projectedPoints[i], null, out Vector2 localPt);
                // Convert from centered local coords to bottom-left anchored coordinates
                Vector2 size = root.rect.size;
                nodeBadgeRects[i].anchoredPosition = localPt + size * .5f;
            }
        }

        public void Animate(float dt)
        {
            if (activeScreen != GameScreen.LevelComplete) return;
            winAnimTime += dt;

            // Reveal earned stars one by one (0.24s, 0.62s, 1.00s) with sound & radial spark burst!
            for (int s = 0; s < winEarnedStars; s++)
            {
                float triggerAt = .24f + s * .38f;
                if (winRevealedStars <= s && winAnimTime >= triggerAt)
                {
                    winRevealedStars = s + 1;
                    winStarPopTime[s] = 0f;
                    winStarImgs[s].color = theme.amber;
                    BurstStarSparks(winStarRects[s].anchoredPosition);
                    onStarPopped?.Invoke(s + 1);
                }

                if (winStarPopTime[s] >= 0f)
                {
                    winStarPopTime[s] += dt;
                    float t = Mathf.Clamp01(winStarPopTime[s] / .34f);
                    // Elastic pop-in: 0.2 -> 1.40 -> 1.00 + subtle breathing shimmer after settle
                    float sc = t < .45f
                        ? Mathf.Lerp(.25f, 1.38f, Mathf.SmoothStep(0f, 1f, t / .45f))
                        : Mathf.Lerp(1.38f, 1.0f, Mathf.SmoothStep(0f, 1f, (t - .45f) / .55f));
                    if (t >= 1f)
                        sc = 1f + .035f * Mathf.Sin((winAnimTime - triggerAt) * 4.2f + s);
                    winStarRects[s].localScale = Vector3.one * sc;

                    float haloA = t < .5f ? Mathf.Lerp(.72f, .38f, t * 2f) : Mathf.Lerp(.38f, .28f, (t - .5f) * 2f);
                    winStarHalos[s].color = new Color(1f, .84f, .34f, haloA);
                    winStarHalos[s].rectTransform.localScale = Vector3.one * (1f + (1f - t) * .35f);
                }
            }

            // Animate star celebration sparks
            for (int i = 0; i < StarSparkCount; i++)
            {
                if (starSparkTimes[i] >= 1f) continue;
                starSparkTimes[i] += dt / .46f;
                if (starSparkTimes[i] >= 1f)
                {
                    starSparks[i].gameObject.SetActive(false);
                    continue;
                }
                float t = starSparkTimes[i];
                float dist = Mathf.Lerp(10f, 58f, 1f - (1f - t) * (1f - t));
                starSparks[i].anchoredPosition = starSparkOrigins[i] + starSparkDirs[i] * dist;
                float s = (1f - t) * 1.15f;
                starSparks[i].localScale = Vector3.one * s;
                Color c = starSparkImgs[i].color;
                c.a = 1f - t * t;
                starSparkImgs[i].color = c;
            }
        }

        void BurstStarSparks(Vector2 center)
        {
            for (int i = 0; i < StarSparkCount; i++)
            {
                float ang = (i / (float)StarSparkCount) * Mathf.PI * 2f + .22f;
                starSparkOrigins[i] = center;
                starSparkDirs[i] = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                starSparkTimes[i] = 0f;
                starSparkImgs[i].color = (i & 1) == 0 ? theme.amber : Color.white;
                starSparks[i].anchoredPosition = center;
                starSparks[i].localScale = Vector3.one;
                starSparks[i].gameObject.SetActive(true);
            }
        }

        public bool IsPointOnMapChrome(Vector2 screenPos) =>
            activeScreen == GameScreen.LevelMap && (Hit(mapTopBg.rectTransform, screenPos) || Hit(mapCardRect, screenPos));

        public bool TryPickMapBadge(Vector2 screenPos, out int levelIndex)
        {
            levelIndex = -1;
            if (activeScreen != GameScreen.LevelMap) return false;
            for (int i = 0; i < MapNodeCount; i++)
            {
                if (Hit(nodeBadgeRects[i], screenPos))
                {
                    levelIndex = i;
                    return true;
                }
            }
            return false;
        }

        public MenuAction HandleTap(Vector2 screenPos)
        {
            switch (activeScreen)
            {
                case GameScreen.MainMenu:
                    if (Hit(menuPlayBtn, screenPos)) return MenuAction.PlayCampaign;
                    if (Hit(menuEndlessBtn, screenPos)) return MenuAction.PlayEndless;
                    if (Hit(menuSettingsBtn, screenPos)) return MenuAction.OpenSettings;
                    if (Hit(menuQuitBtn, screenPos)) return MenuAction.QuitGame;
                    if (Hit(menuMapBtn, screenPos)) return MenuAction.OpenLevelMap;
                    if (Hit(menuHeroBtn, screenPos)) return MenuAction.ChooseHero;
                    return MenuAction.None;

                case GameScreen.LevelMap:
                    if (Hit(mapBackBtn, screenPos)) return MenuAction.BackToMenu;
                    if (mapLaunchEnabled && Hit(mapLaunchBtn, screenPos)) return MenuAction.StartSelectedLevel;
                    return MenuAction.None;

                case GameScreen.Paused:
                    if (Hit(pauseResumeBtn, screenPos)) return MenuAction.ResumeGame;
                    if (Hit(pauseRetryBtn, screenPos)) return MenuAction.RetryRun;
                    if (Hit(pauseMapBtn, screenPos)) return MenuAction.OpenLevelMap;
                    if (Hit(pauseMenuBtn, screenPos)) return MenuAction.BackToMenu;
                    if (!Hit(pauseCardRect, screenPos)) return MenuAction.ResumeGame;
                    return MenuAction.None;

                case GameScreen.LevelComplete:
                    if (winHasNext && Hit(winNextBtn, screenPos)) return MenuAction.NextLevel;
                    if (Hit(winRetryBtn, screenPos)) return MenuAction.RetryRun;
                    if (Hit(winMapBtn, screenPos)) return MenuAction.OpenLevelMap;
                    return MenuAction.None;

                case GameScreen.LevelFailed:
                    if (Hit(failRetryBtn, screenPos)) return MenuAction.RetryRun;
                    if (Hit(failMapBtn, screenPos)) return MenuAction.OpenLevelMap;
                    return MenuAction.None;

                default:
                    return MenuAction.None;
            }
        }

        static int ParseLevelNumber(string id)
        {
            if (string.IsNullOrEmpty(id)) return 1;
            int dash = id.LastIndexOf('-');
            string tail = dash >= 0 ? id.Substring(dash + 1) : id;
            return int.TryParse(tail, out int n) ? n : 1;
        }

        static bool Hit(RectTransform rt, Vector2 screenPos) =>
            rt && rt.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(rt, screenPos);

        public void SetHeroName(string heroName) =>
            menuHeroLabel.text = string.Format(GameStrings.BtnHeroFormat, heroName);

        RectTransform MakeMenuButton(Transform parent, string name, string caption, float bottomY, float w, float h, int fontSize,
            out Image bgImg, out Image borderImg, out Text label, bool withBorder)
        {
            borderImg = null;
            Transform btnParent = parent;
            RectTransform hitRect;
            if (withBorder)
            {
                borderImg = Panel(parent, name + "_Border", theme.hudDividerColor);
                hitRect = borderImg.rectTransform;
                Place(hitRect, new Vector2(.5f, 0f), new Vector2(0f, bottomY), new Vector2(w, h), Vector2.one * .5f);
                bgImg = Panel(hitRect, name, theme.hudPanelColor);
                bgImg.rectTransform.anchorMin = Vector2.zero;
                bgImg.rectTransform.anchorMax = Vector2.one;
                bgImg.rectTransform.offsetMin = new Vector2(1.5f, 1.5f);
                bgImg.rectTransform.offsetMax = new Vector2(-1.5f, -1.5f);
                btnParent = bgImg.rectTransform;
            }
            else
            {
                bgImg = Panel(parent, name, theme.mint);
                hitRect = bgImg.rectTransform;
                Place(hitRect, new Vector2(.5f, 0f), new Vector2(0f, bottomY), new Vector2(w, h), Vector2.one * .5f);
                btnParent = hitRect;
            }
            label = Label(btnParent, caption, fontSize, Color.white, TextAnchor.MiddleCenter);
            label.fontStyle = FontStyle.Bold;
            Stretch(label.rectTransform);
            return hitRect;
        }

        RectTransform MakeModalButton(Transform parent, string name, string caption, float x, float y, float w, float h, int fontSize,
            out Image bgImg, out Text label)
        {
            bgImg = Panel(parent, name, theme.hudButtonBg);
            var rt = bgImg.rectTransform;
            Place(rt, Vector2.one * .5f, new Vector2(x, y), new Vector2(w, h), Vector2.one * .5f);
            label = Label(rt, caption, fontSize, Color.white, TextAnchor.MiddleCenter);
            label.fontStyle = FontStyle.Bold;
            Stretch(label.rectTransform);
            return rt;
        }

        Text MakeMetricColumn(Transform parent, string headingText, float x, float y, out Text heading)
        {
            heading = Label(parent, headingText, 11, theme.mint, TextAnchor.MiddleCenter);
            heading.fontStyle = FontStyle.Bold;
            Place(heading.rectTransform, Vector2.one * .5f, new Vector2(x, y + 14f), new Vector2(92f, 18f), Vector2.one * .5f);
            var val = Label(parent, "0", 22, Color.white, TextAnchor.MiddleCenter);
            val.fontStyle = FontStyle.Bold;
            Place(val.rectTransform, Vector2.one * .5f, new Vector2(x, y - 10f), new Vector2(92f, 28f), Vector2.one * .5f);
            return val;
        }

        Image MakeStarImage(Transform parent, string name, Vector2 pos, float size, Color color)
        {
            var img = Rect(name, parent).gameObject.AddComponent<Image>();
            img.sprite = starSprite;
            img.color = color;
            img.raycastTarget = false;
            Place(img.rectTransform, Vector2.one * .5f, pos, new Vector2(size, size), Vector2.one * .5f);
            return img;
        }

        static void AddSoftShadow(Text text)
        {
            var sh = text.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0f, .02f, .10f, .72f);
            sh.effectDistance = new Vector2(0f, -2f);
        }

        static RectTransform Rect(string name, Transform parent)
        {
            var t = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            t.SetParent(parent, false);
            return t;
        }

        static Image Panel(Transform parent, string name, Color color)
        {
            var img = Rect(name, parent).gameObject.AddComponent<Image>();
            img.raycastTarget = false;
            img.color = color;
            return img;
        }

        Text Label(Transform parent, string value, int size, Color color, TextAnchor align)
        {
            var t = Rect("Label", parent).gameObject.AddComponent<Text>();
            t.font = font;
            t.text = value;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.raycastTarget = false;
            return t;
        }

        static void Stretch(RectTransform t)
        {
            t.anchorMin = t.offsetMin = t.offsetMax = Vector2.zero;
            t.anchorMax = Vector2.one;
        }

        static void Place(RectTransform t, Vector2 anchor, Vector2 pos, Vector2 size, Vector2 pivot)
        {
            t.anchorMin = t.anchorMax = anchor;
            t.pivot = pivot;
            t.sizeDelta = size;
            t.anchoredPosition = pos;
        }

        // Crisp anti-aliased 5-point SDF star sprite generated once (zero external texture assets!)
        static Texture2D BuildStarTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "ProceduralStarSprite",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color32[size * size];
            float inv = 2f / size;
            const float rOuter = .88f;
            const float rInner = .40f;
            float sector = Mathf.PI * 2f / 5f;
            float halfSector = sector * .5f;

            for (int y = 0; y < size; y++)
            {
                float py = (y + .5f) * inv - 1f;
                for (int x = 0; x < size; x++)
                {
                    float px = (x + .5f) * inv - 1f;
                    // Angle starting at +Y (top star tip)
                    float ang = Mathf.Atan2(px, py);
                    if (ang < 0f) ang += Mathf.PI * 2f;
                    float localAng = Mathf.Repeat(ang + halfSector, sector) - halfSector;
                    float a = Mathf.Abs(localAng);
                    float r = Mathf.Sqrt(px * px + py * py);

                    // Line segment from outer tip (0, rOuter) to inner valley (sin(halfSector)*rInner, cos(halfSector)*rInner)
                    Vector2 tip = new Vector2(0f, rOuter);
                    Vector2 valley = new Vector2(Mathf.Sin(halfSector) * rInner, Mathf.Cos(halfSector) * rInner);
                    Vector2 p = new Vector2(Mathf.Sin(a) * r, Mathf.Cos(a) * r);
                    Vector2 edge = valley - tip;
                    Vector2 normal = new Vector2(edge.y, -edge.x).normalized;
                    float signedDist = Vector2.Dot(p - tip, normal);

                    float alpha = Mathf.Clamp01(.5f + signedDist * (size * .36f));
                    byte aByte = (byte)Mathf.RoundToInt(alpha * 255f);
                    // Subtle warm center highlight so stars feel softly sculpted
                    float glow = Mathf.Clamp01(1f - r * .55f);
                    byte cByte = (byte)Mathf.RoundToInt(Mathf.Lerp(238f, 255f, glow));
                    pixels[y * size + x] = new Color32(cByte, cByte, cByte, aByte);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }

        static Texture2D BuildRadialHaloTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "ProceduralStarHalo",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color32[size * size];
            float inv = 2f / size;
            for (int y = 0; y < size; y++)
            {
                float py = (y + .5f) * inv - 1f;
                for (int x = 0; x < size; x++)
                {
                    float px = (x + .5f) * inv - 1f;
                    float r = Mathf.Sqrt(px * px + py * py);
                    float falloff = Mathf.Pow(Mathf.Clamp01(1f - r), 2.3f);
                    byte a = (byte)Mathf.RoundToInt(falloff * 255f);
                    pixels[y * size + x] = new Color32(255, 250, 224, a);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }

        public void Dispose()
        {
            if (starSprite) UnityEngine.Object.Destroy(starSprite);
            if (starTex) UnityEngine.Object.Destroy(starTex);
            if (haloSprite) UnityEngine.Object.Destroy(haloSprite);
            if (haloTex) UnityEngine.Object.Destroy(haloTex);
        }
    }
}
