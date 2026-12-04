using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Horse.Gameplay.Descent.Editor
{
    public static class DescentKitWiring
    {
        const string Folder = "Assets/_Project/Scripts/Descent/Resources";
        const string AssetPath = Folder + "/DescentKit.asset";
        const string BasaltFolder = Folder + "/Basalt";

        [MenuItem("Tools/Gambit's Eye/Wire descent kit")]
        public static void Wire()
        {
            Directory.CreateDirectory(Folder);
            var kit = AssetDatabase.LoadAssetAtPath<DescentKit>(AssetPath);
            if (!kit)
            {
                kit = ScriptableObject.CreateInstance<DescentKit>();
                AssetDatabase.CreateAsset(kit, AssetPath);
            }
            kit.descentShader = Shader.Find("Gambit/Descent Unlit");
            kit.eyeModel = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Art/Models/GambitCutscenes/GambitEye.fbx");
            kit.heartModel = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Art/Models/GambitCutscenes/GambitHeart.fbx");
            kit.wallBasalt = LoadMaterial("WallBasalt");
            kit.floorBasalt = LoadMaterial("FloorBasalt");
            kit.lavaCrackBed = LoadMaterial("LavaCrackBed");
            kit.bronzeMeander = LoadMaterial("BronzeMeander");
            EditorUtility.SetDirty(kit);
            AssetDatabase.SaveAssets();
            Check();
            Debug.Log("[DescentKit] wired: " + AssetPath);
        }

        static Material LoadMaterial(string name) => AssetDatabase.LoadAssetAtPath<Material>(BasaltFolder + "/" + name + ".mat");

        public static void Check()
        {
            var kit = AssetDatabase.LoadAssetAtPath<DescentKit>(AssetPath);
            if (!kit) throw new System.InvalidOperationException("DescentKit.asset is missing: run Tools > Gambit's Eye > Wire descent kit.");
            if (!kit.descentShader) throw new System.InvalidOperationException("DescentKit has no Gambit/Descent Unlit shader.");
            if (!kit.descentShader.isSupported) throw new System.InvalidOperationException("Gambit/Descent Unlit does not compile.");
            foreach (Material surface in new[] { kit.wallBasalt, kit.floorBasalt, kit.lavaCrackBed, kit.bronzeMeander })
                if (!surface || surface.shader.name != "Universal Render Pipeline/Lit")
                    throw new System.InvalidOperationException("Story masonry must reference URP Lit materials.");
            if (!kit.wallBasalt.GetTexture("_BumpMap") || !kit.floorBasalt.GetTexture("_BumpMap") ||
                !kit.wallBasalt.GetTexture("_EmissionMap") || !kit.wallBasalt.IsKeywordEnabled("_EMISSION") ||
                !kit.lavaCrackBed.IsKeywordEnabled("_EMISSION") ||
                kit.floorBasalt.GetColor("_BaseColor").grayscale >= kit.wallBasalt.GetColor("_BaseColor").grayscale)
                throw new System.InvalidOperationException("Story masonry needs chipped normals, lava fissures and darker slabs.");
            if (GraphicsSettings.currentRenderPipeline is not UniversalRenderPipelineAsset pipeline ||
                pipeline.additionalLightsRenderingMode != LightRenderingMode.PerPixel || pipeline.maxAdditionalLightsCount < 5)
                throw new System.InvalidOperationException("The board sconces need pixel lighting in the URP asset.");
        }
    }
}
