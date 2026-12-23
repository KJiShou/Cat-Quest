using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

public sealed partial class SqlitePlayerService
{
    readonly SemaphoreSlim cloudNetwork = new SemaphoreSlim(1,1);
    CloudBinding cloud = new CloudBinding();
    SqlitePlayerRepository CloudStore => repository as SqlitePlayerRepository;
    public ICloudTransport CloudTransport { get; set; }
    public bool CloudEnabled => cloud.enabled;
    bool RequiresPetBondInitialization {
        get {
#if UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX || UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            return CloudEnabled && cloud.petBondVersion > 0 && !Bond.initialized;
#else
            return false;
#endif
        }
    }
    public string CloudOwner => cloud.owner;
    public string CloudZone => cloud.zone;
    public bool CloudBusy => cloudNetwork.CurrentCount == 0;
    public int CloudPending { get; private set; }
    public string CloudMessage { get; private set; } = "";
    public IReadOnlyList<CloudConflict> CloudConflicts { get; private set; } = Array.Empty<CloudConflict>();
    public event Action CloudChanged;
    public event Action<FocusSession> SharedFocusChanged;
    public bool CloudRefreshNeeded { get; private set; }
    public bool CloudSaveChanged { get; private set; }
    public DateTime LastCloudContact { get; private set; }

    static readonly HashSet<string> OnlineOnly = new HashSet<string> {
        nameof(ExchangeBossTicketAsync), nameof(DrawLootAsync), nameof(UpgradeEquipmentAsync),
        nameof(ClaimDailyGoalAsync), nameof(ClaimEquipmentAsync), nameof(BeginBattleAsync),
        nameof(ResolveBattleAsync), nameof(ClaimLetterAsync), nameof(ClaimVersionGiftAsync)
    };
    static readonly HashSet<string> DeviceCommands = new HashSet<string> {
        nameof(SaveSettingsAsync),nameof(SaveAccountSettingsAsync),nameof(PatchAccountSettingsAsync),
        nameof(RefreshDayAsync),nameof(InitializeTaskStateAsync),nameof(RecoverInterruptedBattlesAsync)
    };

