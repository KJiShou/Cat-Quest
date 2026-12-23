using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

// Strings contain one SQLite record in its existing serialization. Credentials,
// device preferences, and ranking consent never enter this protocol.
[Serializable]
public sealed class CloudRow
{
    public string kind, id, before, json;
    public string Key => kind + "/" + id;
    public T Read<T>() where T : class => string.IsNullOrEmpty(json) ? null : JsonUtility.FromJson<T>(json);
}

[Serializable]
public sealed class CloudRequest
{
    public string action, epoch, id, command, day, cursor, stage, code, zone, conflict, choice, json, petUtc;
    public int rev, page;
    public List<CloudRow> rows;
    public static CloudRequest Push(string command, CloudBinding state) => new CloudRequest {
        action = "push", command = command, id = Guid.NewGuid().ToString("N"), epoch = state.epoch,
        rev = state.rev, rows = new List<CloudRow>()
    };
}

[Serializable]
public sealed class CloudReply
{
    public bool unlocked, more, accepted;
    public string message, epoch, zone, serverUtc, timer, battle, cursor;
    public int rev, offset, petBondVersion;
    public List<CloudRow> rows;
}

[Serializable]
public sealed class CloudBinding
{
    public string owner, epoch, zone, timer, battle;
    public int rev, offset, petBondVersion;
    public bool enabled, changedWhilePaused;
    public CloudBinding Copy() => (CloudBinding)MemberwiseClone();
    public void Accept(CloudReply reply)
    {
        epoch = reply.epoch; rev = reply.rev; zone = reply.zone; offset = reply.offset;
        timer = reply.timer; battle = reply.battle; petBondVersion = reply.petBondVersion;
    }
}
[Serializable]
public sealed class CloudConflict
{
    public string id, kind, target, original, mine, remote;
    public string[] fields;
}

public interface ICloudTransport
{
    string Owner { get; }
    Task<CloudReply> SendAsync(CloudRequest request);
}

public sealed class CloudFailure : Exception
{
    public readonly long Status;
    public CloudFailure(string message, long status = 0) : base(message) { Status = status; }
}

internal sealed class CloudClock : ITaskClock
{
    readonly ITaskClock device;
    TimeZoneInfo zone;
    int? offset;
    internal CloudClock(ITaskClock device) { this.device = device; }
    public DateTime UtcNow => device.UtcNow;
    public DateTime LocalNow => offset.HasValue ? LocalAt(UtcNow) : device.LocalNow;
    internal DateTime LocalAt(DateTime utc) => zone != null
        ? TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone)
        : offset.HasValue ? DateTime.SpecifyKind(utc.AddMinutes(offset.Value), DateTimeKind.Unspecified) : utc.ToLocalTime();

    internal void Set(CloudBinding binding)
    {
        zone = null; offset = null;
        if (!binding.enabled) return;
        offset = binding.offset;
        if (string.IsNullOrEmpty(binding.zone) || binding.zone.StartsWith("UTC+", StringComparison.Ordinal)
            || binding.zone.StartsWith("UTC-", StringComparison.Ordinal)) return;
        try { zone = TimeZoneInfo.FindSystemTimeZoneById(binding.zone); }
        catch (TimeZoneNotFoundException) { /* Use the server-provided offset until the next sync. */ }
        catch (InvalidTimeZoneException) { /* Some OS time zone databases use different identifiers. */ }
    }

    public static string DeviceZone()
    {
        var local = TimeZoneInfo.Local;
        if (local.Id.Contains("/") || local.Id == "UTC") return local.Id;
        // IANA equivalents for the Windows zones most commonly used in this app.
        switch (local.Id) {
            case "Singapore Standard Time": return "Asia/Kuala_Lumpur";
            case "China Standard Time": return "Asia/Shanghai";
            case "Taipei Standard Time": return "Asia/Taipei";
            case "Tokyo Standard Time": return "Asia/Tokyo";
            case "Eastern Standard Time": return "America/New_York";
            case "Pacific Standard Time": return "America/Los_Angeles";
            case "GMT Standard Time": return "Europe/London";
        }
        var delta = local.GetUtcOffset(DateTime.UtcNow);
        return "UTC" + (delta.Ticks < 0 ? "-" : "+") + delta.Duration().ToString(@"hh\:mm", CultureInfo.InvariantCulture);
    }
}

