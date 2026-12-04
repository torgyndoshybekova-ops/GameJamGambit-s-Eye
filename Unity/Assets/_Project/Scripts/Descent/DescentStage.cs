using Horse.Gameplay.Story;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace Horse.Gameplay.Descent
{
    /// <summary>
    /// Camera, shaft backdrop and depth meter of the story campaign. Lives on the StoryCampaign entry object,
    /// so every story screen shows the descent behind it, and the 3D run board reuses the same camera.
    /// </summary>
    public sealed class DescentStage : MonoBehaviour
    {
        public const float BoardPitch = 51f, BoardFov = 38f, BoardDistance = 11f;
        static readonly int HorizonFadeId = Shader.PropertyToID("_HorseHorizonFade");
        static readonly int HorizonFogId = Shader.PropertyToID("_HorseHorizonFogColor");

        public static DescentStage Active { get; private set; }

        public Camera View { get; private set; }
        public DungeonDescentBackdrop Backdrop { get; private set; }
        public Transform BoardRoot { get; private set; }
        public bool BoardMode { get; private set; }

        Canvas hud;
        Text depthLabel, chapterLabel;
        CanvasGroup hudGroup;
        Light key;
        Vector3 shakeOffset;
        float shakeTime, shakeAmplitude, punch, hudHold;
        float poseBlend = 1f;
        Vector3 poseFromPosition;
        Quaternion poseFromRotation;
        float poseFromFov;
        Vector3 boardFocus = new(0f, 0f, 2.1f);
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
            key.color = new Color(.83f, .92f, .96f);
            key.intensity = 1.1f;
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
            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(.95f);
            bloom.intensity.Override(.9f);
            bloom.scatter.Override(.72f);
            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.Override(.38f);
            vignette.smoothness.Override(.5f);
            var tone = profile.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.Neutral);
            var volume = new GameObject("Descent post").AddComponent<Volume>();
            volume.transform.SetParent(transform, false);
            volume.isGlobal = true;
            volume.priority = 5f;
            volume.sharedProfile = profile;
        }

        void BuildHud()
        {
            hud = StoryUiStyle.CreateOverlayCanvas(transform, "Depth meter", 170);
            hudGroup = hud.gameObject.AddComponent<CanvasGroup>();
            hudGroup.blocksRaycasts = false;
            hudGroup.interactable = false;
            var plate = StoryUiStyle.CreatePanel(hud.transform, "Depth plate", new Color(.02f, .03f, .07f, .62f));
            StoryUiStyle.SetAnchors(plate.rectTransform, .835f, .905f, .985f, .985f);
            depthLabel = StoryUiStyle.CreateText(plate.transform, "Depth", "", 34, StoryUiStyle.PrimaryAccent, TextAnchor.MiddleRight);
            StoryUiStyle.SetAnchors(depthLabel.rectTransform, .04f, .38f, .94f, 1f);
            chapterLabel = StoryUiStyle.CreateText(plate.transform, "Chapter", "", 13, StoryUiStyle.MutedText, TextAnchor.MiddleRight);
            StoryUiStyle.SetAnchors(chapterLabel.rectTransform, .02f, .02f, .94f, .40f);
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

        /// <summary>Story screens look down the shaft at the Eye; the run looks at the board at 51°.</summary>
        public void SetBoardMode(bool board, bool instant = false)
        {
            BoardMode = board;
            key.enabled = board;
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

        public void ResetBoardFraming() => SetBoardFraming(new Vector3(0f, 0f, 2.1f), BoardDistance, BoardPitch, BoardFov);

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
            View.transform.localPosition = position + rotation * (shakeOffset + jitter);
            View.transform.localRotation = rotation;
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
            chapterLabel.text = DescentDepth.ShortTitle(level.Chapter);
            hudHold = Mathf.Max(0f, hudHold - dt);
            float emphasis = Backdrop.IsDescending || hudHold > 0f ? 1f : 0f;
            depthLabel.fontSize = Mathf.RoundToInt(Mathf.Lerp(depthLabel.fontSize, 34 + 14 * emphasis, 1f - Mathf.Exp(-8f * dt)));
            depthLabel.color = Color.Lerp(StoryUiStyle.PrimaryAccent, StoryUiStyle.DangerAccent, Backdrop.FallStrength);
        }

        void OnDestroy()
        {
            if (Active == this) Active = null;
            Shader.SetGlobalVector(HorizonFadeId, Vector4.zero);
        }
    }
}
