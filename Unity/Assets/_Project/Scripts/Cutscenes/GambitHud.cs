using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Horse.Gameplay.Gambit
{
    static class GambitHud
    {
        internal static readonly Color Paper = GambitStage.Hex("#f3e8d3");
        internal static readonly Color Muted = GambitStage.Hex("#abc1cd");
        internal static readonly Color Brass = GambitStage.Hex("#e1b775");
        internal static readonly Color Ink = GambitStage.Hex("#09121d");

        internal static RectTransform Create(Transform parent)
        {
            var root = new GameObject("Interface", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.transform.SetParent(parent, false);
            root.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            if (!EventSystem.current)
            {
                var events = new GameObject("Event system", typeof(EventSystem), typeof(InputSystemUIInputModule));
                events.transform.SetParent(parent, false);
            }
            return (RectTransform)root.transform;
        }

        internal static RectTransform Rect(Transform parent, string name, Vector2 min, Vector2 max,
            Vector2 pivot, Vector2 position, Vector2 size)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.pivot = pivot;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        internal static RectTransform Box(Transform parent, string name, Vector2 min, Vector2 max,
            Vector2 pivot, Vector2 position, Vector2 size, Color color)
        {
            var rect = Rect(parent, name, min, max, pivot, position, size);
            var graphic = rect.gameObject.AddComponent<Image>();
            graphic.color = color;
            graphic.raycastTarget = false;
            return rect;
        }

        internal static Text Label(Transform parent, string name, string content, Vector2 anchor,
            Vector2 position, Vector2 size, int fontSize, Color color, TextAnchor alignment = TextAnchor.MiddleLeft)
        {
            var rect = Rect(parent, name, anchor, anchor, anchor, position, size);
            var text = rect.gameObject.AddComponent<Text>();
            text.fontSize = fontSize;
            Horse.Gameplay.Story.StoryUiStyle.ApplyFont(text, fontSize, FontStyle.Normal); // the game's own fonts (OFL)
            text.alignment = alignment;
            text.text = content;
            text.color = color;
            text.raycastTarget = false;
            return text;
        }

        internal static Button Action(Transform parent, string content, Vector2 anchor, Vector2 position,
            Vector2 size, UnityEngine.Events.UnityAction action)
        {
            var rect = Rect(parent, content, anchor, anchor, anchor, position, size);
            var background = rect.gameObject.AddComponent<Image>();
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = background;
            var colors = button.colors;
            colors.normalColor = GambitStage.Hex("#23364b");
            colors.highlightedColor = GambitStage.Hex("#3b566e");
            colors.pressedColor = GambitStage.Hex("#50677d");
            colors.selectedColor = colors.highlightedColor;
            colors.disabledColor = GambitStage.Hex("#151f2d");
            button.colors = colors;
            Label(rect, "Label", content, new Vector2(.5f, .5f), Vector2.zero,
                size - new Vector2(14, 2), 17, Paper, TextAnchor.MiddleCenter);
            button.onClick.AddListener(action);
            return button;
        }
    }
}
