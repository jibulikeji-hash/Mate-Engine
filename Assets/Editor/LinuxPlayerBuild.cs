using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class LinuxPlayerBuild
{
    public static void Build()
    {
        string outDir = "/home/ubuntu/MateEngineX-linux";
        string location = outDir + "/MateEngineX.x86_64";
        System.IO.Directory.CreateDirectory(outDir);

        bool switched = EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Standalone, BuildTarget.StandaloneLinux64);
        if (!switched)
        {
            Debug.LogError("[LinuxPlayerBuild] Could not switch the active target to Linux x64.");
            EditorApplication.Exit(2);
            return;
        }

        var options = new BuildPlayerOptions
        {
            scenes = new[] { "Assets/MATE ENGINE - Scenes/Mate Engine Main.unity" },
            locationPathName = location,
            target = BuildTarget.StandaloneLinux64,
            targetGroup = BuildTargetGroup.Standalone,
            options = BuildOptions.None
        };

        BuildReport report = BuildPipeline.BuildPlayer(options);
        BuildSummary summary = report.summary;
        if (summary.result != BuildResult.Succeeded)
        {
            Debug.LogError("[LinuxPlayerBuild] Build failed: " + summary.result + " errors=" + summary.totalErrors);
            EditorApplication.Exit(1);
            return;
        }

        Debug.Log("[LinuxPlayerBuild] Built " + location + " size=" + summary.totalSize);
        EditorApplication.Exit(0);
    }
}
