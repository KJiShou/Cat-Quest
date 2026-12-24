using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

// This file is copied only into an isolated test project. It never ships in the app.
public static class CloudSmokePlayer
{
    [Serializable] sealed class Fixture { public string token,code,run,role; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static async void Test()
    {
        if (Application.isEditor || !Debug.isDebugBuild) return;
        // Standalone Windows can report an empty application identifier.
        // The staging builder sets both names before packaging the fixture.
        if (Application.companyName!="CatQuestCloudTest" || Application.productName!="CloudVerification") {
            Debug.LogError("CLOUD_DEVICE_FAIL unexpected test build identity");
            Application.Quit(1);
            return;
        }
        Application.targetFrameRate=30;
        string root=Application.persistentDataPath;
        string run="startup";
        try {
            Debug.Log("CLOUD_DEVICE_START "+Application.platform+" "+root);
            string path=Path.Combine(root,"cloud-test.json");
            if(!File.Exists(path)) {Debug.Log("CLOUD_DEVICE_NEEDS_FIXTURE"); return;}
            var fixture=JsonUtility.FromJson<Fixture>(File.ReadAllText(path));
            run=fixture.run;
            File.Delete(path);
            string target=AccountCredentials.Target("demo-catquest-sync","cloud-test");
            var first=new AccountCredential {uid="fake",refreshToken=Guid.NewGuid().ToString("N")};
            if(!AccountCredentials.Write(target,first) || AccountCredentials.Read(target)?.refreshToken!=first.refreshToken)
                throw new Exception("Failed to round-trip test credentials.");
            if(!AccountCredentials.Delete(target) || AccountCredentials.Read(target)!=null)
                throw new Exception("Failed to remove test credentials.");
            Debug.Log("CLOUD_CREDENTIALS_PASS");
            string dir=Path.Combine(root,"isolated",Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            if(string.IsNullOrEmpty(fixture.role)) await CloudSyncFixture.Verify(fixture.token,fixture.code,dir);
            else await CloudSyncFixture.Pair(fixture.token,fixture.code,dir,fixture.role);
            Debug.Log("CLOUD_DEVICE_PASS "+fixture.run);
        } catch(Exception ex) {
            Debug.LogError("CLOUD_DEVICE_FAIL "+run+" "+ex);
        } finally { Application.Quit(); }
    }
}

// Both real players share only the emulator UID. Coordinate through ordinary
// cloud operations so no test process can read the other device's SQLite file.
public static partial class CloudSyncFixture
{
    public static async Task Pair(string token,string code,string dir,string role)
    {
        bool desktop=role=="windows";
        using var wire=new Wire(token);
        var clock=new Clock();
        var service=new SqlitePlayerService(new SqlitePlayerRepository(Path.Combine(dir,"pair.sqlite3")),clock);
        var until=DateTime.UtcNow.AddMinutes(4);
        async Task Wait(string label,Func<Task<bool>> test) {
            while(!await test()) {
                Check(DateTime.UtcNow<until,"timed out waiting for "+label);
                await Task.Delay(750);
            }
        }
        async Task WaitForTask(string title) => await Wait(title,async()=>{
            await Sync(service);
            return service.TaskSnapshot.tasks.Any(t=>t.title==title);
        });
        async Task<string> Add(string title) =>
            Success(await service.UpsertAsync(new QuestTask {title=title},Array.Empty<string>()));
        try {
            Success(await service.InitializeAsync());
            service.CloudTransport=wire;
            Check(await service.CloudAccessAsync(code),"linked account");
            if(desktop) {
                for(int n=0;n<4;n++)
                    Success(await service.CompleteAsync(await Add("Level up "+n),true));
                await Add("Shared task");
                await Add("Conflicting title");
                await Add("Offline completion");
                await service.EnableCloudAsync(await service.CompareCloudAsync(),true,false);
            } else {
                await Wait("Windows save",async()=>!string.IsNullOrEmpty((await wire.SendAsync(new CloudRequest{action="status"})).epoch));
                await service.EnableCloudAsync(await service.CompareCloudAsync(),false,false);
            }
            Check(service.Bond.initialized && service.Bond.points==12, "four completed tasks share their bond progress");
            var tasks=service.TaskSnapshot.tasks;
            var shared=tasks.Single(t=>t.title=="Shared task").DetachedCopy();
            var conflict=tasks.Single(t=>t.title=="Conflicting title").DetachedCopy();
            string removed=tasks.Single(t=>t.title=="Offline completion").id;
            var edit=service.CaptureEdit(shared,Array.Empty<string>());
            var titleEdit=service.CaptureEdit(conflict,Array.Empty<string>());
            if(desktop) {
                await WaitForTask("Android ready");
                shared.title="From Windows";
                conflict.title="Windows edit";
            } else {
                await Add("Android ready");
                await Sync(service);
                wire.Offline=true;
                shared.description="From Android";
                conflict.title="Android edit";
            }
            Success(await service.UpsertAsync(shared,Array.Empty<string>(),edit));
            Success(await service.UpsertAsync(conflict,Array.Empty<string>(),titleEdit));
            if(desktop) {
                Success(await service.DeleteAsync(removed));
                Success(await service.BeginFocusAsync());
                await Sync(service);
                await WaitForTask("Android confirmed");
            } else {
                Success(await service.CompleteAsync(removed,true));
                Check(!await service.SyncCloudAsync() && service.Experience==100,"offline reward not spendable");
                wire.Offline=false;
                await Wait("Windows timer",async()=>!string.IsNullOrEmpty((await wire.SendAsync(new CloudRequest{action="status"})).timer));
                await Sync(service);
                var choice=service.CloudConflicts.Single();
                var combined=JsonUtility.FromJson<QuestTask>(choice.mine);
                combined.title="Combined title";
                await service.ResolveCloudAsync(choice,"edit",JsonUtility.ToJson(combined));
                var active=service.SharedFocus;
                Check(active!=null,"Windows timer visible on phone");
                clock.Now=DateTime.Parse(active.startedUtc,null,System.Globalization.DateTimeStyles.RoundtripKind).ToUniversalTime().AddMinutes(25);
                Success(await service.FinishFocusAsync(active.id,1500,false));
                await Add("Android confirmed");
                await Sync(service);
            }
            var actual=Success(await service.GetTaskAsync(shared.id));
            Check(actual.title=="From Windows" && actual.description=="From Android","cross-platform automatic merge");
            Check(Success(await service.GetTaskAsync(conflict.id)).title=="Combined title" && !service.CloudConflicts.Any(),
                "cross-platform manual merge");
            Check(Success(await service.GetTaskAsync(removed))==null && Success(await service.QueryHistoryPageAsync()).TotalCount==5,
                "cross-platform delete and complete");
            Check(service.Experience==140 && service.FishCoins==66 && service.Tickets==1 && service.SharedFocus==null,
                "cross-platform reward and timer");
            Check(service.Bond.initialized && service.Bond.points==19,
                "the offline completion and shared focus award bond progress once");
            if(desktop) {await Add("Windows confirmed"); await Sync(service);}
            else await WaitForTask("Windows confirmed");
            Debug.Log("CLOUD_PAIR_PASS "+role+" requests="+wire.Requests);
        } finally {await service.CloseAsync();}
    }
}
