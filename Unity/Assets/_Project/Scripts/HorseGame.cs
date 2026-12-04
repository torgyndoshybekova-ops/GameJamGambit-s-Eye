using System;
using System.Collections.Generic;
using System.IO;
using Horse.Core;
using Horse.Gameplay.Story;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Random = UnityEngine.Random;

namespace Horse.Gameplay
{
    [DisallowMultipleComponent]
    public sealed class HorseGame : MonoBehaviour
    {
        [SerializeField] ThemeData theme;
        [SerializeField] ThemeData secondaryTheme;
        [SerializeField] BackgroundTheme backgroundOverride;
        [SerializeField] int tilePresetIndex;
        [SerializeField] JuiceSettings juice = JuiceSettings.CreateDefault();

        const int RollDurationMs = 400;
        // Wider screens keep this frame height: the hero and at least 6 rows ahead stay visible.
        const float MaxFitAspect = .66f;
        const float BufferSeconds = .1f;
        const float FpsBucketSeconds = .5f;
        const float CameraPitchDeg = 56f;
        const float CameraFovDeg = 38f;
        const float IntroDuration = 1.25f;
        const float DeathOrbitDuration = 1.05f;
        const float LevelCompleteOrbitDuration = .38f;
        const float QualityProbeWarmup = .35f;
        const float QualityProbeDuration = 5.0f;
        const float QualityAutoThresholdFps = 40f;
        const float MobileRenderScaleNormal = .80f;
        const float LightModeRenderScale = .70f;
        const string PrefQualityManual = "HorseQualityManual";
        const string PrefFastMode = "HorseFastMode";
        const string PrefThemeIsDream = "HorseThemeIsDream";
        const string PrefTilePreset = "HorseTilePreset";
        const int SfxPoolSize = 4;

        static readonly int HeroPosGlobalProp = Shader.PropertyToID("_HorseHeroPos");

        readonly GameParams rules = GameParams.CreateDefault();
        readonly Dictionary<int, RowData> liveRows = new Dictionary<int, RowData>(32);
        List<LevelDefinition> chapter1;
        ProgressStore progressStore;
        LevelMapView levelMap;
        GameScreen screen = GameScreen.MainMenu;
        LevelDefinition activeLevel;
        int activeLevelIndex = -1;
        bool lastRunWasNewRecord;
        float menuFlyClock, menuScroll;
        int menuNextScenicRow;
        bool mapPointerDown, mapDragging;
        Vector2 mapPointerDownPos, mapPointerLastPos;

        BackgroundTheme[] availableBackgrounds = Array.Empty<BackgroundTheme>();
        ThemeData defaultTheme, dreamThemeAsset, dungeonThemeAsset;
        PlayerProfile profile;
        string profilePath;
        GameSession session;
        RunStatsStore stats;
        RibbonView ribbon;
        EnemyDirector enemies;
        StorySaveStore story;
        HeroSelectScreen heroSelect;
        CampaignDirector campaign;
        HeroClass? storyRunHero;
        RunSummary pendingStorySummary;

        public event Action<RunSummary> StoryRunFinished;
        /// <summary>A story run's session exists but has not started yet: the Eye listens to it from the first window.</summary>
        public event Action<GameSession> StorySessionStarted;
        SkyBackdropView skyBackdrop;
        RideHud hud;
        Camera view;
        UniversalAdditionalCameraData urpCam;
        Volume postVolume;
        Light keyLight;
        AudioSource[] sfxPool;
        int sfxPoolIndex;
        RideAudioSynth audioSynth;
        MainMenuMusicPlayer menuMusic;
        InputAction press;
        MoveResult flight;
        WindowInfo lastWindow;
        bool hasLastWindow;
        int currentRunSeed = 1337;
        int appliedPresetIndex = -1;
        BackgroundTheme appliedBackground;
        ThemeData appliedTheme;
        Vector2 queuedTap;
        JumpDir? queuedDir;
        double expires, waitingSeconds;
        long firstMoveMs;
        float scroll, jumpProgress;
        bool landBouncing;
        float landBounceElapsed;
        float readRecoilElapsed, readRecoilDuration;
        Vector2 readRecoilOffset;
        float shakeRemaining, shakeDuration, shakeAmplitude, shakeRollDeg, shakeFrequency, shakePhase;
        int runFpsFrames, fpsBucketFrames;
        float runFpsSeconds, fpsBucketSeconds, runMinFps;

        // Cinematic camera moments & parameterized slow-mo / courage surge
        bool inIntro, inDeathOrbit;
        float introTime, deathOrbitTime;
        float dramaticSlowRemaining, dramaticSlowScale = .35f, dramaticPushBlend, courageZoomBlend;
        float courageBoostRemaining;
        float demoCloseUpTarget, demoCloseUpBlend;
        bool demoFocusMimic;

        // Adaptive / manual quality mode (High URP Bloom + 3 point lights vs Fast emission + light pools)
        bool fastMode, qualityUserManual, qualityAutoChecked;
        float qualityWarmupSeconds, qualityProbeSeconds;
        int qualityProbeFrames;

        bool jumping, buffered, pendingEnd, summary, courageArmed;
        bool sawClosedMimicFork, inMimicPhase;
        int currentMimicConfidence;
        Color backgroundCalm, backgroundMimic, fogCalm, fogMimic;
        Vector3 cameraHome;
        Quaternion cameraHomeRot;

        public ThemeData ActiveTheme => theme;
        public ThemeData SecondaryTheme => secondaryTheme;
        public BackgroundTheme ActiveBackground => backgroundOverride ? backgroundOverride : (theme ? theme.backgroundTheme : null);
        public int ActiveTilePresetIndex => ribbon != null ? ribbon.CurrentTilePresetIndex : tilePresetIndex;
        public int BoardColumns => rules.Columns;
        public bool IsInIntro => inIntro;
        public bool IsJumping => jumping;
        public bool IsSummary => summary;
        public bool IsInMimicPhase => inMimicPhase;
        public bool HasOpenMimic => hasLastWindow && lastWindow.IsOpenPrediction && !pendingEnd;
        public bool HasWideOpenMimic => ribbon != null && ribbon.TryGetOpenMimicWorldPosition(out _);
        public bool TryGetActiveMimicRead(out float readElapsed)
        {
            if (ribbon != null && ribbon.TryGetActiveMimicReadState(out readElapsed, out _)) return true;
            readElapsed = -1f;
            return false;
        }
        public JumpDir? OpenMimicDir => hasLastWindow && lastWindow.IsOpenPrediction && !pendingEnd ? lastWindow.OpenPrediction : null;
        public bool IsSettingsOpen => hud != null && hud.IsSettingsOpen;
        public GameScreen CurrentScreen => screen;
        public int Chapter1Count => chapter1 != null ? chapter1.Count : 0;

        public void SetDemoCloseUp(float targetBlend, bool focusMimic = false)
        {
            demoCloseUpTarget = Mathf.Clamp01(targetBlend);
            demoFocusMimic = focusMimic;
        }

        public void DemoSeedPreviewProgress(int completedLevels)
        {
            if (progressStore == null || chapter1 == null) return;
            progressStore.UseTemporaryPreview(chapter1, completedLevels);
            hud?.SyncMainMenu(progressStore.Data, chapter1.Count);
            if (levelMap != null)
            {
                levelMap.SyncProgress(chapter1, progressStore.Data);
                hud?.SyncLevelMap(chapter1, progressStore.Data, levelMap.SelectedIndex, levelMap.CurrentFrontierIndex);
            }
        }

        public void DemoEnterMainMenu() => EnterMainMenu();
        public void DemoEnterLevelMap(int focusIndex = -1, float startScrollZ = -1f)
        {
            EnterLevelMap(focusIndex >= 0 ? (int?)focusIndex : null);
            if (startScrollZ >= 0f && levelMap != null)
            {
                levelMap.SetScrollInstant(startScrollZ);
                levelMap.SelectIsland(focusIndex >= 0 ? focusIndex : levelMap.CurrentFrontierIndex, scrollToIt: false);
                hud?.SyncLevelMap(chapter1, progressStore.Data, levelMap.SelectedIndex, levelMap.CurrentFrontierIndex);
            }
        }
        public void DemoSetMapScroll(float z) => levelMap?.SetScrollTarget(z);
        public void DemoStartLevel(int index, bool skipIntro = true) => StartLevel(index, skipIntro);
        public void DemoStartEndless(bool skipIntro = true) => StartEndless(skipIntro);
        public void DemoSetPaused(bool paused) => SetPaused(paused);

        public void DemoShowLevelComplete(int levelIndex, int stars, int score, int bluffs, int guessedPct, bool isRecord = true)
        {
            int idx = Mathf.Clamp(levelIndex, 0, chapter1.Count - 1);
            activeLevelIndex = idx;
            activeLevel = chapter1[idx];
            screen = GameScreen.LevelComplete;
            summary = true;
            pendingEnd = true;
            inDeathOrbit = false;
            hud.ShowLevelCompletePreview(activeLevel, idx, stars, score, bluffs, guessedPct, isRecord, idx + 1 < chapter1.Count);
        }

        public void DemoShowLevelFailed(int levelIndex, int progress, int score, int bluffs, int guessedPct, string styleTitle)
        {
            int idx = Mathf.Clamp(levelIndex, 0, chapter1.Count - 1);
            activeLevelIndex = idx;
            activeLevel = chapter1[idx];
            screen = GameScreen.LevelFailed;
            summary = true;
            pendingEnd = true;
            inDeathOrbit = false;
            hud.ShowLevelFailedPreview(activeLevel, idx, GameOverReason.Exhausted, activeLevel.GoalType, progress, activeLevel.GoalTarget, score, guessedPct, bluffs, styleTitle);
            PlaySfx(audioSynth.LevelFailTone, .72f, 1f);
        }

        public void DemoSetLightQuality(bool lightMode)
        {
            qualityUserManual = true;
            ApplyQualityMode(lightMode, "demo", 0f);
        }

        public void OpenSettings(bool open)
        {
            if (hud == null) return;
            hud.OpenSettings(open);
            if (open) SyncSettingsHud();
        }

        public void SetBoardWidth(int columns)
        {
            int next = columns <= 3 ? 3 : columns >= 7 ? 7 : 5;
            if (rules.Columns == next && ribbon != null) return;
            rules.Columns = next;
            RebuildRibbonForColumns(rules.Columns);
            if (screen == GameScreen.MainMenu)
                ResetScenicMenuRibbon();
            else if (screen == GameScreen.Playing || screen == GameScreen.Paused)
                Restart(skipIntro: true);
            SyncSettingsHud();
#if DEVELOPMENT_BUILD
            Debug.Log($"RideBoardWidth columns={rules.Columns}");
#endif
        }

        void RebuildRibbonForColumns(int columns)
        {
            ribbon?.Dispose();
            ribbon = new RibbonView(transform, theme, defaultTheme, columns);
            ribbon.SetFastMode(fastMode);
            SyncTilePresetVisuals(tilePresetIndex);
            skyBackdrop?.SetBoardWidth(columns);
            FitCamera();
        }

        public IReadOnlyList<LegalMove> GetCurrentLegalMoves() => session != null ? session.GetLegalMoves() : Array.Empty<LegalMove>();

