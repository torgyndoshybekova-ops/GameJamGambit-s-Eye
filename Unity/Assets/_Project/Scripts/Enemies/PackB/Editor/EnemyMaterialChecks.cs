using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Horse.Gameplay.Enemies.Editor
{
    /// <summary>Checks imported FBX slot order against the prefab after an enemy model reimport.</summary>
    public sealed class EnemyMaterialChecks : IPreprocessBuildWithReport
    {
        public int callbackOrder => -100;

        public void OnPreprocessBuild(BuildReport report) => Run();

        [MenuItem("Tools/Enemies/Check Pack A and B material bindings")]
        public static void Run()
        {
            var errors = new List<string>();
            int renderers = 0;
            foreach (string resource in new[] { "PackA/Boggle", "PackA/Quickling", "PackA/Magmin", "PackA/Mimic",
                "PackB/Darkling", "PackB/Gargoyle", "PackB/WillOWisp" })
            {
                GameObject prefab = Resources.Load<GameObject>(resource);
                if (!prefab) { errors.Add(resource + ": prefab missing"); continue; }
                foreach (MeshFilter filter in prefab.GetComponentsInChildren<MeshFilter>(true))
                {
                    string context = resource + "/" + filter.name;
                    Mesh mesh = filter.sharedMesh;
                    MeshRenderer renderer = filter.GetComponent<MeshRenderer>();
                    if (!mesh || !renderer) { errors.Add(context + ": missing mesh or renderer after FBX import"); continue; }
                    renderers++;
                    Material[] materials = renderer.sharedMaterials;
                    if (materials.Length != mesh.subMeshCount)
                        errors.Add(context + ": " + materials.Length + " materials for " + mesh.subMeshCount + " submeshes");
                    for (int slot = 0; slot < materials.Length; slot++)
                    {
                        Material material = materials[slot];
                        if (!material || !material.shader)
                        { errors.Add(context + ": missing material/shader in slot " + slot); continue; }
                        string expectedShader = filter.name == "Contact" ? "Horse/Ride Blob Shadow" : "Horse/Ride Surface";
                        if (material.shader.name != expectedShader)
                            errors.Add(context + ": shader " + material.shader.name + " in slot " + slot);
                    }
                    string meshPath = AssetDatabase.GetAssetPath(mesh);
                    if (!meshPath.StartsWith("Assets/_Project/Art/Models/Enemies/", StringComparison.Ordinal) ||
                        !meshPath.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase)) continue;
                    GameObject imported = AssetDatabase.LoadAssetAtPath<GameObject>(meshPath);
                    MeshFilter source = imported ? imported.GetComponentsInChildren<MeshFilter>(true)
                        .FirstOrDefault(candidate => candidate.sharedMesh == mesh) : null;
                    if (!source) { errors.Add(context + ": referenced mesh not present in imported FBX"); continue; }
                    MeshRenderer sourceRenderer = source.GetComponent<MeshRenderer>();
                    if (!sourceRenderer) { errors.Add(context + ": FBX renderer missing"); continue; }
                    Material[] sourceMaterials = sourceRenderer.sharedMaterials;
                    if (sourceMaterials.Length != materials.Length)
                        errors.Add(context + ": imported FBX material count differs");
                    for (int slot = 0; slot < Math.Min(sourceMaterials.Length, materials.Length); slot++)
                    {
                        if (!sourceMaterials[slot] || !materials[slot]) continue;
                        if (Role(sourceMaterials[slot].name, prefab.name) != Role(materials[slot].name, prefab.name))
                            errors.Add(context + ": slot " + slot + " expects " + sourceMaterials[slot].name + ", got " + materials[slot].name);
                    }
                }
            }
            if (errors.Count > 0)
                throw new BuildFailedException("Enemy material bindings failed:\n" + string.Join("\n", errors));
            Debug.Log("Pack A/B material bindings passed: 7 prefabs, " + renderers + " renderers. Imported mesh IDs, slots and shaders checked.");
        }

        static string Role(string name, string prefab)
        {
            string prefix = prefab + "_";
            if (name.StartsWith(prefix, StringComparison.Ordinal)) name = name.Substring(prefix.Length);
            return name.StartsWith("M_", StringComparison.Ordinal) ? name.Substring(2) : name;
        }
    }
}
