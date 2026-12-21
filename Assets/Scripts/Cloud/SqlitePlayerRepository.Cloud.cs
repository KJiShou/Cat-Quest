using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using SQLite;
using UnityEngine;

public sealed partial class SqlitePlayerRepository
{
    // Existing cq_meta supports private application state. No database version
    // change, no rewriting local saves and no metadata in portable exports.
    const string CloudStateKey = "sync:binding";
    const string Outbox = "sync:out:";
    const string Conflict = "sync:conflict:";
    internal sealed class CloudItem { public string key { get; set; } public string value { get; set; } }
    internal sealed class LocalCloud
    {
        public CloudBinding state;
        public CloudItem first;
        public int count;
        public List<CloudConflict> conflicts;
    }

    static bool Shared(PlayerRecordKind kind) => kind != PlayerRecordKind.Account && kind != PlayerRecordKind.Settings;
    static Transaction Tx(IPlayerTransaction tx) => (Transaction)tx;
    static SQLiteConnection Db(IPlayerTransaction tx) => Tx(tx).CloudDatabase;
    static void SaveBinding(SQLiteConnection db,CloudBinding state)
        => SqlitePlayerSchema.SetMeta(db, CloudStateKey, JsonUtility.ToJson(state));

    internal Task<OperationResult<LocalCloud>> ReadCloudAsync() => Queue(() => {
        var json = SqlitePlayerSchema.MetaValue(database,CloudStateKey);
        return new LocalCloud {
            state = string.IsNullOrEmpty(json) ? new CloudBinding() : JsonUtility.FromJson<CloudBinding>(json),
            first = database.Query<CloudItem>("SELECT key,value FROM cq_meta WHERE key GLOB 'sync:out:*' ORDER BY key LIMIT 1").FirstOrDefault(),
            count = database.ExecuteScalar<int>("SELECT count(*) FROM cq_meta WHERE key GLOB 'sync:out:*'"),
            conflicts = database.Query<CloudItem>("SELECT value FROM cq_meta WHERE key GLOB 'sync:conflict:*' ORDER BY key")
                .Select(r => JsonUtility.FromJson<CloudConflict>(r.value)).ToList()
        };
    });

    internal Task<OperationResult<List<CloudRow>>> SnapshotCloudAsync() => Queue(() => {
        var rows = new List<CloudRow>();
        foreach (var map in SqlitePlayerSchema.Mappings.Where(m => Shared(m.Kind))) {
            var sql = "SELECT id,payload FROM " + SqlitePlayerSchema.Table(map.Kind) + " ORDER BY sequence";
            foreach (var row in database.DeferredQuery<SqlitePlayerSchema.Row>(sql))
                rows.Add(new CloudRow { kind = map.Kind.ToString(), id = row.id, json = row.payload });
        }
        foreach (var r in database.Query<SavedMailState>("SELECT id,state FROM cq_mail_state"))
            rows.Add(new CloudRow { kind = "Mail", id = r.id, json = MailJson(r.state) });
        return rows;
    });

    static string MailJson(int state) => state == 0 ? null : "{\"state\":" + state + "}";
    [Serializable] sealed class MailValue { public int state = 0; }

