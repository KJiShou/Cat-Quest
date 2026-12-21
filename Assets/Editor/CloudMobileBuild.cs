using System.IO;
using UnityEditor;
using UnityEngine;

#if UNITY_ANDROID
using UnityEditor.Android;

public sealed class CloudMobileBuild : IPostGenerateGradleAndroidProject
{
    public int callbackOrder => 230;
    public void OnPostGenerateGradleAndroidProject(string path)
    {
        string module=Path.Combine(path,"build.gradle");
        string properties=Path.Combine(Path.GetDirectoryName(path),"gradle.properties");
        const string marker="// Cat Quest Google account";
        if (!File.ReadAllText(module).Contains(marker))
            File.AppendAllText(module,"\n"+marker+@"
dependencies {
    implementation 'androidx.credentials:credentials:1.5.0'
    implementation 'androidx.credentials:credentials-play-services-auth:1.5.0'
    implementation 'com.google.android.libraries.identity.googleid:googleid:1.1.1'
}
");
        if(!File.Exists(properties) || !File.ReadAllText(properties).Contains("android.useAndroidX=true"))
            File.AppendAllText(properties,"\nandroid.useAndroidX=true\n");
    }
}
#elif UNITY_IOS
using UnityEditor.Callbacks;
using UnityEditor.iOS.Xcode;

public static class CloudMobileBuild
{
    [PostProcessBuild(230)]
    public static void Configure(BuildTarget target,string path)
    {
        if(target!=BuildTarget.iOS) return;
        var config=Resources.Load<AccountConnectionConfig>("AccountConnectionConfig");
        if (!config || string.IsNullOrWhiteSpace(config.googleIosClientId) || string.IsNullOrWhiteSpace(config.googleWebClientId))
        {
            Debug.LogWarning("iOS Google sign-in is disabled. Supply the iOS and web OAuth client IDs to enable cloud sync.");
            return;
        }

        string file=PBXProject.GetPBXProjectPath(path);
        var project=new PBXProject();
        project.ReadFromFile(file);
        string framework=project.GetUnityFrameworkTargetGuid();
        const string package="https://github.com/google/GoogleSignIn-iOS.git";
        if(!File.ReadAllText(file).Contains(package)) {
            string guid=project.AddRemotePackageReferenceAtVersionUpToNextMinor(package,"9.2.0");
            project.AddRemotePackageFrameworkToProject(framework,"GoogleSignIn",guid,false);
        }
        project.AddFrameworkToProject(framework,"Security.framework",false);
        project.WriteToFile(file);

        string info=Path.Combine(path,"Info.plist");
        var plist=new PlistDocument();
        plist.ReadFromFile(info);
        plist.root.SetString("GIDClientID",config.googleIosClientId);
        plist.root.SetString("GIDServerClientID",config.googleWebClientId);
        if(!plist.WriteToString().Contains("<string>"+config.IosScheme+"</string>")) {
            var urls=plist.root.values.TryGetValue("CFBundleURLTypes",out var types)
                ? types.AsArray() : plist.root.CreateArray("CFBundleURLTypes");
            urls.AddDict().CreateArray("CFBundleURLSchemes").AddString(config.IosScheme);
        }
        plist.WriteToFile(info);
    }
}
#endif
