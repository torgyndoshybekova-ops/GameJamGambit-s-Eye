using System;
using Horse.Core;
using Horse.Gameplay.Gambit;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Horse.Gameplay.Story.Editor
{
    public static class StoryCutsceneChecks
    {
        [MenuItem("Tools/Story/Check cutscene assets and skip")]
        public static void Run()
        {
            Check("Cutscene_Prologue", GambitCutscene.Chapter.Prologue, 36);
            Check("Cutscene_Heart", GambitCutscene.Chapter.Heart, 30);
            foreach (string model in new[] { "GambitEye", "GambitHeart" })
                if (!AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Art/Models/GambitCutscenes/" + model + ".fbx"))
                    throw new InvalidOperationException("Missing LFS model: " + model);
            Debug.Log("Cutscene durations, dice bindings, Eye/Heart assets and idempotent skip passed.");
        }

        static void CheckCaptionSource(CutsceneCaptionTrack track, string chapterId)
        {
            TextAsset original = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/_Project/Story/" + chapterId + ".json");
            if (original == null) throw new InvalidOperationException("Missing authored chapter: " + chapterId);
            StoryChapter source = StoryChapter.FromJson(original.text);
            float previous = -1f;
            foreach (CutsceneCaptionTrack.Cue cue in track.Cues)
            {
                StoryLine line = source.GetNode(cue.NodeId).Lines[cue.LineIndex];
                if (cue.Text != line.Text || cue.Speaker != line.Speaker || cue.Start <= previous || cue.Start >= track.Duration)
                    throw new InvalidOperationException("Cutscene caption no longer matches authored chapter: " + cue.NodeId);
                previous = cue.Start;
            }
            if (track.At(0f) == string.Empty || track.At(track.Duration) == string.Empty)
                throw new InvalidOperationException("Cutscene caption track is incomplete: " + source.ChapterId);
        }

        static void Check(string name, GambitCutscene.Chapter chapter, float duration)
        {
            var preview = EditorSceneManager.OpenPreviewScene("Assets/_Project/Scenes/" + name + ".unity");
            int finished = 0;
            Action<GambitCutscene.Chapter> listener = got => { if (got == chapter) finished++; };
            GambitCutscene.CutsceneFinished += listener;
            try
            {
                GambitCutscene cutscene = null;
                foreach (var root in preview.GetRootGameObjects())
                    if (root.TryGetComponent(out GambitCutscene found)) cutscene = found;
                if (!cutscene || cutscene.Duration != duration) throw new InvalidOperationException("Invalid cutscene duration: " + name);
                bool prologue = chapter == GambitCutscene.Chapter.Prologue;
                CheckCaptionSource(cutscene.LoadCaptionTrack(), prologue ? "prologue" : "chapter5");
                if (prologue) GambitDiceBindings.Resolve(cutscene);
                cutscene.Skip(); cutscene.Skip();
                if (finished != 1) throw new InvalidOperationException("CutsceneFinished must fire once: " + name);
            }
            finally
            {
                GambitCutscene.CutsceneFinished -= listener;
                EditorSceneManager.ClosePreviewScene(preview);
            }
        }
    }
}