    void Adopt(CloudBinding state)
    {
        cloud = state;
        ((CloudClock)clock).Set(state);
    }
    async Task<SqlitePlayerRepository.LocalCloud> ReadCloudState()
    {
        var result = await CloudStore.ReadCloudAsync();
        CheckCloud(result);
        CloudPending = result.Value.count;
        CloudConflicts = result.Value.conflicts;
        return result.Value;
    }
    static void CheckCloud<T>(OperationResult<T> result)
    {
        if (!result.Succeeded) throw new CloudFailure(result.Message ?? "Unable to save cloud progress.");
    }
    static OperationResult<T> CloudError<T>(string message) => new OperationResult<T> {
        Message = message, Error = PlayerStorageError.InvalidData
    };
    string SignedInOwner()
    {
        var uid = CloudTransport?.Owner;
        if (string.IsNullOrEmpty(uid)) throw new CloudFailure("Connect and sign in with Google to sync.",401);
        if ((!string.IsNullOrEmpty(cloud.owner) && uid != cloud.owner) ||
            (!string.IsNullOrEmpty(AccountSettings?.boundUid) && uid != AccountSettings.boundUid))
            throw new CloudFailure("This save belongs to a different Google account.",403);
        return uid;
    }
    async Task<CloudReply> CloudCall(CloudRequest request)
    {
        var owner = SignedInOwner();
        var reply = await CloudTransport.SendAsync(request);
        if (SignedInOwner() != owner || closed) throw new CloudFailure("The account changed. Please sign in again.");
        if (reply == null) throw new CloudFailure("Could not read the sync response.");
        LastCloudContact = DateTime.UtcNow;
        return reply;
    }
    public async Task<bool> CloudAccessAsync(string code = null)
    {
        var reply = await CloudCall(new CloudRequest { action = code == null ? "status" : "redeem", code = code });
        return reply.unlocked;
    }
    async Task<OperationResult<T>> ExecuteCloudAsync<T>(Func<IPlayerTransaction,T> command,string name)
    {
        if (CloudStore == null || DeviceCommands.Contains(name)) return await repository.ExecuteAsync(command);
        if (!CloudEnabled) {
            if (string.IsNullOrEmpty(cloud.epoch) || cloud.changedWhilePaused) return await repository.ExecuteAsync(command);
            var local=cloud.Copy();
            var saved=await repository.ExecuteAsync(tx=>{
                var value=command(tx);
                SqlitePlayerRepository.TrackIndependentPlay(tx,local);
                return value;
            });
            if(saved.Succeeded && local.changedWhilePaused) Adopt(local);
            return saved;
        }
        var online = OnlineOnly.Contains(name);
        if (online && (CloudPending > 0 || CloudRefreshNeeded || CloudSaveChanged))
            return CloudError<T>("Sync pending changes before spending or collecting rewards.");
        if (online && (CloudTransport == null || CloudTransport.Owner != cloud.owner))
            return CloudError<T>("Sign in and connect to use this action.");
        var op = CloudRequest.Push(name,cloud);
        op.day = TaskService.DateKey(clock.LocalNow);
        if (name == nameof(PetTouchAsync))
            op.petUtc = clock.UtcNow.ToString("o", System.Globalization.CultureInfo.InvariantCulture);
        var result = await repository.ExecuteAsync(tx => {
            SqlitePlayerRepository.StartCapture(tx,op,online);
            var value = command(tx);
            SqlitePlayerRepository.EndCapture(tx,op,online);
            return value;
        });
        if (!result.Succeeded || op.rows.Count == 0) return result;
        if (!online) {
            CloudPending++;
            CloudRefreshNeeded = true;
            Publish(CloudChanged);
            return result;
        }
        // A purchase is only a preview in a rolled-back SQLite savepoint. The
        // real mutation and the receipt come from the same server transaction.
        try {
            var reply = await CloudCall(op);
            if (!reply.accepted || reply.epoch != cloud.epoch || reply.rev != cloud.rev + 1)
                throw new CloudFailure("Review the latest balance before trying again.");
            var next = cloud.Copy(); next.Accept(reply);
            var committed = await repository.ExecuteAsync(tx => {
                SqlitePlayerRepository.ApplyCloud(tx,next,reply.rows,false);
                if (result.Value is LootReceipt)
                    return (T)(object)reply.rows.Single(r => r.kind=="LootReceipts").Read<LootReceipt>();
                if (result.Value is BattleAttempt)
                    return (T)(object)reply.rows.Single(r => r.kind=="Battles").Read<BattleAttempt>();
                return result.Value;
            });
            if (committed.Succeeded) Adopt(next); else CloudRefreshNeeded = true;
            return committed;
        } catch (CloudFailure failure) {
            // A timeout does not prove that the debit failed. No further debit
            // is allowed until the next pull recovers the authoritative result.
            CloudRefreshNeeded = true;
            CloudMessage = failure.Message;
            Publish(CloudChanged);
            return CloudError<T>(failure.Message);
        }
    }

    // Leave the command lock available while the network is slow. Apply a
    // download only after rechecking the journal under the same lock as edits.
    public async Task<bool> SyncCloudAsync()
    {
        if (!IsReady || closed || !CloudEnabled || !acceptingCommands || !await cloudNetwork.WaitAsync(0)) return false;
        try {
            var current = await ReadCloudState();
            int batch = 0;
            while (current.first != null && batch++ < 32) {
                var item = current.first;
                var op = JsonUtility.FromJson<CloudRequest>(item.value);
                var accepted = await CloudCall(op);
                if (!accepted.accepted || accepted.epoch!=cloud.epoch) throw new CloudFailure("Save changed. Review both saves.");
                CheckCloud(await repository.ExecuteAsync(tx => { SqlitePlayerRepository.Acknowledge(tx,item); return true; }));
                current = await ReadCloudState();
            }
            if (current.count > 0) {
                CloudMessage="Syncing remaining changes...";
                return false;
            }
            bool initializingBond = false;
            while (true) {
                var reply = await CloudCall(new CloudRequest { action="pull", epoch=cloud.epoch, rev=cloud.rev });
                if (reply.epoch!=cloud.epoch || reply.rev<cloud.rev) throw new CloudFailure("Save changed. Review both saves.");
                await commands.WaitAsync();
                try {
                    if (closed || !acceptingCommands || (await ReadCloudState()).count>0) return false;
                    if (reply.rev!=cloud.rev || reply.offset!=cloud.offset || reply.petBondVersion!=cloud.petBondVersion) {
                        var next = cloud.Copy(); next.Accept(reply);
                        await InstallCloud(next,reply.rows ?? new List<CloudRow>(),false);
                    }
                    if (reply.more) continue;
                    // Request backfill only after the entire feed. If another client already
                    // initialized this profile, its revision will arrive on the next pull.
                    if (!RequiresPetBondInitialization || initializingBond) {
                        CloudRefreshNeeded = false;
                        CloudSaveChanged = false;
                        CloudMessage = CloudConflicts.Count>0 ? "Review conflicting changes." : "Up to date";
                        return true;
                    }
                } finally { commands.Release(); }
                initializingBond = true;
                // Pull again, including any concurrent edits. Never install a single push out of order.
                var init = await CloudCall(CloudRequest.Push("InitializePetBond",cloud));
                if (!init.accepted || init.epoch!=cloud.epoch) throw new CloudFailure("Save changed. Review both saves.");
            }
        } catch (CloudFailure ex) {
            if (ex.Status==409 && ex.Message.Contains("active save")) CloudSaveChanged=true;
            CloudMessage=ex.Message;
            return false;
        } finally { cloudNetwork.Release(); Publish(CloudChanged); }
    }

