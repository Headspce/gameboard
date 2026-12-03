using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// CI build entry point for the TV Static prototype.
/// Invoked via: -executeMethod BuildTVScript.BuildAndroid
/// Generates the TV scene, stamps TV-specific player settings, and builds
/// ONLY that scene to Builds/Android/TVStatic.apk. No keystore is required:
/// the APK falls back to Unity's debug signing (fine for a phone prototype).
/// </summary>
public static class BuildTVScript
{
    public static void BuildAndroid()
    {
        BuildTVScene.Build();

        PlayerSettings.productName = "TV Static";
        PlayerSettings.bundleVersion = "2.0";
        PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.progranimation.tvstatic");
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
        PlayerSettings.allowedAutorotateToPortrait = true;
        PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
        PlayerSettings.allowedAutorotateToLandscapeLeft = false;
        PlayerSettings.allowedAutorotateToLandscapeRight = false;

        var runNumber = System.Environment.GetEnvironmentVariable("GITHUB_RUN_NUMBER");
        if (int.TryParse(runNumber, out var versionCode) && versionCode > 0)
        {
            PlayerSettings.Android.bundleVersionCode = versionCode;
            Debug.Log($"BuildTVScript: bundleVersionCode set to {versionCode}");
        }

        var outputDir = Path.Combine(Directory.GetCurrentDirectory(), "Builds", "Android");
        Directory.CreateDirectory(outputDir);
        var outputPath = Path.Combine(outputDir, "TVStatic.apk");

        var options = new BuildPlayerOptions
        {
            scenes = new[] { BuildTVScene.ScenePath },
            locationPathName = outputPath,
            target = BuildTarget.Android,
            options = BuildOptions.None,
        };

        Debug.Log($"BuildTVScript: building TV scene to {outputPath}");
        var report = BuildPipeline.BuildPlayer(options);
        var result = report.summary.result;
        Debug.Log($"BuildTVScript: build finished with result {result}");

        if (result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
        {
            EditorApplication.Exit(1);
        }
    }
}
