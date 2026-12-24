using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// The server has already merged the independent edits into both candidates.
// Only the fields still in dispute need a decision.
internal sealed class CloudMergeDraft
{
    internal sealed class Step
    {
        internal string Name, Mine, Remote;
        internal int Limit;
        internal Action<string> EditText;
        internal Action TakeRemote;
    }
    internal readonly List<Step> Steps=new List<Step>();
    [Serializable] sealed class NameEdit { public string username; }
    readonly string profileCaption;
    internal string Caption=>profileCaption??string.Join(", ",Steps.Select(s=>s.Name).Distinct());
    readonly object result;
    internal string ToJson()=>JsonUtility.ToJson(result);

    internal CloudMergeDraft(CloudConflict c)
    {
        if(string.IsNullOrEmpty(c.mine) || string.IsNullOrEmpty(c.remote)) return;
        var fields=c.fields??Array.Empty<string>();
        if(c.kind=="Profile") {
            switch(fields.FirstOrDefault()) {
                case "username":
                    var name=JsonUtility.FromJson<NameEdit>(c.mine);
                    result=name;
                    Text("Display name",name.username,JsonUtility.FromJson<NameEdit>(c.remote).username,20,v=>name.username=v);
                    break;
                case "equippedWeaponId": profileCaption="Equipped weapon"; break;
                case "equippedBodyOutfitId": profileCaption="Equipped outfit"; break;
                case "equippedHeadAccessoryId": profileCaption="Equipped head accessory"; break;
            }
            return;
        }
        if(c.kind=="Tags") {
            var left=JsonUtility.FromJson<QuestTag>(c.mine);
            var right=JsonUtility.FromJson<QuestTag>(c.remote);
            result=left;
            if(fields.Contains("name")) Text("Tag name",left.name,right.name,30,value=>left.name=value);
            if(fields.Contains("colorHex")) Choice("Tag color",left.colorHex,right.colorHex,()=>left.colorHex=right.colorHex);
            return;
        }
        var mine=JsonUtility.FromJson<QuestTask>(c.mine);
        var remote=JsonUtility.FromJson<QuestTask>(c.remote);
        result=mine;
        if(fields.Contains("title")) Text("Task title",mine.title,remote.title,100,value=>mine.title=value);
        if(fields.Contains("description")) Text("Description",mine.description,remote.description,500,value=>mine.description=value);
        if(fields.Contains("difficulty")) Choice("Difficulty",TaskService.DifficultyName(mine.difficulty),TaskService.DifficultyName(remote.difficulty),
            ()=>mine.difficulty=remote.difficulty);
        if(fields.Any(IsSchedule)) Choice("Schedule",Schedule(mine),Schedule(remote),()=>{
            mine.scheduled=remote.scheduled;
            mine.date=remote.date;
            mine.daily=remote.daily;
            mine.repeatInterval=remote.repeatInterval;
            mine.repeatUnit=remote.repeatUnit;
            mine.repeatWeekdays=remote.repeatWeekdays;
            mine.repeatUntil=remote.repeatUntil;
        });
        foreach(string field in fields.Where(f=>f.StartsWith("subtask ",StringComparison.Ordinal))) {
            string key=field.Substring(8);
            if(key.EndsWith(".title",StringComparison.Ordinal)) key=key.Substring(0,key.Length-6);
            var a=mine.subtasks.FirstOrDefault(s=>s.id==key);
            var b=remote.subtasks.FirstOrDefault(s=>s.id==key);
            if(a!=null && b!=null) Text("Subtask title",a.title,b.title,150,value=>a.title=value);
            else Choice("Subtask",a?.title??"Deleted",b?.title??"Deleted",()=>{
                mine.subtasks.RemoveAll(s=>s.id==key);
                if (b!=null) mine.subtasks.Add(b.DetachedCopy());
            });
        }
    }

    void Text(string name,string a,string b,int limit,Action<string> edit)
        => Steps.Add(new Step{Name=name,Mine=a,Remote=b,Limit=limit,EditText=edit});
    void Choice(string name,string a,string b,Action remote)
        => Steps.Add(new Step{Name=name,Mine=a,Remote=b,TakeRemote=remote});
    static bool IsSchedule(string field) => field=="scheduled" || field=="schedule" || field=="date" ||
        field=="daily" || field.StartsWith("repeat",StringComparison.Ordinal);
    static string Schedule(QuestTask task)
    {
        if(!task.scheduled) return "No date";
        if(!task.daily || !TaskService.TryDate(task.date,out var start)) return task.date;
        var rule=TaskRepeat.Label(task.repeatUnit,Math.Max(1,task.repeatInterval),start);
        if(task.repeatUnit==RepeatUnit.Weeks && task.repeatWeekdays!=0) {
            var days=new[]{"Mon","Tue","Wed","Thu","Fri","Sat","Sun"};
            rule+=" "+string.Join(", ",days.Where((_,n)=>(task.repeatWeekdays&(1<<n))!=0));
        }
        return task.date+"  "+rule+(string.IsNullOrEmpty(task.repeatUntil)?"":" until "+task.repeatUntil);
    }
    internal static string Describe(CloudConflict conflict,string json)
    {
        if(string.IsNullOrEmpty(json) || json=="null")return "Deleted";
        if(conflict.kind=="Profile") {
            var profile=JsonUtility.FromJson<PlayerData>(json);
            string field=conflict.fields?.FirstOrDefault();
            if(field=="username") return string.IsNullOrWhiteSpace(profile.username)?"No display name":profile.username;
            string id=field=="equippedWeaponId"?profile.equippedWeaponId:
                field=="equippedBodyOutfitId"?profile.equippedBodyOutfitId:profile.equippedHeadAccessoryId;
            return string.IsNullOrEmpty(id)?"Unequipped":EquipmentRules.Find(id)?.Name??id;
        }
        if(conflict.kind=="Tags") {
            var tag=JsonUtility.FromJson<QuestTag>(json);
            return tag.name+"   "+tag.colorHex;
        }
        var task=JsonUtility.FromJson<QuestTask>(json);
        var fields=conflict.fields??Array.Empty<string>();
        // Keep unrelated fields out of the two short comparison columns.
        if(fields.Length==1) {
            if(fields[0]=="title") return task.title;
            if(fields[0]=="description") return task.title+"\n"+task.description;
            if(fields[0]=="difficulty") return task.title+"\n"+TaskService.DifficultyName(task.difficulty);
        }
        if(fields.Any(f=>f.StartsWith("subtask ",StringComparison.Ordinal)))
            return task.title+"\n"+string.Join(", ",task.subtasks.Select(s=>s.title));
        if(fields.Any(IsSchedule)) return task.title+"\n"+Schedule(task);
        return task.title+"\n"+task.description+"\n"+Schedule(task)+"   "+TaskService.DifficultyName(task.difficulty);
    }
}
