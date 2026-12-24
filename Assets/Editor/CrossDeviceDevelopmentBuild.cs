using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class CrossDeviceDevelopmentBuild
{
    [MenuItem("Tools/Cat Quest/Build Android Development APK")]
    public static void Android() => Build(BuildTarget.Android, "CatQuest.apk");

    [MenuItem("Tools/Cat Quest/Build Windows Development Player")]
    public static void Windows() => Build(BuildTarget.StandaloneWindows64, "CatQuest.exe");

    static void Build(BuildTarget target, string filename)
    {
        var group = BuildPipeline.GetBuildTargetGroup(target);
        if (!BuildPipeline.IsBuildTargetSupported(group, target))
            throw new BuildFailedException($"Install Unity Build Support for {target}.");

        if (EditorUserBuildSettings.activeBuildTarget != target)
            throw new BuildFailedException($"Select {target} in Build Profiles before running this build.");

        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new BuildFailedException("Exit Play Mode before building.");

        var scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray();
        if (scenes.Length == 0)
            throw new BuildFailedException("The build has no enabled scenes.");

        var directory = Path.GetFullPath(Path.Combine("Builds", "CrossDeviceDevelopmentBuilds",
            target.ToString(), DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff")));
        Directory.CreateDirectory(directory);
        var output = Path.Combine(directory, filename);

        bool previousBundleSetting = EditorUserBuildSettings.buildAppBundle;
        try
        {
            if (target == BuildTarget.Android) EditorUserBuildSettings.buildAppBundle = false;
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = output,
                target = target,
                options = BuildOptions.Development
            });
            if (report == null || report.summary.result != BuildResult.Succeeded || report.summary.totalErrors != 0 || !File.Exists(output))
                throw new BuildFailedException($"{target} development build failed. See the current Unity log.");

            File.WriteAllText(Path.Combine(directory, "build-result.txt"),
                $"{DateTime.UtcNow:O} {Application.unityVersion} {target} {report.summary.result}{Environment.NewLine}{output}");
            Debug.Log($"Development build saved to {output}");
        }
        finally
        {
            if (target == BuildTarget.Android) EditorUserBuildSettings.buildAppBundle = previousBundleSetting;
        }
    }
}
