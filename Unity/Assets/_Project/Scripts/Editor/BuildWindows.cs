using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Batch: Unity.exe -batchmode -quit -projectPath Unity -buildTarget Win64 -executeMethod BuildWindows.Build -logFile build.log
internal static class BuildWindows
{
    static readonly string[] Scenes =
    {
        "Assets/_Project/Scenes/Intro.unity",
        "Assets/_Project/Scenes/Ride.unity",
        "Assets/_Project/Scenes/Cutscene_Prologue.unity",
        "Assets/_Project/Scenes/GambitExpedition.unity",
        "Assets/_Project/Scenes/Cutscene_Heart.unity"
    };

    [MenuItem("Tools/Gambit's Eye/Build Windows (release)")]
    public static void Build() => Run("Windows", BuildOptions.None);

    [MenuItem("Tools/Gambit's Eye/Build Windows (development)")]
    public static void BuildDevelopment() => Run("Windows-dev", BuildOptions.Development);

    static void Run(string folder, BuildOptions buildOptions)
    {
        if (!WireDiceHeroes.IsWired) WireDiceHeroes.Run();

        PlayerSettings.productName = "Gambit's Eye";
        PlayerSettings.defaultScreenWidth = 1920;
        PlayerSettings.defaultScreenHeight = 1080;
        PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
        PlayerSettings.resizableWindow = true;
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);

        string output = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Builds", folder, "GambitsEye.exe"));
        Directory.CreateDirectory(Path.GetDirectoryName(output));
        BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = Scenes,
            locationPathName = output,
            target = BuildTarget.StandaloneWindows64,
            targetGroup = BuildTargetGroup.Standalone,
            options = buildOptions
        });
        if (report.summary.result != BuildResult.Succeeded)
            throw new Exception($"Windows build failed: {report.summary.result} ({report.summary.totalErrors} errors)");
        Debug.Log($"[BuildWindows] {output} ({report.summary.totalSize / (1024f * 1024f):F1} MB)");
    }
}
