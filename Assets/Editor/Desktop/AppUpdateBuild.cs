using System;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Every Windows build gets the same helper and build identity. Publishing remains explicit.
public sealed class AppUpdateBuild : IPostprocessBuildWithReport
{
    internal const string AccountConfigPath = "Assets/Resources/AccountConnectionConfig.asset";

    internal static bool HasLeaderboardConfiguration()
    {
        var config = AssetDatabase.LoadAssetAtPath<AccountConnectionConfig>(AccountConfigPath);
        return config != null && config.IsConfigured;
    }

    public int callbackOrder => 1000;
    public void OnPostprocessBuild(BuildReport report)
    {
        if(report.summary.platform!=BuildTarget.StandaloneWindows64) return;
        string output=Path.GetDirectoryName(Path.GetFullPath(report.summary.outputPath));
        string data=Path.Combine(output,Path.GetFileNameWithoutExtension(report.summary.outputPath)+"_Data");
        string sqlite=Path.Combine(data,"Plugins","x86_64","gilzoide-sqlite-net.dll");
        if(!File.Exists(sqlite))throw new BuildFailedException("The Windows build is missing its x86_64 SQLite native dependency.");
        CatQuest.Updates.UpdateRules.ValidateX64NativeLibrary(sqlite);
        string pet = Path.Combine(data, "Plugins", "x86_64", "CatQuestWindowsPet.dll");
        if (!File.Exists(pet)) throw new BuildFailedException("Missing Windows desktop pet. Run python Tools/WindowsPet/build.py.");
        CatQuest.Updates.UpdateRules.ValidateX64NativeLibrary(pet);
        File.Copy(Path.GetFullPath("SQLITE_THIRD_PARTY_NOTICES.txt"),Path.Combine(output,"SQLITE_THIRD_PARTY_NOTICES.txt"),true);
        string script=Path.GetFullPath("Tools/Updater/Build-Updater.ps1");
        var start=new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File \""+script+"\" -OutputDirectory \""+output+"\"") {UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
        using(var process=Process.Start(start))
        {
            var stdout=process.StandardOutput.ReadToEndAsync();var stderr=process.StandardError.ReadToEndAsync();
            if(!process.WaitForExit(60000)) {process.Kill();throw new BuildFailedException("Updater compilation timed out.");}
            if(process.ExitCode!=0) throw new BuildFailedException(stdout.Result+stderr.Result);
        }
        File.WriteAllText(Path.Combine(output, "catquest-build.json"), JsonUtility.ToJson(new BuildIdentity {
            version = PlayerSettings.bundleVersion,
            productName = PlayerSettings.productName,
            development = (report.summary.options & BuildOptions.Development) != 0,
            leaderboardConfigured = HasLeaderboardConfiguration()
        }));
    }
    [Serializable] public sealed class BuildIdentity { public string version, productName; public bool development, leaderboardConfigured; }
}
