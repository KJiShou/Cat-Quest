using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

// Run exclusively in a disposable copy of the project with no production configuration.
public static class CloudSmokeBuild
{
    public static void Build()
    {
        string root=Directory.GetParent(Application.dataPath).FullName;
        if(!File.Exists(Path.Combine(root,".isolated-cloud-test")) ||
           File.Exists(Path.Combine(Application.dataPath,"Resources","AccountConnectionConfig.asset")))
            throw new InvalidOperationException("An isolated test project is required.");
        var platform=EditorUserBuildSettings.activeBuildTarget;
        var group=NamedBuildTarget.FromBuildTargetGroup(BuildPipeline.GetBuildTargetGroup(platform));
        PlayerSettings.SetApplicationIdentifier(group,"com.catquest.cloudtest");
        PlayerSettings.companyName="CatQuestCloudTest";
        PlayerSettings.productName="CloudVerification";
        PlayerSettings.insecureHttpOption=InsecureHttpOption.DevelopmentOnly;
        PlayerSettings.SetManagedStrippingLevel(group, ManagedStrippingLevel.Minimal);
        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        const string path="Assets/SmokeOnly.unity";
        if (!EditorSceneManager.SaveScene(scene,path)) throw new InvalidOperationException("Cannot create test scene.");
        string output="CloudVerification.exe";
        if(platform==BuildTarget.Android) {
            PlayerSettings.SetScriptingBackend(group,ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures=AndroidArchitecture.ARM64;
            PlayerSettings.Android.forceInternetPermission=true;
            PlayerSettings.Android.useCustomKeystore=false;
            EditorUserBuildSettings.buildAppBundle=false;
            output="CloudVerification.apk";
        } else if(platform==BuildTarget.StandaloneOSX) output="CloudVerification.app";
        else if(platform!=BuildTarget.StandaloneWindows64) throw new InvalidOperationException(platform.ToString());

        var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions {
            scenes=new[]{path},locationPathName=Path.Combine(root,"Checks",output),
            target=platform, options=BuildOptions.Development,
            extraScriptingDefines=new[]{"CATQUEST_CLOUD_FIXTURE"}
        });
        if (report.summary.result!=BuildResult.Succeeded)
            throw new InvalidOperationException("Cloud verification build "+report.summary.result);
        Debug.Log("CLOUD_BUILD_PASS "+platform);
    }
}
