using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using Experiment1.ARGlasses;
using UnityEngine;

public static class ExperimentARGlassesBuild
{
    private const string TestScenePath = "Assets/Experiment/Scenes/Experiment1ARGlassesAppTest.unity";
    [MenuItem("Tools/Experiment 1/AR Glasses/Build Android APK")]
    public static void Build()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play first.");
        const string directory = "Builds/Android/Experiment1ARGlasses";
        Directory.CreateDirectory(directory);
        string oldName = PlayerSettings.productName;
        string oldId = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
#pragma warning disable CS0618
        var oldIcons = PlayerSettings.GetIconsForTargetGroup(BuildTargetGroup.Android);
#pragma warning restore CS0618
        try
        {
            PlayerSettings.productName = "20261218_app_test_ar_glasses";
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "jp.arpet.experiment1.app_test_ar_glasses");
#pragma warning disable CS0618
            var appIcon = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Experiment/HealthcareAppIconBlue.png");
            if (appIcon == null) throw new InvalidOperationException("Healthcare app icon missing.");
            var icons = new Texture2D[PlayerSettings.GetIconSizesForTargetGroup(BuildTargetGroup.Android).Length];
            for (int i = 0; i < icons.Length; i++) icons[i] = appIcon;
            PlayerSettings.SetIconsForTargetGroup(BuildTargetGroup.Android, icons);
#pragma warning restore CS0618
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { TestScenePath },
                locationPathName = directory + "/20261221_app_test_ar_glasses_rotation_notification.apk",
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
#pragma warning disable CS0618
            PlayerSettings.SetIconsForTargetGroup(BuildTargetGroup.Android, oldIcons);
#pragma warning restore CS0618
            AssetDatabase.SaveAssets();
        }
    }
    public static void PrepareAndBuild()
    {
        if (!File.Exists(TestScenePath))
        {
            if (!AssetDatabase.CopyAsset(ExperimentARGlassesSetup.ScenePath, TestScenePath))
                throw new InvalidOperationException("Could not copy AR glasses scene.");
        }
        var scene = EditorSceneManager.OpenScene(TestScenePath);
        var controller = UnityEngine.Object.FindAnyObjectByType<Experiment1.InterventionController>();
        if (controller == null) throw new InvalidOperationException("InterventionController missing.");
        if (controller.GetComponent<GlassesNotificationFlow>() == null)
            controller.gameObject.AddComponent<GlassesNotificationFlow>();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Build();
    }
}
