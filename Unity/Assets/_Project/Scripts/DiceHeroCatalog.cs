using System;
using UnityEngine;

namespace Horse.Gameplay
{
    /// <summary>Resources/DiceHeroes.asset, written by Tools > Gambit's Eye > Wire dice heroes.</summary>
    public sealed class DiceHeroCatalog : ScriptableObject
    {
        [Serializable]
        public sealed class Entry
        {
            public string key;
            public GameObject model;
            public AnimationClip idle, rollStart, rollA, rollB, stopB;
        }

        public Entry[] heroes = Array.Empty<Entry>();

        public Entry Find(string key)
        {
            foreach (var hero in heroes)
                if (hero.key == key && hero.model) return hero;
            return null;
        }
    }
}
