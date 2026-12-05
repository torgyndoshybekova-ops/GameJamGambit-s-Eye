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
    /// Depth by chapter, in the northern palette (Horse.Gameplay.Story.NordPalette): grey stone with pale straw runes
    /// at the top, down to dried-blood rock lit by the pulsing Eye. The Eye burns ember orange at every depth (the
    /// fire lens of the board), a little redder each chapter. Each chapter is darker and narrower than the last.
    /// </summary>
    public static class DescentDepth
    {
        public const int BottomMeters = 666;

        static readonly DescentLevel[] Levels =
        {
            new(DescentChapter.Prologue, 40, "Пролог · Бросок, которого не было",
                "#4b3a2d", "#e9e09f", "#0c0907", "#c8601f", "#dcb88e", 10f, 52f, .30f, .45f, 7.5f, 7.4f,
                DescentProps.Chains),
            new(DescentChapter.Gallery, 120, "Глава I · Галерея предсказаний",
                "#4a392b", "#e9e09f", "#0b0806", "#c8601f", "#d8b088", 9.5f, 48f, .36f, .54f, 6.2f, 7.0f,
                DescentProps.Chains | DescentProps.Roots | DescentProps.Frescoes),
            new(DescentChapter.Market, 230, "Глава II · Рынок последнего шанса",
                "#46362a", "#e0c49a", "#0a0806", "#cc5a20", "#cfa47c", 9f, 44f, .42f, .62f, 5.0f, 6.6f,
                DescentProps.Chains | DescentProps.BlueTorches | DescentProps.Roots),
            new(DescentChapter.Doors, 350, "Глава III · Зал семи дверей",
                "#413128", "#d9b9a0", "#090706", "#d05322", "#c99c80", 8.5f, 40f, .50f, .70f, 3.9f, 6.2f,
                DescentProps.Doors | DescentProps.Chains | DescentProps.BlueTorches),
            new(DescentChapter.Infirmary, 470, "Глава IV · Лазарет без живых",
                "#3f3029", "#ecdcc8", "#0a0807", "#d24c22", "#cdb39a", 8f, 36f, .58f, .80f, 3.0f, 5.8f,
                DescentProps.Bones | DescentProps.Mirrors | DescentProps.Roots),
            new(DescentChapter.Heart, 590, "Глава V · Сердце Глаза",
                "#3e2620", "#c08463", "#0e0606", "#d8432a", "#d0a088", 7.5f, 32f, .66f, .90f, 2.2f, 5.4f,
                DescentProps.Rings | DescentProps.Chains | DescentProps.Bones),
            new(DescentChapter.LastRoll, 666, "Глава VI · Последний бросок",
                "#34221b", "#bb5c4f", "#0c0504", "#e03a24", "#a66e53", 7f, 29f, .74f, 1.00f, 1.6f, 5.1f,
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

        /// <summary>Depth of a campaign chapter of campaign.json: prologue, then chapter1..chapter6 down to the Eye.</summary>
        public static DescentChapter ForChapter(string chapterId, DescentChapter fallback = DescentChapter.Prologue)
        {
            switch (chapterId)
            {
                case "prologue": return DescentChapter.Prologue;
                case "chapter1": return DescentChapter.Gallery;
                case "chapter2": return DescentChapter.Market;
                case "chapter3": return DescentChapter.Doors;
                case "chapter4": return DescentChapter.Infirmary;
                case "chapter5": return DescentChapter.Heart;
                case "chapter6": return DescentChapter.LastRoll;
                default: return fallback;
            }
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