    internal static void StartCapture(IPlayerTransaction tx,CloudRequest op,bool simulate)
    {
        Tx(tx).Capture = new Dictionary<string,CloudRow>();
        if (simulate) Db(tx).Execute("SAVEPOINT cloud_preview");
    }
    internal static void EndCapture(IPlayerTransaction tx,CloudRequest op,bool simulate)
    {
        var t = Tx(tx);
        var db = t.CloudDatabase;
        foreach (var row in t.Capture.Values) {
            row.json = t.CloudPayload(row.kind,row.id);
            if (row.before == row.json) continue;
            // An editor can stay open across a pull. Compare against what the
            // player actually saw, even when that task has since been deleted.
            if (t.DraftBase!=null && t.DraftBase.TryGetValue(row.Key,out string original))
                row.before=original;
            op.rows.Add(row);
        }
        t.DraftBase = null;
        t.Capture = null;
        if (simulate) {
            db.Execute("ROLLBACK TO cloud_preview"); db.Execute("RELEASE cloud_preview");
            t.Changed.Clear();
        } else if (op.rows.Count > 0) {
            Enqueue(db,op);
        }
    }
    internal static void ApplyDraftBase(IPlayerTransaction tx, QuestTask original, TaskOccurrence occurrence)
    {
        var transaction=Tx(tx);
        if(transaction.Capture==null) return;
        transaction.DraftBase=new Dictionary<string,string> {
            ["Tasks/"+original.id]=JsonUtility.ToJson(original),
            ["Occurrences/"+SqlitePlayerSchema.OccurrenceId(original.id,occurrence.day)]=JsonUtility.ToJson(occurrence)
        };
    }
    static void Enqueue(SQLiteConnection db,CloudRequest op)
    {
        var rev = long.Parse(SqlitePlayerSchema.MetaValue(db,"revision"),System.Globalization.CultureInfo.InvariantCulture);
        var k = Outbox + rev.ToString("D20",System.Globalization.CultureInfo.InvariantCulture) + ":" + op.id;
        var json = JsonUtility.ToJson(op);
        if (op.rows.Count>375 || System.Text.Encoding.UTF8.GetByteCount(json)>1800000)
            throw new PlayerCommandException("This change is too large to sync. Try fewer items.");
        SqlitePlayerSchema.SetMeta(db,k,json);
    }
    internal static void Acknowledge(IPlayerTransaction tx,CloudItem item)
    {
        if (Db(tx).Execute("DELETE FROM cq_meta WHERE key=? AND value=?",item.key,item.value)!=1)
            throw new PlayerCommandException("The pending sync changed. Refresh and retry.");
    }
    internal static void PauseCloud(IPlayerTransaction tx, CloudBinding state)
    {
        var db=Db(tx);
        state.changedWhilePaused=false;
        state.enabled=false;
        SaveBinding(db,state);
    }
    internal static void TrackIndependentPlay(IPlayerTransaction tx,CloudBinding next)
    {
        if(!Tx(tx).Changed.Any(Shared)) return;
        next.changedWhilePaused=true;
        SaveBinding(Db(tx),next);
    }
    static void TrackIndependentImport(SQLiteConnection db)
    {
        string data=SqlitePlayerSchema.MetaValue(db,CloudStateKey);
        if(string.IsNullOrEmpty(data)) return;
        var state=JsonUtility.FromJson<CloudBinding>(data);
        if(state.enabled) throw new PlayerCommandException("Turn off sync before importing a backup.");
        state.changedWhilePaused=true;
        SaveBinding(db,state);
    }

    internal static void ApplyCloud(IPlayerTransaction tx,CloudBinding binding,IEnumerable<CloudRow> rows,bool replace)
    {
        var db=Db(tx);
        if (replace) {
            foreach (var m in SqlitePlayerSchema.Mappings.Where(m => Shared(m.Kind))) {
                db.Execute("DELETE FROM " + SqlitePlayerSchema.Table(m.Kind));
                Tx(tx).Changed.Add(m.Kind);
            }
            db.Execute("UPDATE cq_totals SET taskCount=0,focusSeconds=0");
            db.Execute("DELETE FROM cq_mail_state");
            db.Execute("DELETE FROM cq_meta WHERE key GLOB 'sync:conflict:*' OR key GLOB 'sync:out:*'");
        }
        foreach (var row in rows) {
            if (row.kind=="Conflicts") {
                if (string.IsNullOrEmpty(row.json)) db.Execute("DELETE FROM cq_meta WHERE key=?",Conflict+row.id);
                else SqlitePlayerSchema.SetMeta(db,Conflict+row.id,row.json);
                continue;
            }
            if (!Enum.TryParse<PlayerRecordKind>(row.kind,out var kind) || !Shared(kind))
                throw new PlayerCommandException("Update Cat Quest before downloading this save.");
            if (kind==PlayerRecordKind.Mail) { tx.SetMailState(row.id,row.Read<MailValue>().state); continue; }
            var map = SqlitePlayerSchema.Get(kind);
            if (string.IsNullOrEmpty(row.json)) { tx.Delete(kind,row.id); continue; }
            var item=JsonUtility.FromJson(row.json,map.Type);
            if (map.Id(item)!=row.id) throw new PlayerCommandException("Cloud record identity mismatch.");
            if (item is TaskCompletion receipt) {
                var prior=tx.FindCompletion(receipt.taskId,receipt.day);
                if (prior!=null && prior.id!=receipt.id) tx.Delete(PlayerRecordKind.History,prior.id);
            }
            SqlitePlayerSchema.Put(db,map,item);
            Tx(tx).Changed.Add(kind);
        }
        if (replace) SqlitePlayerSchema.ValidateDatabase(db,true);
        SaveBinding(db,binding);
    }

    sealed partial class Transaction
    {
        internal SQLiteConnection CloudDatabase => db;
        internal Dictionary<string,CloudRow> Capture;
        internal Dictionary<string,string> DraftBase;
        internal string CloudPayload(string kind,string id)
        {
            if(kind=="Mail") return MailJson(ReadMailState(id));
            var table=SqlitePlayerSchema.Table((PlayerRecordKind)Enum.Parse(typeof(PlayerRecordKind),kind));
            return db.ExecuteScalar<string>("SELECT payload FROM "+table+" WHERE id=?",id);
        }
        void Remember(PlayerRecordKind kind,string id)
        {
            if (Capture==null || !Shared(kind)) return;
            var name=kind.ToString();
            var key=name+"/"+id;
            if(!Capture.ContainsKey(key)) Capture.Add(key,new CloudRow {kind=name,id=id,before=CloudPayload(name,id)});
        }
    }
}
