using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Serialized views own display and input only; TaskService owns local commits.
public sealed class SettingsPanelUI : MonoBehaviour
{
    public GameObject settingsPage, tagsPage, tagEditorPage, accountPage, confirmPage;
    public GameObject aiPage;
    public Button aiButton, aiBack;
    public Button importBackup, exportBackup;
    public Toggle notifications, upload;
    public Toggle reduceMotion;
    [SerializeField] Toggle pauseMusicWhenUnfocused;
    [SerializeField] Toggle preloadPetWidget;
    [SerializeField] Button[] petModes;
    bool displayedDesktopMode;
    public Slider sound, music;
    public Button soundMute, musicMute;
    public SettingsSliderCommit soundCommit, musicCommit;
    public TMP_Text settingsStatus, soundValue, musicValue;
    public Button close, accountButton, tagsButton, tagsBack, accountBack, tagCancel;
    public Button addTag, saveTag, confirmDelete, cancelDelete;
    public TMP_InputField tagName, playerName;
    public TMP_Text tagEditorTitle, tagError, emptyTags, confirmMessage, accountIdentity, accountStatus, comparison;
    public GameObject tagPreview;
    public Button[] colorButtons;
    public GameObject[] colorSelected;
    public Sprite tagTintSprite;
    public RectTransform tagList;
    public SettingsTagRow tagRowTemplate;
    public Button googleSignIn, signOut, savePlayerName, retryUpload, replaceStatistics;
    public Button[] backdropButtons;
    public Button[] defaultTaskTabs;
    TaskTab selectedTaskTab;
    public Button[] dashboardRankings;
    public Sprite rankingNormal, rankingSelected;
    public Toggle showDashboardRanking, showDashboardTasks, showDashboardDailyRewards, showDashboardFocus, showDashboardCharacter;
    public Color settingsInk = new Color32(35, 78, 125, 255);
    SqlitePlayerService service;
    AccountController account;
    CloudSettings cloud;
    SettingsAudio audioPlayer;
    GameObject returnFocus;
    string editingTagId, deletingTagId, selectedColor = TagColors.DefaultHex;
    [NonSerialized] bool initialized, subscribed;
    bool refreshing, nameDirty, savingLocalName;
    float lastSoundVolume = 1f, lastMusicVolume = 1f;
    bool closeAiToOpener;
    bool closeAccountToOpener;
    bool closeCloudToOpener;
    LeaderboardKind selectedRanking;
    GameObject lastSelection;
    readonly List<SettingsTagRow> rows = new List<SettingsTagRow>();
    public string CurrentView { get; private set; }
    public bool TutorialOwnsInput { get; set; }