        public bool ExecuteLegalMove(JumpDir dir)
        {
            if (screen != GameScreen.Playing || session == null || inIntro || pendingEnd || summary || jumping || IsSettingsOpen) return false;
            return TryHeroMove(dir);
        }

        void Awake()
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 60;
            if (Application.isMobilePlatform) Screen.orientation = ScreenOrientation.Portrait;
            rules.JumpDurationMs = RollDurationMs;
            dreamThemeAsset = Resources.Load<ThemeData>("Dream");
            dungeonThemeAsset = Resources.Load<ThemeData>("Dungeon");
            if (!dungeonThemeAsset) dungeonThemeAsset = Resources.Load<ThemeData>("Dusk");
            availableBackgrounds = Resources.LoadAll<BackgroundTheme>("Backgrounds");
            defaultTheme = dreamThemeAsset ? dreamThemeAsset : dungeonThemeAsset;

            // Restore persisted user visual preferences (default Dream + Jelly)
            if (PlayerPrefs.HasKey(PrefThemeIsDream))
            {
                bool wantDream = PlayerPrefs.GetInt(PrefThemeIsDream, 1) == 1;
                if (wantDream && dreamThemeAsset) theme = dreamThemeAsset;
                else if (!wantDream && dungeonThemeAsset) theme = dungeonThemeAsset;
            }
            if (!theme) theme = defaultTheme;
            if (!secondaryTheme)
                secondaryTheme = theme == dreamThemeAsset ? dungeonThemeAsset : dreamThemeAsset;
            if (theme && theme.juice != null && theme.juice.jumpArcHeight > .01f) juice = theme.juice;
            if (juice == null || juice.jumpArcHeight <= .01f) juice = JuiceSettings.CreateDefault();
            tilePresetIndex = PlayerPrefs.HasKey(PrefTilePreset)
                ? PlayerPrefs.GetInt(PrefTilePreset, theme ? theme.defaultTilePresetIndex : 0)
                : (theme ? theme.defaultTilePresetIndex : 0);

            chapter1 = LevelCatalog.Chapter1();
            audioSynth = new RideAudioSynth(juice.baseChimeHz);
            AudioClip menuMusicClip = theme && theme.menuMusic ? theme.menuMusic
                : (defaultTheme ? defaultTheme.menuMusic : null);
            menuMusic = new MainMenuMusicPlayer(transform, menuMusicClip);
            BuildCamera(defaultTheme);
            skyBackdrop = new SkyBackdropView(transform, view);
            skyBackdrop.SetBoardWidth(rules.Columns);
            sfxPool = new AudioSource[SfxPoolSize];
            for (int i = 0; i < SfxPoolSize; i++)
            {
                var src = gameObject.AddComponent<AudioSource>();
                src.playOnAwake = false;
                sfxPool[i] = src;
            }
            story = new StorySaveStore();
            ActiveHero.Provider = () => HeroCatalog.Get(storyRunHero ?? story.Data.Captain).Id;
            ribbon = new RibbonView(transform, theme, defaultTheme, rules.Columns);
            ThemeData mapTheme = dreamThemeAsset ? dreamThemeAsset : theme;
            BackgroundTheme mapBg = mapTheme && mapTheme.backgroundTheme ? mapTheme.backgroundTheme : ActiveBackground;
            levelMap = new LevelMapView(transform, mapTheme, mapBg);
            hud = new RideHud(transform, theme, rules.CourageStreak, OnStarPopped);
            enemies = new EnemyDirector(transform, hud.EnemyEvent);
            appliedTheme = theme;
            ApplyThemeEnvironment();
            SyncTilePresetVisuals(tilePresetIndex);

            stats = new RunStatsStore(Application.persistentDataPath);
            progressStore = new ProgressStore(Application.persistentDataPath);
            heroSelect = gameObject.AddComponent<HeroSelectScreen>();
            heroSelect.OnCaptainConfirmed += HeroChosen;
            profilePath = Path.Combine(Application.persistentDataPath, "player-profile.json");
            profile = LoadProfile();
            InitQualityMode();
            SyncSettingsHud();
            press = new InputAction("Landing", InputActionType.Button, "<Pointer>/press");
            press.performed += Tap;

            EnterMainMenu();
        }

        void OnStarPopped(int starNumber)
        {
            AudioClip clip = starNumber == 1 ? audioSynth.StarChime1
                : starNumber == 2 ? audioSynth.StarChime2
                : audioSynth.StarChime3;
            PlaySfx(clip, .82f, 1f);
        }

        public void SetTilePreset(int index)
        {
            if (ribbon == null || ribbon.TilePresetCount == 0) return;
            int wrapped = ((index % ribbon.TilePresetCount) + ribbon.TilePresetCount) % ribbon.TilePresetCount;
            tilePresetIndex = wrapped;
            SyncTilePresetVisuals(wrapped);
#if DEVELOPMENT_BUILD
            Debug.Log($"RideTilePreset idx={wrapped} id={ribbon.CurrentTilePreset.id} name={ribbon.CurrentTilePreset.displayName}");
#endif
        }

        public void CycleTilePreset()
        {
            if (ribbon == null || ribbon.TilePresetCount < 2) return;
            SetTilePreset(ribbon.CurrentTilePresetIndex + 1);
        }

        void SyncTilePresetVisuals(int index)
        {
            if (ribbon == null) return;
            ribbon.ApplyTilePreset(index);
            appliedPresetIndex = ribbon.CurrentTilePresetIndex;
            tilePresetIndex = appliedPresetIndex;
            SyncSettingsHud();
        }

        public bool ShowIntroEnabled => IntroFlowController.ShowIntroEnabled;

        public void SetShowIntro(bool enabled)
        {
            IntroFlowController.SetShowIntroPreference(enabled);
            SyncSettingsHud();
        }

        void SyncSettingsHud()
        {
            if (hud == null) return;
            bool isDream = theme != null && theme.floatingBoard;
            string bgName = ActiveBackground ? ActiveBackground.displayName : "Пэрриш";
            hud.SyncSettingsState(isDream, appliedPresetIndex < 0 ? 0 : appliedPresetIndex, bgName, fastMode, IntroFlowController.ShowIntroEnabled, rules.Columns);
        }

        public void CycleBackgroundTheme()
        {
            if (availableBackgrounds == null || availableBackgrounds.Length == 0) return;
            BackgroundTheme cur = ActiveBackground;
            int idx = 0;
            for (int i = 0; i < availableBackgrounds.Length; i++)
            {
                if (availableBackgrounds[i] == cur)
                {
                    idx = (i + 1) % availableBackgrounds.Length;
                    break;
                }
            }
            SetBackgroundTheme(availableBackgrounds[idx]);
        }

        public void SetBackgroundTheme(BackgroundTheme bg)
        {
            backgroundOverride = bg;
            ApplyThemeEnvironment();
            SyncPhaseBackdrop();
            SyncSettingsHud();
#if DEVELOPMENT_BUILD
            Debug.Log($"RideBackground name={(ActiveBackground ? ActiveBackground.displayName : "None")}");
#endif
        }

        public void ToggleTheme()
        {
            if (!secondaryTheme) return;
            ThemeData next = secondaryTheme;
            secondaryTheme = theme;
            SetTheme(next);
        }

        /// <summary>
        /// Live-switches between themes (e.g. Dream <-> Dungeon) without restarting the current run.
        /// </summary>
        public void SetTheme(ThemeData newTheme)
        {
            if (!newTheme || newTheme == appliedTheme) return;
            theme = newTheme;
            appliedTheme = newTheme;
            if (theme.juice != null && theme.juice.jumpArcHeight > .01f) juice = theme.juice;
            tilePresetIndex = theme.defaultTilePresetIndex;

            // Rebuild RibbonView and rehydrate live rows & knight state seamlessly without resetting session
            ribbon?.Dispose();
            ribbon = new RibbonView(transform, theme, defaultTheme, rules.Columns);
            ribbon.SetFastMode(fastMode);
            ribbon.ResetRows(currentRunSeed);

            foreach (var kv in liveRows)
                ribbon.SpawnRow(kv.Value);

            if (session != null)
            {
                ribbon.SetMimicPhase(inMimicPhase);
                ribbon.SweepBefore(Mathf.Max(session.SweepRow, session.Horse.Row - 1));
                ribbon.Pose(session.Horse.Col, session.Horse.Row, 0f, 0f, scroll);
                if (hasLastWindow && !pendingEnd && !jumping)
                {
                    var moves = session.GetLegalMoves();
                    ribbon.ShowMoves(moves, lastWindow.IsFork, lastWindow.IsOpenPrediction ? lastWindow.OpenPrediction : null);
                }
                ribbon.UpdateMarkVisibility(session.Horse, snapReveal: true);
            }

            hud?.ApplyTheme(theme);
            SyncTilePresetVisuals(tilePresetIndex);
            ApplyThemeEnvironment();
            FitCamera();
            SyncPhaseBackdrop();
#if DEVELOPMENT_BUILD
            Debug.Log($"RideTheme switched to={theme.themeName} floating={theme.floatingBoard}");
#endif
        }

        void ApplyThemeEnvironment()
        {
            if (!theme) return;
            VolumeProfile postProfile = theme.postProcessProfile
                ? theme.postProcessProfile
                : (defaultTheme ? defaultTheme.postProcessProfile : null);
            if (postVolume && postProfile)
            {
                postVolume.sharedProfile = postProfile;
                if (postVolume.profile && postVolume.profile.TryGet(out Bloom bloom))
                    bloom.active = !fastMode && !Application.isMobilePlatform;
            }

            BackgroundTheme bg = ActiveBackground;
            appliedBackground = bg;

            if (theme.floatingBoard && bg != null)
            {
                skyBackdrop?.ApplyBackground(bg, keyLight, fastMode);
                backgroundCalm = theme.hudTopBackdrop.a > .01f ? theme.hudTopBackdrop : bg.zenithColor;
                backgroundMimic = Color.Lerp(backgroundCalm, bg.mimicTintColor, .58f);
                fogCalm = bg.horizonFogColor;
                fogMimic = Color.Lerp(bg.horizonFogColor, bg.mimicTintColor, .52f);
                if (view) view.backgroundColor = bg.abyssSkyColor;
            }
            else
            {
                skyBackdrop?.SetVisible(false);
                backgroundCalm = theme.hudTopBackdrop.a > .01f ? theme.hudTopBackdrop : theme.background;
                backgroundMimic = Color.Lerp(backgroundCalm, new Color(.14f, .04f, .12f, 1f), .62f);
                fogCalm = theme.fogColor.a > 0 ? theme.fogColor : new Color32(11, 27, 36, 255);
                fogMimic = theme.fogMimicColor.a > 0 ? theme.fogMimicColor : new Color32(28, 13, 28, 255);
                if (view) view.backgroundColor = fogCalm;
                if (keyLight)
                {
                    keyLight.color = theme.sunlight;
                    keyLight.intensity = fastMode ? theme.intensity * 1.18f : theme.intensity;
                    keyLight.transform.rotation = Quaternion.Euler(theme.lightAngles);
                }
                RenderSettings.ambientMode = AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(.22f, .34f, .40f);
                RenderSettings.fog = true;
                RenderSettings.fogMode = FogMode.Linear;
                RenderSettings.fogColor = fogCalm;
                RenderSettings.fogStartDistance = 22.5f;
                RenderSettings.fogEndDistance = 32.5f;
            }
        }

