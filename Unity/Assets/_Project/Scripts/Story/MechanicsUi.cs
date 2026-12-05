using System;
using UnityEngine;
using UnityEngine.UI;

namespace Horse.Gameplay.Story
{
    public static class MechanicsUi
    {
        /// <param name="plain">True for in-game HUDs: nothing built in this canvas gets the menu skin.</param>
        public static RectTransform Frame(Transform parent, string name, out Canvas canvas, bool plain = false)
        {
            StoryUiStyle.EnsureEventSystem();
            canvas = StoryUiStyle.CreateOverlayCanvas(parent, name, 150);
            if (plain) StoryUiStyle.MarkPlain(canvas.transform);
            Image background = StoryUiStyle.CreatePanel(canvas.transform, "Background", StoryUiStyle.BackdropDim, true);
            StoryUiStyle.Stretch(background.rectTransform);
            Image frame = StoryUiStyle.CreatePanel(background.transform, "Frame", StoryUiStyle.CardBg, true);
            if (plain) StoryUiStyle.SetAnchors(frame.rectTransform, .06f, .06f, .94f, .94f);
            else UiWindow.Make(frame.rectTransform, 800f, 550f);
            StoryUiStyle.AddBorder(frame, StoryUiStyle.PrimaryAccent);
            // Auction, Witness and Alibi sit in the same carved stone as the story windows.
            if (!plain) StoneSkin.FrameAround(frame);
            return frame.rectTransform;
        }

        public static Text Label(Transform parent, string text, float x, float y, float width, float height, int size = 20)
        {
            Text label = StoryUiStyle.CreateText(parent, "Label", text, size, StoryUiStyle.IvoryText, TextAnchor.MiddleLeft);
            StoryUiStyle.SetAnchors(label.rectTransform, x, y, x + width, y + height);
            return label;
        }

        public static Button Button(Transform parent, string text, float x, float y, float width, float height, Action click)
        {
            Button button = StoryUiStyle.CreateButton(parent, "Action", text, 18, StoryUiStyle.ButtonBg,
                StoryUiStyle.IvoryText, StoryUiStyle.PrimaryAccent, () => click(), out _, out Text label);
            StoryUiStyle.SetAnchors(button.GetComponent<RectTransform>(), x, y, x + width, y + height);
            // Stone for the window's actions (550-unit windows: 30 units is the stone's least height); the thin
            // card rows of a list stay flat, and so do buttons on a gameplay HUD.
            if (height * 550f >= 30f && !StoryUiStyle.InPlain(parent)) StoneSkin.Button(button, label);
            return button;
        }
    }
}
