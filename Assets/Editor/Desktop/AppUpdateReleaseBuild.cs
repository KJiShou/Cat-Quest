using System;
using System.IO;
using System.Linq;
using CatQuest.Updates;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Explicit production build request; does not author UI or publish a release.
[InitializeOnLoad] public static class AppUpdateReleaseBuild
{
    [Serializable] public sealed class Request { public string version, outputDirectory, verificationProductName; public bool restoreVersion = true; public bool development; }
    const string RequestPath = "Temp/build-app-release.request";
    static AppUpdateReleaseBuild() { EditorApplication.update += Poll; }
    // Both batch targets reuse the same checks as the existing Editor build requests.
    public static void BuildDesktopBatch() => BuildDesktop(false);
    public static void BuildWindowsVerificationBatch() => BuildDesktop(true);

    static void BuildDesktop(bool verification)
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Use Unity -batchmode.");
        string expected = Environment.GetEnvironmentVariable("CATQUEST_UNITY_VERSION");
        if (Application.unityVersion != expected)
            throw new InvalidOperationException($"Expected Unity {expected}, running {Application.unityVersion}.");
        bool mac = EditorUserBuildSettings.activeBuildTarget == BuildTarget.StandaloneOSX;
        if (!mac && EditorUserBuildSettings.activeBuildTarget != BuildTarget.StandaloneWindows64)
            throw new InvalidOperationException("Select StandaloneOSX or Win64.");
        string output = Environment.GetEnvironmentVariable("CATQUEST_BUILD_DIR");
        if (string.IsNullOrEmpty(output) || !Path.IsPathRooted(output) || Directory.Exists(output))
            throw new InvalidOperationException("Set CATQUEST_BUILD_DIR to a new absolute directory.");
        var request = new Request { version = PlayerSettings.bundleVersion, outputDirectory = output };
        if (verification) {
            if (mac) throw new InvalidOperationException("Select Win64 for the isolated verification build.");
            request.development = true;
            request.verificationProductName = "CatQuest SQLite Verification Pet";
        }
        string path = mac ? "Temp/build-mac.request" : RequestPath;
        string result = Path.ChangeExtension(path, "result");
        Directory.CreateDirectory("Temp");
        using (var writer = new StreamWriter(new FileStream(path, FileMode.CreateNew, FileAccess.Write)))
            writer.Write(JsonUtility.ToJson(request));
        if (mac) MacBuild.Poll();
        else Poll();
        string message = File.Exists(result) ? File.ReadAllText(result) : "Missing build report.";
        if (!message.StartsWith("PASS ") || !message.Contains("errors=0") ||
            !message.Contains(output) || !Directory.Exists(output))
            throw new InvalidOperationException(message);
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(output), "build-result.txt"), message);
    }

    static void Poll()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode || !File.Exists(RequestPath)) return;
        string json = File.ReadAllText(RequestPath); File.Delete(RequestPath);
        string prior = PlayerSettings.bundleVersion;
        string priorProduct=PlayerSettings.productName;
        byte[] settings = File.ReadAllBytes("ProjectSettings/ProjectSettings.asset");
        bool restore = true;
        try
        {
            var request = JsonUtility.FromJson<Request>(json);
            UpdateRules.VersionOf(request.version);
            if (!Path.IsPathRooted(request.outputDirectory)) throw new ArgumentException("An absolute output directory is required.");
            string output = Path.GetFullPath(request.outputDirectory);
            if (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any()) throw new IOException("Use an empty production build directory.");
            if (!request.development && !AppUpdateBuild.HasLeaderboardConfiguration())
                throw new InvalidOperationException("Windows release requires a valid leaderboard configuration at " + AppUpdateBuild.AccountConfigPath + ". See Firebase/SETUP.md.");
            Directory.CreateDirectory(output);
            if(!string.IsNullOrWhiteSpace(request.verificationProductName)) {
                if(!request.development || !request.restoreVersion || request.verificationProductName==priorProduct)throw new ArgumentException("Verification product name requires an isolated Development build and settings restoration.");
                PlayerSettings.productName=request.verificationProductName;
            }
            PlayerSettings.bundleVersion = request.version;
            var report = BuildPipeline.BuildPlayer(EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(), Path.Combine(output,"CatQuest.exe"), BuildTarget.StandaloneWindows64, request.development ? BuildOptions.Development : BuildOptions.None);
            if (report == null || report.summary.result != BuildResult.Succeeded) throw new Exception("Release build failed. See the Editor log.");
            restore = request.restoreVersion;
            File.WriteAllText("Temp/build-app-release.result", "PASS " + DateTime.UtcNow.ToString("O") + "\nversion=" + request.version + "\ndevelopment=" + request.development + "\nerrors=" + report.summary.totalErrors + "\n" + output);
        }
        catch (Exception e) { File.WriteAllText("Temp/build-app-release.result", "FAIL " + e); Debug.LogException(e); }
        finally { if (restore) { PlayerSettings.bundleVersion = prior; PlayerSettings.productName=priorProduct; File.WriteAllBytes("ProjectSettings/ProjectSettings.asset",settings); } }
    }
}