        void InitQualityMode()
        {
            qualityUserManual = PlayerPrefs.GetInt(PrefQualityManual, 0) == 1;
            bool savedFast = qualityUserManual && PlayerPrefs.GetInt(PrefFastMode, 0) == 1;
            qualityAutoChecked = qualityUserManual;
            ApplyQualityMode(savedFast, qualityUserManual ? "saved" : "init", 0f);
        }

        void ApplyQualityMode(bool lightMode, string reason, float measuredFps)
        {
            fastMode = lightMode;
            bool isMobile = Application.isMobilePlatform;
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
            {
                urp.msaaSampleCount = 1;
                urp.maxAdditionalLightsCount = 0;
                // Light tier ("Лёгкий" for weak phones like Galaxy A06): Render Scale 0.70, no post-processing, simplified clouds!
                urp.renderScale = lightMode ? LightModeRenderScale : (isMobile ? MobileRenderScaleNormal : 1.0f);
            }
            if (urpCam)
            {
                urpCam.renderPostProcessing = !lightMode;
                urpCam.antialiasing = (lightMode || isMobile)
                    ? AntialiasingMode.None
                    : AntialiasingMode.FastApproximateAntialiasing;
            }
            bool useHdr = !lightMode && !isMobile;
            if (view) view.allowHDR = useHdr;
            if (postVolume)
            {
                postVolume.enabled = !lightMode;
                if (postVolume.profile && postVolume.profile.TryGet(out Bloom bloom))
                    bloom.active = !lightMode && !isMobile;
            }
            if (keyLight)
            {
                BackgroundTheme bg = ActiveBackground;
                float baseIntensity = (theme.floatingBoard && bg != null) ? bg.keyLightIntensity : theme.intensity;
                keyLight.intensity = lightMode ? baseIntensity * 1.06f : baseIntensity;
            }
            skyBackdrop?.SetSimpleClouds(lightMode);
            ribbon?.SetFastMode(lightMode);
            SyncSettingsHud();
#if DEVELOPMENT_BUILD
            var culture = System.Globalization.CultureInfo.InvariantCulture;
            float scale = GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urpLog ? urpLog.renderScale : 1f;
            Debug.Log($"RideQuality mode={(lightMode ? "Light" : "Normal")} mobile={isMobile} renderScale={scale.ToString("0.00", culture)} hdr={useHdr} simpleClouds={lightMode} reason={reason} avgFps={measuredFps.ToString("0.0", culture)}");
#endif
        }

        void SampleQualityAutoGuard(float unscaledDt)
        {
            if (fastMode || qualityAutoChecked || qualityUserManual || Time.captureFramerate > 0) return;
            if (qualityWarmupSeconds < QualityProbeWarmup)
            {
                qualityWarmupSeconds += unscaledDt;
                return;
            }
            qualityProbeSeconds += unscaledDt;
            qualityProbeFrames++;
            if (qualityProbeSeconds < QualityProbeDuration) return;

            qualityAutoChecked = true;
            float avgFps = qualityProbeFrames / Mathf.Max(.1f, qualityProbeSeconds);
            if (avgFps < QualityAutoThresholdFps)
                ApplyQualityMode(true, "auto", avgFps);
        }

        PlayerProfile LoadProfile()
        {
            try
            {
                if (File.Exists(profilePath))
                {
                    var loaded = PlayerProfile.FromJson(File.ReadAllText(profilePath));
#if DEVELOPMENT_BUILD
                    Debug.Log($"RideProfile loaded runs={loaded.RunsPlayed} mimicForks={loaded.MimicForks}");
#endif
                    return loaded;
                }
            }
            catch (Exception error)
            {
                Debug.LogWarning($"Ride profile load failed, starting fresh: {error.Message}");
            }
#if DEVELOPMENT_BUILD
            Debug.Log("RideProfile fresh runs=0 mimicForks=0");
#endif
            return new PlayerProfile();
        }

