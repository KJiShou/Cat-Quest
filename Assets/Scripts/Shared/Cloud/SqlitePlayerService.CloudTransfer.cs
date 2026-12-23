using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

public sealed partial class SqlitePlayerService
{
    public async Task<CloudComparison> CompareCloudAsync()
    {
        await cloudNetwork.WaitAsync();
        try {
            var owner=SignedInOwner();
            var head=await CloudCall(new CloudRequest {action="status"});
            if (!head.unlocked) throw new CloudFailure("Redeem a developer code first.");
            var local=await CloudStore.SnapshotCloudAsync();
            CheckCloud(local);
            var binding=await CloudStore.ReadCloudAsync();
            CheckCloud(binding);
            var remote=new List<CloudRow>();
            if (!string.IsNullOrEmpty(head.epoch)) {
                string cursor=null;
                do {
                    var reply=await CloudCall(new CloudRequest {action="snapshot",epoch=head.epoch,rev=head.rev,cursor=cursor});
                    if (reply.rows==null || head.epoch!=reply.epoch || head.rev!=reply.rev)
                        throw new CloudFailure("The save changed during the preview. Please refresh.");
                    remote.AddRange(reply.rows);
                    cursor=reply.cursor;
                } while(!string.IsNullOrEmpty(cursor));
                if(!remote.Any(r=>r.kind=="Profile")) throw new CloudFailure("Incomplete cloud save. No changes made.");
            }
            return new CloudComparison {
                Owner=owner, Head=head, LocalRows=local.Value, RemoteRows=remote, LocalRevision=local.Version,
                Local=new CloudSaveSummary(local.Value), Remote=new CloudSaveSummary(remote),
                UnsettledChanges=binding.Value.count+binding.Value.conflicts.Count,
                EditedWhileOff=binding.Value.state.changedWhilePaused,
                OnlyRemoteChanged=!binding.Value.state.enabled && binding.Value.state.epoch==head.epoch &&
                    !binding.Value.state.changedWhilePaused
            };
        } finally { cloudNetwork.Release(); }
    }

    public async Task EnableCloudAsync(CloudComparison preview,bool useLocal,bool importUnfinished)
    {
        if (preview==null || (!preview.HasRemote && !useLocal)) throw new CloudFailure("Review both saves first.");
        await cloudNetwork.WaitAsync();
        await commands.WaitAsync();
        try {
            if (!IsReady || closed || !acceptingCommands || SignedInOwner()!=preview.Owner)
                throw new CloudFailure("The account changed. Refresh the preview.");
            if (CloudEnabled && !CloudSaveChanged) throw new CloudFailure("Sync is already enabled.");
            var head=preview.Head;
            var verify=await CloudCall(new CloudRequest {action="status"});
            if (verify.epoch!=head.epoch || verify.rev!=head.rev)
                throw new CloudFailure("The cloud save changed. Review the new version.");
            var local=await CloudStore.ReadCloudAsync();
            CheckCloud(local);
            if (preview.LocalRevision!=local.Version) throw new CloudFailure("This device changed. Review both saves again.");
            if (presentation.focusSessions.Any(s=>s.status==FocusSessionStatus.Running) ||
                presentation.battles.Any(b=>b.outcome==BattleOutcome.Running))
                throw new CloudFailure("Finish Focus or battle before switching saves.");
            if (useLocal && (head.timer?.Length>0 || head.battle?.Length>0))
                throw new CloudFailure("Finish the active cloud session before replacing the save.");
            bool unsettled=local.Value.count>0 || local.Value.conflicts.Count>0;
            if (useLocal && unsettled)
                throw new CloudFailure("Keep the newer cloud save and import unfinished tasks. Unsettled rewards cannot be uploaded as a new master.");
            if (repository.DatabasePath!=":memory:") {
                var folder=System.IO.Path.Combine(System.IO.Path.GetDirectoryName(repository.DatabasePath),"CloudBackups");
                var suffix=DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N")+".sqlite3";
                CheckCloud(await repository.ExportBackupAsync(System.IO.Path.Combine(folder,"before-cloud-"+suffix)));
                // Portable exports deliberately omit the sync journal and conflicts.
                // Preserve these locally before joining a different save generation.
                if (unsettled)
                    CheckCloud(await CloudStore.CreateRecoveryBackupAsync(System.IO.Path.Combine(folder,"unsynced-"+suffix)));
            }
            var chosen=new List<CloudRow>(useLocal ? preview.LocalRows : preview.RemoteRows);
            var imports=importUnfinished ? preview.Importable(useLocal) : new List<CloudRow>();
            CloudReply committed;
            if (useLocal) {
                chosen.AddRange(imports);
                committed=await UploadSeed(head,chosen);
            } else if (imports.Count>0) {
                committed=await ImportUnfinished(head,imports,chosen);
            } else committed=verify;
            var next=new CloudBinding {enabled=true,owner=preview.Owner};
            next.Accept(committed);
            // Selecting an unchanged local master needs no player data rewrite.
            var replace=!useLocal || imports.Count>0;
            await InstallCloud(next,replace ? chosen : new List<CloudRow>(),replace);
            CloudSaveChanged=false; CloudRefreshNeeded=RequiresPetBondInitialization;
            CloudMessage=CloudRefreshNeeded ? "Syncing pet progress..." : "Up to date";
        } finally { commands.Release(); cloudNetwork.Release(); Publish(CloudChanged); }
    }

    async Task<CloudReply> ImportUnfinished(CloudReply head,List<CloudRow> imports,List<CloudRow> chosen)
    {
        // Keep each task and its progress together. If a later page meets a
        // concurrent edit, a new preview skips IDs already accepted by the server.
        int index=0;
        while(index<imports.Count) {
            var op=CloudRequest.Push("ImportTasks",new CloudBinding {epoch=head.epoch,rev=head.rev});
            int bytes=0;
            while(index<imports.Count) {
                var row=imports[index];
                if(row.kind!="Occurrences" && (op.rows.Count>=100 || bytes>=400000)) break;
                op.rows.Add(row);
                bytes+=System.Text.Encoding.UTF8.GetByteCount(JsonUtility.ToJson(row));
                index++;
            }
            var result=await CloudCall(op);
            if(!result.accepted || result.rev!=head.rev+1 || result.epoch!=head.epoch || result.rows==null)
                throw new CloudFailure("The save changed. Review the latest version.");
            chosen.AddRange(result.rows);
            head=result;
        }
        return head;
    }

    async Task<CloudReply> UploadSeed(CloudReply head,List<CloudRow> rows)
    {
        var stage=Guid.NewGuid().ToString("N");
        int page=0, index=0;
        while (index<rows.Count) {
            var batch=new List<CloudRow>();
            int size=0;
            while (index<rows.Count && batch.Count<100 && size<480000) {
                var record=rows[index++];
                batch.Add(record);
                size+=System.Text.Encoding.UTF8.GetByteCount(record.json);
            }
            await CloudCall(new CloudRequest {action="stage",epoch=head.epoch,rev=head.rev,stage=stage,page=page++,rows=batch});
        }
        var result=await CloudCall(new CloudRequest {action="activate",epoch=head.epoch,rev=head.rev,stage=stage,page=page,
            zone=CloudClock.DeviceZone()});
        if(result.epoch!=stage || !result.unlocked) throw new CloudFailure("Save activation was not confirmed.");
        return result;
    }
}
