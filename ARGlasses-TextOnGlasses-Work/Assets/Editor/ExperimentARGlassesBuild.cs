using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class ExperimentARGlassesBuild
{
    [MenuItem("Tools/Experiment 1/AR Glasses/Build Android APK")]
    public static void Build()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play first.");
        const string directory = "Builds/Android/Experiment1ARGlasses";
        Directory.CreateDirectory(directory);
        string oldName = PlayerSettings.productName;
        string oldId = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
        try
        {
            PlayerSettings.productName = "20261124_Experiment1_ARGlasses_x2";
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "jp.arpet.experiment1.arglassesx2");
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ExperimentARGlassesSetup.ScenePath },
                locationPathName = directory + "/20261202_Experiment1_ARGlasses_x2_small_background.apk",
                target = BuildTarget.Android,
                options = BuildOptions.None
            });
            File.WriteAllText(directory + "/build-result.txt", report.summary.result + "; errors=" + report.summary.totalErrors + "; warnings=" + report.summary.totalWarnings);
            if (report.summary.result != BuildResult.Succeeded) throw new BuildFailedException("AR glasses Android build failed.");
        }
        finally
        {
            PlayerSettings.productName = oldName;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, oldId);
            AssetDatabase.SaveAssets();
        }
    }
    public static void PrepareAndBuild()
    {
        ExperimentARGlassesSetup.ConfigureScene();
        Build();
    }
}