        void SaveProfile()
        {
            try
            {
                string dir = Path.GetDirectoryName(profilePath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                string temporary = profilePath + ".tmp";
                File.WriteAllText(temporary, profile.ToJson(false));
                if (File.Exists(profilePath)) File.Replace(temporary, profilePath, null);
                else File.Move(temporary, profilePath);
#if DEVELOPMENT_BUILD
                Debug.Log($"RideProfile saved runs={profile.RunsPlayed} mimicForks={profile.MimicForks}");
#endif
            }
            catch (Exception error)
            {
                Debug.LogWarning($"Ride profile save failed: {error.Message}");
            }
        }

        void PlaySfx(AudioClip clip, float volume = 1f, float pitch = 1f)
        {
            if (!clip || sfxPool == null || sfxPool.Length == 0) return;
            var src = sfxPool[sfxPoolIndex++ % sfxPool.Length];
            src.pitch = Mathf.Clamp(pitch, .5f, 2.5f);
            src.PlayOneShot(clip, Mathf.Clamp01(volume));
        }

        void TriggerShake(float duration, float amplitude, float rollDeg, float frequency)
        {
            if (duration <= 0f || amplitude <= 0f) return;
            if (shakeRemaining > 0f && shakeAmplitude > amplitude) return;
            shakeDuration = duration;
            shakeRemaining = duration;
            shakeAmplitude = amplitude;
            shakeRollDeg = rollDeg;
            shakeFrequency = Mathf.Max(8f, frequency);
            shakePhase = 0f;
        }

        void TriggerSlowMo(float duration, float scale)
        {
            if (duration <= 0f) return;
            dramaticSlowRemaining = Mathf.Max(dramaticSlowRemaining, duration);
            dramaticSlowScale = Mathf.Clamp(scale, .1f, .9f);
        }

        void BuildCamera(ThemeData defaults)
        {
            var rig = new GameObject("Ride camera");
            rig.transform.SetParent(transform, false);
            view = rig.AddComponent<Camera>();
            rig.AddComponent<AudioListener>();
            rig.tag = "MainCamera";
            view.clearFlags = CameraClearFlags.SolidColor;
            view.backgroundColor = theme.background;
            view.orthographic = false;
            view.fieldOfView = CameraFovDeg;
            view.allowHDR = true;
            view.allowMSAA = false;
            view.nearClipPlane = 1f;
            view.farClipPlane = 80f;

            // Enable URP Post-Processing (Bloom, ACES Tonemapping, Color Grading, Vignette) + fast mobile FXAA
            urpCam = rig.AddComponent<UniversalAdditionalCameraData>();
            urpCam.renderPostProcessing = true;
            urpCam.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
            urpCam.requiresColorOption = CameraOverrideOption.Off;
            urpCam.requiresDepthOption = CameraOverrideOption.Off;

            VolumeProfile postProfile = theme.postProcessProfile
                ? theme.postProcessProfile
                : (defaults ? defaults.postProcessProfile : null);
            var volGo = new GameObject("PostProcessVolume");
            volGo.transform.SetParent(transform, false);
            postVolume = volGo.AddComponent<Volume>();
            postVolume.isGlobal = true;
            postVolume.priority = 1f;
            if (postProfile) postVolume.sharedProfile = postProfile;

            float pitchDeg = theme && theme.cameraPitchDeg > 10f ? theme.cameraPitchDeg : CameraPitchDeg;
            cameraHomeRot = Quaternion.Euler(pitchDeg, 0, 0);
            rig.transform.rotation = cameraHomeRot;
            FitCamera();

            // Key directional light (driven by active BackgroundTheme in Dream, or theme.sunlight in Dungeon)
            keyLight = new GameObject("Key light").AddComponent<Light>();
            keyLight.transform.SetParent(transform, false);
            keyLight.type = LightType.Directional;
            keyLight.color = theme.sunlight;
            keyLight.intensity = theme.intensity;
            keyLight.shadows = LightShadows.None;
            keyLight.transform.rotation = Quaternion.Euler(theme.lightAngles);
        }

        void FitCamera()
        {
            float pitchDeg = theme && theme.cameraPitchDeg > 10f ? theme.cameraPitchDeg : CameraPitchDeg;
            float sideMargin = theme && theme.cameraSideMargin > .1f ? theme.cameraSideMargin : .82f;
            cameraHomeRot = Quaternion.Euler(pitchDeg, 0f, 0f);

            float aspect = Mathf.Clamp(view.aspect, .1f, MaxFitAspect);
            float tanHalfFov = Mathf.Tan(CameraFovDeg * .5f * Mathf.Deg2Rad);
            float sinPitch = Mathf.Sin(pitchDeg * Mathf.Deg2Rad);
            float cosPitch = Mathf.Cos(pitchDeg * Mathf.Deg2Rad);

            // Frame 3, 5, and 7 column chapters cleanly (width 3 stays sleek in sky; width 7 fits edge-to-edge)
            float adjustedMargin = rules.Columns >= 7 ? sideMargin * .68f : sideMargin;
            float halfWidthAtKnight = Mathf.Max(2.90f, rules.Columns * .5f + adjustedMargin);
            float depthAtKnight = halfWidthAtKnight / (tanHalfFov * aspect);
            float rowViewportHeight = sinPitch / (2f * depthAtKnight * tanHalfFov);
            float knightViewportY = Mathf.Clamp(.055f + 1.55f * rowViewportHeight, .14f, .21f);

            float focusZ = (.5f - knightViewportY) * (2f * depthAtKnight * tanHalfFov) / sinPitch;
            float camDistance = depthAtKnight + focusZ * cosPitch;
            Vector3 homeForward = cameraHomeRot * Vector3.forward;
            cameraHome = new Vector3(0f, 0f, focusZ) - homeForward * camDistance;
        }

        void OnEnable() => press?.Enable();
        void OnDisable()
        {
            press?.Disable();
            buffered = false;
        }

        void EnterMainMenu()
        {
            DetachSession();
            session = null;
            jumping = buffered = pendingEnd = summary = courageArmed = false;
            inIntro = inDeathOrbit = false;
            inMimicPhase = false;
            currentMimicConfidence = 0;
            mapPointerDown = mapDragging = false;

            screen = GameScreen.MainMenu;
            menuMusic?.SetActive(true);
            levelMap?.SetVisible(false);
            ribbon?.SetVisible(true);
            ribbon?.SetKnightVisible(false);
            ribbon?.SetMimicPhase(false);
            ApplyThemeEnvironment();
            // Elevate sky clouds/islands slightly for the shallow 21-deg Main Menu flyover pitch!
            skyBackdrop?.SetMapMode(false, 0f, offsetY: 5.4f);
            ResetScenicMenuRibbon();

            hud.OpenSettings(false);
            hud.SetScreen(GameScreen.MainMenu);
            hud.SyncMainMenu(progressStore.Data, chapter1.Count);
            hud.SetHeroName(HeroCatalog.Get(story.Data.Captain).NameRu);
            ApplyMenuFlyoverCamera(0f);
            skyBackdrop?.Tick(view, 0f, menuScroll, 0f);
        }

        void ResetScenicMenuRibbon()
        {
            if (ribbon == null) return;
            menuFlyClock = 0f;
            menuScroll = 2f;
            menuNextScenicRow = 0;
            ribbon.ResetRows(2026);
            ribbon.SetMimicPhase(false);
            ribbon.SetStartPulse(false);
            FeedScenicMenuRows();
            ribbon.Pose(rules.Columns * .5f - .5f, menuScroll, 0f, 0f, menuScroll);
        }

        void FeedScenicMenuRows()
        {
            if (ribbon == null) return;
            int targetAhead = Mathf.CeilToInt(menuScroll) + 18;
            while (menuNextScenicRow <= targetAhead)
            {
                int mask = 0;
                // Tasteful sparse golden diamonds scattered along the surreal floating chessboard
                if (menuNextScenicRow >= 2 && (menuNextScenicRow % 3 == 0))
                {
                    int col = (menuNextScenicRow * 2 + 1) % rules.Columns;
                    mask = 1 << col;
                }
                ribbon.SpawnRow(new RowData(menuNextScenicRow, mask, WavePhase.Calm, 0, 0, rules.Columns));
                menuNextScenicRow++;
            }
            ribbon.SweepBefore(Mathf.Max(0, Mathf.FloorToInt(menuScroll) - 3));
        }

        void EnterLevelMap(int? focusIndex = null)
        {
            DetachSession();
            session = null;
            jumping = buffered = pendingEnd = summary = courageArmed = false;
            inIntro = inDeathOrbit = false;
            inMimicPhase = false;
            currentMimicConfidence = 0;
            mapPointerDown = mapDragging = false;

            screen = GameScreen.LevelMap;
            menuMusic?.SetActive(false);
            ribbon?.SetVisible(false);

            // Level Map always presents the 20 floating Chapter 1 islands in the Dream sky!
            BackgroundTheme mapBg = (dreamThemeAsset && dreamThemeAsset.backgroundTheme)
                ? dreamThemeAsset.backgroundTheme
                : ActiveBackground;
            if (mapBg != null)
            {
                skyBackdrop?.ApplyBackground(mapBg, keyLight, fastMode);
                if (view) view.backgroundColor = mapBg.abyssSkyColor;
            }

            levelMap.SyncProgress(chapter1, progressStore.Data);
            int focus = focusIndex ?? (activeLevelIndex >= 0 ? activeLevelIndex : progressStore.GetCurrentLevelIndex(chapter1));
            levelMap.SelectIsland(focus, scrollToIt: true);
            levelMap.FocusIsland(focus, instant: true);
            levelMap.SetVisible(true);
            skyBackdrop?.SetMapMode(true, levelMap.ScrollZ);

            hud.OpenSettings(false);
            hud.SetScreen(GameScreen.LevelMap);
            hud.SyncLevelMap(chapter1, progressStore.Data, levelMap.SelectedIndex, levelMap.CurrentFrontierIndex);

            levelMap.Tick(0f);
            levelMap.GetCameraPose(out Vector3 mPos, out Quaternion mRot, out float mFov);
            view.transform.SetPositionAndRotation(mPos, mRot);
            view.fieldOfView = mFov;
            Shader.SetGlobalVector(HeroPosGlobalProp, new Vector4(0f, 0f, levelMap.ScrollZ, 0f));
            skyBackdrop?.Tick(view, 0f, levelMap.ScrollZ * .35f, 0f);
            hud.UpdateLevelMapBadges(levelMap, view);
        }

        void StartLevel(int index, bool skipIntro = false)
        {
            if (chapter1 == null || chapter1.Count == 0) return;
            activeLevelIndex = Mathf.Clamp(index, 0, chapter1.Count - 1);
            activeLevel = chapter1[activeLevelIndex];
            EnterRun(skipIntro);
        }

        void StartEndless(bool skipIntro = false)
        {
            activeLevel = null;
            activeLevelIndex = -1;
            EnterRun(skipIntro);
        }

        public void StartStoryRun(LevelDefinition level, HeroClass hero)
        {
            if (level == null) throw new ArgumentNullException(nameof(level));
            if (storyRunHero.HasValue) throw new InvalidOperationException("A story run is already active.");
            level.Validate();

            storyRunHero = hero;
            activeLevel = level;
            activeLevelIndex = -1;
            EnterRun(skipIntro: false);
        }

        void EnterRun(bool skipIntro)
        {
            if (activeLevel != null && rules.Columns != activeLevel.Columns)
            {
                rules.Columns = activeLevel.Columns;
                RebuildRibbonForColumns(rules.Columns);
            }
            RefreshHero();
            levelMap?.SetVisible(false);
            ribbon?.SetVisible(true);
            ribbon?.SetKnightVisible(true);
            ApplyThemeEnvironment();
            skyBackdrop?.SetMapMode(false, 0f);
            screen = GameScreen.Playing;
            menuMusic?.SetActive(false);
            hud.SetScreen(GameScreen.Playing);
            Restart(skipIntro: skipIntro);
        }

        // The hero is chosen between runs: rebuild the ribbon only when the choice really changed.
        void RefreshHero()
        {
            if (ribbon.HeroKey.Length > 0 && ribbon.HeroKey != ActiveHero.Key) RebuildRibbonForColumns(rules.Columns);
        }

        void SetPaused(bool paused)
        {
            if (paused)
            {
                if (screen != GameScreen.Playing || pendingEnd || summary) return;
                screen = GameScreen.Paused;
                buffered = false;
                hud.SyncPause(activeLevel, storyRunHero.HasValue);
                hud.SetScreen(GameScreen.Paused);
            }
            else if (screen == GameScreen.Paused)
            {
                screen = GameScreen.Playing;
                hud.SetScreen(GameScreen.Playing);
            }
        }

        void Restart(bool skipIntro = false)
        {
            DetachSession();
            jumping = buffered = pendingEnd = summary = courageArmed = false;
            lastRunWasNewRecord = false;
            inMimicPhase = false;
            currentMimicConfidence = 0;
            jumpProgress = 0;
            landBouncing = false;
            landBounceElapsed = 0f;
            readRecoilDuration = 0f;
            readRecoilElapsed = 0f;
            shakeRemaining = 0f;
            waitingSeconds = 0;
            firstMoveMs = -1;
            runFpsFrames = fpsBucketFrames = 0;
            runFpsSeconds = fpsBucketSeconds = 0;
            runMinFps = float.PositiveInfinity;

            // Start cinematic fly-in (1.25s, gameplay taps locked until complete!)
            inIntro = !skipIntro;
            introTime = skipIntro ? IntroDuration : 0f;
            inDeathOrbit = false;
            deathOrbitTime = 0f;
            dramaticSlowRemaining = 0f;
            dramaticPushBlend = 0f;
            courageZoomBlend = 0f;
            courageBoostRemaining = 0f;

            hud.Reset();
            hud.SetScreen(GameScreen.Playing);
            hud.ShowTutorial(skipIntro); // Shown right after intro fly-in finishes
            liveRows.Clear();
            hasLastWindow = false;
            int runSeed = activeLevel != null ? activeLevel.Seed : Random.Range(0, int.MaxValue);
            currentRunSeed = runSeed;
            ribbon.ResetRows(runSeed);
            scroll = 0;
            FitCamera();
            view.transform.SetPositionAndRotation(cameraHome, cameraHomeRot);
            view.fieldOfView = CameraFovDeg;
            ribbon.Pose(rules.Columns / 2, 0, 0, 0, 0);

            // Core 0.6.0: launch either Chapter 1 LevelDefinition or Endless session!
            session = activeLevel != null
                ? activeLevel.CreateSession(profile, rules, runsPlayed: profile.RunsPlayed)
                : new GameSession(runSeed, profile, rules, runsPlayed: profile.RunsPlayed);
            bool withEnemies = activeLevel == null || activeLevel.Mechanics.Energy;
            GameSession spender = session;
            enemies.Begin(runSeed, withEnemies, () => spender.Energy, cost => spender.SpendEnergy(cost));
            session.OnRowSpawned += HandleRowSpawned;
            session.OnWindowStarted += ShowMoves;
            session.OnMoved += BeginJump;
            session.OnGameOver += GameOver;
            if (storyRunHero.HasValue) StorySessionStarted?.Invoke(session);
            session.Start();
            scroll = Mathf.Max(session.Horse.Row, session.TapePosition + rules.StartLead);
            ribbon.Pose(session.Horse.Col, session.Horse.Row, 0, 0, scroll);
            ribbon.UpdateMarkVisibility(session.Horse, snapReveal: true);
            ribbon.SetStartPulse(skipIntro);
            ApplyCameraPose(0f); // Position immediately at intro start frame
            skyBackdrop?.Tick(view, 0f, scroll, ribbon.MimicTintBlend);
            UpdateStatus();
            if (skipIntro) PlaceTutorial();
#if DEVELOPMENT_BUILD
            Debug.Log($"RideSession mode={(activeLevel != null ? activeLevel.Id : "endless")} seed={runSeed} cols={rules.Columns} runsPlayed={profile.RunsPlayed} newbie={session.IsNewbieRun}");
#endif
        }

        void HandleRowSpawned(RowData data)
        {
            liveRows[data.Index] = data;
            if (liveRows.Count > 28)
            {
                int minKeep = data.Index - 24;
                var stale = new List<int>(4);
                foreach (int k in liveRows.Keys)
                    if (k < minKeep) stale.Add(k);
                for (int i = 0; i < stale.Count; i++) liveRows.Remove(stale[i]);
            }
            ribbon.SpawnRow(data);
            enemies.RowSpawned(data);
        }

        void ShowMoves(WindowInfo window)
        {
            // A new window means the last jump has landed (or timed out): resolve the enemy turn first.
            enemies.NextTurn(session.Horse, session.SweepRow, theme);
            if (!session.IsRunning) return;
            lastWindow = window;
            hasLastWindow = true;
            courageArmed = false;
            bool enteringMimic = window.Phase == WavePhase.Mimic;
            if (enteringMimic && !inMimicPhase)
            {
                PlaySfx(theme.mimicEnter ? theme.mimicEnter : audioSynth.MimicEnter, .72f, 1f);
            }
            inMimicPhase = enteringMimic;
            ribbon.SetMimicPhase(inMimicPhase);

            var moves = session.GetLegalMoves();
            ribbon.ShowMoves(moves, window.IsFork, window.IsOpenPrediction ? window.OpenPrediction : null);
            ribbon.UpdateMarkVisibility(session.Horse, snapReveal: session.InputLog.Count == 0);
            if (window.IsMimic && !window.IsOpenPrediction && !sawClosedMimicFork)
            {
                sawClosedMimicFork = true;
                ribbon.ShowClosedFork(moves, cameraHomeRot);
            }
            currentMimicConfidence = window.MimicConfidencePercent;
            SyncPhaseBackdrop();
#if DEVELOPMENT_BUILD
            LogWindowMoves(window, moves);
#endif
        }

#if DEVELOPMENT_BUILD
        void LogWindowMoves(WindowInfo window, System.Collections.Generic.IReadOnlyList<LegalMove> moves)
        {
            // Temporarily evaluate against home camera pose if intro is still playing (window 0)
            Vector3 savedPos = view.transform.position;
            Quaternion savedRot = view.transform.rotation;
            float savedFov = view.fieldOfView;
            if (inIntro)
            {
                view.transform.SetPositionAndRotation(cameraHome, cameraHomeRot);
                view.fieldOfView = CameraFovDeg;
            }
            var sb = new System.Text.StringBuilder();
            sb.Append($"RideWin idx={window.Index} phase={window.Phase} fork={window.IsFork} mimic={window.IsMimic} open={window.IsOpenPrediction} openDir={(window.IsOpenPrediction ? window.OpenPrediction.Value.ToString() : "None")} conf={window.MimicConfidencePercent} moves=");
            for (int i = 0; i < moves.Count; i++)
            {
                var m = moves[i];
                Vector3 sp = view.WorldToScreenPoint(ribbon.LandingPoint(m.Target));
                int sx = Mathf.RoundToInt(sp.x);
                int sy = Mathf.RoundToInt(Screen.height - sp.y);
                if (i > 0) sb.Append(';');
                sb.Append($"{m.Dir}:{(m.HasMark ? 1 : 0)}:{sx},{sy}");
            }
            if (inIntro)
            {
                view.transform.SetPositionAndRotation(savedPos, savedRot);
                view.fieldOfView = savedFov;
            }
            Debug.Log(sb.ToString());
        }
#endif

        void Tap(InputAction.CallbackContext context)
        {
            if (context.control.device is not Pointer pointer || heroSelect.IsVisible || screen == GameScreen.Campaign) return;
            Vector2 position = pointer.position.ReadValue();
            if (hud.IsSettingsOpen)
            {
                PlaySfx(audioSynth.UiClick, .6f, 1f);
                HandleSettingsAction(hud.HandleSettingsTap(position));
                return;
            }

            if (screen == GameScreen.MainMenu)
            {
                HandleMenuAction(hud.HandleMenuTap(position));
                return;
            }

            // LevelMap handles press/drag/release cleanly in UpdateLevelMapPointer()
            if (screen == GameScreen.LevelMap)
                return;

            if (screen == GameScreen.Paused || screen == GameScreen.LevelComplete || screen == GameScreen.LevelFailed)
            {
                HandleMenuAction(hud.HandleMenuTap(position));
                return;
            }

            if (screen == GameScreen.EndlessSummary)
            {
                if (hud.IsEndlessMenuTap(position))
                {
                    PlaySfx(audioSynth.UiClick, .6f, 1f);
                    EnterMainMenu();
                }
                else if (hud.IsExportTap(position))
                {
                    PlaySfx(audioSynth.UiClick, .6f, 1f);
                    bool exported = stats.TryExport();
                    hud.ShowExportResult(exported);
                }
                else
                {
                    PlaySfx(audioSynth.UiClick, .6f, 1f);
                    StartEndless();
                }
                return;
            }

            // In-game Gear icon -> Pause menu (Settings live in Main Menu!)
            if (hud.IsSettingsButtonTap(position))
            {
                PlaySfx(audioSynth.UiClick, .65f, 1f);
                SetPaused(true);
                return;
            }

            // Input locked during start cinematic fly-in and during end orbit!
            if (inIntro || pendingEnd) return;
            if (jumping)
            {
                queuedTap = position;
                queuedDir = null;
                expires = context.time + BufferSeconds;
                buffered = true;
                return;
            }
            TryMoveAt(position);
        }

        void HandleMenuAction(MenuAction action)
        {
            if (action == MenuAction.None) return;
            PlaySfx(audioSynth.UiClick, .65f, 1f);
            switch (action)
            {
                case MenuAction.PlayCampaign:
                    OpenCampaign();
                    break;
                case MenuAction.PlayEndless:
                    StartEndless();
                    break;
                case MenuAction.OpenSettings:
                    OpenSettings(true);
                    break;
                case MenuAction.ChooseHero:
                    heroSelect.Show(story.Data);
                    break;
                case MenuAction.QuitGame:
                    Application.Quit();
                    break;
                case MenuAction.BackToMenu:
                    if (storyRunHero.HasValue)
                    {
                        SetPaused(false);
                        session.Quit();
                    }
                    else EnterMainMenu();
                    break;
                case MenuAction.StartSelectedLevel:
                    if (levelMap != null && progressStore.Data.IsUnlocked(chapter1, levelMap.SelectedIndex))
                        StartLevel(levelMap.SelectedIndex);
                    break;
                case MenuAction.ResumeGame:
                    SetPaused(false);
                    break;
                case MenuAction.RetryRun:
                    if (storyRunHero.HasValue) EnterRun(skipIntro: true);
                    else if (activeLevel != null && activeLevelIndex >= 0) StartLevel(activeLevelIndex, skipIntro: true);
                    else StartEndless(skipIntro: true);
                    break;
                case MenuAction.OpenLevelMap:
                    EnterLevelMap(activeLevelIndex >= 0 ? (int?)activeLevelIndex : null);
                    break;
                case MenuAction.NextLevel:
                    if (activeLevelIndex + 1 < chapter1.Count)
                        StartLevel(activeLevelIndex + 1);
                    else
                        EnterLevelMap(activeLevelIndex);
                    break;
            }
        }

        void OpenCampaign()
        {
            if (!campaign)
            {
                var host = new GameObject(nameof(CampaignDirector));
                host.transform.SetParent(transform, false);
                campaign = host.AddComponent<CampaignDirector>();
                campaign.AutoStartOnPlay = false;
                campaign.BoardRunStarter = StartCampaignBoard;
                campaign.OnCampaignCancelled += EnterMainMenu;
                campaign.OnCampaignCompleted += _ => EnterMainMenu();
                campaign.OnCutsceneStarted += _ => view.enabled = false;
                campaign.OnChapterStarted += _ => view.enabled = true;
            }

            ShowCampaignBackdrop();
            campaign.StartCampaign();
        }

        void ShowCampaignBackdrop()
        {
            screen = GameScreen.Campaign;
            menuMusic?.SetActive(false);
            hud.SetScreen(screen);
        }

        void StartCampaignBoard(string levelId, Action<RunSummary> onCompleted)
        {
            LevelDefinition level = chapter1.Find(candidate => candidate.Id == levelId);
            if (level == null)
                throw new InvalidOperationException($"Unknown campaign board: {levelId}");

            if (AuctionRewards.ConsumeRunHint(campaign.State))
            {
                level = level.Clone();
                level.Mechanics.Mimic = MimicMode.Open;
            }

            StoryRunFinished += Complete;
            StartStoryRun(level, campaign.State.Captain);

            void Complete(RunSummary run)
            {
                StoryRunFinished -= Complete;
                onCompleted(run);
            }
        }

        void HeroChosen(HeroClass hero)
        {
            story.Save();
            hud.SetHeroName(HeroCatalog.Get(hero).NameRu);
        }

        void UpdateLevelMapPointer()
        {
            if (screen != GameScreen.LevelMap || hud.IsSettingsOpen || levelMap == null) return;

            var mouse = Mouse.current;
            if (mouse != null)
            {
                float wheelY = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(wheelY) > .01f)
                    levelMap.SetScrollTarget(levelMap.ScrollZ + wheelY * .018f);
            }

            var ptr = Pointer.current;
            if (ptr == null) return;
            Vector2 pos = ptr.position.ReadValue();
            bool pressed = ptr.press.isPressed;

            if (pressed && !mapPointerDown)
            {
                mapPointerDown = true;
                mapDragging = false;
                mapPointerDownPos = mapPointerLastPos = pos;
            }
            else if (pressed && mapPointerDown)
            {
                Vector2 delta = pos - mapPointerLastPos;
                mapPointerLastPos = pos;
                if (!mapDragging && !hud.IsPointOnMapChrome(mapPointerDownPos) && Vector2.Distance(pos, mapPointerDownPos) > 12f)
                {
                    mapDragging = true;
                    levelMap.BeginDrag();
                }
                if (mapDragging)
                    levelMap.DragByPixels(delta.y, Screen.height);
            }
            else if (!pressed && mapPointerDown)
            {
                bool wasDragging = mapDragging;
                mapPointerDown = false;
                mapDragging = false;
                if (wasDragging)
                {
                    levelMap.EndDrag();
                    return;
                }

                // Clean tap on Level Map UI or a 3D floating island
                MenuAction act = hud.HandleMenuTap(pos);
                if (act != MenuAction.None)
                {
                    HandleMenuAction(act);
                    return;
                }

                if (hud.TryPickMapBadge(pos, out int idx) || levelMap.TryPickIsland(view, pos, out idx))
                {
                    bool unlocked = progressStore.Data.IsUnlocked(chapter1, idx);
                    if (unlocked && idx == levelMap.SelectedIndex)
                    {
                        PlaySfx(audioSynth.UiClick, .72f, 1.08f);
                        StartLevel(idx);
                    }
                    else
                    {
                        PlaySfx(audioSynth.UiClick, .55f, unlocked ? 1f : .72f);
                        levelMap.SelectIsland(idx, scrollToIt: true);
                        if (!unlocked) levelMap.NudgeLockedIsland(idx);
                        hud.SyncLevelMap(chapter1, progressStore.Data, levelMap.SelectedIndex, levelMap.CurrentFrontierIndex);
                    }
                }
            }
        }

