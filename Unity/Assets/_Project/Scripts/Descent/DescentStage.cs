using Horse.Gameplay.Story;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace Horse.Gameplay.Descent
{
    /// <summary>
    /// Camera, shaft backdrop and depth meter of the story campaign. Lives on the CampaignDirector of StoryCampaign.unity,
    /// so every story screen shows the descent behind it, and the 3D run board reuses the same camera.
    /// </summary>
    public sealed class DescentStage : MonoBehaviour
    {
        public const float BoardPitch = 47f, BoardFov = 38f, BoardDistance = 11.4f;
        static readonly int HorizonFadeId = Shader.PropertyToID("_HorseHorizonFade");
        static readonly int HorizonFogId = Shader.PropertyToID("_HorseHorizonFogColor");

        public static DescentStage Active { get; private set; }

        public Camera View { get; private set; }
        public DungeonDescentBackdrop Backdrop { get; private set; }
        public Transform BoardRoot { get; private set; }
        public bool BoardMode { get; private set; }

        Canvas hud;
        Text depthLabel;
        Image depthArrow;
        Sprite[] arrowFrames;
        float arrowClock, tick;
        int lastTens = int.MinValue;
        CanvasGroup hudGroup;
        Light key;
        Bloom bloom;
        ColorAdjustments grade;
        SplitToning split;
        Vector3 shakeOffset;
        float shakeTime, shakeAmplitude, punch, hudHold;
        float poseBlend = 1f;
        Vector3 poseFromPosition;
        Quaternion poseFromRotation;
        float poseFromFov;
        // The run keeps the hero on one spot and scrolls the board: at z 1.1 the hero stands above the move buttons.
        static readonly Vector3 DefaultBoardFocus = new(0f, 0f, 1.1f);
        Vector3 boardFocus = DefaultBoardFocus;
        float boardDistance = BoardDistance, boardPitch = BoardPitch, boardFov = BoardFov;

        public static DescentStage Ensure(Transform host, DescentChapter chapter)
        {
            if (Active) return Active;
            var stage = host.gameObject.AddComponent<DescentStage>();
            stage.Build(chapter);
            return stage;
        }

        void Build(DescentChapter chapter)
        {
            Active = this;
            var rig = new GameObject("Descent camera");
            rig.transform.SetParent(transform, false);
            View = rig.AddComponent<Camera>();
            View.clearFlags = CameraClearFlags.SolidColor;
            View.nearClipPlane = .3f;
            View.farClipPlane = 140f;
            View.fieldOfView = BoardFov;
            View.allowHDR = true;
            View.allowMSAA = false;
            rig.tag = "MainCamera";
            if (!FindFirstObjectByType<AudioListener>()) rig.AddComponent<AudioListener>();
            var data = rig.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
            data.renderShadows = false;
            BuildPost();

            key = new GameObject("Board key light").AddComponent<Light>();
            key.transform.SetParent(transform, false);
            key.type = LightType.Directional;
            key.shadows = LightShadows.None;
            // Warm-neutral fill lets the local sconces put colour back into the basalt.
            key.color = new Color32(255, 236, 217, 255);
            key.intensity = 1.55f;
            key.transform.rotation = Quaternion.Euler(52f, -28f, 0f);
            key.enabled = false;

            BoardRoot = new GameObject("Board").transform;
            BoardRoot.SetParent(transform, false);
            Backdrop = DungeonDescentBackdrop.Create(transform, View, chapter);
            BuildHud();
            SetBoardMode(false, instant: true);
        }

        void BuildPost()
        {
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            // Northern grade: little colour, cold stone shadows, pale fire, dark corners (NordPalette).
            bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(.86f);
            bloom.intensity.Override(.9f);
            bloom.scatter.Override(.72f);
            bloom.tint.Override(NordPalette.FireCore);
            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.Override(.46f);
            vignette.smoothness.Override(.55f);
            vignette.color.Override(NordPalette.Step(NordPalette.DawnstarNight, .15f));
            var tone = profile.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.ACES);
            grade = profile.Add<ColorAdjustments>(true);
            grade.postExposure.Override(.6f);
            grade.contrast.Override(14f);
            grade.saturation.Override(-24f);
            split = profile.Add<SplitToning>(true);
            split.shadows.Override(NordPalette.WinterholdGlacier);
            split.highlights.Override(NordPalette.WhiterunStraw);
            split.balance.Override(-10f);
            var grain = profile.Add<FilmGrain>(true);
            grain.type.Override(FilmGrainLookup.Medium1);
            grain.intensity.Override(.18f);
            grain.response.Override(.8f);
            var volume = new GameObject("Descent post").AddComponent<Volume>();
            volume.transform.SetParent(transform, false);
            volume.isGlobal = true;
            volume.priority = 5f;
            volume.sharedProfile = profile;
        }

        void BuildHud()
        {
            // Under the story cards (105+): the meter shows over the shaft and the board, never over a panel or its buttons.
            hud = StoryUiStyle.CreateOverlayCanvas(transform, "Depth meter", 100);
            hudGroup = hud.GetComponent<CanvasGroup>();
            if (!hudGroup) hudGroup = hud.gameObject.AddComponent<CanvasGroup>();
            hudGroup.blocksRaycasts = false;
            hudGroup.interactable = false;
            // Only the depth, no plate: the chapter name is already on the story screens.
            depthLabel = StoryUiStyle.CreateText(hud.transform, "Depth", "", 34, StoryUiStyle.PrimaryAccent, TextAnchor.MiddleRight);
            StoryUiStyle.SetAnchors(depthLabel.rectTransform, .76f, .915f, .95f, .99f);
            depthLabel.rectTransform.pivot = new Vector2(1f, .5f);
            depthLabel.gameObject.AddComponent<Shadow>().effectColor = new Color(0f, 0f, 0f, .8f);
            // Bronze chevrons sliding down beside the number (a 32-frame Blender loop, Art/GambitCutscenes/render_depth_chevrons.py).
            var sheet = Resources.Load<Texture2D>("EyeFlipbook/DepthChevrons");
            if (sheet)
            {
                const int cell = 128, columns = 8, frames = 32;
                arrowFrames = new Sprite[frames];
                for (int k = 0; k < frames; k++)
                    arrowFrames[k] = Sprite.Create(sheet, new Rect(k % columns * cell, sheet.height - (k / columns + 1) * cell, cell, cell),
                        new Vector2(.5f, .5f), 100f);
                var arrow = new GameObject("Depth arrow", typeof(RectTransform), typeof(Image));
                arrow.transform.SetParent(hud.transform, false);
                depthArrow = arrow.GetComponent<Image>();
                depthArrow.sprite = arrowFrames[0];
                depthArrow.preserveAspect = true;
                depthArrow.raycastTarget = false;
                StoryUiStyle.SetAnchors(depthArrow.rectTransform, .952f, .915f, .992f, .99f);
            }
        }

        /// <summary>Hide everything while an additive cutscene owns the screen.</summary>
        public void Suspend(bool suspended)
        {
            View.enabled = !suspended;
            hud.enabled = !suspended;
            Backdrop.gameObject.SetActive(!suspended);
            BoardRoot.gameObject.SetActive(!suspended);
        }

        public void SetHudVisible(bool visible) => hud.enabled = visible;

        // The shaft's distant Eye belongs to the story transition. The board has its own lens and HDR grading.
        internal void SetWorldEye(bool active)
        {
            Backdrop.EyeTransform.gameObject.SetActive(!active);
            bloom.intensity.Override(active ? .93f : .9f);
            bloom.scatter.Override(active ? .60f : .72f);
            bloom.highQualityFiltering.Override(active);
        }

        /// <summary>Story screens look down the shaft at the Eye; the run looks at the board at 51°.</summary>
        public void SetBoardMode(bool board, bool instant = false)
        {
            BoardMode = board;
            key.enabled = board;
            // The shaft is torch-lit: warm umber shadows and nearly full colour, so fire reads as fire (the old
            // northern grade, -24 saturation and glacier-blue shadows, turned the stone green-grey).
            grade.saturation.Override(board ? -6f : -4f);
            split.shadows.Override(board ? new Color(.5f, .5f, .5f) : new Color(.6f, .47f, .36f));
            bloom.threshold.Override(board ? .86f : .7f);
            Shader.SetGlobalVector(HorizonFadeId, board ? new Vector4(9f, 17f, 0f, 1f) : Vector4.zero);
            poseFromPosition = View.transform.localPosition;
            poseFromRotation = View.transform.localRotation;
            poseFromFov = View.fieldOfView;
            poseBlend = instant ? 1f : 0f;
            ApplyPose(0f);
        }

        /// <summary>Frame the board differently (bestiary, poster). Reset with ResetBoardFraming.</summary>
        public void SetBoardFraming(Vector3 focus, float distance, float pitch, float fov)
        {
            boardFocus = focus;
            boardDistance = distance;
            boardPitch = pitch;
            boardFov = fov;
        }

        public void ResetBoardFraming() => SetBoardFraming(DefaultBoardFocus, BoardDistance, BoardPitch, BoardFov);

        /// <summary>Shake in metres, decays over the given time. Used for hits, the Eye and the fall.</summary>
        public void Shake(float amplitude, float seconds)
        {
            shakeAmplitude = Mathf.Max(shakeAmplitude, amplitude);
            shakeTime = Mathf.Max(shakeTime, seconds);
        }

        /// <summary>Short FOV punch for impacts and boss entrances.</summary>
        public void Punch(float amount) => punch = Mathf.Max(punch, amount);

        public void ShowDepthFor(float seconds) => hudHold = Mathf.Max(hudHold, seconds);

        void TargetPose(out Vector3 position, out Quaternion rotation, out float fov)
        {
            if (BoardMode)
            {
                rotation = Quaternion.Euler(boardPitch, 0f, 0f);
                position = boardFocus - rotation * Vector3.forward * boardDistance;
                fov = boardFov;
            }
            else
            {
                // Hanging in the shaft, looking down at the Eye far below.
                position = new Vector3(0f, 7.5f, -6f);
                rotation = Quaternion.Euler(28f, 0f, 0f);
                fov = 46f;
            }
        }

        void ApplyPose(float dt)
        {
            TargetPose(out Vector3 position, out Quaternion rotation, out float fov);
            if (poseBlend < 1f)
            {
                poseBlend = Mathf.Min(1f, poseBlend + dt / .9f);
                float e = Mathf.SmoothStep(0f, 1f, poseBlend);
                position = Vector3.Lerp(poseFromPosition, position, e);
                rotation = Quaternion.Slerp(poseFromRotation, rotation, e);
                fov = Mathf.Lerp(poseFromFov, fov, e);
            }
            float fall = Backdrop ? Backdrop.FallStrength : 0f;
            if (shakeTime > 0f)
            {
                shakeTime = Mathf.Max(0f, shakeTime - dt);
                float s = shakeAmplitude * Mathf.Clamp01(shakeTime * 6f);
                float t = Time.unscaledTime * 47f;
                shakeOffset = new Vector3(Mathf.PerlinNoise(t, 1.3f) - .5f, Mathf.PerlinNoise(2.1f, t) - .5f, 0f) * 2f * s;
            }
            else shakeOffset = Vector3.Lerp(shakeOffset, Vector3.zero, 1f - Mathf.Exp(-20f * dt));
            float tremor = fall * .05f;
            Vector3 jitter = new Vector3(Mathf.Sin(Time.unscaledTime * 61f), Mathf.Sin(Time.unscaledTime * 53f), 0f) * tremor;
            punch = Mathf.MoveTowards(punch, 0f, dt * 3f);
            // A slow hand-held drift, so the shaft and the board never look like a frozen render.
            float now = Time.unscaledTime, drift = BoardMode ? .035f : .22f;
            Vector3 sway = new Vector3(Mathf.Sin(now * .21f), Mathf.Sin(now * .17f + 1.3f) * .6f, 0f) * drift;
            Quaternion lean = Quaternion.Euler(Mathf.Sin(now * .11f + .4f) * drift * 2.2f, Mathf.Sin(now * .13f) * drift * 4f, 0f);
            View.transform.localPosition = position + rotation * (shakeOffset + jitter + sway);
            View.transform.localRotation = rotation * lean;
            View.fieldOfView = fov + 6f * fall - 4f * punch;
        }

        void LateUpdate()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, .1f);
            ApplyPose(dt);
            if (!Backdrop) return;
            DescentLevel level = Backdrop.Level;
            Color fog = level.Fog;
            Shader.SetGlobalVector(HorizonFogId, new Vector4(fog.linear.r, fog.linear.g, fog.linear.b, 1f));
            depthLabel.text = DescentDepth.FormatDepth(Backdrop.DepthMeters);
            hudHold = Mathf.Max(0f, hudHold - dt);
            float emphasis = Backdrop.IsDescending || hudHold > 0f ? 1f : 0f;
            depthLabel.fontSize = Mathf.RoundToInt(Mathf.Lerp(depthLabel.fontSize, 34 + 14 * emphasis, 1f - Mathf.Exp(-8f * dt)));
            depthLabel.color = Color.Lerp(StoryUiStyle.PrimaryAccent, StoryUiStyle.DangerAccent, Backdrop.FallStrength);
            // Every ten metres the number throbs, like a mark scratched on the shaft wall going by.
            int tens = Mathf.FloorToInt(Backdrop.DepthMeters / 10f);
            if (lastTens != int.MinValue && tens != lastTens) tick = 1f;
            lastTens = tens;
            tick = Mathf.MoveTowards(tick, 0f, dt * 5f);
            depthLabel.rectTransform.localScale = Vector3.one * (1f + .12f * tick * tick);
            if (depthArrow)
            {
                // Idle: the chevrons drift slowly; falling: they race, faster the harder the fall.
                float fps = Backdrop.IsDescending ? 22f + 26f * Backdrop.FallStrength : 6f;
                arrowClock = (arrowClock + dt * fps) % arrowFrames.Length;
                depthArrow.sprite = arrowFrames[(int)arrowClock];
                Color c = Color.Lerp(Color.white, depthLabel.color, .3f);
                depthArrow.color = new Color(c.r, c.g, c.b, 1f);
                depthArrow.rectTransform.localScale = Vector3.one * (1f + .08f * tick);
            }
        }

        void OnDestroy()
        {
            if (Active == this) Active = null;
            Shader.SetGlobalVector(HorizonFadeId, Vector4.zero);
        }
    }
}