    void Awake() => Initialize();
    void Initialize()
    {
        if (initialized) return;
        initialized = true;
        if (MobileMainNavigation.UseAdaptiveLayout && !GetComponent<SettingsPortraitLayout>())
            gameObject.AddComponent<SettingsPortraitLayout>();
        service = GameDataManager.EnsureInstance().Service;
        account = AccountController.EnsureInstance();
        if (AppPlatform.CloudSupported && !DemoProfile.IsActive) cloud = new CloudSettings(this,account,service);
        audioPlayer = SettingsAudio.EnsureInstance();
        close.onClick.AddListener(Close);
        importBackup.onClick.AddListener(() => TransferBackup(false));
        exportBackup.onClick.AddListener(() => TransferBackup(true));
        accountButton.onClick.AddListener(OpenAccount);
        if (aiButton) aiButton.onClick.AddListener(OpenAI);
        if (aiBack) aiBack.onClick.AddListener(BackToSettings);
        tagsButton.onClick.AddListener(OpenTags);
        tagsBack.onClick.AddListener(BackToSettings);
        accountBack.onClick.AddListener(BackToSettings);
        tagCancel.onClick.AddListener(OpenTags);
        addTag.onClick.AddListener(() => EditTag(null));
        saveTag.onClick.AddListener(SaveTag);
        confirmDelete.onClick.AddListener(DeleteTag);
        cancelDelete.onClick.AddListener(OpenTags);
        notifications.onValueChanged.AddListener(_ => { if (!refreshing) SaveSettings(); });
        if(reduceMotion)reduceMotion.onValueChanged.AddListener(_ => { if(!refreshing)SaveSettings(); });
        if (pauseMusicWhenUnfocused)
            pauseMusicWhenUnfocused.onValueChanged.AddListener(_ => { if (!refreshing) SaveSettings(); });
        petModes[0].transform.parent.gameObject.SetActive(AppPlatform.WindowsDesktop);
        petModes[0].onClick.AddListener(() => SelectPetMode(true));
        petModes[1].onClick.AddListener(() => SelectPetMode(false));
        preloadPetWidget.transform.parent.gameObject.SetActive(false);
        preloadPetWidget.onValueChanged.AddListener(_ => { if (!refreshing) SaveSettings(); });
        sound.onValueChanged.AddListener(_ => PreviewVolumes(soundCommit));
        music.onValueChanged.AddListener(_ => PreviewVolumes(musicCommit));
        soundMute.onClick.AddListener(ToggleSoundMute);
        musicMute.onClick.AddListener(ToggleMusicMute);
        soundCommit.Commit += SaveSettings;
        musicCommit.Commit += SaveSettings;
        foreach (var toggle in new[] { showDashboardRanking, showDashboardTasks, showDashboardDailyRewards, showDashboardFocus, showDashboardCharacter })
            toggle.onValueChanged.AddListener(_ => { if (!refreshing) SaveSettings(); });
        for (int i = 0; i < dashboardRankings.Length; i++)
        {
            var kind = (LeaderboardKind)i;
            dashboardRankings[i].onClick.AddListener(() => {
                if (selectedRanking == kind) return;
                selectedRanking = kind;
                SaveSettings();
                RefreshRankingSelection();
            });
        }
        for (int i = 0; i < defaultTaskTabs.Length; i++)
        {
            var tab = (TaskTab)i;
            defaultTaskTabs[i].onClick.AddListener(() => {
                if (selectedTaskTab == tab) return;
                selectedTaskTab = tab;
                SaveSettings();
                RefreshTaskTabSelection();
            });
        }
        tagName.onValueChanged.AddListener(_ => UpdateTagPreview());
        playerName.onValueChanged.AddListener(_ => {
            if (refreshing) return;
            nameDirty = true;
            if (MobileMainNavigation.UseAdaptiveLayout && !savingLocalName) accountStatus.text = "";
        });
        savePlayerName.onClick.AddListener(() => {
            if (MobileMainNavigation.UseAdaptiveLayout) { SaveLocalName(); return; }
            string draft = playerName.text;
            account.SetPlayerName(draft);
            nameDirty = account.State.playerName != draft.Trim();
            RefreshAccount();
        });
        googleSignIn.onClick.AddListener(account.SignIn);
        signOut.onClick.AddListener(account.SignOut);
        retryUpload.onClick.AddListener(account.Retry);
        replaceStatistics.onClick.AddListener(account.UseThisDeviceStatistics);
        upload.onValueChanged.AddListener(enabled => { if (!refreshing) account.SetUploadEnabled(enabled); });
        for (int i = 0; i < colorButtons.Length; i++)
        {
            string color = TagColors.Palette[i];
            colorButtons[i].onClick.AddListener(() => { selectedColor = color; UpdateTagPreview(); });
        }
        foreach (var backdrop in backdropButtons) backdrop.onClick.AddListener(Back);
        foreach (var input in GetComponentsInChildren<TMP_InputField>(true)) TaskUIBuilder.BlueCaret(input);
    }
    void OnEnable()
    {
        Initialize();
        if (!subscribed) { service.Changed += OnDataChanged; account.Changed += RefreshAccount; subscribed = true; }
    }
    void OnDisable()
    {
        if (!initialized) return;
        cloud?.Dismiss();
        soundCommit.Flush(); musicCommit.Flush();
        if (audioPlayer) audioPlayer.ApplySaved();
        if (subscribed) { service.Changed -= OnDataChanged; account.Changed -= RefreshAccount; subscribed = false; }
    }
    public void Open(GameObject opener)
    {
        Initialize(); returnFocus = opener; closeAiToOpener = false; closeAccountToOpener = false; closeCloudToOpener = false;
        gameObject.SetActive(true); transform.SetAsLastSibling();
        RefreshSettings(); Show(settingsPage, "Settings", AppPlatform.WindowsDesktop ? notifications.gameObject : sound.gameObject);
    }
    public void Close()
    {
        account.CancelSignIn();
        soundCommit.Flush(); musicCommit.Flush();
        gameObject.SetActive(false);
        if (returnFocus && returnFocus.activeInHierarchy && EventSystem.current) EventSystem.current.SetSelectedGameObject(returnFocus);
    }
    void Update()
    {
        cloud?.Tick();
        // Either native view can fail after a mode switch has returned to the UI.
        var host = CompanionHost.Instance;
        if (AppPlatform.WindowsDesktop && settingsPage.activeInHierarchy && host &&
            displayedDesktopMode != host.DesktopMode) {
            DisplayPetMode(host.DesktopMode);
            BindNavigation(settingsPage);
            if (!string.IsNullOrEmpty(host.Error)) {
                settingsStatus.text = host.Error;
                settingsStatus.color = TaskUIBuilder.Overdue;
            }
        }
        if (TryGetComponent<AppUpdatePanel>(out var updates) && updates.OwnsInput) return;
        if(TutorialOwnsInput) return;
        if (UiInput.BackPressed) { Back(); return; }
        // Keep keyboard focus within the visible modal, including after dynamic rows refresh.
        if (UiInput.TabPressed && EventSystem.current)
        {
            var page = ActivePage();
            var controls = Controls(page);
            if (controls.Length == 0) return;
            int current = Array.FindIndex(controls, s => s.gameObject == EventSystem.current.currentSelectedGameObject);
            int direction = UiInput.ShiftHeld ? -1 : 1;
            int index = (current + direction + controls.Length) % controls.Length;
            EventSystem.current.SetSelectedGameObject(controls[index].gameObject);
        }
    }
    void LateUpdate()
    {
        if (!EventSystem.current || !tagsPage.activeSelf) return;
        var selected = EventSystem.current.currentSelectedGameObject;
        if (selected == lastSelection) return;
        lastSelection = selected;
        if (!selected || !selected.transform.IsChildOf(tagList)) return;
        var scroll = tagList.GetComponentInParent<ScrollRect>();
        Canvas.ForceUpdateCanvases();
        var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(scroll.viewport, selected.transform);
        float adjustment = bounds.min.y < scroll.viewport.rect.yMin ? scroll.viewport.rect.yMin - bounds.min.y
            : bounds.max.y > scroll.viewport.rect.yMax ? scroll.viewport.rect.yMax - bounds.max.y : 0;
        if (Mathf.Abs(adjustment) < .1f) return;
        scroll.StopMovement();
        var position = tagList.anchoredPosition;
        position.y = Mathf.Clamp(position.y + adjustment, 0, Mathf.Max(0, tagList.rect.height - scroll.viewport.rect.height));
        tagList.anchoredPosition = position;
    }
    GameObject ActivePage() => CurrentView == "Cloud" ? cloud.Page : CurrentView == "Tags" ? tagsPage : CurrentView == "TagEditor" ? tagEditorPage
        : CurrentView == "Account" ? accountPage : CurrentView == "AI" ? aiPage : CurrentView == "Confirm" ? confirmPage : settingsPage;
    Selectable[] Controls(GameObject page) => page.GetComponentsInChildren<Selectable>()
        .Where(s => s.IsInteractable() && s != cloud?.Backdrop && !backdropButtons.Contains(s as Button)).ToArray();
    void BindNavigation(GameObject page)
    {
        var controls = Controls(page);
        for (int i = 0; i < controls.Length; i++)
        {
            var previous = controls[(i + controls.Length - 1) % controls.Length];
            var next = controls[(i + 1) % controls.Length];
            var navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = previous, selectOnDown = next };
            if (!(controls[i] is Slider) && !(controls[i] is TMP_InputField))
            { navigation.selectOnLeft = previous; navigation.selectOnRight = next; }
            controls[i].navigation = navigation;
        }
    }
    void Show(GameObject page, string view, GameObject focus)
    {
        if(cloud!=null) cloud.Page.SetActive(page==cloud.Page);
        soundCommit.Flush(); musicCommit.Flush();
        foreach (var item in new[] { settingsPage, tagsPage, tagEditorPage, accountPage, confirmPage }) item.SetActive(item == page);
        if (aiPage) aiPage.SetActive(aiPage == page);
        var card = page.transform.Find("Popup") as RectTransform;
        if (view == "Settings" && TryGetComponent<SettingsPortraitLayout>(out var mobile))
            mobile.Prepare(card);
        else if (MobileMainNavigation.UseAdaptiveLayout && view is "Tags" or "TagEditor" or "Confirm" or "Account")
            SettingsPortraitLayout.PrepareSubpage(card, view);
        else if (view != "Cloud") MobilePopupLayout.Apply(card);
        CurrentView = view;
        BindNavigation(page);
        if (EventSystem.current) EventSystem.current.SetSelectedGameObject(focus);
    }
    void Back()
    {
        if(CurrentView=="Cloud"){ cloud.Back();return; }
        if (CurrentView == "Settings") Close();
        else if (CurrentView == "TagEditor" || CurrentView == "Confirm") OpenTags();
        else BackToSettings();
    }
    void BackToSettings()
    {
        if (CurrentView == "AI" && closeAiToOpener) { Close(); return; }
        if (CurrentView == "Account" && closeAccountToOpener) { Close(); return; }
        if (CurrentView == "Account") account.CancelSignIn();
        RefreshSettings(); Show(settingsPage, "Settings", CurrentView == "Account" ? accountButton.gameObject :
            CurrentView == "AI" && aiButton ? aiButton.gameObject : tagsButton.gameObject);
    }
    AppSettings ReadSettings()
    {
        var draft = service.Settings;
        draft.notificationsEnabled = notifications.isOn;
        if(reduceMotion)draft.reduceMotion = reduceMotion.isOn;
        draft.soundVolume = sound.value;
        draft.musicVolume = music.value;
        if (pauseMusicWhenUnfocused) draft.playMusicInBackground = !pauseMusicWhenUnfocused.isOn;
        if (AppPlatform.WindowsDesktop) draft.preloadPetWidget = preloadPetWidget.isOn;
        draft.defaultTaskTab = selectedTaskTab;
        draft.dashboardRanking = selectedRanking.ToString();
        draft.hideDashboardRanking = !showDashboardRanking.isOn;
        draft.hideDashboardTasks = !showDashboardTasks.isOn;
        draft.hideDashboardDailyRewards = !showDashboardDailyRewards.isOn;
        draft.hideDashboardFocus = !showDashboardFocus.isOn;
        draft.hideDashboardCharacter = !showDashboardCharacter.isOn;
        return draft;
    }
    void SelectPetMode(bool desktop)
    {
        var host = CompanionHost.Ensure();
        bool changed = host.SelectDesktopMode(desktop);
        RefreshPetMode();
        BindNavigation(settingsPage);
        settingsStatus.text = changed ? "Settings saved" : host.Error ?? "Could not switch the widget.";
        settingsStatus.color = changed ? settingsInk : TaskUIBuilder.Overdue;
    }

    void RefreshPetMode()
    {
        if (!AppPlatform.WindowsDesktop) return;
        DisplayPetMode(CompanionHost.Ensure().DesktopMode);
    }

    public void DisplayPetMode(bool desktop)
    {
        displayedDesktopMode = desktop;
        preloadPetWidget.transform.parent.gameObject.SetActive(!desktop);
        for (int i = 0; i < petModes.Length; i++) {
            bool selected = (i == 0) == desktop;
            ((Image)petModes[i].targetGraphic).sprite = selected ? rankingSelected : rankingNormal;
            petModes[i].GetComponentInChildren<TMP_Text>(true).color = selected ? Color.white : settingsInk;
        }
    }

    void RefreshTaskTabSelection()
    {
        for (int i = 0; i < defaultTaskTabs.Length; i++)
        {
            bool selected = i == (int)selectedTaskTab;
            if (i == 1 && MobileMainNavigation.UseAdaptiveLayout)
                defaultTaskTabs[i].GetComponentInChildren<TMP_Text>().text = "Daily";
            if (MobileMainNavigation.UseAdaptiveLayout)
                MobileTheme.Pill(defaultTaskTabs[i].image, 56 * MobileDesignTokens.Units(defaultTaskTabs[i].transform),
                    selected ? MobileTheme.Navy : MobileTheme.Mist);
            else ((Image)defaultTaskTabs[i].targetGraphic).sprite = selected ? rankingSelected : rankingNormal;
            defaultTaskTabs[i].GetComponentInChildren<TMP_Text>().color = selected ? Color.white : settingsInk;
        }
    }
    void RefreshRankingSelection()
    {
        for (int i = 0; i < dashboardRankings.Length; i++)
        {
            bool selected = i == (int)selectedRanking;
            ((Image)dashboardRankings[i].targetGraphic).sprite = selected ? rankingSelected : rankingNormal;
            dashboardRankings[i].GetComponentInChildren<TMP_Text>().color = selected ? Color.white : settingsInk;
        }
    }
    void PreviewVolumes(SettingsSliderCommit committer)
    {
        if (refreshing) return;
        RememberVolumes();
        committer.MarkChanged();
        if (audioPlayer) audioPlayer.Preview(ReadSettings());
        RefreshVolumeLabels();
    }
    void RememberVolumes()
    {
        if (sound.value > 0) lastSoundVolume = sound.value;
        if (music.value > 0) lastMusicVolume = music.value;
    }
    void ToggleSoundMute()
    {
        sound.value = sound.value > 0 ? 0 : lastSoundVolume;
        SaveSettings();
    }
    void ToggleMusicMute()
    {
        music.value = music.value > 0 ? 0 : lastMusicVolume;
        SaveSettings();
    }
    void RefreshVolumeLabels()
    {
        soundValue.text = sound.value <= 0 ? "Muted" : Mathf.RoundToInt(sound.value * 100) + "%";
        musicValue.text = music.value <= 0 ? "Muted" : Mathf.RoundToInt(music.value * 100) + "%";
    }
    bool transferPending;
    async void TransferBackup(bool export)
    {
        if(transferPending)return;transferPending=true;
        try
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            throw new InvalidOperationException("Backup transfer is available in the Windows application.");
#else
            if (!export && GameDataManager.Instance.TryGetComponent<FocusRunner>(out var runner) && runner.Controller.Phase == FocusPhase.Resting)
                throw new InvalidOperationException("Finish Rest before importing a backup.");
            if (!export && account.State.busy) throw new InvalidOperationException("Wait for the account operation to finish.");
            string path = SaveFileDialog.Pick(export);
            if (string.IsNullOrEmpty(path) || (!export && !SaveFileDialog.ConfirmImport(path))) return;
            if(!await FlushPendingSettingsAsync())throw new InvalidOperationException("Settings could not be saved. Retry before transferring a backup.");
            var transfer = await service.TransferBackupAsync(path, export);
            if (!transfer.Succeeded) throw new InvalidOperationException(transfer.Message);
            if (!this || !isActiveAndEnabled) return;
            if (!service.IsReady) { settingsStatus.color = TaskUIBuilder.Overdue; settingsStatus.text = transfer.Message ?? service.LastError; return; }
            if (!export) { RefreshSettings(); audioPlayer.ApplySaved(); }
            settingsStatus.color = settingsInk;
            settingsStatus.text = export ? "Backup exported." : "Backup imported. Previous progress backed up.";
#endif
        }
        catch (Exception e) { if(this && isActiveAndEnabled) {settingsStatus.color = TaskUIBuilder.Overdue; settingsStatus.text = e.Message;} }
        finally {transferPending=false;}
    }

    readonly System.Collections.Generic.List<System.Threading.Tasks.Task<bool>> pendingSettings = new System.Collections.Generic.List<System.Threading.Tasks.Task<bool>>();
    void SaveSettings()
    {
        pendingSettings.RemoveAll(task=>task.Status==System.Threading.Tasks.TaskStatus.RanToCompletion && task.Result);
        pendingSettings.Add(SaveSettingsAsync());
    }
    public async System.Threading.Tasks.Task<bool> FlushPendingSettingsAsync()
    {
        if(!initialized)return true;
        soundCommit.Flush();musicCommit.Flush();
        var pending=pendingSettings.ToArray();pendingSettings.Clear();
        bool saved=true;
        foreach(var task in pending) saved &= await task;
        return saved;
    }
    async System.Threading.Tasks.Task<bool> SaveSettingsAsync()
    {
        soundCommit.Clear(); musicCommit.Clear();
        bool saved = (await service.SaveSettingsAsync(ReadSettings())).Succeeded;
        if (!this || !isActiveAndEnabled) return saved;
        settingsStatus.text = saved ? "Settings saved" : service.LastError;
        settingsStatus.color = saved ? settingsInk : TaskUIBuilder.Overdue;
        if (!saved) RefreshSettings(false);
        if (audioPlayer) { audioPlayer.ApplySaved(); if (saved) audioPlayer.PlayPreview(); }
        return saved;
    }
    void RefreshSettings(bool clearStatus = true)
    {
        if (MobileMainNavigation.UseAdaptiveLayout) RefreshAccount();
        var saved = service.Settings;
        selectedTaskTab = saved.DefaultTaskTab;
        RefreshTaskTabSelection();
        selectedRanking = saved.DashboardRanking;
        RefreshRankingSelection();
        refreshing = true;
        showDashboardRanking.SetIsOnWithoutNotify(!saved.hideDashboardRanking);
        showDashboardTasks.SetIsOnWithoutNotify(!saved.hideDashboardTasks);
        showDashboardDailyRewards.SetIsOnWithoutNotify(!saved.hideDashboardDailyRewards);
        showDashboardFocus.SetIsOnWithoutNotify(!saved.hideDashboardFocus);
        showDashboardCharacter.SetIsOnWithoutNotify(!saved.hideDashboardCharacter);
        notifications.SetIsOnWithoutNotify(saved.notificationsEnabled);
        if(reduceMotion)reduceMotion.SetIsOnWithoutNotify(saved.reduceMotion);
        if (pauseMusicWhenUnfocused) pauseMusicWhenUnfocused.SetIsOnWithoutNotify(!saved.playMusicInBackground);
        preloadPetWidget.SetIsOnWithoutNotify(saved.preloadPetWidget);
        RefreshPetMode();
        sound.SetValueWithoutNotify(saved.soundVolume); music.SetValueWithoutNotify(saved.musicVolume);
        RememberVolumes();
        // Native sliders do not notify visual adapters during programmatic initialization.
        sound.onValueChanged.Invoke(sound.value); music.onValueChanged.Invoke(music.value);
        refreshing = false;
        soundCommit.Clear(); musicCommit.Clear(); RefreshVolumeLabels();
        if (!AppPlatform.WindowsDesktop) {
            notifications.interactable = importBackup.interactable = false;
            exportBackup.interactable = false;
        }
        if (clearStatus) settingsStatus.text = AppPlatform.Browser
            ? "This is a session-only experience. Install the Windows application to keep your progress."
            : AppPlatform.WindowsDesktop || MobileMainNavigation.UseAdaptiveLayout ? "" : "Notifications and manual backup files are available on Windows.";
    }
    void OnDataChanged() { if (tagsPage.activeSelf) RefreshTags(); }
    public void OpenTags() { RefreshTags(); Show(tagsPage, "Tags", addTag.gameObject); }
    void RefreshTags()
    {
        var selected = EventSystem.current ? EventSystem.current.currentSelectedGameObject : null;
        var selectedRow = selected ? selected.GetComponentInParent<SettingsTagRow>() : null;
        string selectedId = selectedRow ? selectedRow.name : null;
        bool selectedDelete = selectedRow && selected == selectedRow.delete.gameObject;
        foreach (var row in rows) if (row) { row.gameObject.SetActive(false); Destroy(row.gameObject); }
        rows.Clear();
        var snapshot = service.TaskSnapshot;
        emptyTags.gameObject.SetActive(snapshot.tags.Count == 0);
        foreach (var tag in snapshot.tags)
        {
            var row = Instantiate(tagRowTemplate, tagList); row.gameObject.SetActive(true);
            row.name = "Tag_" + tag.id;
            if (MobileMainNavigation.UseAdaptiveLayout) TaskUIBuilder.LayoutTag(row.chip, tag.name, 37, 72);
            else TaskUIBuilder.LayoutTag(row.chip, tag.name, 22, 42);
            FitChip(row.chip, 380);
            TagColors.Apply(row.chip, tag.colorHex, tagTintSprite);
            int count = snapshot.tasks.Count(t => t.tagIds.Contains(tag.id));
            row.count.text = count + (count == 1 ? " task" : " tasks");
            if (MobileMainNavigation.UseAdaptiveLayout) SettingsPortraitLayout.FitTagRow(row);
            string id = tag.id;
            row.edit.onClick.AddListener(() => EditTag(id));
            row.delete.onClick.AddListener(() => ConfirmTagDelete(id));
            rows.Add(row);
        }
        if (tagsPage.activeInHierarchy)
        {
            BindNavigation(tagsPage);
            if (selectedId != null && EventSystem.current)
            {
                var replacement = rows.FirstOrDefault(r => r.name == selectedId);
                EventSystem.current.SetSelectedGameObject(replacement ? (selectedDelete ? replacement.delete.gameObject : replacement.edit.gameObject) : addTag.gameObject);
            }
        }
    }
    public void EditTag(string id)
    {
        var tag = service.TagCatalog.FirstOrDefault(t => t.id == id);
        editingTagId = tag?.id; selectedColor = TagColors.Normalize(tag?.colorHex);
        tagName.SetTextWithoutNotify(tag?.name ?? "");
        tagEditorTitle.text = tag == null ? "New tag" : "Edit tag";
        tagError.text = ""; UpdateTagPreview();
        Show(tagEditorPage, "TagEditor", tagName.gameObject); tagName.ActivateInputField();
    }
    void UpdateTagPreview()
    {
        string preview = string.IsNullOrWhiteSpace(tagName.text) ? "Tag preview" : tagName.text.Trim();
        if (MobileMainNavigation.UseAdaptiveLayout) TaskUIBuilder.LayoutTag(tagPreview, preview, 38, 68);
        else TaskUIBuilder.LayoutTag(tagPreview, preview, 24, 48);
        FitChip(tagPreview, 700);
        TagColors.Apply(tagPreview, selectedColor, tagTintSprite);
        for (int i = 0; i < colorSelected.Length; i++) colorSelected[i].SetActive(TagColors.Palette[i] == selectedColor);
    }
    bool tagPending;
    async void SaveTag()
    {
        if(tagPending)return;tagPending=true;string id=editingTagId;
        bool saved;try{saved=(await service.SaveTagAsync(id, tagName.text, selectedColor)).Succeeded;}finally{tagPending=false;}
        if(!this || !isActiveAndEnabled || editingTagId!=id || !tagEditorPage.activeInHierarchy)return;
        if (saved) OpenTags();
        else tagError.text = service.LastError;
    }
    static void FitChip(GameObject chip, float maximum)
    {
        var rect = (RectTransform)chip.transform;
        // Editors are prepared while their page is inactive; LayoutUtility ignores
        // inactive LayoutElements and would collapse the first preview to zero.
        rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, Mathf.Min(maximum, chip.GetComponent<LayoutElement>().preferredWidth));
        chip.GetComponentInChildren<TMP_Text>(true).overflowMode = TextOverflowModes.Ellipsis;
    }
    void ConfirmTagDelete(string id)
    {
        var snapshot = service.TaskSnapshot; var tag = snapshot.tags.FirstOrDefault(t => t.id == id);
        if (tag == null) { RefreshTags(); return; }
        deletingTagId = id;
        int count = snapshot.tasks.Count(t => t.tagIds.Contains(id));
        confirmMessage.text = "Delete \"" + tag.name + "\"?\n\nThis removes the tag from " + count + (count == 1 ? " task." : " tasks.") + " Your tasks and completion history will stay.";
        Show(confirmPage, "Confirm", cancelDelete.gameObject);
    }
    async void DeleteTag()
    {
        if(tagPending)return;tagPending=true;string id=deletingTagId;
        bool saved;try{saved=(await service.DeleteTagAsync(id)).Succeeded;}finally{tagPending=false;}
        if(!this || !isActiveAndEnabled || deletingTagId!=id || !confirmPage.activeInHierarchy)return;
        if (saved) { deletingTagId = null; OpenTags(); }
        else confirmMessage.text = service.LastError;
    }
    public void OpenAccount()
    {
        if (MobileMainNavigation.UseAdaptiveLayout)
        {
            accountStatus.text = "";
            playerName.SetTextWithoutNotify(service.PlayerName ?? "");
        }
        nameDirty = false; RefreshAccount(); Show(accountPage, "Account", playerName.gameObject);
    }
    internal void ShowCloud(GameObject page,GameObject focus) => Show(page,"Cloud",focus);
    internal void OpenTaskReview(GameObject opener, string taskId)
    {
        Open(opener);
        closeCloudToOpener = true;
        cloud?.OpenTaskReview(taskId);
    }
    internal void ReturnFromCloud(GameObject entry)
    {
        if (closeCloudToOpener) { Close(); return; }
        if (!MobileMainNavigation.UseAdaptiveLayout) { OpenAccount(); return; }
        RefreshSettings();
        Show(settingsPage, "Settings", entry);
    }
    internal void CloudNavigation(GameObject page,GameObject focus)
    {
        BindNavigation(page);
        if(EventSystem.current) EventSystem.current.SetSelectedGameObject(focus);
    }

    async void SaveLocalName()
    {
        if (savingLocalName) return;
        string value = playerName.text.Trim();
        accountStatus.color = MobileTheme.DangerInk;
        if (!AccountAggregate.ValidName(value))
        {
            accountStatus.text = value.Length == 0
                ? "Enter a name to save."
                : "Remove angle brackets and line breaks.";
            return;
        }

        savingLocalName = true;
        playerName.interactable = savePlayerName.interactable = false;
        accountStatus.color = MobileTheme.Navy;
        accountStatus.text = "Saving...";
        try
        {
            var result = await service.RenamePlayerAsync(value);
            if (!this || !accountPage.activeInHierarchy) return;
            if (result.Succeeded)
            {
                playerName.SetTextWithoutNotify(service.PlayerName);
                accountStatus.text = "Name saved";
            }
            else
            {
                accountStatus.color = MobileTheme.DangerInk;
                accountStatus.text = result.Message;
            }
        }
        catch (Exception error)
        {
            if (!this) return;
            Debug.LogException(error, this);
            accountStatus.color = MobileTheme.DangerInk;
            accountStatus.text = "Couldn't save your name. Please try again.";
        }
        finally
        {
            savingLocalName = false;
            if (this) playerName.interactable = savePlayerName.interactable = true;
        }
    }
    public void OpenAccountFromPage(GameObject opener)
    {
        Open(opener);
        closeAccountToOpener = true;
        OpenAccount();
    }
    public void OpenAI()
    {
        if (!aiPage) return;
        Show(aiPage, "AI", aiBack.gameObject);
    }
    public void OpenAIFromChat(GameObject opener)
    {
        Open(opener);
        closeAiToOpener = true;
        OpenAI();
    }
    public void RefreshAiNavigation()
    {
        if (CurrentView != "AI" || !aiPage || !aiPage.activeInHierarchy) return;
        BindNavigation(aiPage);
        var selected = EventSystem.current ? EventSystem.current.currentSelectedGameObject : null;
        if (!selected || !selected.activeInHierarchy || (selected.GetComponent<Selectable>() is Selectable control && !control.IsInteractable()))
            if (EventSystem.current) EventSystem.current.SetSelectedGameObject(aiBack.gameObject);
    }
    void RefreshAccount()
    {
        if (!account) return;
        if (MobileMainNavigation.UseAdaptiveLayout)
        {
            // Phone settings keep the name editor separate from account access.
            googleSignIn.gameObject.SetActive(false);
            signOut.gameObject.SetActive(cloud != null && account.State.signedIn);
            signOut.interactable = !account.State.busy;
            cloud?.UpdateEntry();
            upload.gameObject.SetActive(false);
            comparison.gameObject.SetActive(false);
            retryUpload.gameObject.SetActive(false);
            replaceStatistics.gameObject.SetActive(false);
            return;
        }
        var state = account.State;
        refreshing = true;
        if (!nameDirty && !playerName.isFocused) playerName.SetTextWithoutNotify(state.playerName ?? "");
        upload.SetIsOnWithoutNotify(state.uploadEnabled);
        refreshing = false;
        accountIdentity.text = state.signedIn ? state.accountLabel : "Play locally. Connect when you are ready.";
        accountStatus.text = state.status;
        comparison.text = state.comparison ?? "";
        comparison.gameObject.SetActive(state.conflict);
        googleSignIn.gameObject.SetActive(!state.signedIn);
        cloud?.UpdateEntry();
        googleSignIn.interactable = state.configured && !state.busy;
        signOut.gameObject.SetActive(state.signedIn); signOut.interactable = true;
        // Turning sharing off is always local, including while signed out or on another account.
        upload.interactable = state.uploadEnabled || (state.signedIn && !state.busy && !state.wrongAccount);
        savePlayerName.interactable = !state.busy;
        retryUpload.gameObject.SetActive(state.signedIn); retryUpload.interactable = !state.busy;
        replaceStatistics.gameObject.SetActive(state.conflict); replaceStatistics.interactable = !state.busy;
        if (accountPage.activeSelf)
        {
            BindNavigation(accountPage);
            var selected = EventSystem.current ? EventSystem.current.currentSelectedGameObject : null;
            if (selected && selected.transform.IsChildOf(accountPage.transform)
                && (!selected.activeInHierarchy || (selected.GetComponent<Selectable>() is Selectable control && !control.IsInteractable())))
                EventSystem.current.SetSelectedGameObject(playerName.gameObject);
        }
    }
}
