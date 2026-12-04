using UnityEngine;

namespace Horse.Gameplay.Enemies
{
    public enum EnemyMoveStyle { Skitter, Dash, Lumber, Hop, Glide, Flap, Float }
    public enum EnemyDeathStyle { IntoPortal, IntoTrail, Burst, Planks, Ash, Petrify, Implode }

    /// <summary>
    /// How each enemy reads at a glance from the 51° camera: size, signature glow, rhythm of movement, death.
    /// Enemies glow warm or acid; the dice heroes keep their own ivory and gold.
    /// </summary>
    public readonly struct EnemyLook
    {
        public readonly EnemyType Type;
        public readonly string SizeRu;
        public readonly float Scale;          // relative to the v2 model, which fills a tile
        public readonly Color Glow;           // ground sigil, afterimages, debris
        public readonly Color Eyes;
        public readonly float StepSeconds;    // one cell of travel
        public readonly EnemyMoveStyle Move;
        public readonly EnemyDeathStyle Death;
        public readonly float IdleHz, IdleAmount;
        public readonly float Hover;          // metres above the tile
        public readonly float SigilRadius;

        EnemyLook(EnemyType type, string size, float scale, string glow, string eyes, float step, EnemyMoveStyle move,
            EnemyDeathStyle death, float idleHz, float idleAmount, float hover, float sigil)
        {
            Type = type;
            SizeRu = size;
            Scale = scale;
            Glow = Hex(glow);
            Eyes = Hex(eyes);
            StepSeconds = step;
            Move = move;
            Death = death;
            IdleHz = idleHz;
            IdleAmount = idleAmount;
            Hover = hover;
            SigilRadius = sigil;
        }

        static Color Hex(string hex) => ColorUtility.TryParseHtmlString(hex, out Color c) ? c : Color.magenta;

        public static EnemyLook For(EnemyType type) => type switch
        {
            EnemyType.Boggle => new(type, "маленький, 0.6 м", .72f, "#9b5cff", "#ffd84a", .32f,
                EnemyMoveStyle.Skitter, EnemyDeathStyle.IntoPortal, 2.6f, .035f, 0f, .46f),
            EnemyType.Quickling => new(type, "маленький, 0.65 м", .76f, "#2fd8ff", "#7ff6ff", .18f,
                EnemyMoveStyle.Dash, EnemyDeathStyle.IntoTrail, 4.2f, .025f, .04f, .42f),
            EnemyType.Magmin => new(type, "средний, 0.75 м", .9f, "#ff4a12", "#ffcf3a", .45f,
                EnemyMoveStyle.Lumber, EnemyDeathStyle.Burst, 1.1f, .05f, 0f, .56f),
            EnemyType.Mimic => new(type, "средний, сундук", .95f, "#ffc43a", "#ff8a1e", .30f,
                EnemyMoveStyle.Hop, EnemyDeathStyle.Planks, .35f, .012f, 0f, .54f),
            EnemyType.Darkling => new(type, "средний, 0.8 м", .9f, "#e8eeff", "#ffffff", .36f,
                EnemyMoveStyle.Glide, EnemyDeathStyle.Ash, .8f, .02f, 0f, .5f),
            EnemyType.Gargoyle => new(type, "крупный, 0.95 м", 1.15f, "#c8ff2a", "#ffa43a", .42f,
                EnemyMoveStyle.Flap, EnemyDeathStyle.Petrify, .5f, .01f, 0f, .66f),
            _ => new(type, "парит", .8f, "#7dffc0", "#ffd25a", .40f,
                EnemyMoveStyle.Float, EnemyDeathStyle.Implode, 1.4f, .1f, .32f, .4f),
        };

        /// <summary>UI name: the Russian names of Docs/ENEMY_NAMES.md and Story/enemy-names.ru.json.</summary>
        public static string NameRu(EnemyType type) => type switch
        {
            EnemyType.Boggle => "Смазень",
            EnemyType.Quickling => "Скокрень",
            EnemyType.Magmin => "Магмин",
            EnemyType.Mimic => "Мимик",
            EnemyType.Darkling => "Тенегран",
            EnemyType.Gargoyle => "Горгулья",
            _ => "Блуждающий огонёк",
        };
    }
}