        void HandleSettingsAction(SettingsAction action)
        {
            switch (action)
            {
                case SettingsAction.Close:
                    OpenSettings(false);
                    break;
                case SettingsAction.ThemeDream:
                    if (dreamThemeAsset)
                    {
                        PlayerPrefs.SetInt(PrefThemeIsDream, 1);
                        PlayerPrefs.Save();
                        SetTheme(dreamThemeAsset);
                        if (screen == GameScreen.MainMenu) ResetScenicMenuRibbon();
                    }
                    break;
                case SettingsAction.ThemeDungeon:
                    if (dungeonThemeAsset)
                    {
                        PlayerPrefs.SetInt(PrefThemeIsDream, 0);
                        PlayerPrefs.Save();
                        SetTheme(dungeonThemeAsset);
                        if (screen == GameScreen.MainMenu) ResetScenicMenuRibbon();
                    }
                    break;
                case SettingsAction.PresetJelly:
                    PlayerPrefs.SetInt(PrefTilePreset, 0);
                    PlayerPrefs.Save();
                    SetTilePreset(0);
                    break;
                case SettingsAction.PresetHoney:
                    PlayerPrefs.SetInt(PrefTilePreset, 1);
                    PlayerPrefs.Save();
                    SetTilePreset(1);
                    break;
                case SettingsAction.BackgroundNext:
                    CycleBackgroundTheme();
                    break;
                case SettingsAction.QualityHigh:
                    SetManualQualityMode(false);
                    break;
                case SettingsAction.QualityFast:
                    SetManualQualityMode(true);
                    break;
                case SettingsAction.IntroOn:
                    SetShowIntro(true);
                    break;
                case SettingsAction.IntroOff:
                    SetShowIntro(false);
                    break;
                case SettingsAction.Width3:
                    SetBoardWidth(3);
                    break;
                case SettingsAction.Width5:
                    SetBoardWidth(5);
                    break;
                case SettingsAction.Width7:
                    SetBoardWidth(7);
                    break;
            }
        }

        void SetManualQualityMode(bool nextFast)
        {
            qualityUserManual = true;
            qualityAutoChecked = true;
            PlayerPrefs.SetInt(PrefQualityManual, 1);
            PlayerPrefs.SetInt(PrefFastMode, nextFast ? 1 : 0);
            PlayerPrefs.Save();
            ApplyQualityMode(nextFast, "manual", 0f);
        }

