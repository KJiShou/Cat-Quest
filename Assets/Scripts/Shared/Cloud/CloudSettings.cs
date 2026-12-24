using System;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

// UI state is local to one open settings window. Re-check the owner before
// displaying any asynchronous response or applying a selected save.
internal sealed class CloudSettings
{
    readonly SettingsPanelUI panel;
    readonly AccountController account;
    readonly SqlitePlayerService service;
    readonly CloudPanelView view;
    bool busy,locked,home,showingReplacement;
    int generation;
    string currentOwner, reviewTask;
    CloudComparison comparison;
    public GameObject Page => view.Page;
    public UnityEngine.UI.Button Backdrop => view.Backdrop;
    public bool Active => Page && Page.activeInHierarchy;

    internal CloudSettings(SettingsPanelUI panel,AccountController account,SqlitePlayerService service)
    {
        this.panel=panel; this.service=service; this.account=account;
        view=new CloudPanelView(panel,Open,Back);
        view.Entry.gameObject.SetActive(AppPlatform.CloudSupported && !DemoProfile.IsActive);
    }
    public void Tick()
    {
        if (panel.accountPage.activeInHierarchy || Active) view.Fit();
        if (!Active) return;
        if (currentOwner!=account.Owner && !account.State.busy) { Open(); return; }
        if (!busy && string.IsNullOrEmpty(currentOwner)) {
            view.Status.text=account.State.status;
            view.Primary.interactable=account.State.configured && !account.State.busy;
        }
        if (!busy && home && !locked && service.CloudEnabled) {
            bool attention=service.CloudConflicts.Count>0 || service.CloudSaveChanged;
            if (attention!=view.Tertiary.gameObject.activeSelf || showingReplacement!=service.CloudSaveChanged) Home();
            else view.Status.text=Status();
        }
    }
    public void UpdateEntry() => view.UpdateEntry(service.CloudConflicts.Count>0 || service.CloudSaveChanged);
    public void Dismiss()
    {
        generation++;
        comparison=null;
        reviewTask=null;
        busy=false;
        if(view.Field) view.Field.SetTextWithoutNotify("");
    }
    public void Back()
    {
        if (busy) return;
        account.CancelSignIn();
        Dismiss();
        panel.ReturnFromCloud(view.Entry.gameObject);
    }
    void Render()
    {
        if (Active) panel.CloudNavigation(Page,view.Field.gameObject.activeSelf?view.Field.gameObject:
            view.Primary.gameObject.activeSelf?view.Primary.gameObject:view.Close.gameObject);
    }
    void Open()
    {
        Dismiss();
        currentOwner=account.Owner;
        panel.ShowCloud(Page,view.Close.gameObject);
        view.Fit();
        home=false; locked=true;
        if(account.State.wrongAccount) {
            view.WrongAccount(Back);
            Render(); return;
        }
        if(string.IsNullOrEmpty(currentOwner)) {
            view.SignIn(account.State.status,account.SignIn);
            view.Primary.interactable=account.State.configured && !account.State.busy;
            Render(); return;
        }
        if(service.CloudEnabled) { locked=false; Home(); return; }
        view.Begin("Cloud sync","Checking your account","Looking up your cloud sync access.");
        Run(async guard=>{
            bool hasAccess=await service.CloudAccessAsync();
            if(!guard()) return;
            locked=!hasAccess; Home();
        },Open);
    }
    string Status()
    {
        if(!service.CloudEnabled) return "This device is using its local save.";
        if(service.CloudSaveChanged) return "The main save changed. Review your progress before continuing.";
        if(service.CloudPending>0) return (service.CloudPending==1 ? "1 change" : service.CloudPending+" changes")+" waiting to sync. Rewards settle online.";
        if(service.CloudConflicts.Count>0) return service.CloudConflicts.Count==1 ? "1 change needs your review." : service.CloudConflicts.Count+" changes need your review.";
        return service.CloudMessage;
    }
    void Home()
    {
        home=true; comparison=null; reviewTask=null;
        if(locked) {
            view.Locked(account.State.accountLabel,()=>{
                string code=view.Field.text.Trim();
                if(string.IsNullOrEmpty(code)) {view.Status.text="Enter your developer code.";return;}
                Run(async guard=>{
                    bool ok=await service.CloudAccessAsync(code);
                    if(!guard()) return;
                    locked=!ok; Home();
                },Home);
            });
        } else {
            bool on=service.CloudEnabled;
            view.Begin("Cloud sync",on?"Sync is on":"Cloud sync unlocked",account.State.accountLabel+
                "\nYour private save is shared only with devices you enable.",
                on?"Daily reset time zone   "+service.CloudZone:"Turning on sync lets you review both saves before uploading.",Status());
            view.SetSwitch("Sync on this device",on,value=>{
                view.Switch.SetIsOnWithoutNotify(on);
                if(value) Compare(); else Pause();
            });
            if(on) {
                showingReplacement=service.CloudSaveChanged;
                bool review=service.CloudConflicts.Count>0;
                view.Buttons("Sync now",Sync,"Time zone",Zone,showingReplacement?"Review saves":review?"Review edits":null,
                    ()=>{if(service.CloudSaveChanged)Compare();else Review();});
            } else view.Buttons("Review saves",Compare);
        }
        Render();
    }
    void Sync() => Run(async guard=>{
        bool ok=await service.SyncCloudAsync();
        if(guard()) {Home();if(!ok)view.Status.text=service.CloudMessage;}
    },Home);
    void Zone()
    {
        home=false;
        view.Begin("Time zone","Daily reset time","Choose one time zone for all connected devices.",
            "Use a city zone such as Asia/Kuala_Lumpur or an offset such as UTC+08:00.",
            "Previous rewards keep their original dates.");
        view.Input("Time zone",service.CloudZone,80);
        view.Buttons("Save time zone",()=>Run(async guard=>{
            await service.ChangeCloudZoneAsync(view.Field.text); if(guard())Home();
        },Zone),"Cancel",Home);
        Render();
    }
    void Pause()
    {
        home=false;
        view.Begin("Cloud sync","Turn off sync here?","You can keep playing on this device. Other devices will continue to sync.",
            "If both saves change, you can choose which progress to keep when reconnecting.",
            "Your cloud save and access will stay available.");
        view.Buttons("Turn off here",()=>Run(async guard=>{await service.PauseCloudAsync();if(guard())Home();},Home),"Cancel",Home);
        Render();
    }
    void Compare() => Run(async guard=>{
        var preview=await service.CompareCloudAsync();
        if(!guard())return;
        comparison=preview; home=false;
        if(!preview.HasRemote){Confirm(true);return;}
        if(!preview.RequiresChoice){Confirm(false);return;}
        if(!preview.CanUseLocal) {
            view.Begin("Review saves","The cloud save has changed",
                preview.UnsettledChanges>0?"Another device replaced the main save. This device still has pending changes."
                    :"Finish the shared Focus or battle before replacing the cloud save.",
                "If you continue, you can import unfinished tasks from this device.",
                "Cancel to keep this device's progress unchanged.");
            view.Buttons("Use cloud",()=>Confirm(false),"Cancel",Home);
        } else {
            view.Begin("Choose a save","Which progress should continue?",
                "Choose one main save for all synced devices.",
                "You can also import unfinished tasks from the other save.",
                "Coins, equipment and rewards will not be added together.");
            view.Buttons("Use cloud",()=>Confirm(false),"Use this device",()=>Confirm(true),"Cancel",Home);
        }
        view.Left.text=Summary("This device",preview.Local);
        view.Right.text=Summary("Cloud",preview.Remote);
    },Home);
    static string Summary(string source,CloudSaveSummary data) => source+"\nLevel "+data.level+"    •    "+data.fish+" Fish Coins\n"+
        data.tasks+" tasks    •    "+data.history+" in history";
    void Confirm(bool local)
    {
        home=false;
        var preview=comparison;
        var extra=preview.Importable(local).Where(r=>r.kind=="Tasks").Select(r=>r.Read<QuestTask>().title).ToArray();
        string titles=string.Join("   •   ",extra.Take(4))+(extra.Length>4?"   +"+(extra.Length-4):"");
        if(preview.UnsettledChanges>0) view.ReplacementWarning(preview.UnsettledChanges,titles);
        else view.Begin("Confirm sync",local?"Use this device's save?":"Use your cloud save?",
                local && preview.HasRemote ? "This replaces the cloud save for all connected devices. Other devices will be asked to review it."
                :local?"Upload your progress to your private Google account save.":"This replaces local progress with your cloud save.",
                titles,"A local backup will be saved before switching.");
        bool import=false;
        if(extra.Length>0)view.SetSwitch("Import "+extra.Length+" unfinished tasks",false,v=>import=v);
        view.Buttons("Confirm and sync",()=>Run(async guard=>{
            await service.EnableCloudAsync(preview,local,import);
            if (guard()) Home();
        },Home),"Cancel",Home);
        Render();
    }
    internal void OpenTaskReview(string taskId)
    {
        Open();
        if(!home || locked || busy || !service.CloudEnabled || service.CloudSaveChanged) return;
        reviewTask=taskId;
        Review();
    }
    void Review()
    {
        home=false;
        var conflict=reviewTask==null ? service.CloudConflicts.FirstOrDefault()
            : service.CloudConflicts.FirstOrDefault(c=>c.kind=="Tasks" && c.target==reviewTask);
        if(conflict==null){Home();return;}
        void Choose(string choice,string edited=null)=>Run(async guard=>{
            await service.ResolveCloudAsync(conflict,choice,edited);
            if(guard())Home();
        },Home);
        bool tag=conflict.kind=="Tags";
        bool leftDeleted=string.IsNullOrEmpty(conflict.mine);
        bool rightDeleted=string.IsNullOrEmpty(conflict.remote);
        bool deletion=leftDeleted || rightDeleted;
        var draft=new CloudMergeDraft(conflict);
        string subject=tag?"tag":conflict.kind=="Profile"?"profile":"task";
        string heading=deletion?"Keep or delete this "+subject+"?":"One "+subject+", two versions";
        view.Begin("Review changes",heading,deletion?"One device deleted this "+subject+" while another edited it.":draft.Caption,
            "Original   "+CloudMergeDraft.Describe(conflict,conflict.original),"Other tasks keep syncing while you decide.");
        view.Left.text="Submitted edit\n"+CloudMergeDraft.Describe(conflict,conflict.mine);
        view.Right.text="Cloud version\n"+CloudMergeDraft.Describe(conflict,conflict.remote);
        view.Buttons(rightDeleted?"Delete "+subject:deletion?"Keep "+subject:"Keep cloud",()=>Choose("remote"),
            leftDeleted?"Delete "+subject:deletion?"Keep "+subject:"Keep edit",()=>Choose("mine"),
            draft.Steps.Count>0?"Merge edits":null,()=>EditConflict(draft,0,json=>Choose("edit",json)));
        Render();
    }
    void EditConflict(CloudMergeDraft draft,int index,Action<string> save)
    {
        var step=draft.Steps[index];
        bool last=index+1==draft.Steps.Count;
        void Next()
        {
            if(last) save(draft.ToJson());
            else EditConflict(draft,index+1,save);
        }
        string subtitle="Change "+(index+1)+" of "+draft.Steps.Count;
        if(step.EditText!=null) {
            bool showingRemote=false;
            view.Begin("Merge changes",step.Name,"Cloud version\n"+step.Remote,"",subtitle);
            view.Input(step.Name,step.Mine,step.Limit,step.Limit==500);
            void UpdateButtons()
            {
                view.Buttons(last?"Save changes":"Next",()=>{
                    string text=view.Field.text;
                    if(step.Limit!=500 && string.IsNullOrWhiteSpace(text)){view.Status.text="Enter a value.";return;}
                    step.EditText(step.Limit==500?text:text.Trim());
                    Next();
                },showingRemote?"Load edit":"Load cloud",()=>{
                    showingRemote=!showingRemote;
                    view.Field.SetTextWithoutNotify(showingRemote?step.Remote:step.Mine);
                    view.Detail.text=showingRemote?"Submitted edit\n"+step.Mine:"Cloud version\n"+step.Remote;
                    UpdateButtons();
                },"Cancel",Review);
            }
            UpdateButtons();
        } else {
            view.Begin("Merge changes",step.Name,"Choose the value you want to keep.","",subtitle);
            view.Left.text="Submitted edit\n"+step.Mine;
            view.Right.text="Cloud version\n"+step.Remote;
            view.Buttons("Use cloud",()=>{step.TakeRemote();Next();},"Use edit",Next,"Cancel",Review);
        }
        Render();
    }
    async void Run(Func<Func<bool>,Task> work,Action retry)
    {
        if(busy)return;
        int owner=generation;
        bool Current()=>Page && Page.activeInHierarchy && generation==owner && currentOwner==account.Owner;
        busy=true;home=false;
        view.Status.text="Connecting...";
        foreach(var control in Page.GetComponentsInChildren<UnityEngine.UI.Selectable>())control.interactable=false;
        try { await work(Current); }
        catch(Exception error) {
            if(!Current()) return;
            view.Begin("Cloud sync","Could not finish",error is CloudFailure ? error.Message : "Check your connection and try again.",
                "Your local progress is still available.");
            view.Buttons("Review",retry,"Back",Back);
        } finally {
            if(owner==generation && Page) {
                busy=false;
                foreach(var control in Page.GetComponentsInChildren<UnityEngine.UI.Selectable>(true))control.interactable=true;
                Render();
            }
        }
    }
}
