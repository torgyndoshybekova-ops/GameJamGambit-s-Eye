using UnityEditor;
using UnityEditor.SceneManagement;

namespace Horse.Gameplay.Story.Editor
{
    /// <summary>
    /// Editor play-through of the campaign from StoryCampaign.unity (the first scene of the build), as pressing Play would.
    /// Batch: Unity.exe -batchmode -projectPath Unity -executeMethod Horse.Gameplay.Story.Editor.CampaignWalkthroughEditor.Run
    /// --gambit-walkthrough=walk.txt (no -quit: CampaignWalkthrough exits the Editor with 0, or 3 on breaks or errors).
    /// The scene is opened, never saved.
    /// </summary>
    public static class CampaignWalkthroughEditor
    {
        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scripts/Story/Scenes/StoryCampaign.unity", OpenSceneMode.Single);
            EditorApplication.EnterPlaymode();
        }
    }
}