public sealed class CloudSaveSummary
{
    public int level, fish, tasks, history, tickets;
    public bool HasPlayData;
    internal CloudSaveSummary(List<CloudRow> rows)
    {
        var p = rows.FirstOrDefault(r => r.kind == "Profile")?.Read<PlayerData>();
        if (p == null) return;
        TaskService.CatLevel(p.experience,out level,out _,out _);
        fish = p.fishCoins; tickets = p.tickets;
        history = rows.Count(r => r.kind == "History");
        tasks = rows.Count(r => r.kind == "Tasks");
        HasPlayData = p.experience > 0 || fish > 0 || tickets > 0 || tasks > 0 || history > 0 ||
            rows.Any(r => r.kind == "FocusSessions" || r.kind == "Equipment" || r.kind == "Battles") ||
            !string.IsNullOrEmpty(p.username);
    }
}

public sealed class CloudComparison
{
    public CloudSaveSummary Local, Remote;
    public bool HasRemote => !string.IsNullOrEmpty(Head.epoch);
    public int UnsettledChanges { get; internal set; }
    public bool CanUseLocal => UnsettledChanges==0 && string.IsNullOrEmpty(Head.timer) && string.IsNullOrEmpty(Head.battle);
    public bool RequiresChoice => HasRemote && (Local.HasPlayData || EditedWhileOff || UnsettledChanges>0) && !OnlyRemoteChanged;
    public string Owner;
    internal CloudReply Head;
    internal bool OnlyRemoteChanged, EditedWhileOff;
    internal long LocalRevision;
    internal List<CloudRow> LocalRows, RemoteRows;
    public List<CloudRow> Importable(bool useLocal)
    {
        var source = useLocal ? RemoteRows : LocalRows;
        var selected = useLocal ? LocalRows : RemoteRows;
        var present = new HashSet<string>(selected.Where(r => r.kind == "Tasks").Select(r => r.id));
        var settled = new HashSet<string>(selected.Concat(source).Where(r => r.kind == "History")
            .Select(r => r.Read<TaskCompletion>()).Select(h => SqlitePlayerSchema.OccurrenceId(h.taskId, h.day)));
        var done = new HashSet<string>(source.Concat(selected).Where(r => r.kind == "Occurrences")
            .Where(r => { var o = r.Read<TaskOccurrence>(); return o.completed || o.rewardGranted; }).Select(r => r.id));
        var result = new List<CloudRow>();
        var selectedTags = selected.Where(r=>r.kind=="Tags").Select(r=>r.Read<QuestTag>()).ToList();
        var names = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach (var tag in selectedTags) names[tag.name]=tag.id;
        var known = new HashSet<string>(selectedTags.Select(t=>t.id));
        var tags = source.Where(r=>r.kind=="Tags").ToDictionary(r=>r.id);
        var states = source.Where(r=>r.kind=="Occurrences").ToDictionary(r=>r.id);
        var utc = DateTime.TryParse(Head.serverUtc,CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal|DateTimeStyles.AssumeUniversal,out var serverTime) ? serverTime : DateTime.UtcNow;
        var day = TaskService.DateKey(utc.AddMinutes(Head.offset));
        foreach (var r in source.Where(r => r.kind == "Tasks" && !present.Contains(r.id))) {
            var task = r.Read<QuestTask>();
            if (task.daily && !string.IsNullOrEmpty(task.repeatUntil) &&
                string.CompareOrdinal(task.repeatUntil,day)<0) continue;
            var oid = SqlitePlayerSchema.OccurrenceId(r.id,task.daily ? day : "once");
            if (settled.Contains(oid) || done.Contains(oid)) continue;
            // Independently created tags can have different IDs and the same
            // name. Prefer the main save's spelling, colour and identifier.
            var ids = new List<string>();
            foreach (var id in task.tagIds) {
                if (known.Contains(id)) { ids.Add(id); continue; }
                if (!tags.TryGetValue(id,out var row)) continue;
                var tag = row.Read<QuestTag>();
                if (!names.TryGetValue(tag.name,out var target)) {
                    names[tag.name]=target=id;
                    known.Add(id);
                    result.Add(row);
                }
                ids.Add(target);
            }
            task.tagIds=ids.Distinct().ToList();
            result.Add(new CloudRow {kind=r.kind,id=r.id,json=JsonUtility.ToJson(task)});
            if (states.TryGetValue(oid,out var state)) result.Add(state);
        }
        return result;
    }
}
