using UnityEngine;

namespace Horse.Gameplay.Story
{
    /// <summary>
    /// A window of fixed size in the middle of the screen, the way game menus sit over the world instead of covering it
    /// edge to edge. Every time it opens (its object or its canvas switched on) it rises a little and settles into
    /// place on a soft ease-out. Scale and position only, so the window's own layout and clicks are untouched.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class UiWindow : MonoBehaviour
    {
        const float Duration = .38f;

        RectTransform rect;
        Canvas canvas;
        Vector2 rest;
        float progress = 1f;
        bool wasShown;

        /// <summary>Centres the rect at a fixed size in reference pixels (1280 x 720), kept inside the screen.</summary>
        public static UiWindow Make(RectTransform target, float width, float height, float yOffset = 0f)
        {
            target.anchorMin = target.anchorMax = new Vector2(.5f, .5f);
            target.pivot = new Vector2(.5f, .5f);
            target.sizeDelta = new Vector2(width, height);
            target.anchoredPosition = new Vector2(0f, yOffset);
            var window = target.GetComponent<UiWindow>();
            if (!window) window = target.gameObject.AddComponent<UiWindow>();
            window.rest = new Vector2(0f, yOffset);
            return window;
        }

        void Awake()
        {
            rect = (RectTransform)transform;
            rest = rect.anchoredPosition;
        }

        void OnEnable()
        {
            canvas = GetComponentInParent<Canvas>();
            Play();
        }

        void OnDisable()
        {
            progress = 1f;
            if (rect) { rect.localScale = Vector3.one; rect.anchoredPosition = rest; }
        }

        void Play()
        {
            progress = 0f;
            wasShown = Shown;
            Apply(0f);
        }

        bool Shown => !canvas || canvas.enabled;

        void LateUpdate()
        {
            bool shown = Shown;
            if (shown && !wasShown) Play();
            wasShown = shown;
            if (progress >= 1f) return;
            progress = Mathf.Min(1f, progress + Mathf.Min(Time.unscaledDeltaTime, 1f / 30f) / Duration);
            Apply(progress);
        }

        void Apply(float t)
        {
            if (!rect) rect = (RectTransform)transform;
            // Ease-out quint: quick at first, a long soft landing, no overshoot.
            float e = 1f - Mathf.Pow(1f - t, 5f);
            float s = Mathf.Lerp(.965f, 1f, e);
            rect.localScale = new Vector3(s, s, 1f);
            rect.anchoredPosition = rest + new Vector2(0f, -14f * (1f - e));
        }
    }
}