        void TryMoveAt(Vector2 position)
        {
            var moves = session.GetLegalMoves();
            if (moves.Count == 0) return;
            Ray ray = view.ScreenPointToRay(position);
            var board = new Plane(transform.up, transform.position);
            if (!board.Raycast(ray, out float distance)) return;
            Cell target = ribbon.CellAt(ray.GetPoint(distance));
            for (int i = 0; i < moves.Count; i++)
            {
                var move = moves[i];
                if (move.Target != target) continue;
                TryHeroMove(move.Dir);
                return;
            }
        }

        bool TryHeroMove(JumpDir dir)
        {
            var moves = session.GetLegalMoves();
            bool legal = false;
            for (int i = 0; i < moves.Count; i++) legal |= moves[i].Dir == dir;
            if (!legal || !enemies.TryBeginJump()) return false;
            if (!session.IsRunning) return false; // the glue took the last energy
            return session.TryMove(dir).Landed;
        }

        // Left to right on the board: A W S D, or arrows left, up, down, right.
        static bool TryReadMoveKey(Keyboard kb, out JumpDir dir)
        {
            dir = JumpDir.WideLeft;
            if (kb.aKey.wasPressedThisFrame || kb.leftArrowKey.wasPressedThisFrame) return true;
            dir = JumpDir.LongLeft;
            if (kb.wKey.wasPressedThisFrame || kb.upArrowKey.wasPressedThisFrame) return true;
            dir = JumpDir.LongRight;
            if (kb.sKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame) return true;
            dir = JumpDir.WideRight;
            return kb.dKey.wasPressedThisFrame || kb.rightArrowKey.wasPressedThisFrame;
        }

        void ReadKeyboard()
        {
            var kb = Keyboard.current;
            if (kb == null || heroSelect.IsVisible || screen == GameScreen.Campaign) return;
            if (kb.escapeKey.wasPressedThisFrame)
            {
                HandleEscape();
                return;
            }
            if (screen != GameScreen.Playing || session == null || inIntro || pendingEnd || IsSettingsOpen) return;
            if (!TryReadMoveKey(kb, out JumpDir dir)) return;
            if (jumping)
            {
                queuedDir = dir;
                expires = InputState.currentTime + BufferSeconds;
                buffered = true;
                return;
            }
            TryHeroMove(dir);
        }

        void HandleEscape()
        {
            if (IsSettingsOpen) OpenSettings(false);
            else if (screen == GameScreen.Playing) SetPaused(true);
            else if (screen == GameScreen.Paused) SetPaused(false);
            else if (screen == GameScreen.LevelComplete || screen == GameScreen.LevelFailed)
                HandleMenuAction(MenuAction.OpenLevelMap);
            else if (screen == GameScreen.LevelMap || screen == GameScreen.EndlessSummary)
                HandleMenuAction(MenuAction.BackToMenu);
        }

        void BeginJump(MoveResult result)
        {
            if (!result.Landed) return;
            if (firstMoveMs < 0)
            {
                firstMoveMs = (long)(waitingSeconds * 1000);
                ribbon.SetStartPulse(false);
            }
            hud.ShowTutorial(session.InputLog.Count < 3);
            flight = result;
            jumpProgress = 0;
            landBouncing = false;
            landBounceElapsed = 0f;
            readRecoilDuration = 0f;
            readRecoilElapsed = 0f;
            jumping = true;
            courageArmed |= result.CourageTriggered;
            ribbon.ShowMoves(session.GetLegalMoves(), false);
            ribbon.SetKnightHeading(result.From, result.To);
            ribbon.ShowJumpTrajectory(result.From, result.To);
            currentMimicConfidence = 0;
            SyncPhaseBackdrop();
            // Frame-exact tap/takeoff click placeholder SFX
            AudioClip clickClip = juice.useProceduralPlaceholders ? audioSynth.TapClick : theme.jump;
            PlaySfx(clickClip, juice.clickVolume, 1f);
        }

        void GameOver(RunSummary run)
        {
            profile.RecordRun(session);
            SaveProfile();
            if (storyRunHero.HasValue) pendingStorySummary = run;
            else lastRunWasNewRecord = progressStore.Record(session);
            ComputeRunFps(out float avgFps, out float minFps);
            if (!stats.Record(run, firstMoveMs, avgFps, minFps))
                hud.ShowStatsSaveError();
            pendingEnd = true;
            buffered = false;
            inMimicPhase = false;
            currentMimicConfidence = 0;
            ribbon.SetStartPulse(false);
            ribbon.SetMimicPhase(false);
            hud.ShowTutorial(false);
            ribbon.HideClosedFork();
            ribbon.ShowMoves(session.GetLegalMoves(), false);
            SyncPhaseBackdrop();
            if (!jumping) BeginDeathOrbit();
        }

        void BeginDeathOrbit()
        {
            if (inDeathOrbit || summary) return;
            inDeathOrbit = true;
            deathOrbitTime = 0f;
        }

        void SampleRunFps(float unscaledDt)
        {
            if (unscaledDt <= 0f || unscaledDt > .5f) return;
            runFpsFrames++;
            runFpsSeconds += unscaledDt;
            fpsBucketFrames++;
            fpsBucketSeconds += unscaledDt;
            if (fpsBucketSeconds >= FpsBucketSeconds)
            {
                float bucketFps = fpsBucketFrames / fpsBucketSeconds;
                if (bucketFps < runMinFps) runMinFps = bucketFps;
                fpsBucketFrames = 0;
                fpsBucketSeconds = 0f;
            }
        }

        void ComputeRunFps(out float avgFps, out float minFps)
        {
            avgFps = runFpsSeconds > 0f ? runFpsFrames / runFpsSeconds : 0f;
            if (fpsBucketSeconds >= .2f)
            {
                float tailFps = fpsBucketFrames / fpsBucketSeconds;
                if (tailFps < runMinFps) runMinFps = tailFps;
            }
            minFps = float.IsFinite(runMinFps) ? Mathf.Min(runMinFps, avgFps) : avgFps;
        }

        void FinishStoryRun()
        {
            RunSummary run = pendingStorySummary;
            pendingStorySummary = null;
            storyRunHero = null;
            inDeathOrbit = false;

            if (campaign && campaign.IsAwaitingBoardRun)
            {
                DetachSession();
                session = null;
                ShowCampaignBackdrop();
            }
            else EnterMainMenu();

            StoryRunFinished?.Invoke(run);
        }

        void ShowSummary()
        {
            inDeathOrbit = false;
            summary = true;

            if (session != null && session.IsLevel && session.LevelResult != null && activeLevel != null)
            {
                LevelResult lr = session.LevelResult;
                if (lr.Completed)
                {
                    screen = GameScreen.LevelComplete;
                    hud.ShowLevelComplete(activeLevel, activeLevelIndex, lr, lastRunWasNewRecord, activeLevelIndex + 1 < chapter1.Count);
                }
                else
                {
                    screen = GameScreen.LevelFailed;
                    hud.ShowLevelFailed(activeLevel, activeLevelIndex, lr, session.Summary);
                    PlaySfx(audioSynth.LevelFailTone, .75f, 1f);
                }
            }
            else
            {
                screen = GameScreen.EndlessSummary;
                hud.End(session.Summary);
                Sound(theme.end);
            }
#if DEVELOPMENT_BUILD
            Debug.Log($"RideDossier screen={screen} score={session.Summary.Score} moves={session.Summary.MovesTotal} read={session.Summary.ReadCount} fooled={session.Summary.FooledCount}");
#endif
        }

        void Sound(AudioClip clip) => PlaySfx(clip, 1f, 1f);

        void SyncPhaseBackdrop()
        {
            float blend = ribbon.MimicTintBlend;
            Color hudBg = Color.Lerp(backgroundCalm, backgroundMimic, blend);
            Color fog = Color.Lerp(fogCalm, fogMimic, blend);
            if (!theme.floatingBoard || ActiveBackground == null)
                view.backgroundColor = fog;
            else
                view.backgroundColor = Color.Lerp(ActiveBackground.abyssSkyColor, ActiveBackground.mimicTintColor, blend * .45f);
            RenderSettings.fogColor = fog;
            hud.SetMimicEye(currentMimicConfidence, inMimicPhase, hudBg);
        }

        void CheckLiveThemeSwitches()
        {
            if (theme && theme != appliedTheme)
                SetTheme(theme);
            if (tilePresetIndex != appliedPresetIndex)
                SyncTilePresetVisuals(tilePresetIndex);
            BackgroundTheme desiredBg = ActiveBackground;
            if (desiredBg != appliedBackground)
                ApplyThemeEnvironment();

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.digit1Key.wasPressedThisFrame) SetTilePreset(0);
                else if (kb.digit2Key.wasPressedThisFrame) SetTilePreset(1);
                else if (kb.pKey.wasPressedThisFrame) CycleTilePreset();
                else if (kb.tKey.wasPressedThisFrame) ToggleTheme();
            }
