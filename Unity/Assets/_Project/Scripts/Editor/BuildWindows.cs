using System;
using System.IO;
using System.IO.Compression;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Batch: Unity.exe -batchmode -quit -projectPath Unity -buildTarget Win64 -executeMethod BuildWindows.Build -gameVersion next -logFile build.log
// -gameVersion takes X.Y.Z or "next" (bumps Z). The release build also writes Builds/GambitsEye-vX.Y.Z-Windows.zip.
internal static class BuildWindows
{
    static readonly string[] Scenes =
    {
        "Assets/_Project/Scripts/Story/Scenes/StoryCampaign.unity",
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
        ApplyVersionArgument();

        string builds = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Builds"));
        // -buildFolder NAME builds into Builds/NAME instead (e.g. while the usual build is open and locked).
        string[] args = Environment.GetCommandLineArgs();
        int custom = Array.IndexOf(args, "-buildFolder");
        if (custom >= 0 && custom + 1 < args.Length) folder = args[custom + 1];
        string output = Path.Combine(builds, folder, "GambitsEye.exe");
        // Start clean so files from an older build never end up in the zip
        if (Directory.Exists(Path.GetDirectoryName(output))) Directory.Delete(Path.GetDirectoryName(output), true);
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
        Debug.Log($"[BuildWindows] v{PlayerSettings.bundleVersion} {output} ({report.summary.totalSize / (1024f * 1024f):F1} MB)");

        if ((buildOptions & BuildOptions.Development) == 0)
        {
            string zip = Path.Combine(builds, $"GambitsEye-v{PlayerSettings.bundleVersion}-Windows.zip");
            Zip(Path.GetDirectoryName(output), zip, $"GambitsEye-v{PlayerSettings.bundleVersion}");
            Debug.Log($"[BuildWindows] {zip} ({new FileInfo(zip).Length / (1024f * 1024f):F1} MB)");
        }
    }

    static void ApplyVersionArgument()
    {
        string[] args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, "-gameVersion");
        if (i < 0 || i + 1 >= args.Length) return;

        string current = PlayerSettings.bundleVersion;
        string next = args[i + 1];
        if (next == "next")
        {
            Match m = Regex.Match(current, @"^(\d+)\.(\d+)\.(\d+)$");
            if (!m.Success) throw new Exception($"Cannot bump version '{current}': expected X.Y.Z");
            next = $"{m.Groups[1].Value}.{m.Groups[2].Value}.{int.Parse(m.Groups[3].Value) + 1}";
        }
        if (!Regex.IsMatch(next, @"^\d+\.\d+\.\d+$")) throw new Exception($"-gameVersion '{next}': expected X.Y.Z or next");

        PlayerSettings.bundleVersion = next;
        AssetDatabase.SaveAssets();
        Debug.Log($"[BuildWindows] version {current} -> {next}");
    }

    // Everything the player needs (exe, _Data, MonoBleedingEdge, UnityPlayer.dll, D3D12, crash handler),
    // inside one top folder; Unity's *_DoNotShip debug symbols stay out.
    static void Zip(string folder, string zip, string top)
    {
        if (File.Exists(zip)) File.Delete(zip);
        using ZipArchive archive = ZipFile.Open(zip, ZipArchiveMode.Create);
        foreach (string file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
        {
            string relative = file.Substring(folder.Length).TrimStart('\\', '/').Replace('\\', '/');
            if (relative.Split('/')[0].EndsWith("_DoNotShip", StringComparison.Ordinal)) continue;
            ZipArchiveEntry entry = archive.CreateEntry(top + "/" + relative, System.IO.Compression.CompressionLevel.Optimal);
            using Stream source = File.OpenRead(file);
            using Stream target = entry.Open();
            source.CopyTo(target);
        }
    }
}
