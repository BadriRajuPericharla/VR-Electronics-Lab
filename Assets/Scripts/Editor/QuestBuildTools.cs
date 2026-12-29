using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// One-click Android (Meta Quest) builds: an APK that runs on the headset
/// without a PC or Quest Link connection.
/// </summary>
public static class QuestBuildTools
{
    private const string OutputPath = "Builds/VR-Electronics-Lab.apk";

    [MenuItem("OpenLab VR/Build Quest APK (standalone)")]
    public static void BuildQuestApk()
    {
        Build(false);
    }

    [MenuItem("OpenLab VR/Build and Run on Quest (USB)")]
    public static void BuildAndRunOnQuest()
    {
        Build(true);
    }

    private static void Build(bool run)
    {
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
        {
            bool switched = EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
            if (!switched)
            {
                Debug.LogError("[QuestBuild] Could not switch the build target to Android. Switch it from File > Build Settings first.");
                return;
            }
        }

        string dir = Path.GetDirectoryName(OutputPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        var scenes = new System.Collections.Generic.List<string>();
        foreach (EditorBuildSettingsScene scene in EditorBuildSettings.scenes)
        {
            if (scene != null && scene.enabled) scenes.Add(scene.path);
        }

        var options = new BuildPlayerOptions
        {
            scenes = scenes.ToArray(),
            locationPathName = OutputPath,
            target = BuildTarget.Android,
            options = run ? BuildOptions.AutoRunPlayer : BuildOptions.None
        };

        BuildReport report = BuildPipeline.BuildPlayer(options);
        BuildSummary summary = report.summary;

        if (summary.result == BuildResult.Succeeded)
        {
            Debug.Log("[QuestBuild] APK built: " + OutputPath +
                      " (" + (summary.totalSize / (1024f * 1024f)).ToString("0.0") + " MB)" +
                      (run ? " - installing and launching on the Quest." : ""));
        }
        else
        {
            Debug.LogError("[QuestBuild] Build failed: " + summary.result + " (" + summary.totalErrors + " errors)");
        }
    }
}