#endif
        }

        void Update()
        {
            CheckLiveThemeSwitches();
            ReadKeyboard();
            float rawDt = Time.deltaTime;
            float unscaledDt = Time.captureFramerate > 0 ? Time.deltaTime : Time.unscaledDeltaTime;
            menuMusic?.Tick(unscaledDt);
            SampleQualityAutoGuard(unscaledDt);
            FitCamera();

            // ---- Main Menu: slow scenic flyover across the sunlit Dream world
            if (screen == GameScreen.MainMenu)
            {
                menuFlyClock += unscaledDt;
                menuScroll += unscaledDt * .72f;
                FeedScenicMenuRows();
                ribbon.Pose(rules.Columns * .5f - .5f, menuScroll, 0f, 0f, menuScroll);
                ApplyMenuFlyoverCamera(unscaledDt);
                ribbon.AnimateVisuals(unscaledDt);
                skyBackdrop?.Tick(view, unscaledDt, menuScroll, 0f);
                hud.Animate(unscaledDt);
#if DEVELOPMENT_BUILD
                hud.SampleFps(unscaledDt, "menu");
#endif
                return;
            }

            // ---- 3D Level Map: 20 floating Chapter 1 islands + smooth camera scroll
            if (screen == GameScreen.LevelMap)
            {
                UpdateLevelMapPointer();
                levelMap.Tick(unscaledDt);
                levelMap.GetCameraPose(out Vector3 mPos, out Quaternion mRot, out float mFov);
                view.transform.SetPositionAndRotation(mPos, mRot);
                view.fieldOfView = mFov;
                Shader.SetGlobalVector(HeroPosGlobalProp, new Vector4(0f, 0f, levelMap.ScrollZ, 0f));
                skyBackdrop?.SetMapMode(true, levelMap.ScrollZ);
                skyBackdrop?.Tick(view, unscaledDt, levelMap.ScrollZ * .35f, 0f);
                hud.UpdateLevelMapBadges(levelMap, view);
                hud.Animate(unscaledDt);
#if DEVELOPMENT_BUILD
                hud.SampleFps(unscaledDt, "map");
#endif
                return;
            }

            // ---- Paused / End overlays: keep sky & star celebration animations alive, freeze gameplay simulation
            if (screen == GameScreen.Paused || screen == GameScreen.LevelComplete
                || screen == GameScreen.LevelFailed || screen == GameScreen.EndlessSummary || IsSettingsOpen)
            {
                ApplyCameraPose(unscaledDt);
                ribbon.AnimateVisuals(0f);
                skyBackdrop?.Tick(view, unscaledDt, scroll, ribbon.MimicTintBlend);
                SyncPhaseBackdrop();
                hud.Animate(unscaledDt);
#if DEVELOPMENT_BUILD
                hud.SampleFps(unscaledDt, screen == GameScreen.Paused ? "pause" : "summary");
#endif
                return;
            }

            if (session == null) return;

            // Micro slow-motion (Mimic bite / BLUFF) & short Courage speed-up burst
            float simScale = 1f;
            if (dramaticSlowRemaining > 0f)
            {
                dramaticSlowRemaining = Mathf.Max(0f, dramaticSlowRemaining - unscaledDt);
                simScale = dramaticSlowScale;
            }
            else if (courageBoostRemaining > 0f)
            {
                courageBoostRemaining = Mathf.Max(0f, courageBoostRemaining - unscaledDt);
                float boostT = courageBoostRemaining / Mathf.Max(.05f, juice.courageBoostDuration);
                simScale = Mathf.Lerp(1f, juice.courageBoostScale, boostT * boostT);
            }
            float simDt = rawDt * simScale;

            if (inIntro)
            {
                introTime += unscaledDt;
                if (introTime >= IntroDuration)
                {
                    inIntro = false;
                    introTime = IntroDuration;
                    hud.ShowTutorial(true);
                    ribbon.SetStartPulse(true);
                    PlaceTutorial();
#if DEVELOPMENT_BUILD
                    Vector2 sPos = hud.SettingsButtonScreenCenter();
                    Debug.Log($"RideIntroDone settingsBtn={Mathf.RoundToInt(sPos.x)},{Mathf.RoundToInt(sPos.y)}");
#endif
                }
            }
            else if (!pendingEnd)
            {
                if (firstMoveMs < 0)
                    waitingSeconds += unscaledDt;
                else
                {
                    SampleRunFps(unscaledDt);
                    session.Tick(simDt);
                }
            }

            if (jumping)
            {
                float duration = rules.JumpDurationMs / 1000f;
                jumpProgress = pendingEnd && duration > 0
                    ? Mathf.Min(1, jumpProgress + simDt / duration)
                    : session.IsJumping ? session.JumpProgress : 1;
                AnimateJump();
            }
            else
            {
                if (!pendingEnd && firstMoveMs >= 0)
                {
                    scroll = Mathf.Max(session.Horse.Row, session.TapePosition + rules.StartLead);
                    ribbon.SweepBefore(Mathf.Max(session.SweepRow, session.Horse.Row - 1));
                }
                float landSquash = 0f, landHop = 0f;
                if (landBouncing)
                {
                    landBounceElapsed += simDt;
                    float bt = Mathf.Clamp01(landBounceElapsed / Mathf.Max(.04f, juice.landBounceDuration));
                    if (bt >= 1f)
                    {
                        landBouncing = false;
                    }
                    else if (bt < .34f)
                    {
                        // Phase 1: snappy compression on touchdown
                        landSquash = juice.landSquashDepth * Mathf.Sin(Mathf.PI * (bt / .34f));
                    }
                    else
                    {
                        // Phase 2: elastic upward rebound stretch + micro-hop settle
                        float r = (bt - .34f) / .66f;
                        float wave = Mathf.Sin(Mathf.PI * r);
                        landSquash = -juice.landReboundStretch * wave * (1f - r * .45f);
                        landHop = juice.landReboundHop * wave;
                    }
                }
                float poseCol = session.Horse.Col;
                float poseRow = session.Horse.Row;
                float poseTilt = 0f;
                if (readRecoilDuration > 0f)
                {
                    readRecoilElapsed += simDt;
                    float rt = Mathf.Clamp01(readRecoilElapsed / readRecoilDuration);
                    if (rt >= 1f)
                    {
                        readRecoilDuration = 0f;
                    }
                    else
                    {
                        // Snappy knockback off the opening eyelid so eye + narrowed pupil + spark suction stay unobstructed,
                        // then smooth settle back onto the sealed tile as the eyelid blinks & closes!
                        float env = rt < .16f
                            ? Mathf.SmoothStep(0f, 1f, rt / .16f)
                            : rt < .70f
                                ? 1f
                                : Mathf.SmoothStep(1f, 0f, (rt - .70f) / .30f);
                        poseCol += readRecoilOffset.x * env;
                        poseRow += readRecoilOffset.y * env;
                        landHop = Mathf.Max(landHop, .16f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(rt * 1.15f)) * env);
                        poseTilt = -12f * env;
                    }
                }
                ribbon.Pose(poseCol, poseRow, landHop, landSquash, scroll, poseTilt);
            }

            // End orbit (quick joyful settle on Level Complete; cinematic orbit on failure/endless)
            if (inDeathOrbit && dramaticSlowRemaining <= 0f)
            {
                deathOrbitTime += unscaledDt;
                float orbitLen = (session.IsLevel && session.LevelResult != null && session.LevelResult.Completed)
                    ? LevelCompleteOrbitDuration
                    : DeathOrbitDuration;
                if (deathOrbitTime >= orbitLen)
                {
                    if (pendingStorySummary != null)
                    {
                        FinishStoryRun();
                        return;
                    }
                    ShowSummary();
                }
            }

            if (shakeRemaining > 0f)
            {
                shakeRemaining = Mathf.Max(0f, shakeRemaining - unscaledDt);
                shakePhase += unscaledDt * shakeFrequency;
            }
            ApplyCameraPose(unscaledDt);

            ribbon.AnimateVisuals(simDt);
            enemies.Tick(simDt, ribbon.BoardOrigin);
            hud.EnemyStatus(enemies.Status);
            skyBackdrop?.Tick(view, unscaledDt, scroll, ribbon.MimicTintBlend);
            SyncPhaseBackdrop();
            if (!inIntro) PlaceTutorial();
            UpdateStatus();
            hud.Animate(unscaledDt);
#if DEVELOPMENT_BUILD
            hud.SampleFps(unscaledDt, summary ? "dossier" : (inIntro || firstMoveMs < 0) ? "idle" : "play");
