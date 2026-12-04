using System;
using UnityEngine;

namespace Horse.Gameplay.Descent
{
    public enum DescentChapter { Prologue, Gallery, Market, Doors, Infirmary, Heart, LastRoll }

    [Flags]
    public enum DescentProps
    {
        None = 0, Chains = 1, Roots = 2, Frescoes = 4, BlueTorches = 8, Doors = 16, Bones = 32, Mirrors = 64, Rings = 128
    }

    /// <summary>One step of the descent: how deep, how dark, how close the Eye is.</summary>
    public readonly struct DescentLevel
    {
        public readonly DescentChapter Chapter;
        public readonly int DepthMeters;
        public readonly string Title;
        public readonly Color Stone, Rune, Fog, Eye, Key;
        public readonly float FogNear, FogFar, HeightFog;
        public readonly float EyeSize, BlinkSeconds;
        public readonly float ShaftHalfWidth;
        public readonly DescentProps Props;

        public DescentLevel(DescentChapter chapter, int depth, string title, string stone, string rune, string fog,
            string eye, string key, float fogNear, float fogFar, float heightFog, float eyeSize, float blink,
            float halfWidth, DescentProps props)
        {
            Chapter = chapter;
            DepthMeters = depth;
            Title = title;
            Stone = Hex(stone);
            Rune = Hex(rune);
            Fog = Hex(fog);
            Eye = Hex(eye);
            Key = Hex(key);
            FogNear = fogNear;
            FogFar = fogFar;
            HeightFog = heightFog;
            EyeSize = eyeSize;
            BlinkSeconds = blink;
            ShaftHalfWidth = halfWidth;
            Props = props;
        }

        static Color Hex(string hex) => ColorUtility.TryParseHtmlString(hex, out Color c) ? c : Color.magenta;
    }

    /// <summary>
    /// Depth by chapter, from cold turquoise stone with amber runes (the Dungeon theme of horse_art.py)
    /// down to crimson-violet rock lit by the pulsing Eye. Each chapter is darker and narrower than the last.
    /// </summary>
    public static class DescentDepth
    {
        public const int BottomMeters = 666;

        static readonly DescentLevel[] Levels =
        {
            new(DescentChapter.Prologue, 40, "Пролог · Бросок, которого не было",
                "#24484b", "#f0b45a", "#06141a", "#ff6a55", "#a8c8cc", 10f, 52f, .30f, .45f, 7.5f, 7.4f,
                DescentProps.Chains),
            new(DescentChapter.Gallery, 120, "Глава I · Галерея предсказаний",
                "#21434a", "#f2b85c", "#05121a", "#ff5d50", "#a0c2c8", 9.5f, 48f, .36f, .54f, 6.2f, 7.0f,
                DescentProps.Chains | DescentProps.Roots | DescentProps.Frescoes),
            new(DescentChapter.Market, 230, "Глава II · Рынок последнего шанса",
                "#1f3646", "#63bcff", "#050c19", "#ff5257", "#98b4e0", 9f, 44f, .42f, .62f, 5.0f, 6.6f,
                DescentProps.Chains | DescentProps.BlueTorches | DescentProps.Roots),
            new(DescentChapter.Doors, 350, "Глава III · Зал семи дверей",
                "#262c47", "#c7a4ff", "#070818", "#ff4a62", "#a6a6d6", 8.5f, 40f, .50f, .70f, 3.9f, 6.2f,
                DescentProps.Doors | DescentProps.Chains | DescentProps.BlueTorches),
            new(DescentChapter.Infirmary, 470, "Глава IV · Лазарет без живых",
                "#2e2642", "#bfe3f0", "#0a0714", "#ff3f62", "#b4a8cc", 8f, 36f, .58f, .80f, 3.0f, 5.8f,
                DescentProps.Bones | DescentProps.Mirrors | DescentProps.Roots),
            new(DescentChapter.Heart, 590, "Глава V · Сердце Глаза",
                "#3a1a35", "#ff5f6e", "#0f0410", "#ff3248", "#d09aae", 7.5f, 32f, .66f, .90f, 2.2f, 5.4f,
                DescentProps.Rings | DescentProps.Chains | DescentProps.Bones),
            new(DescentChapter.LastRoll, 666, "Глава VI · Последний бросок",
                "#3e1227", "#ff3c3c", "#0c0208", "#ff2440", "#e098a2", 7f, 29f, .74f, 1.00f, 1.6f, 5.1f,
                DescentProps.Rings | DescentProps.Chains),
        };

        public static int Count => Levels.Length;
        public static DescentLevel Get(DescentChapter chapter) => Levels[(int)chapter];

        /// <summary>Where a campaign_route node sits in the descent. Unknown nodes keep the given fallback.</summary>
        public static DescentChapter ForNode(string nodeId, DescentChapter fallback = DescentChapter.Prologue)
        {
            if (string.IsNullOrEmpty(nodeId)) return fallback;
            if (nodeId == "gallery" || nodeId == "run_gallery") return DescentChapter.Gallery;
            if (nodeId == "market" || nodeId == "run_after_market") return DescentChapter.Market;
            if (nodeId == "doors" || nodeId.StartsWith("trial_", StringComparison.Ordinal)) return DescentChapter.Doors;
            if (nodeId == "infirmary") return DescentChapter.Infirmary;
            if (nodeId == "heart_vision" || nodeId.StartsWith("boss", StringComparison.Ordinal)) return DescentChapter.Heart;
            if (nodeId == "duel" || nodeId == "final_choice" || nodeId == "ending") return DescentChapter.LastRoll;
            return fallback;
        }

        /// <summary>"Глава II" out of "Глава II · Рынок последнего шанса".</summary>
        public static string ShortTitle(DescentChapter chapter)
        {
            string title = Get(chapter).Title;
            int dot = title.IndexOf(" · ", StringComparison.Ordinal);
            return dot > 0 ? title.Substring(0, dot) : title;
        }

        /// <summary>HUD text such as "−230 м".</summary>
        public static string FormatDepth(float meters) => "−" + Mathf.RoundToInt(meters) + " м";
    }
}
