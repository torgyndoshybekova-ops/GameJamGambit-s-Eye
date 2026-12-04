using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Horse.Gameplay;
using UnityEditor;
using UnityEngine;

internal static class WireDiceHeroes
{
    const string Models = "Assets/_Project/Art/Models/DiceHeroes";
    const string CatalogPath = "Assets/_Project/Scenes/DefaultTheme/Resources/DiceHeroes.asset";

    public static bool IsWired => AssetDatabase.LoadAssetAtPath<DiceHeroCatalog>(CatalogPath);

    // Batch: -executeMethod WireDiceHeroes.Run
    [MenuItem("Tools/Gambit's Eye/Wire dice heroes")]
    public static void Run()
    {
        if (!EditorApplication.ExecuteMenuItem("Tools/Dice Heroes/Set up FBX files"))
            throw new Exception("DiceHeroesSetup menu item not found");

        var heroes = new List<DiceHeroCatalog.Entry>();
        foreach (string path in Directory.GetFiles(Models, "DiceWalk_*.fbx").OrderBy(p => p, StringComparer.Ordinal))
        {
            string asset = Models + "/" + Path.GetFileName(path);
            var clips = AssetDatabase.LoadAllAssetsAtPath(asset).OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__preview__", StringComparison.Ordinal)).ToDictionary(c => c.name);
            AnimationClip Clip(string name) => clips.TryGetValue(name, out var clip)
                ? clip : throw new Exception($"{asset}: clip {name} is missing");
            heroes.Add(new DiceHeroCatalog.Entry
            {
                key = Path.GetFileNameWithoutExtension(asset).Substring("DiceWalk_".Length),
                model = AssetDatabase.LoadAssetAtPath<GameObject>(asset),
                idle = Clip("Idle"), rollStart = Clip("RollStart"), rollA = Clip("RollA"),
                rollB = Clip("RollB"), stopB = Clip("StopB"),
            });
        }
        if (heroes.Count == 0) throw new Exception("No DiceWalk_*.fbx found");

        var catalog = AssetDatabase.LoadAssetAtPath<DiceHeroCatalog>(CatalogPath);
        if (!catalog)
        {
            catalog = ScriptableObject.CreateInstance<DiceHeroCatalog>();
            AssetDatabase.CreateAsset(catalog, CatalogPath);
        }
        catalog.heroes = heroes.ToArray();
        EditorUtility.SetDirty(catalog);
        AssetDatabase.SaveAssets();
        Debug.Log($"[WireDiceHeroes] {heroes.Count} heroes wired.");
    }
}
