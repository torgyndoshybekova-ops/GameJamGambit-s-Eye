using System;
using System.Collections;
using Horse.Intro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Horse.Gameplay
{
    /// <summary>
    /// Coordinates the startup sequence Intro.unity -> StoryCampaign.unity (the story campaign, hero select first):
    /// - Always plays Intro on the very first launch (HorseIntroSeen == 0).
    /// - On subsequent launches, obeys the Settings toggle "Показывать интро" (HorseShowIntro, default ON).
    /// - Subscribes to IntroDirector.IntroFinished, preloads StoryCampaign.unity asynchronously in the background,
    ///   and performs a seamless black crossfade straight into the campaign without any loading screen.
    /// </summary>
    public sealed class IntroFlowController : MonoBehaviour
    {
        const string IntroSceneName = "Intro";
        const string NextSceneName = "StoryCampaign"; // «Играть» goes straight into the story campaign
        const string PrefShowIntro = "HorseShowIntro";
        const string PrefIntroSeen = "HorseIntroSeen";
        const float PreloadDelaySeconds = 1.0f;
        const float FadeOutFromIntroSeconds = 0.45f;
        const float FadeOutWhenSkippedSeconds = 0.25f;

        static IntroFlowController activeInstance;

        Image curtain;
        AsyncOperation preloadOp;
        bool transitionStarted;

        public static bool HasSeenIntro => PlayerPrefs.GetInt(PrefIntroSeen, 0) != 0;

        public static bool ShowIntroEnabled => PlayerPrefs.GetInt(PrefShowIntro, 1) != 0;

        public static bool ShouldPlayIntroOnLaunch => !HasSeenIntro || ShowIntroEnabled;

        public static void MarkIntroSeen()
        {
            if (HasSeenIntro) return;
            PlayerPrefs.SetInt(PrefIntroSeen, 1);
            PlayerPrefs.Save();
        }

        public static void SetShowIntroPreference(bool enabled)
        {
            PlayerPrefs.SetInt(PrefShowIntro, enabled ? 1 : 0);
            PlayerPrefs.SetInt(PrefIntroSeen, 1);
            PlayerPrefs.Save();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => activeInstance = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void BootstrapBeforeSceneLoad()
        {
            ApplyDebugLaunchFlags();
            bool skipImmediately = !ShouldPlayIntroOnLaunch || IsAutoCaptureSkipRequested();
            if (!skipImmediately) return;

            // In standalone/mobile builds Scene 0 is always Intro.unity; in Editor only skip if Intro is the active startup scene.
            if (Application.isEditor)
            {
                Scene active = SceneManager.GetActiveScene();
                if (!string.Equals(active.name, IntroSceneName, StringComparison.Ordinal))
                    return;
            }

            if (activeInstance) return;
            var go = new GameObject("IntroFlowController");
            DontDestroyOnLoad(go);
            activeInstance = go.AddComponent<IntroFlowController>();
            activeInstance.SkipBeforeIntroAwake();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void BootstrapAfterSceneLoad()
        {
            if (activeInstance) return;

            Scene active = SceneManager.GetActiveScene();
            if (!string.Equals(active.name, IntroSceneName, StringComparison.Ordinal))
                return;

            var go = new GameObject("IntroFlowController");
            DontDestroyOnLoad(go);
            activeInstance = go.AddComponent<IntroFlowController>();
            activeInstance.InitializeForIntroScene();
        }

        void SkipBeforeIntroAwake()
        {
            BuildCurtain();
            transitionStarted = true;
            SetCurtainAlpha(1f, blockInput: true);
            // Load StoryCampaign.unity synchronously before Intro.unity even runs Awake(), avoiding wasted Intro allocations.
            SceneManager.LoadScene(NextSceneName, LoadSceneMode.Single);
            StartCoroutine(FadeOutAfterSceneSettle(FadeOutWhenSkippedSeconds));
        }

        void InitializeForIntroScene()
        {
            BuildCurtain();
            ApplyDebugLaunchFlags();

            bool skipImmediately = !ShouldPlayIntroOnLaunch || IsAutoCaptureSkipRequested();
            if (skipImmediately)
            {
                // Disable IntroDirector before Start() so no intro audio or frame renders.
                var director = FindFirstObjectByType<IntroDirector>();
                if (director) director.enabled = false;

                transitionStarted = true;
                SetCurtainAlpha(1f, blockInput: true);
                StartCoroutine(LoadRideAndFadeOut(FadeOutWhenSkippedSeconds));
                return;
            }

            SetCurtainAlpha(0f, blockInput: false);
            IntroDirector.IntroFinished += HandleIntroFinished;
            StartCoroutine(PreloadRideInBackground());
        }

        void BuildCurtain()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;

            var imageGo = new GameObject("TransitionCurtain", typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)imageGo.transform;
            rt.SetParent(transform, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            curtain = imageGo.GetComponent<Image>();
            curtain.color = new Color(0f, 0f, 0f, 0f);
            curtain.raycastTarget = false;
            curtain.enabled = false;
        }

        IEnumerator PreloadRideInBackground()
        {
            float waited = 0f;
            while (waited < PreloadDelaySeconds)
            {
                if (transitionStarted) yield break;
                waited += StepDeltaTime();
                yield return null;
            }

            if (transitionStarted || preloadOp != null) yield break;

            Application.backgroundLoadingPriority = ThreadPriority.Low;
            preloadOp = SceneManager.LoadSceneAsync(NextSceneName, LoadSceneMode.Single);
            if (preloadOp != null)
                preloadOp.allowSceneActivation = false;
        }

        void HandleIntroFinished()
        {
            IntroDirector.IntroFinished -= HandleIntroFinished;
            if (transitionStarted) return;
            transitionStarted = true;

            MarkIntroSeen();
            // IntroDirector ends on solid black (shutter alpha = 1); take over seamlessly on top.
            SetCurtainAlpha(1f, blockInput: true);
            StartCoroutine(LoadRideAndFadeOut(FadeOutFromIntroSeconds));
        }

        IEnumerator LoadRideAndFadeOut(float fadeOutSeconds)
        {
            Application.backgroundLoadingPriority = ThreadPriority.High;
            if (preloadOp == null)
                preloadOp = SceneManager.LoadSceneAsync(NextSceneName, LoadSceneMode.Single);

            if (preloadOp != null)
            {
                preloadOp.allowSceneActivation = true;
                while (!preloadOp.isDone)
                    yield return null;
            }

            Application.backgroundLoadingPriority = ThreadPriority.Normal;
            yield return FadeOutAfterSceneSettle(fadeOutSeconds);
        }

        IEnumerator FadeOutAfterSceneSettle(float fadeOutSeconds)
        {
            // Let HorseGame.Awake() and the first Main Menu frame settle cleanly before fading in.
            yield return null;
            yield return null;

            float elapsed = 0f;
            float duration = Mathf.Max(0.05f, fadeOutSeconds);
            while (elapsed < duration)
            {
                elapsed += StepDeltaTime();
                float u = Mathf.Clamp01(elapsed / duration);
                float smooth = u * u * (3f - 2f * u);
                float alpha = 1f - smooth;
                SetCurtainAlpha(alpha, blockInput: alpha >= 0.35f);
                yield return null;
            }

            SetCurtainAlpha(0f, blockInput: false);
            if (activeInstance == this) activeInstance = null;
            Destroy(gameObject);
        }

        void SetCurtainAlpha(float alpha, bool blockInput)
        {
            if (!curtain) return;
            bool visible = alpha > 0.002f;
            curtain.enabled = visible;
            curtain.raycastTarget = visible && blockInput;
            if (visible)
                curtain.color = new Color(0f, 0f, 0f, Mathf.Clamp01(alpha));
        }

        static float StepDeltaTime() =>
            Time.captureFramerate > 0 ? Time.deltaTime : Mathf.Min(Time.unscaledDeltaTime, 0.05f);

        static void ApplyDebugLaunchFlags()
        {
#if UNITY_STANDALONE_OSX || UNITY_EDITOR
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "--horse-reset-intro-prefs", StringComparison.Ordinal))
                {
                    PlayerPrefs.DeleteKey(PrefIntroSeen);
                    PlayerPrefs.DeleteKey(PrefShowIntro);
                    PlayerPrefs.Save();
                }
            }
#endif
        }

        static bool IsAutoCaptureSkipRequested()
        {
#if UNITY_STANDALONE_OSX || UNITY_EDITOR
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (a.StartsWith("--horse-test-intro", StringComparison.Ordinal))
                    return false;
            }
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (a.StartsWith("--horse-capture", StringComparison.Ordinal) ||
                    a.StartsWith("--horse-shots-", StringComparison.Ordinal) ||
                    a.StartsWith("--horse-bench=", StringComparison.Ordinal))
                    return true;
            }
#endif
            return false;
        }

        void OnDestroy()
        {
            IntroDirector.IntroFinished -= HandleIntroFinished;
            if (activeInstance == this) activeInstance = null;
        }
    }
}
