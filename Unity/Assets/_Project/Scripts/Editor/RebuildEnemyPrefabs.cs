using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Horse.Gameplay.Enemies;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

/// <summary>
/// Rebuilds the Pack A and Pack B enemy prefabs from the Blender v2 models (Art/Scripts/SM_Enemy_*.py).
/// The prefab root, its enemy component, Contact and Signal stay; the model under Visual is replaced.
/// Every enemy gets its own materials: one per palette role of its Blender script, so colours match the concept.
/// Batch: -executeMethod RebuildEnemyPrefabs.Run
/// </summary>
internal static class RebuildEnemyPrefabs
{
    const string Models = "Assets/_Project/Art/Models/Enemies/";
    const string MaterialFolder = "Assets/_Project/Art/Models/Enemies/Materials";
    const string PackA = "Assets/_Project/Scripts/Enemies/PackA/Resources/PackA/";
    const string PackB = "Assets/_Project/Scripts/Enemies/PackB/Resources/PackB/";
    const string Template = "Assets/_Project/Scripts/Enemies/PackA/Palette.asset";

    sealed class Enemy
    {
        public string Name, Prefab, Model;
        public bool PackB;
    }

    static readonly Enemy[] Enemies =
    {
        new Enemy { Name = "Boggle", Prefab = PackA + "Boggle.prefab", Model = "SM_Enemy_Boggle" },
        new Enemy { Name = "Quickling", Prefab = PackA + "Quickling.prefab", Model = "SM_Enemy_Quickling" },
        new Enemy { Name = "Magmin", Prefab = PackA + "Magmin.prefab", Model = "SM_Enemy_Magmin" },
        new Enemy { Name = "Mimic", Prefab = PackA + "Mimic.prefab", Model = "SM_Enemy_MimicChest" },
        new Enemy { Name = "Darkling", Prefab = PackB + "Darkling.prefab", Model = "SM_Enemy_Darkling", PackB = true },
        new Enemy { Name = "Gargoyle", Prefab = PackB + "Gargoyle.prefab", Model = "SM_Enemy_Gargoyle", PackB = true },
        new Enemy { Name = "WillOWisp", Prefab = PackB + "WillOWisp.prefab", Model = "SM_Enemy_WillOWisp", PackB = true },
    };

    // Parts the enemy code moves, turns or scales: they must come in with an identity rotation and unit scale.
    static readonly string[] Driven = { "Pool", "Portal", "Wake", "Embers", "Burst", "Lid", "Fangs", "Tendril", "Wing_L", "Wing_R" };