#endif
        }

        void ApplyCameraPose(float unscaledDt)
        {
            // Smooth push-in on BLUFF / Mimic bite, smooth pull-back on Courage
            float pushTarget = dramaticSlowRemaining > 0f ? 1f : 0f;
            dramaticPushBlend = Mathf.MoveTowards(dramaticPushBlend, pushTarget, unscaledDt / (pushTarget > dramaticPushBlend ? .09f : .30f));

            bool courageActive = !pendingEnd && (courageArmed || (session != null && session.IsCourageActive));
            float courageTarget = courageActive ? 1f : 0f;
            courageZoomBlend = Mathf.MoveTowards(courageZoomBlend, courageTarget, unscaledDt / .45f);

            Vector3 homeForward = cameraHomeRot * Vector3.forward;
            Vector3 pos = cameraHome;
            Quaternion rot = cameraHomeRot;
            float fov = CameraFovDeg;

            if (inIntro)
            {
                float t = Mathf.Clamp01(introTime / IntroDuration);
                float ease = 1f - Mathf.Pow(1f - t, 3f); // Ease-out cubic glide into gameplay framing
                Vector3 lookTarget = new Vector3(0f, .25f, 3.6f);
                Vector3 introStartPos = cameraHome + new Vector3(3.1f, -2.1f, 3.6f);
                Quaternion introStartRot = Quaternion.LookRotation((lookTarget - introStartPos).normalized, Vector3.up);
                pos = Vector3.Lerp(introStartPos, cameraHome, ease);
                rot = Quaternion.Slerp(introStartRot, cameraHomeRot, ease);
                fov = Mathf.Lerp(CameraFovDeg + 5f, CameraFovDeg, ease);
            }
            else if (inDeathOrbit)
            {
                float t = Mathf.Clamp01(deathOrbitTime / DeathOrbitDuration);
                float ease = 1f - Mathf.Pow(1f - t, 3f);
                // Smooth cinematic orbit centered on knight & corridor before opening Dossier
                Vector3 lookTarget = ribbon.ActorWorldPosition + new Vector3(0f, .35f, 2.2f);
                Vector3 offset = cameraHome - lookTarget;
                Quaternion orbitYaw = Quaternion.Euler(0f, 18f * ease, 0f);
                pos = lookTarget + orbitYaw * offset + (orbitYaw * homeForward) * (2.1f * ease) + new Vector3(0f, -1.6f * ease, 0f);
                Quaternion orbitRot = Quaternion.LookRotation((lookTarget - pos).normalized, Vector3.up);
                rot = Quaternion.Slerp(cameraHomeRot, orbitRot, ease);
                fov = Mathf.Lerp(CameraFovDeg, CameraFovDeg - 2.5f, ease);
            }
            else
            {
                // Stable gameplay camera + subtle cinematic push-in (bluff/bite) or pull-back (courage)
                float pushEase = dramaticPushBlend * dramaticPushBlend * (3f - 2f * dramaticPushBlend);
                float courageEase = courageZoomBlend * courageZoomBlend * (3f - 2f * courageZoomBlend);
                pos += homeForward * (1.85f * pushEase - 1.45f * courageEase);
                fov += -3.5f * pushEase + 2.5f * courageEase;

                // Optional demo showcase close-up (active ONLY when HorseDemoCapture requests close-up jelly/honey/mimic view!)
                demoCloseUpBlend = Mathf.MoveTowards(demoCloseUpBlend, demoCloseUpTarget, unscaledDt / .45f);
                if (demoCloseUpBlend > .001f)
                {
                    float ce = demoCloseUpBlend * demoCloseUpBlend * (3f - 2f * demoCloseUpBlend);
                    Vector3 focus;
                    Vector3 closePos;
                    if (demoFocusMimic && (ribbon.TryGetActiveMimicReadState(out _, out Vector3 readPos) || ribbon.TryGetOpenMimicWorldPosition(out readPos)))
                    {
                        focus = readPos + new Vector3(0f, .22f, -.08f);
                        closePos = focus + new Vector3(0.32f, 4.35f, -3.55f);
                    }
                    else
                    {
                        focus = ribbon.ActorWorldPosition + new Vector3(0f, .18f, 1.15f);
                        closePos = focus + new Vector3(0.55f, 7.6f, -8.0f);
                    }
                    Quaternion closeRot = Quaternion.LookRotation((focus - closePos).normalized, Vector3.up);
                    pos = Vector3.Lerp(pos, closePos, ce);
                    rot = Quaternion.Slerp(rot, closeRot, ce);
                    fov = Mathf.Lerp(fov, CameraFovDeg - 3.0f, ce);
                }
            }

            if (shakeRemaining > 0f && shakeDuration > 0f)
            {
                float s = shakeRemaining / shakeDuration;
                float decay = s * s; // Sharp initial punch, smooth settle
                float sx = Mathf.Sin(shakePhase * 6.28318f) * shakeAmplitude * decay;
                float sy = Mathf.Sin(shakePhase * 8.95f + 1.1f) * (shakeAmplitude * .58f) * decay;
                pos += new Vector3(sx, sy, 0f);
                if (shakeRollDeg > .01f)
                {
                    float roll = Mathf.Sin(shakePhase * 5.2f) * shakeRollDeg * decay;
                    rot *= Quaternion.Euler(0f, 0f, roll);
                }
            }

            view.transform.SetPositionAndRotation(pos, rot);
            view.fieldOfView = fov;
        }

        void PlaceTutorial()
        {
            if (pendingEnd || inIntro || session.InputLog.Count >= 3) return;
            var moves = session.GetLegalMoves();
            if (moves.Count == 0) return;
            float top = 0;
            for (int i = 0; i < moves.Count; i++)
                top = Mathf.Max(top, view.WorldToViewportPoint(ribbon.LandingPoint(moves[i].Target)).y);
            hud.PlaceTutorial(Mathf.Min(Mathf.Max(.58f, top + .16f), hud.BoardTopViewportY - .06f));
        }

        void ApplyMenuFlyoverCamera(float unscaledDt)
        {
            // Slow surreal flyover gliding above the floating Dream board, clouds & distant islands
            float swayX = Mathf.Sin(menuFlyClock * .30f) * 1.45f;
            float hoverY = 6.9f + Mathf.Sin(menuFlyClock * .44f) * .48f;
            Vector3 pos = new Vector3(swayX, hoverY, -7.8f);
            Vector3 target = new Vector3(swayX * .22f, .55f, 8.8f);
            Quaternion rot = Quaternion.LookRotation((target - pos).normalized, Vector3.up);
            view.transform.SetPositionAndRotation(pos, rot);
            view.fieldOfView = 42f;
        }

        void UpdateStatus()
        {
            if (session == null) return;
            bool energyEnabled = activeLevel == null || activeLevel.Mechanics.Energy;
            float energyNorm = energyEnabled
                ? (float)session.Energy / Mathf.Max(1, session.MaxEnergy)
                : 1f;
            hud.Status(session.Score, energyNorm, session.FooledStreak,
                !pendingEnd && (courageArmed || session.IsCourageActive),
                energyEnabled, session.GoalType, session.GoalProgress, session.GoalTarget);
        }

        void AnimateJump()
        {
            float jumpSeconds = Mathf.Max(.05f, rules.JumpDurationMs / 1000f);
            float crouchFrac = Mathf.Clamp(juice.crouchDuration / jumpSeconds, .08f, .42f);

            float column, row, height, squash, tiltDeg;
            if (jumpProgress < crouchFrac)
            {
                // 1. Anticipation crouch (0.06s default) on origin tile before lifting off
                float c = jumpProgress / crouchFrac;
                float crouchWave = Mathf.Sin(Mathf.PI * c);
                column = flight.From.Col;
                row = flight.From.Row;
                height = 0f;
                squash = juice.crouchSquash * crouchWave;
                tiltDeg = juice.crouchLeanDeg * crouchWave;
            }
            else
            {
                // 2. Hang-time arc: snappy launch -> floaty hang near apex -> decisive landing drop
                float airT = Mathf.InverseLerp(crouchFrac, 1f, jumpProgress);
                float hang = Mathf.Clamp(juice.apexHangStrength, 0f, .70f);
                float u = Mathf.Clamp01(airT + hang * Mathf.Sin(2f * Mathf.PI * airT) / (2f * Mathf.PI));
                float arch = Mathf.Pow(Mathf.Clamp01(4f * u * (1f - u)), juice.apexPlateauPower);
                float lateral = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.18f, 1f, u));
                float forward = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, .84f, u));
                column = Mathf.Lerp(flight.From.Col, flight.To.Col, lateral);
                row = Mathf.Lerp(flight.From.Row, flight.To.Row, forward);
                height = juice.jumpArcHeight * arch;

                float speedNorm = Mathf.Abs(1f - 2f * u);
                float stretchEnv = Mathf.Sin(Mathf.PI * u);
                squash = -juice.airStretch * (.35f + .65f * speedNorm) * stretchEnv;
                tiltDeg = Mathf.Lerp(-juice.airTiltDeg, juice.airTiltDeg, u) * stretchEnv;
            }

            scroll = Mathf.Max(row, session.TapePosition + rules.StartLead);
            ribbon.SweepBefore(Mathf.Max(session.SweepRow, flight.From.Row - 1));
            ribbon.Pose(column, row, height, squash, scroll, tiltDeg);
            ribbon.SetRollProgress(jumpProgress);
            ribbon.UpdateJumpTrajectoryProgress(jumpProgress);
            if (jumpProgress < 1f) return;

            // 3. Exact touchdown frame: landing squash & rebound, tile spring/ripple, sparks, shake/slow-mo & synced SFX
            jumping = false;
            scroll = Mathf.Max(flight.To.Row, session.TapePosition + rules.StartLead);
            ribbon.SweepBefore(Mathf.Max(session.SweepRow, flight.To.Row - 1));
            ribbon.Pose(flight.To.Col, flight.To.Row, 0f, juice.landSquashDepth * .5f, scroll, 0f);
            ribbon.TriggerKnightLand();
            landBouncing = true;
            landBounceElapsed = 0f;

            // Always play weighted stone contact thud right on touchdown
            PlaySfx(juice.useProceduralPlaceholders ? audioSynth.LandThud : theme.land,
                juice.thudVolume, flight.Hit ? 1.0f : .92f);

            if (flight.Predicted)
            {
                TriggerShake(juice.biteShakeDuration, juice.biteShakeAmplitude, juice.biteShakeRollDeg, juice.biteShakeFrequency);
                TriggerSlowMo(juice.biteSlowDuration, juice.biteSlowScale);
                Vector2 drainOffset = Vector2.zero;
                if (ribbon.IsDreamEyelidMimic)
                {
                    // Gentle cosmetic recoil to the tile shoulder so the opening eyelid, narrowed pupil & spark suction
                    // stay 100% unobstructed from our 51-deg portrait camera!
                    float sideX = flight.From.Col != flight.To.Col
                        ? Mathf.Sign(flight.From.Col - flight.To.Col)
                        : (flight.To.Col >= rules.Columns / 2 ? -1f : 1f);
                    drainOffset = new Vector2(sideX * .58f, .18f);
                    readRecoilOffset = drainOffset;
                    readRecoilDuration = .64f;
                    readRecoilElapsed = 0f;
                }
                ribbon.TriggerMimicBite(flight.To, drainOffset);
                ribbon.TriggerTileImpact(flight.To, isMark: false, isStrong: false, juice,
                    ribbon.IsDreamEyelidMimic ? theme.amber : theme.danger);
                PlaySfx(juice.useProceduralPlaceholders ? audioSynth.MimicBite : theme.read, juice.biteVolume, 1f);
            }
            else if (flight.Hit)
            {
                Color flashCol = flight.IsBluff ? theme.bluffGlow
                    : flight.Fooled ? theme.amber
                    : theme.mint;
                bool strongHit = flight.Fooled || flight.IsBluff || flight.CourageTriggered;
                ribbon.ConsumeMark(flight.To, flashCol);
                ribbon.TriggerTileImpact(flight.To, isMark: true, isStrong: strongHit, juice, flashCol);

                if (flight.IsBluff)
                {
                    TriggerSlowMo(juice.bluffSlowDuration, juice.bluffSlowScale);
                    TriggerShake(juice.bluffShakeDuration, juice.bluffShakeAmplitude, juice.biteShakeRollDeg * .45f, juice.biteShakeFrequency * .9f);
                }
                else
                {
                    TriggerShake(juice.landShakeDuration, juice.landShakeAmplitude, 0f, juice.biteShakeFrequency * .8f);
                }

                // Fooled streak pitch escalation: each consecutive FOOLED rises by +1 full musical tone (+2 semitones)
                if (flight.Fooled)
                {
                    int streak = Mathf.Max(1, session.FooledStreak);
                    float semitones = Mathf.Min((streak - 1) * juice.fooledPitchStepSemitones, juice.maxFooledPitchSemitones);
                    float pitch = Mathf.Pow(2f, semitones / 12f);
                    AudioClip fooledClip = juice.useProceduralPlaceholders
                        ? (flight.IsBluff ? audioSynth.BluffChime : audioSynth.MarkChime)
                        : (flight.IsBluff ? theme.bluffSound : theme.fooledSound);
                    PlaySfx(fooledClip, juice.chimeVolume, pitch);
#if DEVELOPMENT_BUILD
                    var culture = System.Globalization.CultureInfo.InvariantCulture;
                    Debug.Log($"RideAudio event={(flight.IsBluff ? "bluff" : "fooled")} streak={streak} semitones={semitones.ToString("0.0", culture)} pitch={pitch.ToString("0.000", culture)}");
#endif
                }
                else
                {
                    AudioClip chimeClip = juice.useProceduralPlaceholders ? audioSynth.MarkChime : theme.land;
                    PlaySfx(chimeClip, juice.chimeVolume * .82f, 1f);
                }

                // Courage activation: short exhilaration speed-up + screen flash + shimmering chord
                if (flight.CourageTriggered)
                {
                    courageBoostRemaining = juice.courageBoostDuration;
                    hud.TriggerCourageFlash(juice.courageFlashDuration, juice.courageFlashAlpha);
                    PlaySfx(juice.useProceduralPlaceholders ? audioSynth.CourageChord : theme.bluffSound, juice.courageVolume, 1f);
#if DEVELOPMENT_BUILD
                    Debug.Log($"RideCourage triggered boost={juice.courageBoostScale:F2}x for {juice.courageBoostDuration:F2}s");
#endif
                }
            }
            else
            {
                ribbon.TriggerTileImpact(flight.To, isMark: false, isStrong: false, juice, theme.mint);
                TriggerShake(juice.landShakeDuration * .7f, juice.landShakeAmplitude * .65f, 0f, juice.biteShakeFrequency * .8f);
            }

            ribbon.UpdateMarkVisibility(flight.To, snapReveal: false);
            hud.Feedback(flight, view.WorldToScreenPoint(ribbon.LandingPoint(flight.To)));
#if DEVELOPMENT_BUILD
            Debug.Log($"RideLand to={flight.To} hit={flight.Hit} pred={flight.Predicted} fooled={flight.Fooled} bluff={flight.IsBluff} courage={flight.CourageTriggered} streak={session.FooledStreak} energy={flight.Energy} score={session.Score} moves={session.InputLog.Count}");
#endif
            if (pendingEnd) { BeginDeathOrbit(); return; }
            bool playNext = buffered && InputState.currentTime <= expires;
            buffered = false;
            if (!playNext) return;
            if (queuedDir.HasValue) TryHeroMove(queuedDir.Value);
            else TryMoveAt(queuedTap);
        }

        void OnApplicationPause(bool paused)
        {
            if (paused) buffered = false;
            else
            {
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = 60;
            }
        }

        void OnApplicationFocus(bool hasFocus)
        {
            if (hasFocus)
            {
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = 60;
            }
        }

        void DetachSession()
        {
            enemies?.Clear();
            if (session == null) return;
            session.OnRowSpawned -= HandleRowSpawned;
            session.OnWindowStarted -= ShowMoves;
            session.OnMoved -= BeginJump;
            session.OnGameOver -= GameOver;
        }

        void OnDestroy()
        {
            press?.Dispose();
            DetachSession();
            enemies?.Dispose();
            ribbon?.Dispose();
            levelMap?.Dispose();
            hud?.Dispose();
            skyBackdrop?.Dispose();
            menuMusic?.Dispose();
            audioSynth?.Dispose();
        }
    }
}
