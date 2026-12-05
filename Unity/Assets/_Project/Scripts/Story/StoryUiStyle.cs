using System;
using Horse.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Horse.Gameplay.Story
{
    /// <summary>
    /// Общая визуальная система и утилиты построения uGUI для экранов сюжета Gambit's Eye.
    /// Согласована с палитрой Dream/Dungeon проекта и работает под Windows .exe (16:9) и портретный экран.
    /// </summary>
    public static class StoryUiStyle
    {
        // Northern palette (NordPalette, after the public "skyrim" palettes on color-hex.com): soot and night panels,
        // snow text, brass gold frames. One light for everything: the Eye's ember fire glows up from below every
        // card and a cold frost line runs along the top. Accents are the saturated steps of the same palette:
        // gold (primary), frost (Свидетель), fire (Аукцион, the Eye), crimson (danger), arcane violet (Алгоритм).
        public static readonly Color BackdropDim = NordPalette.WithAlpha(NordPalette.Step(NordPalette.DawnstarNight, .1f), 0.86f);
        public static readonly Color CardBg = NordPalette.WithAlpha(NordPalette.Step(Color.Lerp(NordPalette.Slate, NordPalette.MarkarthLeather, .3f), .36f), 0.95f);
        public static readonly Color CardInnerBg = NordPalette.WithAlpha(NordPalette.Step(Color.Lerp(NordPalette.Slate, NordPalette.SolitudeChar, .35f), .24f), 0.94f);
        public static readonly Color TopBarBg = NordPalette.WithAlpha(NordPalette.Step(Color.Lerp(NordPalette.Slate, NordPalette.WindhelmBlue, .4f), .24f), 0.90f);
        public static readonly Color ButtonBg = NordPalette.WithAlpha(NordPalette.Step(NordPalette.MarkarthLeather, .5f), 0.97f);
        public static readonly Color ButtonPrimaryBg = NordPalette.WithAlpha(NordPalette.Step(NordPalette.MarkarthBronze, .42f), 0.98f);
        public static readonly Color ButtonHoverBg = NordPalette.WithAlpha(NordPalette.Step(NordPalette.MarkarthBronze, .45f), 0.98f);
        public static readonly Color ButtonDisabledBg = NordPalette.WithAlpha(NordPalette.Step(NordPalette.MorthalSoot, .3f), 0.72f);
        public static readonly Color PrimaryAccent = new(.96f, .80f, .42f);                                      // золото
        public static readonly Color MintAccent = new(.48f, .80f, .86f);                                         // морозная бирюза
        public static readonly Color AmberAccent = new(1f, .55f, .2f);                                           // огонь Глаза и Аукциона
        public static readonly Color DangerAccent = new(.86f, .26f, .22f);                                       // багрянец
        public static readonly Color EyeViolet = new(.67f, .53f, .95f);                                          // чародейский фиолет Алгоритма
        public static readonly Color FrameBrass = Color.Lerp(NordPalette.WhiterunStraw, NordPalette.MarkarthEmber, .35f); // латунь рамок
        public static readonly Color IvoryText = NordPalette.WinterholdSnow;
        public static readonly Color MutedText = NordPalette.WithAlpha(NordPalette.WinterholdFrost, 0.88f);
        public static readonly Color DividerGold = NordPalette.WithAlpha(FrameBrass, 0.6f);
        public static readonly Color DarkInk = NordPalette.Step(NordPalette.DawnstarNight, .4f);

        private static Font _cachedFont, _cachedBold, _cachedTitle;

        /// <summary>Text size from which CreateText switches to the carved title face (Cormorant SC); bold text from 22.</summary>
        public const int TitleSizeThreshold = 26;

        static Font LoadFont(string name)
        {
            // Alegreya Sans and Cormorant SC (SIL OFL 1.1, see Assets/_Project/Fonts). Built-in font as a fallback.
            var font = Resources.Load<Font>("GambitFonts/" + name);
            return font ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        /// <summary>Body text: Alegreya Sans.</summary>
        public static Font UiFont => _cachedFont ? _cachedFont : _cachedFont = LoadFont("AlegreyaSans-Regular");

        /// <summary>Bold body text and buttons: Alegreya Sans Bold (a real bold face, not a synthetic one).</summary>
        public static Font UiFontBold => _cachedBold ? _cachedBold : _cachedBold = LoadFont("AlegreyaSans-Bold");

        /// <summary>Headings, chapter names, big numbers: Cormorant SC, like letters carved in stone.</summary>
        public static Font TitleFont => _cachedTitle ? _cachedTitle : _cachedTitle = LoadFont("CormorantSC-Bold");

        /// <summary>Gives a Text the face that fits its size and weight. Safe to call again after a size change.</summary>
        public static void ApplyFont(Text txt, int fontSize, FontStyle style)
        {
            bool bold = style == FontStyle.Bold || style == FontStyle.BoldAndItalic;
            if (fontSize >= TitleSizeThreshold || bold && fontSize >= 22)
            {
                txt.font = TitleFont;
                txt.fontStyle = style == FontStyle.Italic || style == FontStyle.BoldAndItalic ? FontStyle.Italic : FontStyle.Normal;
                txt.verticalOverflow = VerticalWrapMode.Overflow; // tall capitals must not be clipped
            }
            else if (bold)
            {
                txt.font = UiFontBold;
                txt.fontStyle = style == FontStyle.BoldAndItalic ? FontStyle.Italic : FontStyle.Normal;
            }
            else
            {
                txt.font = UiFont;
                txt.fontStyle = style;
            }
        }

        /// <summary>Гарантирует наличие EventSystem с InputSystemUIInputModule (проект использует New Input System).</summary>
        public static void EnsureEventSystem()
        {
            if (EventSystem.current != null)
            {
                if (EventSystem.current.GetComponent<InputSystemUIInputModule>() == null &&
                    EventSystem.current.GetComponent<BaseInputModule>() == null)
                {
                    EventSystem.current.gameObject.AddComponent<InputSystemUIInputModule>();
                }
                return;
            }

            var esGo = new GameObject("StoryEventSystem");
            esGo.AddComponent<EventSystem>();
            esGo.AddComponent<InputSystemUIInputModule>();
        }

        /// <summary>Создаёт ScreenSpaceOverlay Canvas с адаптивным CanvasScaler (1280×720, match 0.5).</summary>
        public static Canvas CreateOverlayCanvas(Transform parent, string name, int sortingOrder)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;

            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            go.AddComponent<GraphicRaycaster>();
            go.AddComponent<UiReveal>(); // screens fade in instead of popping
            return canvas;
        }

        public static RectTransform CreateRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            return rt;
        }

        public static void Stretch(RectTransform rt, float padX = 0f, float padY = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(padX, padY);
            rt.offsetMax = new Vector2(-padX, -padY);
        }

        public static void SetAnchors(RectTransform rt, float minX, float minY, float maxX, float maxY,
            float left = 0f, float bottom = 0f, float right = 0f, float top = 0f)
        {
            rt.anchorMin = new Vector2(minX, minY);
            rt.anchorMax = new Vector2(maxX, maxY);
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
        }

        static Sprite _panelSprite;
        static bool _panelSpriteTried;

        /// <summary>Hand-painted stone slab (Art/Scripts/gen_gambit_paint.py), 9-sliced, tinted by the panel colour.</summary>
        public static Sprite PanelSprite
        {
            get
            {
                if (_panelSprite || _panelSpriteTried) return _panelSprite;
                _panelSpriteTried = true;
                var tex = Resources.Load<Texture2D>("GambitPaint/PanelStone");
                if (tex)
                    _panelSprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(.5f, .5f), 100f, 0,
                        SpriteMeshType.FullRect, new Vector4(28, 28, 28, 28));
                return _panelSprite;
            }
        }

        // Menu frame from Art/Scripts/gen_gambit_ui.py (Resources/GambitUi): one thin line, nothing else.
        static Sprite _frameSprite;
        static bool _uiSpritesTried;

        static Sprite LoadSprite(string path, float border)
        {
            var tex = Resources.Load<Texture2D>(path);
            return tex ? Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(.5f, .5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(border, border, border, border)) : null;
        }

        /// <summary>Thin single line (9-sliced), tinted by the border colour. Only the outer panel of a window has it.</summary>
        public static Sprite FrameSprite
        {
            get
            {
                if (!_uiSpritesTried) { _uiSpritesTried = true; _frameSprite = LoadSprite("GambitUi/UiFrame", 8); }
                return _frameSprite;
            }
        }

        // Full-screen dims, hairlines and glows never get a frame.
        static readonly string[] FlatLayers = { "Backdrop", "Background", "Overlay", "Shade", "Dim", "Veil", "Glow", "Accent", "Divider", "Hairline" };

        // Gameplay HUDs (the board run) stay clean: no smoke, grain or frames under anything built inside them.
        static readonly System.Collections.Generic.HashSet<Transform> PlainRoots = new();

        /// <summary>Everything created under <paramref name="root"/> keeps flat colours: use it for in-game HUDs.</summary>
        public static void MarkPlain(Transform root)
        {
            if (root) PlainRoots.Add(root);
        }

        /// <summary>True under a gameplay HUD marked with <see cref="MarkPlain"/>.</summary>
        public static bool InPlain(Transform t) => IsPlain(t);

        static bool IsPlain(Transform t)
        {
            if (PlainRoots.Count == 0) return false;
            PlainRoots.RemoveWhere(r => !r);
            for (; t; t = t.parent)
                if (PlainRoots.Contains(t)) return true;
            return false;
        }

        static float Luminance(Color c) => c.r * .3f + c.g * .59f + c.b * .11f;

        public static Image CreatePanel(Transform parent, string name, Color color, bool raycast = false) =>
            CreatePanel(parent, name, color, raycast, frame: true);

        static Image CreatePanel(Transform parent, string name, Color color, bool raycast, bool frame)
        {
            var rt = CreateRect(name, parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = raycast;
            if (frame) ApplySkin(img, name);
            return img;
        }

        /// <summary>
        /// Flat panels in solid colours: no gradients, glows, grain or nested boxes. Only the outermost dark panel of a
        /// window gets one thin brass line; everything inside it is separated by colour and space, not by borders.
        /// </summary>
        static void ApplySkin(Image img, string name)
        {
            Color color = img.color;
            if (color.a < .8f || color == Color.white || IsPlain(img.transform) || Luminance(color) > .4f) return;
            foreach (string flat in FlatLayers)
                if (name.IndexOf(flat, StringComparison.OrdinalIgnoreCase) >= 0) return;
            if (name.IndexOf("Track", StringComparison.OrdinalIgnoreCase) >= 0) return;
            for (Transform up = img.transform.parent; up; up = up.parent)
                if (up.Find("Frame")) return;
            Overlay(img, "Frame", FrameSprite, Image.Type.Sliced, NordPalette.WithAlpha(FrameBrass, .7f));
        }

        static void Overlay(Image host, string name, Sprite sprite, Image.Type type, Color tint)
        {
            if (!sprite) return;
            var rt = CreateRect(name, host.transform);
            Stretch(rt);
            rt.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            var overlay = rt.gameObject.AddComponent<Image>();
            overlay.sprite = sprite;
            overlay.type = type;
            overlay.color = tint;
            overlay.raycastTarget = false;
        }

        /// <summary>The skin's line frame on a panel, if it has one.</summary>
        public static Image FrameOf(Graphic panel)
        {
            Transform t = panel ? panel.transform.Find("Frame") : null;
            return t ? t.GetComponent<Image>() : null;
        }

        public static Outline AddBorder(Graphic target, Color color, float thickness = 1.5f)
        {
            // Outline draws four shifted copies of the whole panel under it. Through a 5 % translucent card those
            // copies show, and in linear blending 5 % of the gold rim tints the slab olive, so near-opaque cards
            // with a border become fully opaque. Deliberately see-through panels (alpha below .85) are left alone.
            if (target is Image slab && slab.color.a >= .85f && slab.color.a < 1f)
                slab.color = NordPalette.WithAlpha(slab.color, 1f);
            // The outer window shows its border through the line frame and needs no outline at all.
            Image frameLine = FrameOf(target);
            var outline = target.gameObject.AddComponent<AccentOutline>();
            outline.effectColor = color;
            outline.effectDistance = new Vector2(1f, -1f);
            if (frameLine)
            {
                frameLine.color = NordPalette.WithAlpha(color, Mathf.Max(.7f, color.a));
                outline.enabled = false;
            }
            return outline;
        }

        /// <summary>
        /// A border that only shows when it means something: a neutral brass or grey line (the default "box around
        /// everything") is not drawn, an accent colour (selected, locked, a secret word's state) is.
        /// </summary>
        public sealed class AccentOutline : Outline
        {
            public override void ModifyMesh(VertexHelper vh)
            {
                if (IsNeutral(effectColor)) return;
                base.ModifyMesh(vh);
            }

            static bool IsNeutral(Color c)
            {
                if (c.a < .5f) return true;
                float max = Mathf.Max(c.r, Mathf.Max(c.g, c.b)), min = Mathf.Min(c.r, Mathf.Min(c.g, c.b));
                bool grey = max - min < .12f;
                bool brass = Mathf.Abs(c.r - FrameBrass.r) < .06f && Mathf.Abs(c.g - FrameBrass.g) < .06f && Mathf.Abs(c.b - FrameBrass.b) < .06f;
                return grey || brass;
            }
        }

        public static Text CreateText(Transform parent, string name, string content, int fontSize, Color color,
            TextAnchor align = TextAnchor.MiddleLeft, FontStyle style = FontStyle.Normal)
        {
            var rt = CreateRect(name, parent);
            var txt = rt.gameObject.AddComponent<Text>();
            txt.text = content ?? string.Empty;
            txt.fontSize = fontSize;
            txt.color = color;
            txt.alignment = align;
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            txt.verticalOverflow = VerticalWrapMode.Truncate;
            ApplyFont(txt, fontSize, style);
            txt.raycastTarget = false;
            return txt;
        }

        public static Button CreateButton(Transform parent, string name, string caption, int fontSize,
            Color bgColor, Color textColor, Color borderColor, Action onClick, out Image bgImage, out Text label)
        {
            // A light-coloured (primary) button is not a bright slab: a dark button with its caption in the accent
            // colour. Buttons have no frame or glow; they read by their fill and lighten on hover.
            bool primary = Luminance(bgColor) > .4f && !IsPlain(parent);
            bgImage = CreatePanel(parent, name, primary ? ButtonPrimaryBg : bgColor, raycast: true, frame: false);
            if (!primary) AddBorder(bgImage, borderColor, 1.5f);

            var btn = bgImage.gameObject.AddComponent<Button>();
            btn.targetGraphic = bgImage;
            ColorBlock colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.6f, 1.5f, 1.35f, 1f); // dark fills need a strong lift to read as hover
            colors.pressedColor = new Color(0.86f, 0.86f, 0.86f, 1f);
            colors.disabledColor = new Color(0.55f, 0.55f, 0.60f, 0.72f);
            colors.fadeDuration = .08f;
            btn.colors = colors;
            if (onClick != null) btn.onClick.AddListener(() => onClick());
            bgImage.gameObject.AddComponent<UiPress>();

            label = CreateText(bgImage.transform, "Label", caption, fontSize, primary ? bgColor : textColor,
                TextAnchor.MiddleCenter, FontStyle.Bold);
            Stretch(label.rectTransform, 12f, 6f);
            return btn;
        }

        public static Color ParseHex(string hex, Color fallback)
        {
            return !string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString(hex, out Color c) ? c : fallback;
        }

        public static Color HeroAccentColor(HeroClass hero)
        {
            return ParseHex(HeroCatalog.Get(hero).AccentHex, PrimaryAccent);
        }

        public static Color BandColor(D20Band band)
        {
            switch (band)
            {
                case D20Band.CritFail: return DangerAccent;
                case D20Band.Fail: return NordPalette.WhiterunClay;
                case D20Band.SuccessWithCost: return AmberAccent;
                case D20Band.Success: return MintAccent;
                case D20Band.HighSuccess: return NordPalette.WinterholdSnow;
                case D20Band.CritSuccess: return PrimaryAccent;
                default: return IvoryText;
            }
        }

        public static Color MoodAccentColor(StoryMood mood)
        {
            switch (mood)
            {
                case StoryMood.Tense: return AmberAccent;
                case StoryMood.Eye: return EyeViolet;
                case StoryMood.Auction: return PrimaryAccent;
                case StoryMood.Revelation: return MintAccent;
                case StoryMood.Madness: return DangerAccent;
                case StoryMood.Victory: return MintAccent;
                default: return DividerGold;
            }
        }

        public static Color MadnessColor(int madness)
        {
            if (madness >= 100) return DangerAccent;
            if (madness >= 70) return NordPalette.WhiterunClay;
            if (madness >= 40) return AmberAccent;
            return MintAccent;
        }
    }
}
