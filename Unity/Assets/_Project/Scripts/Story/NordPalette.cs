using UnityEngine;

namespace Horse.Gameplay.Story
{
    /// <summary>
    /// The story's colour palette: cold northern stone, smoke, snow and one warm fire. The values are taken from the
    /// public "skyrim &lt;city&gt;" palettes on color-hex.com (author ryan_wnr): plain colour values only, no art, fonts
    /// or interface of the game. Every colour on the story board and its UI is one of these or a darker or lighter
    /// step of one of them.
    /// </summary>
    public static class NordPalette
    {
        // skyrim windhelm — color-hex.com/color-palette/1016458
        public static readonly Color WindhelmStone = Hex(0x595d5c);
        public static readonly Color WindhelmSlate = Hex(0x6d7d85);
        public static readonly Color WindhelmBlue = Hex(0x476f8e);
        public static readonly Color WindhelmMist = Hex(0xa9a7c0);
        // skyrim dawnstar — color-hex.com/color-palette/1016463
        public static readonly Color DawnstarAsh = Hex(0xb5b2b2);
        public static readonly Color DawnstarIron = Hex(0x83898f);
        public static readonly Color DawnstarNight = Hex(0x332f3e);
        public static readonly Color DawnstarUmber = Hex(0x574636);
        // skyrim markarth — color-hex.com/color-palette/1016462
        public static readonly Color MarkarthLeather = Hex(0x4b3a2b);
        public static readonly Color MarkarthBronze = Hex(0x8a7259);
        public static readonly Color MarkarthEmber = Hex(0xac6c38);
        // skyrim morthal — color-hex.com/color-palette/1016460
        public static readonly Color MorthalFen = Hex(0x5c5752);
        public static readonly Color MorthalBog = Hex(0x414c3c);
        public static readonly Color MorthalSoot = Hex(0x383830);
        // skyrim winterhold — color-hex.com/color-palette/1016466
        public static readonly Color WinterholdSnow = Hex(0xe6ecec);
        public static readonly Color WinterholdFrost = Hex(0xb0b0b2);
        public static readonly Color WinterholdGlacier = Hex(0x77909f);
        public static readonly Color WinterholdIce = Hex(0xa4b4bb);
        // skyrim whiterun — color-hex.com/color-palette/1016465
        public static readonly Color WhiterunStraw = Hex(0xe9e09f);
        public static readonly Color WhiterunClay = Hex(0xa66e53);
        // skyrim solitude — color-hex.com/color-palette/1016459
        public static readonly Color SolitudeBlood = Hex(0x552a24);
        public static readonly Color SolitudeChar = Hex(0x34221b);

        // Roles.
        public static Color Stone => WindhelmStone;
        public static Color StoneLight => DawnstarIron;
        public static Color StoneDark => MorthalSoot;
        public static Color Fire => MarkarthEmber;
        public static Color FireCore => WhiterunStraw;
        public static Color Text => WinterholdSnow;
        public static Color TextMuted => WinterholdFrost;
        public static Color Gold => WhiterunStraw;
        public static Color Cold => WinterholdIce;
        public static Color Danger => Step(SolitudeBlood, 2.2f);
        /// <summary>Neutral panel grey: half Dawnstar night, half Windhelm stone (no olive, no blue under the grade).</summary>
        public static Color Slate => Color.Lerp(DawnstarNight, WindhelmStone, .5f);

        /// <summary>A darker (k &lt; 1) or lighter (k &gt; 1) step of a palette colour, alpha kept.</summary>
        public static Color Step(Color c, float k) => new Color(Mathf.Clamp01(c.r * k), Mathf.Clamp01(c.g * k), Mathf.Clamp01(c.b * k), c.a);

        public static Color WithAlpha(Color c, float a) => new Color(c.r, c.g, c.b, a);

        static Color Hex(int rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1f);
    }
}
