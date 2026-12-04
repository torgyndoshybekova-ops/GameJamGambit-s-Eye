using System.IO;
using UnityEditor;
using UnityEngine;

namespace Horse.Gameplay.Descent.Editor
{
    public static class DescentKitWiring
    {
        const string Folder = "Assets/_Project/Scripts/Descent/Resources";
        const string AssetPath = Folder + "/DescentKit.asset";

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
            EditorUtility.SetDirty(kit);
            AssetDatabase.SaveAssets();
            Check();
            Debug.Log("[DescentKit] wired: " + AssetPath);
        }

        public static void Check()
        {
            var kit = AssetDatabase.LoadAssetAtPath<DescentKit>(AssetPath);
            if (!kit) throw new System.InvalidOperationException("DescentKit.asset is missing: run Tools > Gambit's Eye > Wire descent kit.");
            if (!kit.descentShader) throw new System.InvalidOperationException("DescentKit has no Gambit/Descent Unlit shader.");
            if (!kit.descentShader.isSupported) throw new System.InvalidOperationException("Gambit/Descent Unlit does not compile.");
        }
    }
}
