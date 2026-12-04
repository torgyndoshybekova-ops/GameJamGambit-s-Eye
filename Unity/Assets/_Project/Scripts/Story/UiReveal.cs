using UnityEngine;

namespace Horse.Gameplay.Story
{
    /// <summary>
    /// Soft entrance for story canvases: every time a screen is switched on, it fades in over a third of a second
    /// instead of popping. Alpha only, so the screens' own layouts and animations are left alone.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class UiReveal : MonoBehaviour
    {
        public const float Duration = .32f;

        CanvasGroup group;
        float progress = 1f;

        void OnEnable() => Play();

        public void Play()
        {
            if (!group)
            {
                group = GetComponent<CanvasGroup>();
                if (!group) group = gameObject.AddComponent<CanvasGroup>();
            }
            progress = 0f;
            group.alpha = 0f;
        }

        void Update()
        {
            if (progress >= 1f || !group) return;
            progress = Mathf.Min(1f, progress + Mathf.Min(Time.unscaledDeltaTime, .05f) / Duration);
            float eased = 1f - (1f - progress) * (1f - progress) * (1f - progress);
            group.alpha = eased;
        }
    }
}
