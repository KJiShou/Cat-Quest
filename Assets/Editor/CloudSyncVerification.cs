using System;
using System.IO;
using System.Threading;
using UnityEditor;
using UnityEngine;

// Entry point for Tools/Verify-CloudSync.ps1 with an isolated local Auth user.
public static class CloudSyncVerification
{
    public static async void RunSuite()
    {
        if(!Application.isBatchMode || string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CATQUEST_TASK_TEST_STORE")))
            throw new InvalidOperationException("Use the isolated batch-mode cloud verifier.");
        try {
            Run();
            await SettingsAccountVerification.Run();
            Debug.Log("CLOUD_ACCOUNT_REGRESSION_PASS");
            EditorApplication.Exit(0);
        } catch(Exception error) {
            Debug.LogException(error);
            EditorApplication.Exit(1);
        }
    }

    public static void Run()
    {
        var token=Environment.GetEnvironmentVariable("CQ_DEMO_TOKEN");
        var code=Environment.GetEnvironmentVariable("CQ_DEMO_CODE");
        if (string.IsNullOrEmpty(token)||string.IsNullOrEmpty(code)) throw new InvalidOperationException("Use Tools/Verify-CloudSync.ps1 with the local emulators.");
        var dir=Path.Combine(Path.GetTempPath(),"CatQuestCloudTests",Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var context=SynchronizationContext.Current;
        try {
            SynchronizationContext.SetSynchronizationContext(null);
            CloudSyncFixture.Verify(token,code,dir).GetAwaiter().GetResult();
            SqliteTaskCommandVerification.RunAsync(Path.Combine(dir,"legacy"),(ok,label)=>{
                if(!ok) throw new InvalidOperationException("Local regression - "+label);
            }).GetAwaiter().GetResult();
            SettingsVerification.Run(dir);
            Debug.Log("CLOUD_INTEGRATION_PASS "+dir);
        } finally { SynchronizationContext.SetSynchronizationContext(context); }
    }
}