    async Task InstallCloud(CloudBinding next,List<CloudRow> rows,bool replace)
    {
        var previousXP = Experience;
        var saved = await repository.ExecuteAsync(tx => { SqlitePlayerRepository.ApplyCloud(tx,next,rows,replace); return true; });
        CheckCloud(saved);
        Adopt(next);
        ResetTaskDateCache();
        var refreshed = await RefreshPresentationAsync();
        if (!refreshed.Succeeded) {
            FreezeAfterCommittedProjectionFailure(saved,"Cloud changes were saved");
            throw new CloudFailure(LastError);
        }
        await ReadCloudState();
        Publish(RecordsChanged,(IReadOnlyCollection<PlayerRecordKind>)null);
        Publish(Changed);
        Publish(SharedFocusChanged,SharedFocus);
        if (!replace) {
            TaskService.CatLevel(previousXP,out int from,out _,out _);
            TaskService.CatLevel(Experience,out int to,out _,out _);
            if(to>from) Publish(LevelUp,new TaskService.LevelUpReward(from,to,checked((int)(5L*(to-from)*(from+to+1L)/2)),to/5-from/5));
        }
    }
    internal FocusSession SharedFocus => !CloudEnabled ? null :
        presentation.focusSessions?.FirstOrDefault(s=>s.id==cloud.timer && s.status==FocusSessionStatus.Running)
        ?? presentation.focusSessions?.FirstOrDefault(s=>s.status==FocusSessionStatus.Running);
    internal BattleAttempt SharedBattle => !CloudEnabled || string.IsNullOrEmpty(cloud.battle) ? null :
        presentation.battles?.FirstOrDefault(b=>b.id==cloud.battle && b.outcome==BattleOutcome.Running);
    public async Task PauseCloudAsync()
    {
        await cloudNetwork.WaitAsync();
        await commands.WaitAsync();
        try {
            if (!CloudEnabled) return;
            if ((await ReadCloudState()).count>0 || CloudRefreshNeeded || CloudConflicts.Count>0)
                throw new CloudFailure("Sync pending changes and resolve conflicts before disconnecting.");
            if (SharedFocus!=null || presentation.battles.Any(b=>b.outcome==BattleOutcome.Running))
                throw new CloudFailure("Finish Focus or battle before disconnecting.");
            var next = cloud.Copy();
            CheckCloud(await repository.ExecuteAsync(tx=>{SqlitePlayerRepository.PauseCloud(tx,next);return true;}));
            Adopt(next);
            ResetTaskDateCache();
            CloudMessage="Cloud sync is off on this device.";
        } finally { commands.Release(); cloudNetwork.Release(); Publish(CloudChanged); }
    }

    public async Task ResolveCloudAsync(CloudConflict conflict,string choice,string json=null)
    {
        if (conflict==null || (choice!="mine" && choice!="remote" && choice!="edit")) throw new CloudFailure("Choose a version.");
        var op=CloudRequest.Push("resolve",cloud);
        op.conflict=conflict.id; op.choice=choice; op.json=json;
        await CloudControl(op);
    }
    public Task ChangeCloudZoneAsync(string zone)
    {
        var op=CloudRequest.Push("zone",cloud);
        op.zone=zone.Trim();
        return CloudControl(op);
    }
    async Task CloudControl(CloudRequest op)
    {
        await cloudNetwork.WaitAsync();
        try {
            if (!CloudEnabled || cloud.epoch!=op.epoch) throw new CloudFailure("Review the active save first.");
            var reply=await CloudCall(op);
            if(!reply.accepted) throw new CloudFailure("The change could not be confirmed.");
            CloudRefreshNeeded=true;
        } finally { cloudNetwork.Release(); }
        await SyncCloudAsync();
    }
}
