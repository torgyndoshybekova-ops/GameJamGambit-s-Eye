using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Horse.Gameplay.Story
{
    /// <summary>
    /// Buttons answer the hand: they lean in a little under the pointer, sink when pressed and spring back.
    /// Scale only, so layouts and the button's own colour transition stay as they are.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class UiPress : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
    {
        Selectable selectable;
        float target = 1f, scale = 1f, velocity;
        bool over;

        void Awake() => selectable = GetComponent<Selectable>();

        bool Live => !selectable || selectable.IsInteractable();

        public void OnPointerEnter(PointerEventData e)
        {
            over = true;
            if (Live) target = 1.02f;
            if (Live) StoryAmbience.Tick(.35f);
        }

        public void OnPointerExit(PointerEventData e) { over = false; target = 1f; }

        public void OnPointerDown(PointerEventData e)
        {
            if (!Live) return;
            target = .97f;
            StoryAmbience.Tick(1f);
        }

        public void OnPointerUp(PointerEventData e) => target = over && Live ? 1.02f : 1f;

        void OnDisable()
        {
            scale = target = 1f;
            velocity = 0f;
            transform.localScale = Vector3.one;
        }

        void Update()
        {
            if (Mathf.Abs(scale - target) < .0005f && Mathf.Abs(velocity) < .001f) return;
            // A critically damped spring: it glides to the target without overshoot or wobble.
            float dt = Mathf.Min(Time.unscaledDeltaTime, .05f);
            const float omega = 18f;
            float x = scale - target;
            float decay = Mathf.Exp(-omega * dt);
            float next = (x + (velocity + omega * x) * dt) * decay;
            velocity = (velocity - omega * (velocity + omega * x) * dt) * decay;
            scale = target + next;
            transform.localScale = new Vector3(scale, scale, 1f);
        }
    }
}
