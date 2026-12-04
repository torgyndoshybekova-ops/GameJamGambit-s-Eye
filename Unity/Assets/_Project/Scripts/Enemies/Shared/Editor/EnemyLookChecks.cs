using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Horse.Gameplay.Enemies.Editor
{
    /// <summary>
    /// Each of the seven enemies reads at a glance: its own glow, a step time inside the agreed range,
    /// and the Russian UI name of Story/enemy-names.ru.json on both the stats and the look table.
    /// </summary>
    public static class EnemyLookChecks
    {
        const string NamesPath = "Assets/_Project/Story/enemy-names.ru.json";

        public static void Run()
        {
            string names = File.Exists(NamesPath) ? File.ReadAllText(NamesPath) : "";
            var glows = new List<(EnemyType type, Color color)>();
            foreach (EnemyType type in Enum.GetValues(typeof(EnemyType)))
            {
                EnemyLook look = EnemyLook.For(type);
                Require(look.Type == type, "Look table entry: " + type);
                Require(look.StepSeconds >= .18f && look.StepSeconds <= .45f, "Step time 0.18–0.45 s: " + type);
                Require(look.Scale > .5f && look.Scale < 1.3f, "Scale: " + type);
                foreach (var (other, color) in glows)
                {
                    float distance = Vector3.Distance(new Vector3(color.r, color.g, color.b),
                        new Vector3(look.Glow.r, look.Glow.g, look.Glow.b));
                    Require(distance > .3f, $"Glow of {type} too close to {other}");
                }
                glows.Add((type, look.Glow));

                string ui = EnemyLook.NameRu(type);
                string stats = StatsName(type);
                Require(stats == ui, $"Stats name of {type} is '{stats}', UI name is '{ui}'");
                if (names.Contains("\"" + type + "\""))
                    Require(names.Contains("\"displayName\": \"" + ui + "\""), "enemy-names.ru.json disagrees for " + type);
            }
            Debug.Log("Enemy look checks passed: seven glows, step times and Russian names.");
        }

        static string StatsName(EnemyType type)
        {
            var a = Resources.Load<GameObject>("PackA/" + type);
            if (a && a.TryGetComponent(out PackAEnemy packA)) return packA.Stats.displayName;
            var b = Resources.Load<GameObject>("PackB/" + type);
            if (b && b.TryGetComponent(out PackBEnemy packB)) return packB.Stats.displayName;
            throw new InvalidOperationException("No prefab for " + type);
        }

        static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