    [MenuItem("Tools/Gambit's Eye/Enemies: print v2 model layout")]
    public static void Probe()
    {
        var log = new StringBuilder();
        foreach (var e in Enemies)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(Models + e.Model + ".fbx");
            if (!model) throw new Exception("Missing " + e.Model);
            log.AppendLine($"{e.Model}: root rot {model.transform.localRotation.eulerAngles} scale {model.transform.localScale}");
            foreach (Transform part in model.transform)
            {
                var r = part.GetComponent<Renderer>();
                var mesh = part.GetComponent<MeshFilter>()?.sharedMesh;
                log.AppendLine($"  {part.name} pos {part.localPosition:F3} rot {part.localRotation.eulerAngles:F1} scale {part.localScale:F3} " +
                    $"children {part.childCount} tris {(mesh ? mesh.triangles.Length / 3 : 0)} bounds {(mesh ? mesh.bounds.ToString("F2") : "-")} " +
                    $"mats [{(r ? string.Join(", ", r.sharedMaterials.Select(m => m ? m.name : "null")) : "")}]");
            }
        }
        Debug.Log("[RebuildEnemyPrefabs] layout\n" + log);
    }

    [MenuItem("Tools/Gambit's Eye/Enemies: rebuild prefabs from v2 models")]
    public static void Run()
    {
        if (!AssetDatabase.IsValidFolder(MaterialFolder))
            AssetDatabase.CreateFolder(Path.GetDirectoryName(MaterialFolder).Replace('\\', '/'), Path.GetFileName(MaterialFolder));
        var template = AssetDatabase.LoadAllAssetsAtPath(Template).OfType<Material>()
            .First(m => m.name == "M_Slate");
        var report = new StringBuilder();
        foreach (var e in Enemies) Rebuild(e, template, report);
        AssetDatabase.SaveAssets();
        Debug.Log("[RebuildEnemyPrefabs] done\n" + report);
    }

    static void Rebuild(Enemy e, Material template, StringBuilder report)
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(Models + e.Model + ".fbx");
        if (!model) throw new Exception("Missing " + e.Model);
        var materials = Materials(e, template);

        var root = PrefabUtility.LoadPrefabContents(e.Prefab);
        try
        {
            var visual = root.transform.Find("Visual") ?? throw new Exception(e.Prefab + ": no Visual");
            var contact = visual.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Contact");
            string contactParent = contact ? contact.parent.name : null;
            if (contact) contact.SetParent(root.transform, false);
            for (int i = visual.childCount - 1; i >= 0; i--) Object.DestroyImmediate(visual.GetChild(i).gameObject);
            visual.localPosition = Vector3.zero;
            visual.localRotation = Quaternion.identity;
            visual.localScale = Vector3.one;

            // Pack B turns Visual by 180 degrees at runtime; the inner Model node turns the face back to the player.
            var holder = e.PackB ? Node("Model", visual, Quaternion.Euler(0, 180, 0)) : visual;
            var parts = Unpack(model, holder);
            int triangles = 0;
            foreach (var part in parts)
            {
                if (Driven.Contains(part.name) &&
                    (Quaternion.Angle(part.localRotation, Quaternion.identity) > .01f || (part.localScale - Vector3.one).sqrMagnitude > 1e-6f))
                    throw new Exception($"{e.Model}/{part.name} is driven by code but imports with rotation {part.localRotation.eulerAngles} scale {part.localScale}");
                triangles += Dress(part, materials, e.Model);
            }
            if (triangles > 1500) throw new Exception($"{e.Model}: {triangles} triangles");

            if (contact)
            {
                var parent = parts.FirstOrDefault(p => p.name == contactParent) ?? visual;
                contact.SetParent(parent, false);
            }
            if (e.PackB) BindPackB(e, root, visual, holder, materials);

            PrefabUtility.SaveAsPrefabAsset(root, e.Prefab);
            report.AppendLine($"{e.Name}: {triangles} tris, parts {string.Join(", ", parts.Select(p => p.name))}");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    // Batch: -executeMethod RebuildEnemyPrefabs.RenderPreview -previewOut <png>
    // All seven prefabs in a row, initialised as the game spawns them, seen from the game's pitch.
    public static void RenderPreview()
    {
        var args = Environment.GetCommandLineArgs();
        int at = Array.IndexOf(args, "-previewOut");
        string output = at >= 0 && at + 1 < args.Length ? args[at + 1]
            : Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Builds", "enemies_preview.png"));
        var stage = new GameObject("Enemy preview");
        try
        {
            for (int i = 0; i < Enemies.Length; i++)
            {
                var unit = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Enemies[i].Prefab), stage.transform, false);
                var cell = new Horse.Core.Cell(i, 0);
                if (unit.TryGetComponent(out PackAEnemy a)) a.Initialize(cell, null);
                if (unit.TryGetComponent(out PackBEnemy b)) b.Initialize(cell, null);
                var tile = GameObject.CreatePrimitive(PrimitiveType.Cube);
                tile.transform.SetParent(stage.transform, false);
                tile.transform.localPosition = new Vector3(i, -.05f, 0);
                tile.transform.localScale = new Vector3(.96f, .1f, .96f);
                var tileMaterial = new Material(AssetDatabase.LoadAllAssetsAtPath(Template).OfType<Material>().First(m => m.name == "M_Slate"));
                tileMaterial.SetColor("_Color", i % 2 == 0 ? new Color(.93f, .88f, .80f) : new Color(.16f, .15f, .2f));
                tile.GetComponent<Renderer>().sharedMaterial = tileMaterial;
            }
            var light = new GameObject("Sun").AddComponent<Light>();
            light.transform.SetParent(stage.transform, false);
            light.type = LightType.Directional;
            light.intensity = 1.2f;
            light.transform.rotation = Quaternion.Euler(50, -30, 0);
            var camera = new GameObject("Camera").AddComponent<Camera>();
            camera.transform.SetParent(stage.transform, false);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.05f, .07f, .16f);
            camera.orthographic = true;
            camera.orthographicSize = .62f;
            camera.transform.rotation = Quaternion.Euler(51, 0, 0);
            camera.transform.position = new Vector3(3f, .38f, 0) - camera.transform.forward * 8f;
            var target = new RenderTexture(3360, 600, 24);
            camera.targetTexture = target;
            camera.aspect = 3360f / 600f;
            camera.Render();
            RenderTexture.active = target;
            var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            RenderTexture.active = null;
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            File.WriteAllBytes(output, image.EncodeToPNG());
            Debug.Log("[RebuildEnemyPrefabs] preview " + output);
        }
        finally
        {
            Object.DestroyImmediate(stage);
        }
    }

    static Transform Node(string name, Transform parent, Quaternion rotation)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent, false);
        t.localRotation = rotation;
        return t;
    }

    // A plain copy of the model; its top-level parts become children of the holder (the enemy code finds them by name).
    static List<Transform> Unpack(GameObject model, Transform holder)
    {
        var copy = Object.Instantiate(model);
        copy.transform.SetParent(holder, false);
        copy.transform.localPosition = Vector3.zero;
        var parts = copy.transform.Cast<Transform>().ToList();
        foreach (var part in parts) part.SetParent(holder, true);
        Object.DestroyImmediate(copy);
        foreach (var part in parts) Snap(part);
        return parts;
    }

    // Removes float noise left by the axis conversion so identity really is identity.
    static void Snap(Transform t)
    {
        if (Quaternion.Angle(t.localRotation, Quaternion.identity) < .01f) t.localRotation = Quaternion.identity;
        var s = t.localScale;
        if ((s - Vector3.one).sqrMagnitude < 1e-6f) t.localScale = Vector3.one;
    }

    static int Dress(Transform part, Dictionary<string, Material> materials, string model)
    {
        int triangles = 0;
        foreach (var renderer in part.GetComponentsInChildren<MeshRenderer>(true))
        {
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            var slots = renderer.sharedMaterials;
            for (int i = 0; i < slots.Length; i++)
            {
                string role = Role(slots[i] ? slots[i].name : "");
                if (!materials.TryGetValue(role, out var material))
                    throw new Exception($"{model}/{renderer.name}: role '{role}' is not in the palette of its Blender script");
                slots[i] = material;
            }
            renderer.sharedMaterials = slots;
            var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
            for (int i = 0; i < mesh.subMeshCount; i++) triangles += (int)mesh.GetIndexCount(i) / 3;
        }
        return triangles;
    }

    // The FBX importer names the slots M_<role>, sometimes with a Blender .001 suffix.
    static string Role(string materialName) => Regex.Replace(materialName, @"^M_|(\.\d+)$", "");

    static void BindPackB(Enemy e, GameObject root, Transform visual, Transform holder, Dictionary<string, Material> materials)
    {
        var unit = root.GetComponent<PackBEnemy>();
        var so = new SerializedObject(unit);
        so.FindProperty("visual").objectReferenceValue = visual;
        Transform Part(string name) => holder.Find(name) ?? throw new Exception($"{e.Model}: no {name}");
        switch (e.Name)
        {
            case "Gargoyle":
                so.FindProperty("leftWing").objectReferenceValue = Part("Wing_L");
                so.FindProperty("rightWing").objectReferenceValue = Part("Wing_R");
                so.FindProperty("eyes").objectReferenceValue = Part("Eyes").gameObject;
                break;
            case "WillOWisp":
                // Shown while the wisp is invisible: a copy of the arcs outside Visual, which follows Visual's pose.
                var sparks = root.transform.Find("Hidden wisps") ?? new GameObject("Hidden wisps").transform;
                sparks.SetParent(root.transform, false);
                for (int i = sparks.childCount - 1; i >= 0; i--) Object.DestroyImmediate(sparks.GetChild(i).gameObject);
                var inner = Node("Model", sparks, holder.localRotation);
                var arcs = Object.Instantiate(Part("Arcs").gameObject, inner, false);
                arcs.name = "Arcs";
                so.FindProperty("sparks").objectReferenceValue = sparks.gameObject;
                break;
        }
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    // ---- Materials: one per role of the enemy's Blender palette

    static Dictionary<string, Material> Materials(Enemy e, Material template)
    {
        var result = new Dictionary<string, Material>();
        foreach (var (role, color, rough, emit, metal) in Palette(e.Model))
        {
            string path = $"{MaterialFolder}/{e.Name}_{role}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material)
            {
                material = new Material(template);
                AssetDatabase.CreateAsset(material, path);
            }
            else material.CopyPropertiesFromMaterial(template);
            material.name = $"{e.Name}_{role}";
            material.SetColor("_Color", color);
            material.SetFloat("_Smoothness", Mathf.Clamp(1.05f - rough * 1.1f, .29f, .85f));
            material.SetFloat("_Metallic", metal * .55f);
            material.SetColor("_EmissionColor", emit > 0 ? color * (emit * .6f) : Color.black);
            // Near-black voids stay black at the silhouette, as the old Ink role did.
            if (color.maxColorComponent < .12f) material.SetFloat("_BacklightStrength", .005f);
            EditorUtility.SetDirty(material);
            result[role] = material;
        }
        return result;
    }

    static readonly Regex Entry = new Regex(
        @"""(\w+)""\s*:\s*\(\s*""#([0-9A-Fa-f]{6})""\s*,\s*([\d.]+)\s*(?:,\s*\{([^}]*)\})?\s*\)");

    static IEnumerable<(string role, Color color, float rough, float emit, float metal)> Palette(string model)
    {
        string script = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Art", "Scripts", model + ".py"));
        string text = File.ReadAllText(script);
        int start = text.IndexOf("PALETTE", StringComparison.Ordinal);
        if (start < 0) throw new Exception(script + ": no PALETTE");
        int end = text.IndexOf("\n}", start, StringComparison.Ordinal);
        string block = text.Substring(start, end - start);
        int count = 0;
        foreach (Match m in Entry.Matches(block))
        {
            ColorUtility.TryParseHtmlString("#" + m.Groups[2].Value, out var color);
            float Option(string key)
            {
                var o = Regex.Match(m.Groups[4].Value, $@"""{key}""\s*:\s*([\d.]+)");
                return o.Success ? float.Parse(o.Groups[1].Value, CultureInfo.InvariantCulture) : 0f;
            }
            count++;
            yield return (m.Groups[1].Value, color, float.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture), Option("emit"), Option("metal"));
        }
        if (count == 0) throw new Exception(script + ": empty PALETTE");
    }
}
