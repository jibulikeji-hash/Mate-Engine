using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class WindowsPlayerBuild
{
    public static void Build()
    {
        string outDir = "/home/ubuntu/MateEngineX-windows";
        string location = outDir + "/MateEngineX.exe";
        System.IO.Directory.CreateDirectory(outDir);

        bool switched = EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64);
        if (!switched)
        {
            Debug.LogError("[WindowsPlayerBuild] Could not switch the active target to Windows x64. Windows Build Support (Mono) is not available to this editor.");
            EditorApplication.Exit(2);
            return;
        }

        var options = new BuildPlayerOptions
        {
            scenes = new[] { "Assets/MATE ENGINE - Scenes/Mate Engine Main.unity" },
            locationPathName = location,
            target = BuildTarget.StandaloneWindows64,
            targetGroup = BuildTargetGroup.Standalone,
            options = BuildOptions.None
        };

        BuildReport report = BuildPipeline.BuildPlayer(options);
        BuildSummary summary = report.summary;
        if (summary.result != BuildResult.Succeeded)
        {
            Debug.LogError("[WindowsPlayerBuild] Build failed: " + summary.result + " errors=" + summary.totalErrors);
            EditorApplication.Exit(1);
            return;
        }

        Debug.Log("[WindowsPlayerBuild] Built " + location + " size=" + summary.totalSize);
        EditorApplication.Exit(0);
    }
}
