using System;
using Horse.Gameplay.Enemies.Editor;
using Horse.Gameplay.Story.Editor;
using UnityEditor;
using UnityEngine;

namespace Horse.Gameplay.Jam.Editor
{
    /// <summary>
    /// Every Unity-side check of the jam build in one call, for the menu and for batchmode:
    /// Unity.exe -batchmode -quit -projectPath Unity -executeMethod Horse.Gameplay.Jam.Editor.JamChecks.RunAll
    /// A failing check throws, so batchmode exits with a non-zero code.
    /// </summary>
    public static class JamChecks
    {
        [MenuItem("Tools/Gambit's Eye/Run all checks")]
        public static void RunAll()
        {
            Run("Pack A", PackAChecks.Run);
            Run("Pack B", PackBContractChecks.Run);
            Run("Enemy look", EnemyLookChecks.Run);
            Run("Auction and Alibi", StoryMechanicsChecks.Run);
            Run("Cutscene assets and skip", StoryCutsceneChecks.Run);
            Run("Story screens", StoryScreenChecks.Run);
            Run("Eye director and campaign walk", EyeDirectorChecks.Run);
            Run("Descent kit", Horse.Gameplay.Descent.Editor.DescentKitWiring.Check);
            Debug.Log("[JamChecks] All checks passed.");
        }

        static void Run(string name, Action check)
        {
            try
            {
                check();
                Debug.Log("[JamChecks] OK: " + name);
            }
            catch (Exception error)
            {
                Debug.LogError("[JamChecks] FAILED: " + name + ": " + error.Message);
                throw;
            }
        }
    }
}
