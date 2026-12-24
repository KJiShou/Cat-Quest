#if UNITY_EDITOR || CATQUEST_CLOUD_FIXTURE
using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

// Used only in the editor and dedicated emulator test builds.
public static partial class CloudSyncFixture
{
    sealed class Wire : ICloudTransport, IDisposable
    {
        const string Endpoint = "http://127.0.0.1:5001/demo-catquest-sync/asia-southeast1/catQuestSync";
        public string Owner { get; set; } = "emulator-player";
        public int Requests;
        public long BytesSent,BytesReceived;
        public bool Offline, DropReply, LegacyServer;
        public TaskCompletionSource<bool> PullArrived, ReleasePull;
        readonly HttpClient client = new HttpClient(new HttpClientHandler { UseProxy=false, AllowAutoRedirect=false });
        public Wire(string token) { client.DefaultRequestHeaders.Authorization=new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",token); }
        public async Task<CloudReply> SendAsync(CloudRequest request)
        {
            if (Offline) throw new CloudFailure("Simulated offline device.");
            string json=JsonUtility.ToJson(request);
            Interlocked.Increment(ref Requests);
            Interlocked.Add(ref BytesSent,Encoding.UTF8.GetByteCount(json));
            using var payload = new StringContent(json,Encoding.UTF8,"application/json");
            using var response = await client.PostAsync(Endpoint,payload);
            string data=await response.Content.ReadAsStringAsync();
            Interlocked.Add(ref BytesReceived,Encoding.UTF8.GetByteCount(data));
            var result=JsonUtility.FromJson<CloudReply>(data);
            if (!response.IsSuccessStatusCode) throw new CloudFailure(result.message ?? "HTTP failure for "+request.command,(long)response.StatusCode);
            if (LegacyServer) result.petBondVersion = 0;
            if(request.action=="pull" && PullArrived?.TrySetResult(true)==true)
                await ReleasePull.Task;
            if (DropReply && request.action=="push") { DropReply=false; throw new CloudFailure("Lost acknowledgement."); }
            return result;
        }
        public void Dispose() { client.Dispose(); }
    }
    sealed class Clock : ITaskClock
    {
        public DateTime Now=DateTime.UtcNow.AddHours(-1);
        public DateTime LocalNow => Now.ToLocalTime();
        public DateTime UtcNow => Now;
    }
    static void Check(bool ok,string label) { if(!ok) throw new Exception("Cloud verification failed - "+label); }
    static T Success<T>(OperationResult<T> operation) {
        Check(operation.Succeeded, operation.Message+" "+operation.Error);
        return operation.Value;
    }
    static async Task Sync(SqlitePlayerService s) { Check(await s.SyncCloudAsync(),s.CloudMessage); }
    public static async Task Verify(string token,string code,string dir)
    {
        using var wire=new Wire(token);
        var clock=new Clock();
        async Task<SqlitePlayerService> Open(string file) {
            var s=new SqlitePlayerService(new SqlitePlayerRepository(Path.Combine(dir,file+".sqlite3")),clock);
            Success(await s.InitializeAsync());
            s.CloudTransport=wire;
            return s;
        }
        var a=await Open("desktop");
        var b=await Open("phone");
        try {
            Check(!a.CloudEnabled && !b.CloudEnabled,"default off");
            Check(!await a.CloudAccessAsync(),"initial access");
            Check(await a.CloudAccessAsync(code) && await b.CloudAccessAsync(),"account entitlement");
            var task=new QuestTask{title="Read",description="Original"};
            var id=Success(await a.UpsertAsync(task,Array.Empty<string>()));
            string desktopTag=Success(await a.SaveTagAsync(null,"Shared Label"));
            string mobileTag=Success(await b.SaveTagAsync(null,"shared label"));
            var call=new QuestTask {title="Call"};
            call.tagIds.Add(mobileTag);
            var mobileId=Success(await b.UpsertAsync(call,Array.Empty<string>()));
            // Model an account originally uploaded before the pet was introduced.
            var original = await a.CompareCloudAsync();
            var seed = original.LocalRows.Single(row => row.kind == "Profile");
            var legacy = seed.Read<PlayerData>();
            legacy.petBond = default;
            seed.json = JsonUtility.ToJson(legacy);
            await a.EnableCloudAsync(original,true,false);
            int calls=wire.Requests;
            wire.Owner="different-account";
            Check(!await a.SyncCloudAsync() && wire.Requests==calls,"wrong account blocked before network access");
            wire.Owner="emulator-player";
            await Sync(a);
            var preview=await b.CompareCloudAsync();
            Check(preview.RequiresChoice && preview.Importable(false).Any(r=>r.id==mobileId),"import preview");
            await b.EnableCloudAsync(preview,false,true);
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
            // Only a desktop client requests pet history. Simulate that peer on
            // the local emulator and verify both mobile replicas pull its revision.
            Check(!b.Bond.initialized && !b.CloudRefreshNeeded, "mobile waits for the desktop pet profile");
            var peer = new CloudBinding();
            peer.Accept(await wire.SendAsync(new CloudRequest {action="status"}));
            var initialized = await wire.SendAsync(CloudRequest.Push("InitializePetBond", peer));
            Check(initialized.accepted && initialized.epoch==peer.epoch, "desktop initialized this save");
#else
            Check(!b.Bond.initialized && b.CloudRefreshNeeded, "legacy cloud profile requests history");
#endif
            await Sync(b);
            await Sync(a);
            Check(a.Bond.initialized && a.Bond.Equals(b.Bond) && !b.CloudRefreshNeeded,
                "client backfill installs the same initialized profile on both devices");
            Check(Success(await a.GetTaskAsync(mobileId))?.title=="Call","selective import");
            Check(Success(await a.GetTaskAsync(mobileId)).tagIds.Single()==desktopTag &&
                a.TaskSnapshot.tags.All(t=>t.id!=mobileTag),"import reuses the master's tag");
            wire.LegacyServer=true;
            await Sync(a);
            Check(!Success(await a.PetTouchAsync("unsupported")) && a.CloudPending==0,
                "old servers cannot strand a touch in front of offline work");
            wire.LegacyServer=false;
            await Sync(a);
            var savedTime=clock.Now;
            clock.Now=DateTime.UtcNow.Date.AddDays(-4).AddHours(8);
            wire.Offline=true;
            for(int i=0;i<3;i++) {
                Check(Success(await a.PetTouchAsync("win-"+i)),"Windows offline touch");
                clock.Now=clock.Now.AddSeconds(3);
                Check(Success(await b.PetTouchAsync("mac-"+i)),"Mac offline touch");
                clock.Now=clock.Now.AddSeconds(3);
            }
            Check(a.CloudPending==3 && b.CloudPending==3,"two local touch journals");
            wire.Offline=false;
            wire.DropReply=true;
            Check(!await a.SyncCloudAsync() && a.CloudPending==3,"lost touch acknowledgement");
            await Sync(a); await Sync(b); await Sync(a);
            Check(a.Bond.points==5 && a.Bond.Equals(b.Bond) && a.Bond.touches==5,"shared daily touch quota");
            clock.Now=savedTime;
            Success(await a.RenamePlayerAsync("Pip"));
            Success(await b.RenamePlayerAsync("Tom"));
            await Sync(a); await Sync(b);
            var nameConflict=b.CloudConflicts.Single();
            var naming=new CloudMergeDraft(nameConflict);
            Check(naming.Steps.Single().Name=="Display name","profile name field choice");
            naming.Steps[0].EditText("Milo");
            await b.ResolveCloudAsync(nameConflict,"edit",naming.ToJson()); await Sync(a);
            Check(a.PlayerName=="Milo" && b.PlayerName=="Milo" && a.FishCoins==0 && !a.CloudConflicts.Any(),
                "profile choice cannot change balance");
            async Task Edit(SqlitePlayerService s,string title,string description) {
                var t=Success(await s.GetTaskAsync(id)); t.title=title; t.description=description;
                Success(await s.UpsertAsync(t,Array.Empty<string>()));
            }
            await Edit(a,"A","Original"); await Edit(b,"Read","B");
            await Task.WhenAll(Sync(a),Sync(b)); await Sync(a); await Sync(b);
            var updated=Success(await a.GetTaskAsync(id));
            Check(updated.title=="A" && updated.description=="B","independent fields");
            await Edit(a,"mine","B"); await Edit(b,"remote","B");
            await Sync(a); await Sync(b); await Sync(a);
            Check(a.CloudConflicts.Count==1,"same field retained");
            var titleConflict=a.CloudConflicts.Single();
            Check(CloudMergeDraft.Describe(titleConflict,titleConflict.original)=="A" &&
                CloudMergeDraft.Describe(titleConflict,titleConflict.mine)=="remote" &&
                CloudMergeDraft.Describe(titleConflict,titleConflict.remote)=="mine","title comparison shows only disputed values");
            await b.ResolveCloudAsync(b.CloudConflicts.Single(),"mine");
            await Sync(a);
            Check(Success(await a.GetTaskAsync(id)).title=="remote" && !a.CloudConflicts.Any(),"manual resolve");
            var draft=Success(await b.GetTaskAsync(id));
            var baseline=b.CaptureEdit(draft,Array.Empty<string>());
            await Edit(a,"remote","Changed while open");
            await Sync(a); await Sync(b);
            draft.title="Saved later";
            Success(await b.UpsertAsync(draft,Array.Empty<string>(),baseline));
            await Sync(b); await Sync(a);
            var merged=Success(await a.GetTaskAsync(id));
            Check(merged.title=="Saved later" && merged.description=="Changed while open","draft spans a pull");
            baseline=b.CaptureEdit(merged,Array.Empty<string>());
            await Edit(a,"Laptop title",merged.description);
            await Sync(a); await Sync(b);
            merged.title="Phone title";
            Success(await b.UpsertAsync(merged,Array.Empty<string>(),baseline));
            await Sync(b);
            Check(b.CloudConflicts.Count==1 && b.CloudConflicts[0].mine.Contains("Phone title")
                && b.CloudConflicts[0].remote.Contains("Laptop title"),"simultaneous typing retained");
            await b.ResolveCloudAsync(b.CloudConflicts.Single(),"remote"); await Sync(a);
            wire.Offline=true;
            Success(await b.CompleteAsync(id,true));
            Check(b.Experience==0 && b.CloudPending>0,"pending reward not spendable");
            Check(!(await b.ExchangeBossTicketAsync(1,"",Guid.NewGuid().ToString("N"))).Succeeded,"no offline spend");
            await b.CloseAsync(); b=await Open("phone");
            Check(b.CloudEnabled && b.CloudPending>0,"durable pending changes");
            wire.Offline=false;
            Success(await a.DeleteAsync(id)); await Sync(a);
            wire.DropReply=true;
            Check(!await b.SyncCloudAsync(),"acknowledgement loss");
            await Sync(b); await Sync(a);
            Check(a.Experience==25 && b.Experience==25 && a.FishCoins==10 && b.FishCoins==10,"replayed exactly once");
            var history=Success(await b.QueryHistoryPageAsync());
            Check(Success(await b.GetTaskAsync(id))==null && history.TotalCount==1 &&
                history.Rows.Single().history.taskId==id,"deleted task keeps history");
            for(int i=0;i<4;i++) {
                string tid=Success(await a.UpsertAsync(new QuestTask{title="Daily "+i},Array.Empty<string>()));
                Success(await a.CompleteAsync(tid,true));
            }
            await Sync(a); await Sync(b);
            Check(a.RewardLevel>=2 && b.RewardLevel>=2,"server rewards");
            var sid=Success(await a.BeginFocusAsync());
            await Sync(a); await Sync(b);
            Check(Success(await b.FocusReceiptAsync(sid))?.status==FocusSessionStatus.Running,"remote timer");
            clock.Now=clock.Now.AddMinutes(25);
            Success(await b.FinishFocusAsync(sid,1500,false)); await Sync(b); await Sync(a);
            Check(a.Tickets==1 && b.Tickets==1,"single focus payment");
            Check(a.Bond.points==24 && a.Bond.Equals(b.Bond) && a.Bond.Rank==1,
                "five touches, five settled tasks and 25 minutes of shared focus");
            wire.PullArrived=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            wire.ReleasePull=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var oldPoll=Sync(a);
            Check(await Task.WhenAny(wire.PullArrived.Task,oldPoll)==wire.PullArrived.Task,"poll held");
            Task<OperationResult<LootReceipt>> draw;
            try {
                draw=a.DrawLootAsync(1,Guid.NewGuid().ToString("N"));
                Check(!draw.IsCompleted,"spending waits for the outstanding poll");
            } finally { wire.ReleasePull.TrySetResult(true); }
            await oldPoll;
            var receipt=Success(await draw);
            Check(a.Tickets==0,"older response cannot rewind a confirmed draw");
            await Sync(b);
            Check(a.Tickets==0 && b.Tickets==0 && receipt.drops.Length==1,"server draw");
            // Run this historical countdown in the original account zone.
            // A later zone change must not change the date of an earlier reward.
            clock.Now=DateTime.UtcNow.Date.AddDays(-3).AddHours(12);
            clock.Now+=a.LocalNow.Date.AddHours(23).AddMinutes(30)-a.LocalNow;
            var beforeMidnight=TaskService.DateKey(a.LocalNow);
            var timer=Success(await a.BeginFocusAsync());
            clock.Now=clock.Now.AddHours(10);
            Check(TaskService.DateKey(a.LocalNow)!=beforeMidnight,"phone wakes on a later date");
            var delayed=Success(await a.FinishFocusAsync(timer,1500,false));
            Check(delayed.rewardDay==beforeMidnight && delayed.tickets==0,"pending timer day");
            await Sync(a); await Sync(b);
            var settled=Success(await b.FocusReceiptAsync(timer));
            Check(settled.rewardDay==beforeMidnight && settled.tickets==1,"timer expiry day survives late delivery");
            await a.ChangeCloudZoneAsync("UTC+08:00"); await Sync(b);
            Check(b.CloudZone=="UTC+08:00","shared time zone");
            // Anchor new events to the emulator after the zone change, including
            // on a device whose own calendar date differs from the account's.
            var current=await wire.SendAsync(new CloudRequest {action="status"});
            clock.Now=DateTime.Parse(current.serverUtc,System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.RoundtripKind).ToUniversalTime();
            Check(a.LocalNow==clock.Now.AddHours(8) && b.LocalNow==a.LocalNow,"devices use the new account date");
            await b.PauseCloudAsync();
            calls=wire.Requests;
            await b.CloseAsync(); b=await Open("phone");
            Success(await b.SaveSettingsAsync(new AppSettings { soundVolume=.27f, musicVolume=.5f }));
            Check(wire.Requests==calls && !b.CloudEnabled,"no upload on restart with sync disabled");
            var resume=await b.CompareCloudAsync();
            Check(!resume.RequiresChoice,"device settings and startup do not fork the save");
            await b.EnableCloudAsync(resume,false,false);
            await b.PauseCloudAsync();
            Success(await b.UpsertAsync(new QuestTask{title="Local only"},Array.Empty<string>()));
            for (int i=0;i<52;i++)
                Success(await b.UpsertAsync(new QuestTask{title="Pending "+i},Array.Empty<string>()));
            Check(!b.CloudEnabled && a.CloudEnabled && !await b.SyncCloudAsync(),"per-device opt out");
            var reconnect=await b.CompareCloudAsync();
            Check(reconnect.RequiresChoice,"re-enable after local changes");
            await b.EnableCloudAsync(reconnect,false,true);
            await Sync(a);
            Check(a.TaskSnapshot.tasks.Any(t=>t.title=="Local only"),"re-enable and import");
            Check(a.TaskSnapshot.tasks.Count(t=>t.title.StartsWith("Pending ",StringComparison.Ordinal))==52,
                "all pages of unfinished tasks arrived");
            var full=await b.CompareCloudAsync();
            // The dashboard hides finished one-off tasks. Compare the two
            // complete sets of persisted record IDs, including history.
            Check(full.RemoteRows.Count>100 && full.RemoteRows.Count==full.LocalRows.Count &&
                full.RemoteRows.Select(r=>r.Key).OrderBy(k=>k,StringComparer.Ordinal)
                    .SequenceEqual(full.LocalRows.Select(r=>r.Key).OrderBy(k=>k,StringComparer.Ordinal)),
                "paginated snapshot");
            Check(Math.Abs(b.Settings.soundVolume-.27f)<.001f && !b.AccountSettings.uploadEnabled,
                "local device preferences and ranking consent remain independent");
            // Another device publishes a new primary while this one is offline.
            // A stale journal must not be replayed into the replacement save.
            await a.PauseCloudAsync();
            Success(await a.UpsertAsync(new QuestTask{title="New primary"},Array.Empty<string>()));
            string unsent=Success(await b.UpsertAsync(new QuestTask{title="Unsent phone task"},Array.Empty<string>()));
            Success(await b.CompleteAsync(mobileId,true));
            int pending=b.CloudPending;
            int earned=a.Experience;
            await a.EnableCloudAsync(await a.CompareCloudAsync(),true,false);
            Check(!await b.SyncCloudAsync() && b.CloudSaveChanged && b.CloudPending==pending,"old outbox stays local");
            var switched=await b.CompareCloudAsync();
            Check(switched.UnsettledChanges==pending && pending>=2 && !switched.CanUseLocal,
                "replacement review warns about queued operations");
            bool refused=false;
            try { await b.EnableCloudAsync(switched,true,false); } catch(CloudFailure) { refused=true; }
            Check(refused && b.CloudPending==pending,"unsettled progress cannot overwrite a new primary");
            await b.EnableCloudAsync(switched,false,true);
            await Sync(a);
            Check(b.CloudPending==0 && !b.CloudSaveChanged && a.Experience==earned && b.Experience==earned &&
                Success(await a.GetTaskAsync(unsent))!=null && b.TaskSnapshot.tasks.Any(t=>t.title=="New primary"),
                "only unfinished tasks import across a replaced save");
            var backup=Directory.GetFiles(Path.Combine(dir,"CloudBackups"),"unsynced-*.sqlite3").Single();
            File.Copy(backup,Path.Combine(dir,"recovery-copy.sqlite3"));
            var recovered=await Open("recovery-copy");
            try {
                Check(recovered.CloudPending==pending && Success(await recovered.GetTaskAsync(unsent))!=null,
                    "recovery copy retains the local save and its pending operations");
            } finally { await recovered.CloseAsync(); }
            var single=Success(await a.GetTaskAsync(unsent));
            var oldCount=Success(await a.QueryHistoryPageAsync()).TotalCount;
            var date=TaskService.DateKey(a.LocalNow);
            single.daily=true; single.scheduled=true; single.date=date;
            Success(await a.UpsertAsync(single,Array.Empty<string>()));
            Success(await a.CompleteAsync(unsent,true));
            Success(await b.CompleteAsync(unsent,true));
            await Sync(a); await Sync(b); await Sync(a);
            foreach(var device in new[]{a,b}) {
                var rows=Success(await device.QueryHistoryPageAsync());
                Check(rows.TotalCount==oldCount+1 && device.TaskSnapshot.occurrences.Any(o=>
                    o.taskId==unsent && o.day==date && o.completed && o.rewardGranted),
                    "a schedule conversion and two completions keep one receipt");
            }
            Check(a.Experience==b.Experience && a.FishCoins==b.FishCoins,"conversion balances agree");
            Debug.Log("CLOUD_WIRE requests="+wire.Requests+" uploadBytes="+wire.BytesSent+" downloadBytes="+wire.BytesReceived);
        } finally { await a.CloseAsync(); await b.CloseAsync(); }
    }
}
#endif
