using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

// The account popup supplies its authored frame, title, shadow, buttons,
// typefaces and input art. Only the runtime copy is changed.
public sealed class CloudPanelView
{
    public readonly GameObject Page;
    public readonly Button Backdrop;
    public readonly Button Entry, Close, Primary, Secondary, Tertiary;
    public readonly Toggle Switch;
    public readonly TMP_InputField Field;
    public readonly TMP_Text Heading, Detail, Status, Hint, SwitchLabel, Left, Right;
    readonly RectTransform popup, accountPopup;
    readonly SettingsPanelUI source;
    readonly TMP_Text title;
    bool tall, compactSignIn;
    Vector2 lastSize;
    public CloudPanelView(SettingsPanelUI source,Action open,Action back)
    {
        this.source=source;
        accountPopup=(RectTransform)source.accountPage.transform.Find("Popup");
        Page=Object.Instantiate(source.accountPage,source.accountPage.transform.parent,false);
        Page.name="CloudSyncPage";
        Page.SetActive(false);
        popup=(RectTransform)Page.transform.Find("Popup");
        foreach (Transform t in popup)
            if (t.name!="TopBar" && t.name!="TopFrame01") t.gameObject.SetActive(false);
        title=popup.Find("TopBar/Text_Title").GetComponent<TMP_Text>();
        Close=popup.Find("TopBar/Button_Close").GetComponent<Button>();
        Bind(Close,back);
        Backdrop=Page.transform.Find("ScreenDim").GetComponent<Button>();
        Bind(Backdrop,back);

        accountPopup.Find("Privacy").GetComponent<TMP_Text>().text=
            "The leaderboard shares your name, totals and equipped gear.\nTasks and history stay private, even with cloud sync on.";
        if (MobileMainNavigation.UseAdaptiveLayout)
        {
            var settings=source.settingsPage.transform.Find("Popup");
            Entry=Object.Instantiate(source.accountButton,settings,false);
            Entry.name="CloudSync";
            source.signOut.transform.SetParent(settings,false);
        }
        else Entry=CloneButton(source.savePlayerName,accountPopup,"CloudSync",166,197,300);
        SetButton(Entry,"Cloud sync",open);
        Heading=Text(source,"Heading",0,258,960,58,40);
        Detail=Text(source,"Detail",0,167,932,112,28);
        Left=Text(source,"LocalCopy",-234,32,442,190,29);
        Right=Text(source,"CloudCopy",234,32,442,190,29);
        Hint=Text(source,"Hint",0,-110,958,80,26);
        Status=Text(source,"StatusMessage",0,-220,940,96,26);
        Switch=Object.Instantiate(source.upload,popup,false);
        Switch.name="CloudToggle";
        Switch.onValueChanged=new Toggle.ToggleEvent();
        SetRect(Switch.transform,-375,50,96,48);
        SwitchLabel=Text(source,"ToggleLabel",104,50,760,66,31);
        SwitchLabel.alignment=TextAlignmentOptions.MidlineLeft;
        Field=Object.Instantiate(source.playerName,popup,false);
        Field.name="CloudField";
        Field.onValueChanged=new TMP_InputField.OnChangeEvent();
        Field.onEndEdit=new TMP_InputField.SubmitEvent();
        Field.onSubmit=new TMP_InputField.SubmitEvent();
        Field.contentType=TMP_InputField.ContentType.Standard;
        Field.textComponent.richText=false;
        Field.textComponent.fontSize=29;
        Field.textComponent.alignment=TextAlignmentOptions.MidlineLeft;
        Primary=CloneButton(source.savePlayerName,popup,"ConfirmCloud",0,-329,332);
        Secondary=CloneButton(source.retryUpload,popup,"OtherCloud",0,-329,300);
        Tertiary=CloneButton(source.retryUpload,popup,"ThirdCloud",0,-329,300);
        Fit();
    }
    static void SetRect(Transform t,float x,float y,float w,float h)
    {
        var rect=(RectTransform)t;
        rect.localScale=Vector3.one;
        rect.pivot=rect.anchorMin=rect.anchorMax=new Vector2(.5f,.5f);
        rect.sizeDelta=new Vector2(w,h); rect.anchoredPosition=new Vector2(x,y);
    }
    TMP_Text Text(SettingsPanelUI source,string name,float x,float y,float width,float height,int size)
    {
        var label=Object.Instantiate(source.accountIdentity,popup,false);
        label.name=name;
        SetRect(label.transform,x,y,width,height);
        label.richText=false;
        label.raycastTarget=false;
        label.enableAutoSizing=true;
        label.fontSizeMin=Mathf.Min(23,size);
        label.fontSizeMax=size;
        label.fontSize=size;
        label.textWrappingMode=TextWrappingModes.Normal;
        label.overflowMode=TextOverflowModes.Ellipsis;
        label.alignment=TextAlignmentOptions.Center;
        label.color=source.settingsInk;
        return label;
    }
    static Button CloneButton(Button source,Transform parent,string name,int x,int y,int width)
    {
        var b=Object.Instantiate(source,parent,false);
        b.name=name;
        SetRect(b.transform,x,y,width,68);
        b.interactable=true;
        var label=b.GetComponentInChildren<TMP_Text>(true);
        label.enableAutoSizing=true; label.fontSizeMin=21; label.fontSizeMax=30;
        label.alignment=TextAlignmentOptions.Center;
        return b;
    }
    static void Bind(Button button,Action action)
    {
        if (!button) return;
        button.onClick=new Button.ButtonClickedEvent();
        if (action!=null) button.onClick.AddListener(()=>action());
    }
    static void SetButton(Button button,string label,Action action)
    {
        button.gameObject.SetActive(!string.IsNullOrEmpty(label));
        if (!button.gameObject.activeSelf) return;
        button.GetComponentInChildren<TMP_Text>(true).text=label;
        button.interactable=true;
        Bind(button,action);
    }
    public void SignIn(string status, Action signIn)
    {
        if (MobileMainNavigation.UseAdaptiveLayout)
            Begin("Cloud sync","Connect your devices",
                "Use the same Google account on your phone and computer.",
                "One Developer Code unlocks sync for the whole account.",status,true);
        else
            Begin("Cloud sync","Sign in to continue","Keep your quests and progress together on Windows, macOS, Android and iOS.",
                "Your private save is separate from the leaderboard.",status);
        Buttons("Sign in with Google",signIn);
    }
    public void WrongAccount(Action back)
    {
        bool phone=MobileMainNavigation.UseAdaptiveLayout;
        Begin("Cloud sync","Different Google account",
            phone ? "Sign out in Settings, then sign in with the Google account linked to this save."
                  : "Sign in with the account linked to this save.",
            phone ? "Your tasks and progress stay on this device." : "",phoneSignIn:phone);
        Buttons(phone ? "Back to settings" : "Back to account",back);
    }
    public void Begin(string pageTitle,string heading,string detail,string hint="",string status="",bool phoneSignIn=false)
    {
        if (compactSignIn != phoneSignIn)
        {
            compactSignIn=phoneSignIn;
            lastSize=Vector2.zero;
            Fit();
        }
        title.text=pageTitle;
        Heading.text=heading; Detail.text=detail; Hint.text=hint; Status.text=status;
        Left.text=Right.text=SwitchLabel.text="";
        Switch.gameObject.SetActive(false);
        Field.gameObject.SetActive(false);
        Field.SetTextWithoutNotify("");
        Buttons(null,null);
    }
    public void SetSwitch(string label,bool on,Action<bool> change)
    {
        SwitchLabel.text=label;
        Switch.onValueChanged=new Toggle.ToggleEvent();
        Switch.SetIsOnWithoutNotify(on);
        Switch.onValueChanged.AddListener(value=>change?.Invoke(value));
        Switch.gameObject.SetActive(true);
    }
    public void Input(string prompt,string text,int limit,bool multiline=false)
    {
        Field.characterLimit=limit;
        Field.lineType=multiline?TMP_InputField.LineType.MultiLineNewline:TMP_InputField.LineType.SingleLine;
        Field.SetTextWithoutNotify(text??"");
        if (Field.placeholder is TMP_Text placeholder) placeholder.text=prompt;
        Field.gameObject.SetActive(true);
        ArrangeField(multiline);
    }
    void ArrangeField(bool multiline)
    {
        if (tall) SetRect(Field.transform,0,multiline ? 60 : 155,954,multiline ? 354 : 126);
        else SetRect(Field.transform,0,multiline ? -40 : 30,858,multiline ? 215 : 78);
        Field.textComponent.fontSize=tall ? 37 : 29;
    }
    public void Buttons(string primary,Action confirm,string secondary=null,Action other=null,string third=null,Action alt=null)
    {
        SetButton(Primary,primary,confirm); SetButton(Secondary,secondary,other); SetButton(Tertiary,third,alt);
        ArrangeButtons();
    }
    void ArrangeButtons()
    {
        bool three=Tertiary.gameObject.activeSelf;
        bool two=Secondary.gameObject.activeSelf;
        if (compactSignIn)
        {
            SetRect(Primary.transform,0,tall?-391:-241,tall?930:640,tall?146:104);
        }
        else if(tall) {
            int height=MobileMainNavigation.UseAdaptiveLayout?134:122;
            SetRect(Primary.transform,0,three?-390:two?-495:-605,930,height);
            SetRect(Secondary.transform,0,three?-540:-645,930,height);
            SetRect(Tertiary.transform,0,-690,930,height);
        } else {
            int height=MobileMainNavigation.UseAdaptiveLayout?100:82;
            SetRect(Primary.transform,three?320:two?211:0,-327,three?300:376,height);
            SetRect(Secondary.transform,three?-320:-211,-327,three?300:376,height);
            SetRect(Tertiary.transform,0,-327,300,height);
        }
    }
    public void ReplacementWarning(int pending,string titles)
    {
        Begin("Confirm sync","Use the new cloud save?",
            "This replaces local progress. Pending rewards from the old save will not carry over.",
            titles,"A private backup on this device will keep "+pending+(pending==1?" pending change.":" pending changes."));
    }
    public void Locked(string account,Action redeem)
    {
        Begin("Cloud sync","Unlock cloud sync",account + "\nUse one developer code for all your devices.",
            "Sync stays off until you choose to turn it on.");
        Input("Enter developer code","",45);
        Buttons("Redeem code",redeem);
    }
    public void UpdateEntry(bool attention)
    {
        Entry.GetComponentInChildren<TMP_Text>(true).text=attention?"Review sync":"Cloud sync";
        if (!MobileMainNavigation.UseAdaptiveLayout) ArrangeEntry();
    }
    void ArrangeEntry()
    {
        bool signedIn=!source.googleSignIn.gameObject.activeSelf;
        int y=tall?350:197;
        SetRect(source.googleSignIn.transform,tall?-241:-166,y,300,68);
        if (tall) source.googleSignIn.transform.localScale=Vector3.one*1.46f;
        SetRect(Entry.transform,signedIn?0:tall?241:166,y,tall?438:300,tall?100:68);
    }
    static void Label(TMP_Text text,int x,int y,int w,int h,int fontSize)
    {
        SetRect(text.transform,x,y,w,h);
        text.fontSizeMax=fontSize;
        text.fontSizeMin=Mathf.Min(30,fontSize);
    }
    void ArrangeAccount()
    {
        // Keep the same authored controls. Give them more vertical space on a phone.
        TMP_Text LabelOf(string name)=>accountPopup.Find(name).GetComponent<TMP_Text>();
        void Place(string name,int x,int y,int w,int h,int font) {
            var text=LabelOf(name);
            text.enableAutoSizing=true;
            Label(text,x,y,w,h,font);
        }
        accountPopup.sizeDelta=new Vector2(1120,tall?1360:820);
        ArrangeEntry();
        if(tall) {
            Place("Identity",0,470,970,100,37);
            Place("NameLabel",-236,230,500,62,33);
            SetRect(source.playerName.transform,-146,137,680,106);
            SetRect(source.savePlayerName.transform,357,137,263,106);
            SetRect(source.upload.transform,-410,0,96,48);
            source.upload.transform.localScale=Vector3.one*1.55f;
            Place("UploadLabel",90,0,780,98,34);
            Place("Privacy",0,-149,970,170,32);
            Place("Status",0,-296,970,110,33);
            Place("Comparison",0,-427,970,140,31);
        } else {
            Place("Identity",0,267,940,60,26);
            Place("NameLabel",-250,133,450,35,23);
            SetRect(source.playerName.transform,-130,80,680,64);
            SetRect(source.savePlayerName.transform,370,80,230,64);
            SetRect(source.upload.transform,-426,-8,96,48);
            Place("UploadLabel",80,-8,840,50,25);
            Place("Privacy",0,-82,940,78,22);
            Place("Status",0,-163,940,72,24);
            Place("Comparison",0,-246,940,78,22);
        }
        SetRect(source.signOut.transform,0,tall?-564:-335,tall?292:240,tall?105:62);
        SetRect(source.retryUpload.transform,-325,tall?-564:-335,tall?292:240,tall?105:62);
        SetRect(source.replaceStatistics.transform,325,tall?-564:-335,tall?306:270,tall?105:62);
    }
    public void Fit()
    {
        var area=((RectTransform)Page.transform).rect.size;
        if(area.x<=0 || area.y<=0 || lastSize==area) return;
        lastSize=area;
        tall=area.y>area.x;
        float scale=Mathf.Min(1,area.x/1180f,area.y/(tall ? 1770f : 965f));
        int height=compactSignIn ? (tall?1040:674) : (tall?1620:820);
        popup.sizeDelta=new Vector2(1120,height);
        bool mobile=MobileMainNavigation.UseAdaptiveLayout;
        if (!mobile)
        {
            popup.localScale=accountPopup.localScale=Vector3.one*scale;
            ArrangeAccount();
        }
        else if (!Application.isPlaying) popup.localScale=Vector3.one*scale;
        if (compactSignIn)
        {
            Label(Heading,0,tall?300:164,990,tall?96:66,tall?56:42);
            Label(Detail,0,tall?135:59,960,tall?202:110,tall?46:36);
            Label(Hint,0,tall?-58:-43,960,tall?138:84,tall?42:32);
            Label(Status,0,tall?-222:-143,960,tall?138:86,tall?38:32);
        }
        else if(tall) {
            Label(Heading,0,619,990,114,54);
            Label(Detail,0,433,980,200,39);
            Label(Left,-245,145,472,315,36);
            Label(Right,245,145,472,315,36);
            Label(Hint,0,-108,960,152,35);
            Label(Status,0,-255,960,128,34);
            SetRect(Switch.transform,-383,150,96,48);
            Switch.transform.localScale=Vector3.one*1.85f;
            Label(SwitchLabel,111,150,732,145,42);
        } else {
            Label(Heading,0,258,960,58,40);
            Label(Detail,0,169,932,102,29);
            Label(Left,-234,32,442,166,29);
            Label(Right,234,32,442,166,29);
            Label(Hint,0,-110,958,86,27);
            Label(Status,0,-220,940,96,27);
            SetRect(Switch.transform,-375,50,96,48);
            Label(SwitchLabel,104,50,760,66,31);
        }
        foreach (var b in new[] {Primary,Secondary,Tertiary})
            b.GetComponentInChildren<TMP_Text>(true).fontSizeMax=tall?41:30;
        if (!mobile) Entry.GetComponentInChildren<TMP_Text>(true).fontSizeMax=tall?41:30;
        ArrangeButtons();
        ArrangeField(Field.lineType!=TMP_InputField.LineType.SingleLine);
        if (mobile)
        {
            SettingsPortraitLayout.PrepareCloud(popup,this,tall);
            if (Application.isPlaying) MobilePopupLayout.Apply(popup,preferredWidth:tall?440:compactSignIn?490:620);
        }
    }
}
