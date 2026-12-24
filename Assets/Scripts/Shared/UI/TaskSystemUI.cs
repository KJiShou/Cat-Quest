using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.Serialization;

public partial class TaskSystemUI : MonoBehaviour
{
    int observedRewardLevel = -1;
    DateTime displayedDay;
    public long RenderedVersion { get; private set; } = -1;
    public double LastRefreshMainMilliseconds { get; private set; }
    void RefreshRecords(System.Collections.Generic.IReadOnlyCollection<PlayerRecordKind> changed)
    {
        bool levelChanged=observedRewardLevel!=Service.RewardLevel;
        observedRewardLevel=Service.RewardLevel;
        if(changed==null || displayedDay != Service.LocalNow.Date || levelChanged || changed.Contains(PlayerRecordKind.Tasks)
            || changed.Contains(PlayerRecordKind.Occurrences) || changed.Contains(PlayerRecordKind.History)
            || changed.Contains(PlayerRecordKind.Tags) || changed.Contains(PlayerRecordKind.RewardDays)) Refresh();
    }
    public EditTaskDetailsUI editor;
    public RectTransform listContent;
    public RectTransform detailsRoot;
    public TMP_InputField search;
    public Button filterButton;
    public TMP_Text listHeading;
    public Button[] tabButtons;
    public TMP_Text[] tabLabels;
    public TMP_Text[] tabCounts;
    public GameObject[] tabFocus;
    public TMP_Text fishCoins;
    [FormerlySerializedAs("experience")] public TMP_Text tickets;
    public GameObject taskRowTemplate;
    public GameObject addTaskTemplate;
    public GameObject inlineTaskTemplate;
    public GameObject confirmDialogTemplate;
    public TMP_InputField QuickAddInput => quickInput;
    public bool TutorialOwnsInput { get; set; }
    public bool TutorialBlocked => ContextOpen || editing || (confirmation != null && confirmation.Root.activeInHierarchy) || (filters && filters.gameObject.activeInHierarchy);
    public bool TutorialNoticeVisible => resultNotice && resultNotice.gameObject.activeInHierarchy;
    public RectTransform TutorialTaskTarget(string id)
    {
        var row = listContent.Cast<Transform>().FirstOrDefault(t => t.gameObject.activeInHierarchy && t.name == "Task_" + id);
        if (row) return row as RectTransform;
        var revealed = isActiveAndEnabled && (calendar == null || !calendar.Active) ? rows?.RevealTask(id) : null;
        return revealed ? revealed.transform as RectTransform : null;
    }
    public RectTransform TutorialCompletionTarget(string id)
    {
        var row = TutorialTaskTarget(id);
        var tick = row ? row.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Tick") : null;
        return tick ? tick.parent as RectTransform : row;
    }
    public RectTransform TutorialAddTarget
    {
        get
        {
            // Save and the input are siblings. Both need to be inside the touch spotlight.
            if (quickInput) return (RectTransform)(PhoneListActive ? quickInput.transform.parent : quickInput.transform);
            if (PhoneListActive) return (RectTransform)phoneControls.add.transform;
            return listContent.Cast<Transform>().FirstOrDefault(t => t.gameObject.activeInHierarchy && t.name == "AddTask") as RectTransform;
        }
    }
    internal RectTransform TutorialSearchTarget => (RectTransform)(PhoneListActive ? phoneControls.searchToggle.transform : search.transform);
    internal RectTransform TutorialMoreTarget => (RectTransform)(PhoneListActive ? phoneControls.more.transform : tabButtons[4].transform);
    public Sprite roundedSprite;
    public Sprite tagTintSprite;
    public TMP_FontAsset font;
    public SqlitePlayerService Service { get; private set; }
    public TaskTab CurrentTab { get; private set; }
    private TaskTab lastMainTab = TaskTab.Today;
    public string SelectedKey { get; private set; }
    private TaskUIBuilder ui;
    private TaskListViewport rows;
    private GameObject addRow;
    private string rowGroup;
    private TaskDifficulty? difficultyFilter;
    private readonly HashSet<string> tagFilters = new HashSet<string>();
    private List<TaskView> visible = new List<TaskView>();
    private TaskDetailsPresenter details;
    private TMP_InputField quickInput;
    private Button quickSaveButton;
    private QuestTask quickDraft;
    private bool committingQuick;
    private bool pendingQuickBlur;
    private bool pendingRefresh;
    private bool refocusQuick;
    private TaskConfirmDialog confirmation;
    private TaskResultNotice resultNotice;
    private RewardFlightUI rewardFlight;
    public TaskFilterDialog filterDialogTemplate;
    private TaskFilterDialog filters;
    private float nextClockCheck;
    private bool editing, savingDraft;
    private readonly HashSet<string> pendingCompletions = new HashSet<string>();
    private string savedDraftState;
    private int draftRevision;
    private SqlitePlayerService.EditSnapshot editSnapshot;
    private RectTransform taskListPanel;
    private GameObject taskTabsHeader;
    private float mobileSearchUnits;
    private MobileMainNavigation mobileNavigation;
    private PhoneTaskControls phoneControls;
    public bool PhoneListActive => isActiveAndEnabled && phoneControls && phoneControls.Active;
    private bool compactTaskLayout;
    private bool taskViewReady;
    private const float SinglePaneMaxWidth = 1040f;
    private sealed class BrowseState
    {
        public string search = "", selected;
        public TaskDifficulty? difficulty;
        public string[] tags = Array.Empty<string>();
        public float scrollOffset;
    }
    // Session-only browsing context. The saved default is used only on first entry.
    private readonly Dictionary<TaskTab, BrowseState> browseStates = new Dictionary<TaskTab, BrowseState>();
    private float? pendingScrollOffset;
    private readonly List<RaycastResult> outsideClickHits = new List<RaycastResult>();
    private string outsideClickSelection;
    private int refreshGeneration, historyVersion=-1;
    private string historyCursor, historyNext, historyFilter;
    private readonly Stack<string> historyPrevious = new Stack<string>();

    private async void Start()
    {
        var tabBar=tabButtons[0].transform.parent;
        var tabs=tabBar.GetComponent<TaskTabsLayout>() ?? tabBar.gameObject.AddComponent<TaskTabsLayout>();
        tabs.owner=this;tabs.Apply();
        ui = new TaskUIBuilder(font, roundedSprite);
        TaskUIBuilder.Clear(listContent);
        rows = new TaskListViewport(listContent);
        if (MobileMainNavigation.UseAdaptiveLayout)
        {
            var listScroll = listContent.GetComponentInParent<ScrollRect>(true);
            if (listScroll) taskListPanel = listScroll.transform.parent as RectTransform;
            taskTabsHeader = tabBar.parent.gameObject;
            mobileNavigation = GetComponentInParent<MobileMainNavigation>();
            float units = MobileDesignTokens.Units(listContent);
            var listLayout = listContent.GetComponent<VerticalLayoutGroup>();
            if (listLayout) listLayout.spacing = Mathf.Max(listLayout.spacing, MobileDesignTokens.TouchBuffer * units);

        }
        var manager = GameDataManager.EnsureInstance();
        Service = manager.Service;
        Service.RecordsChanged += RefreshRecords;
        for (int i = 0; i < tabButtons.Length; i++)
        {
            int index = i;
            tabButtons[i].onClick.AddListener(() => SelectTab((TaskTab)index));
            foreach(var child in tabButtons[i].GetComponentsInChildren<Button>(true))
                if(child!=tabButtons[i]) { child.onClick.RemoveAllListeners(); child.onClick.AddListener(()=>SelectTab((TaskTab)index)); }
        }
        search.textComponent.fontSize=16; search.textComponent.enableAutoSizing=false;
        if(search.placeholder is TMP_Text hint) { hint.fontSize=search.textComponent.fontSize; hint.enableAutoSizing=false; }
        search.SetTextWithoutNotify("");
        TaskUIBuilder.BlueCaret(search);
        search.onValueChanged.AddListener(_ => Refresh());
        filterButton.onClick.AddListener(ShowFilters);
        foreach(var child in filterButton.GetComponentsInChildren<Button>(true))
            if(child!=filterButton) { child.onClick.RemoveAllListeners(); child.onClick.AddListener(ShowFilters); }
        editor.transform.Find("Footer/Actions/SaveChangesButton").GetComponent<Button>().onClick.AddListener(SaveDraft);
        editor.transform.Find("Footer/Actions/CancelButton").GetComponent<Button>().onClick.AddListener(RequestCancelDraft);
        editor.transform.Find("Header/Close").GetComponent<Button>().onClick.AddListener(RequestCancelDraft);
        BuildDetails(); BuildModal();
        editor.gameObject.SetActive(false); detailsRoot.gameObject.SetActive(false);
        var ready = await manager.Ready;
        if (!this) return;
        if (!ready.Succeeded) { Notify(manager.LoadNotice, true); return; }
        CurrentTab = Service.Settings.DefaultTaskTab;
        if (calendar) calendar.Initialize(this); else Refresh();
        taskViewReady = true;
        if (!string.IsNullOrEmpty(manager.LoadNotice)) Notify(manager.LoadNotice, true);
        else if (!string.IsNullOrEmpty(Service.LastError)) Notify(Service.LastError, true);
    }
    private void Update()
    {
        if (Service == null || !Service.IsReady || details == null) return;
        if (phoneControls && phoneControls.MenuOpen && UiInput.BackPressed)
        {
            phoneControls.CloseMenu(true);
            return;
        }
#if UNITY_ANDROID && !UNITY_EDITOR
        if (UiInput.BackPressed
            && !TouchScreenKeyboard.visible && TaskDialogKeyboard.LastDismissFrame != Time.frameCount)
        {
            if (filters && filters.gameObject.activeInHierarchy) filters.Dismiss();
            else if (ContextOpen) CloseTaskContext();
            else if (PhoneListActive && !editing && !quickInput && SelectedKey == null
                && !HasTaskModal && !TutorialOwnsInput && !calendar.Active)
            {
                if (phoneControls.CloseSearchIfOpen()) return;
                if (CurrentTab is TaskTab.Tags or TaskTab.History) ReturnToTaskList();
                else BackFromTaskRoot();
                return;
            }
            else if (!(editing && editor.DismissMobileSelection())) ReturnToTaskList();
        }
#endif
        if (EventSystem.current && UiInput.TryGetPrimaryPress(out var position))
        {
            outsideClickHits.Clear();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = position }, outsideClickHits);
            CaptureOutsideClick(outsideClickHits.Count>0 ? outsideClickHits[0].gameObject.transform : null);
        }
        if(quickInput && !ContextOpen && !refocusQuick && UiInput.BackPressed
            && !(PhoneListActive && TutorialOwnsInput)) CancelQuickAdd();
        if (Time.unscaledTime >= nextClockCheck)
        {
            nextClockCheck = Time.unscaledTime + 1;
            details.RefreshScheduleColor(Service);
        }
    }
#if UNITY_ANDROID && !UNITY_EDITOR
    internal void BackFromTaskRoot()
    {
        if (!TutorialOwnsInput && mobileNavigation && mobileNavigation.CanLeaveTasksOnBack)
            mobileNavigation.OpenDashboard();
    }
#endif
    private void OnEnable()
    {
        if(Service!=null) { _ = Service.RefreshDateAsync(); Service.RecordsChanged += RefreshRecords; RestoreBrowseState(CurrentTab); Refresh(); }
    }
    public bool PrepareToLeavePage(Action continueNavigation = null)
    {
        if(!CommitQuickAdd(false, continueNavigation)) return false;
        if(!PrepareToDiscardDraft(continueNavigation)) return false;
        outsideClickSelection=null; RememberBrowseState();
        CancelDraft(); CloseModal(); confirmation?.Dismiss();
        return true;
    }
    // A navigation request must not silently overwrite the editor's isolated draft.
    // Save still owns validation and persistence.
    public bool PrepareToDiscardDraft(Action continueNavigation)
    {
        // Back during an in-flight save must not leave a discard prompt over the saved task.
        if (editing && savingDraft) return false;
        if(!editing || savedDraftState == ReadDraftState()) return true;
        if(confirmation.Root.activeSelf) return false;
        int revision=draftRevision;
        CloseModal(); resultNotice.Dismiss();
        confirmation.Show("Discard changes?", "Your edits have not been saved.\nKeep editing to save them, or discard and continue.", () => {
            if(!editing || revision!=draftRevision) return;
            CancelDraft();
            continueNavigation?.Invoke();
        }, "Discard", "Keep editing");
        return false;
    }
    private string ReadDraftState()
    {
        var draft=editor.ReadDraft(out var completed);
        return JsonUtility.ToJson(draft)+"\n"+string.Join(",",completed.OrderBy(id=>id));
    }
    private void OnApplicationFocus(bool focus)
    {
        if (!focus)
        {
            CloseTaskContext();
            if (phoneControls) phoneControls.CloseMenu(false);
        }
        else nextClockCheck = 0;
    }
    private void OnDestroy() { if (contextMenu) Destroy(contextMenu.gameObject); if (Service != null) Service.RecordsChanged -= RefreshRecords; if(filters) Destroy(filters.gameObject); if(resultNotice) Destroy(resultNotice.gameObject); if(confirmation?.Root) Destroy(confirmation.Root); }

    private void BuildDetails()
    {
        details = new TaskDetailsPresenter(detailsRoot, ui, tagTintSprite);
    }
    private void LateUpdate()
    {
        if (MobileMainNavigation.UseAdaptiveLayout) ApplyCompactTaskLayout();
        if (pendingQuickBlur)
        {
            var selected = EventSystem.current ? EventSystem.current.currentSelectedGameObject : null;
            if (!quickSaveButton || selected != quickSaveButton.gameObject)
            {
                pendingQuickBlur = false;
                if (quickInput && !refocusQuick && selected != quickInput.gameObject)
                    CommitQuickAdd();
            }
        }
        // Let the clicked control handle its event before expanding the list underneath it.
        if (calendar == null || !calendar.Active) rows?.Update();
        if(outsideClickSelection!=null)
        {
            string selection=outsideClickSelection; outsideClickSelection=null;
            if(!editing && SelectedKey==selection) { SelectedKey=null; Refresh(); }
        }
        details?.RefreshLayout();
        if (pendingRefresh) { pendingRefresh=false; Refresh(); }
        if(refocusQuick && quickInput) { refocusQuick=false; quickInput.Select(); quickInput.ActivateInputField(); }
    }
    private void ApplyCompactTaskLayout()
    {
        if (!taskListPanel || !detailsRoot || taskListPanel.parent != detailsRoot.parent) return;
        float units = MobileDesignTokens.Units(search.transform);
        bool scaleChanged = units > 0 && !Mathf.Approximately(units, mobileSearchUnits);
        if (scaleChanged)
        {
            mobileSearchUnits = units;
            float height = MobileDesignTokens.MinTouchTarget * units;
            MobileDesignTokens.MinimumHeight((RectTransform)search.transform, height);
            MobileDesignTokens.MinimumHeight((RectTransform)filterButton.transform, height);
            if (search.textViewport)
                TaskUIBuilder.Stretch(search.textViewport, 24 * units, 6 * units, 2 * units, 2 * units);
            MobileDesignTokens.MinimumFont(search.textComponent, MobileDesignTokens.FontBody * units);
            if (search.placeholder is TMP_Text hint)
            {
                hint.text = "Search";
                MobileDesignTokens.MinimumFont(hint, MobileDesignTokens.FontBody * units);
            }
        }

        var panes = (RectTransform)taskListPanel.parent;
        compactTaskLayout = mobileNavigation
            ? mobileNavigation.IsCompact
            : panes.rect.width > 0 && panes.rect.width <= SinglePaneMaxWidth;
        bool calendarActive = calendar && calendar.Active;
        bool showList = !compactTaskLayout || (!editing && !detailsRoot.gameObject.activeSelf);
        if (taskListPanel.gameObject.activeSelf != showList)
        {
            taskListPanel.gameObject.SetActive(showList);
            // The virtual list skips binding while hidden behind a detail pane.
            // Its scroll offset can be unchanged even when the last task is gone.
            if (showList && !calendarActive) rows?.Update(true);
        }
        bool phone = mobileNavigation && mobileNavigation.IsCompact;
        if (phone && !phoneControls)
        {
            var prefab = Resources.Load<PhoneTaskControls>("UI/PhoneTaskControls");
            phoneControls = Instantiate(prefab,taskListPanel);
            TaskUIBuilder.Stretch((RectTransform)phoneControls.transform);
            phoneControls.Bind(this);
        }
        bool changed = phoneControls && phoneControls.Active != phone;
        if (phoneControls) phoneControls.Present(phone, units, showList && !calendarActive);
        if (phone && quickInput && (changed || scaleChanged)) LayoutPhoneQuickAdd(units);
        bool showTabs = showList && !calendarActive && !(phoneControls && phoneControls.TypingQuickTitle);
        if (taskTabsHeader && taskTabsHeader.activeSelf != showTabs) taskTabsHeader.SetActive(showTabs);
        if ((changed || scaleChanged) && Service != null && Service.IsReady) Refresh();
    }

    internal System.Collections.IEnumerator OpenTodayWhenReady(string key, bool create)
    {
        // Start initializes the editor and calendar only on the first visit.
        while (isActiveAndEnabled && !taskViewReady && (Service == null || Service.IsReady)) yield return null;
        if (!isActiveAndEnabled || !taskViewReady || editing || HasTaskModal) yield break;
        if (calendar && calendar.Active)
        {
            if (calendar.DrawerOpen) calendar.CloseDrawer();
            calendar.SetMode(TaskDisplayMode.List);
        }
        SelectTab(TaskTab.Today);
        SelectedKey = null;
        detailsRoot.gameObject.SetActive(false);
        if (create) OpenDraft(NewQuickDraft(), Array.Empty<string>(), "Add Task");
        else if (!string.IsNullOrEmpty(key)) SelectTask(key);
        else Refresh();
    }

    public void ReturnToTaskList()
    {
        if (!compactTaskLayout || HasTaskModal || TouchScreenKeyboard.visible
            || quickInput || (calendar && calendar.Active)) return;
        if (!PrepareToDiscardDraft(ReturnToTaskList)) return;
        if (editing) CancelDraft();
        if (SelectedKey == null)
        {
            if (CurrentTab is TaskTab.Tags or TaskTab.History) SelectTab(lastMainTab);
            return;
        }
        SelectedKey = null;
        Refresh();
    }

    private void CaptureOutsideClick(Transform target)
    {
        if (phoneControls && phoneControls.MenuOpen && (!target || !target.IsChildOf(phoneControls.backdrop.transform)))
            phoneControls.CloseMenu(false);
        if(ContextOpen || (calendar && calendar.Active) || editing || SelectedKey==null || !detailsRoot.gameObject.activeInHierarchy
            || (filters && filters.gameObject.activeSelf) || confirmation.Root.activeSelf) return;
        // Global navigation and Settings preserve the task the user was viewing.
        if(target && !target.IsChildOf(transform)) return;
        if(target && tabButtons.Length>0 && target.IsChildOf(tabButtons[0].transform.parent)) return;
        if(target && calendar && ((calendar.listMode && target.IsChildOf(calendar.listMode.transform))
            || (calendar.calendarMode && target.IsChildOf(calendar.calendarMode.transform)))) return;
        if(target && target.IsChildOf(detailsRoot)) return;
        if(target && quickSaveButton && target.IsChildOf(quickSaveButton.transform)) return;
        for(var current=target; current && current.IsChildOf(listContent); current=current.parent)
            if(current.name.StartsWith("Task_",StringComparison.Ordinal)) return;
        outsideClickSelection=SelectedKey;
    }
    private void BuildModal()
    {
        var canvas=GetComponentInParent<Canvas>().rootCanvas;
        filters=Instantiate(filterDialogTemplate,canvas.transform);
        filters.gameObject.SetActive(false);
        confirmation=new TaskConfirmDialog(confirmDialogTemplate,canvas.transform,font);
        resultNotice=Instantiate(Resources.Load<TaskResultNotice>("TaskResultNotice"),canvas.transform);
        resultNotice.Dismiss();
    }
    public void Notify(string message,bool error=false)
    {
        if(error) { resultNotice.Dismiss(); confirmation.ShowNotice("Notice",message); }
        else resultNotice.Show(message);
    }
    private void CloseModal() { CloseTaskContext(); if(filters) filters.Dismiss(); }
    private void OnDisable() { refreshGeneration++; pendingQuickBlur=false; outsideClickSelection=null; RememberBrowseState(); StopContextFocus(); if (Service != null) Service.RecordsChanged -= RefreshRecords; CloseModal(); confirmation?.Dismiss(); if(resultNotice)resultNotice.Dismiss(); }
    private void Confirm(string title,string message,Action accepted,string confirmLabel="Confirm")
    {
        CloseModal(); confirmation.Show(title,message,accepted,confirmLabel);
    }
    public void SelectTab(TaskTab tab)
    {
        if(phoneControls) phoneControls.CloseMenu(false);
        if (PhoneListActive && CurrentTab != tab) DismissListNotice();
        if(!Enum.IsDefined(typeof(TaskTab),tab)) return;
        if(!CommitQuickAdd(false,()=>SelectTab(tab))) return;
        if(!PrepareToDiscardDraft(()=>SelectTab(tab))) return;
        outsideClickSelection=null;
        RememberBrowseState(); CancelDraft();
        if (CurrentTab is TaskTab.Today or TaskTab.Daily or TaskTab.Todo) lastMainTab = CurrentTab;
        if(CurrentTab!=tab) { CurrentTab=tab; RestoreBrowseState(tab); }
        Refresh();
    }
    private void RememberBrowseState()
    {
        if(Service==null || rows==null) return;
        browseStates[CurrentTab]=new BrowseState {
            search=search.text, selected=SelectedKey, difficulty=difficultyFilter,
            tags=tagFilters.ToArray(), scrollOffset=pendingScrollOffset ?? rows.ScrollOffset
        };
    }
    private void RestoreBrowseState(TaskTab tab)
    {
        if(!browseStates.TryGetValue(tab,out var state)) state=new BrowseState();
        search.SetTextWithoutNotify(state.search); SelectedKey=state.selected; difficultyFilter=state.difficulty;
        tagFilters.Clear(); tagFilters.UnionWith(state.tags);
        pendingScrollOffset=state.scrollOffset;
    }
    public async void Refresh()
    {
        if(Service==null || !Service.IsReady || ui==null || !isActiveAndEnabled) return;
        observedRewardLevel=Service.RewardLevel;
        int generation=++refreshGeneration;
        CloseTaskContext();
        if(committingQuick) { pendingRefresh=true; return; }
        pendingRefresh=false;
        displayedDay = Service.LocalNow.Date;
        if (calendar && calendar.Active) { calendar.Refresh(); return; }
        RefreshTabSelection();
        // Coalesce repeated clicks in the same frame before creating worker jobs.
        await System.Threading.Tasks.Task.Yield();
        if(!this || !isActiveAndEnabled || generation!=refreshGeneration)return;
        var browse=await Service.QueryBrowseAsync(CurrentTab,search.text,difficultyFilter,tagFilters);
        if(!this || !isActiveAndEnabled || generation!=refreshGeneration)return;
        if(!browse.Succeeded){Notify(browse.Message,true);return;}
        if(browse.Version!=Service.ReadVersion){Refresh();return;}
        var data=browse.Value;
        var renderTimer=System.Diagnostics.Stopwatch.StartNew();
        double headerMilliseconds=0;
        tagFilters.RemoveWhere(id=>!data.tags.Any(t=>t.id==id));
        for(int i=0;i<5;i++)
        {
            int count = data.counts[i];
            tabCounts[i].text=count.ToString(); tabCounts[i].color=Color.white;
            tabCounts[i].transform.parent.gameObject.SetActive(i<3 && !PhoneListActive);
        }
        fishCoins.text=data.fishCoins.ToString(); tickets.text=data.tickets.ToString();
        listHeading.text = PhoneListActive && (int)CurrentTab < 3
            ? data.rows.Count + (data.rows.Count == 1 ? " task" : " tasks")
            : new[]{"Today's Tasks","Daily Tasks","Todo","Tags","History"}[(int)CurrentTab];
        if(CurrentTab == TaskTab.History) {
            string filter=search.text+"\n"+difficultyFilter+"\n"+string.Join(",",tagFilters.OrderBy(x=>x));
            if(historyFilter!=filter) {historyFilter=filter;historyCursor=null;historyPrevious.Clear();pendingScrollOffset=0;}
            if(historyVersion!=Service.ReadVersion) {
                pendingScrollOffset ??= rows.ScrollOffset;
                historyVersion=Service.ReadVersion;
            }
            // A keyset position is stable across commits. Rebind its revision to
            // the requested snapshot while retaining the user's page and scroll.
            if(!string.IsNullOrEmpty(historyCursor)) historyCursor=historyVersion.ToString(System.Globalization.CultureInfo.InvariantCulture)+historyCursor.Substring(historyCursor.IndexOf(':'));
            headerMilliseconds=renderTimer.Elapsed.TotalMilliseconds;
            var result=await Service.QueryHistoryPageAsync(historyCursor,search.text,difficultyFilter,tagFilters.ToArray());
            renderTimer.Restart();
            if(!this || !isActiveAndEnabled || generation!=refreshGeneration) return;
            if(!result.Succeeded) {Notify(result.Message,true);return;}
            visible=result.Value.Rows; historyNext=result.Value.NextCursor;
        } else visible=data.rows;
        rowGroup = "";
        if (!addRow) {
            addRow = Instantiate(addTaskTemplate, listContent); addRow.name = "AddTask";
            var button = addRow.GetComponent<Button>() ?? addRow.AddComponent<Button>();
            var row = (RectTransform)addRow.transform;
            MobileDesignTokens.MinimumHeight(row, MobileDesignTokens.ListRowHeight * MobileDesignTokens.Units(row));
            button.onClick.RemoveAllListeners(); button.onClick.AddListener(BeginAdd);
        }
        bool showAdd = !PhoneListActive && CurrentTab != TaskTab.History && !quickInput;
        addRow.SetActive(showAdd);
        if (quickInput) quickInput.transform.parent.SetAsFirstSibling();
        else if (showAdd) addRow.transform.SetAsFirstSibling();
        rows.Begin(quickInput || showAdd ? 1 : 0, quickInput ? LayoutUtility.GetPreferredHeight((RectTransform)quickInput.transform.parent) : showAdd ? LayoutUtility.GetPreferredHeight((RectTransform)addRow.transform) : 0);
        if (visible.Count == 0 && !quickInput)
        {
            if (PhoneListActive)
            {
                float u = MobileDesignTokens.Units(listContent);
                bool filtered = !string.IsNullOrWhiteSpace(search.text) || difficultyFilter.HasValue || tagFilters.Count > 0;
                bool caughtUp = CurrentTab == TaskTab.Today && Service.DailyGoalProgress(DailyRewardGoal.FirstQuest) > 0;
                rows.Add("empty", "phoneEmpty", PhoneTaskEmptyState.Height * u,
                    () => Instantiate(phoneControls.emptyTemplate, listContent).gameObject,
                    go => go.GetComponent<PhoneTaskEmptyState>().Bind(CurrentTab, filtered, caughtUp, u, () => EmptyAction(filtered)));
            }
            else
            {
                string message = CurrentTab == TaskTab.History ? "No completed tasks yet." : "No tasks here. Add a task or adjust your filters.";
                rows.Add("empty", "empty", 28, () => ui.Text(listContent, message, 20, new Color32(123,145,171,255)).gameObject,
                    go => go.GetComponent<TMP_Text>().text = message);
            }
        }
        if(CurrentTab==TaskTab.Todo) RenderDateGroups();
        else if(CurrentTab==TaskTab.Tags) RenderTagGroups(data.tags);
        else foreach(var row in visible) RenderRow(row);
        if(CurrentTab==TaskTab.History) {
            if(historyPrevious.Count>0) AddHistoryPageButton("previous", "Previous 100", false);
            if(!string.IsNullOrEmpty(historyNext)) AddHistoryPageButton("next", "Next 100", true);
        }
        rows.Update(true);
        var selected=visible.FirstOrDefault(v=>v.Key==SelectedKey);
        if(selected==null) SelectedKey=null;
        if(editing) editor.RefreshCatalog(data.tags); else RenderDetails(selected);
        LayoutRebuilder.MarkLayoutForRebuild(listContent);
        if(pendingScrollOffset.HasValue && listContent.gameObject.activeInHierarchy) {
            float offset=pendingScrollOffset.Value; pendingScrollOffset=null;
            rows.RestoreScrollOffset(offset);
        }
        LastRefreshMainMilliseconds=headerMilliseconds+renderTimer.Elapsed.TotalMilliseconds;
        RenderedVersion=browse.Version;
    }
    void RefreshTabSelection()
    {
        // Navigation feedback is immediate even while its data query is pending.
        for(int i=0;i<5;i++) {
            bool active=i==(int)CurrentTab;
            Color color=active?TaskUIBuilder.Blue:new Color32(121,143,173,255);
            if (PhoneListActive)
            {
                color = active ? Color.white : MobileTheme.Muted;
                tabButtons[i].image.color = active ? MobileTheme.Navy : Color.clear;
            }
            tabLabels[i].color=color;tabFocus[i].SetActive(active && !PhoneListActive);
            tabButtons[i].transform.Find("Icon").GetComponent<Image>().color=color;
            var badge=tabCounts[i].transform.parent.GetComponent<Image>();if(badge)badge.color=color;
            foreach(var button in tabButtons[i].GetComponentsInChildren<Button>(true))button.transition=Selectable.Transition.None;
        }
    }
    private void AddHistoryPageButton(string key,string label,bool next)
    {
        rows.Add("history/"+key,"historyPager",64,()=>Instantiate(addTaskTemplate,listContent),go=> {
            go.SetActive(true);var text=go.GetComponentInChildren<TMP_Text>();if(text)text.text=label;
            var button=go.GetComponent<Button>() ?? go.AddComponent<Button>();button.onClick.RemoveAllListeners();
            button.onClick.AddListener(()=> {
                if(next) {historyPrevious.Push(historyCursor);historyCursor=historyNext;}
                else historyCursor=historyPrevious.Pop();
                pendingScrollOffset=0;SelectedKey=null;Refresh();
            });
        });
    }
    private float TaskRowHeight => Mathf.Max(80, (PhoneListActive ? 76 : MobileDesignTokens.ListRowHeight) * MobileDesignTokens.Units(listContent));

    private void RenderRow(TaskView view)
    {
        string kind = PhoneListActive ? "phoneTask" : "task";
        var template = PhoneListActive ? phoneControls.rowTemplate : taskRowTemplate;
        rows.Add(kind+"/"+rowGroup+"/"+view.Key, kind, TaskRowHeight, ()=>Instantiate(template,listContent), row=>BindTaskRow(row,view));
    }
    private void BindTaskRow(GameObject row, TaskView view)
    {
        row.name="Task_"+view.Key; row.SetActive(true);
        var rect=row.GetComponent<RectTransform>(); TaskUIBuilder.Height(rect,TaskRowHeight); TaskUIBuilder.Flex(rect);
        var bindings=TaskRowBindings.For(row);
        bindings.ApplyMobileSizing();
        var title=bindings.title; title.text=view.task.title;
        title.textWrappingMode=TextWrappingModes.NoWrap; title.overflowMode=TextOverflowModes.Ellipsis;
        TaskUIBuilder.Flex(title.transform.parent);
        var date=bindings.schedule;
        date.text = PhoneListActive && view.IsHistory && DateTime.TryParse(view.history.completedUtc, out var completed)
            ? completed.ToLocalTime().ToString("d MMM yy, HH:mm", System.Globalization.CultureInfo.InvariantCulture)
            : PhoneListActive && view.tagNames.Count > 0 ? ScheduleText(view, true) : ScheduleText(view);
        date.color=Service.IsOverdue(view) ? TaskUIBuilder.Overdue : TaskUIBuilder.ScheduleInk;
        SpaceSchedule(date);
        var difficulty=bindings.difficulty;
        TaskUIBuilder.DifficultyBadge(difficulty,view.task.difficulty,editor.difficultySprites);
        float phoneUnits = PhoneListActive ? MobileDesignTokens.Units(row.transform) : 0;
        if (phoneUnits > 0) bindings.FitPhoneRow(phoneUnits, view.Completed);
        var reward=Service.PreviewReward(view);
        // DashboardTask's authored second numeric label belongs to the EXP icon.
        string prefix = PhoneListActive && (view.IsHistory || (view.Completed && view.occurrence.rewardGranted)) ? "+" : "";
        if (bindings.fish) bindings.fish.text=prefix+reward.fishCoins;
        if (bindings.experience) bindings.experience.text=prefix+reward.experience;
        if (MobileMainNavigation.UseAdaptiveLayout && !PhoneListActive)
        {
            var titleColumn = (RectTransform)title.transform.parent;
            titleColumn.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,TaskRowHeight);
            TaskUIBuilder.Height(title.rectTransform, Mathf.Ceil(title.GetPreferredValues(title.text).y));
            FitRewardWidth(bindings.fish);
            FitRewardWidth(bindings.experience);
        }
        var tags=bindings.tags;
        var secondTag = tags.parent.Find("Tag_1");
        var moreTags = tags.parent.Find("MoreTags");
        bool compactTags = phoneUnits > 0;
        if(secondTag) secondTag.gameObject.SetActive(!compactTags && view.tagNames.Count > 1);
        if(moreTags) moreTags.gameObject.SetActive(!compactTags && view.tagNames.Count > 2);
        for (int i=0;i<Math.Min(compactTags ? 1 : 2,view.tagNames.Count);i++)
        {
            var chip=i==0 ? tags.gameObject : secondTag ? secondTag.gameObject : Instantiate(tags.gameObject,tags.parent);
            chip.SetActive(true);
            if(i>0) { chip.name="Tag_"+i; chip.transform.SetSiblingIndex(tags.GetSiblingIndex()+i); }
            string name = compactTags && view.tagNames.Count > 1 ? $"{view.tagNames.Count} tags" : view.tagNames[i];
            TaskUIBuilder.LayoutTag(chip,name, compactTags ? 12*phoneUnits : 15, compactTags ? 21*phoneUnits : 28);
            var chipSize=chip.GetComponent<LayoutElement>();
            chipSize.minWidth=chipSize.preferredWidth=Mathf.Min(compactTags ? 54*phoneUnits : 140,chipSize.preferredWidth);
            chip.GetComponentInChildren<TMP_Text>().overflowMode=TextOverflowModes.Ellipsis;
            TagColors.Apply(chip,view.tagColors!=null && i<view.tagColors.Count ? view.tagColors[i] : TagColors.DefaultHex,tagTintSprite);
        }
        if(!compactTags && view.tagNames.Count>2)
        {
            var extra=moreTags ? moreTags.gameObject : Instantiate(tags.gameObject,tags.parent); extra.name="MoreTags";
            extra.SetActive(true);
            extra.transform.SetSiblingIndex(tags.GetSiblingIndex()+2);
            TaskUIBuilder.LayoutTag(extra,"+"+(view.tagNames.Count-2),15,28);
            TagColors.Apply(extra,TagColors.DefaultHex,tagTintSprite);
        }
        tags.gameObject.SetActive(view.tagNames.Count>0);
        var tick=bindings.tick; if(tick) tick.gameObject.SetActive(view.Completed);
        var checkbox=tick.parent.GetComponent<Button>() ?? tick.parent.gameObject.AddComponent<Button>();
        checkbox.targetGraphic=tick.parent.GetComponent<Image>(); checkbox.onClick.RemoveAllListeners();
        tick.GetComponent<Image>().raycastTarget=false;
        if(view.Completed)
        {
            string historyId=view.IsHistory ? view.history.id : Service.CompletionId(view.task.id,view.occurrence.day);
            checkbox.interactable=Service.CanUndoCompletion(historyId);
            checkbox.onClick.AddListener(async ()=>
            {
                if(!CommitQuickAdd()) return;
                var saved=await Service.UndoCompletionAsync(historyId);
                if(!this || !isActiveAndEnabled)return;
                if(!saved.Succeeded) Notify(Service.LastError,true);
                else Notify("Task restored. Previously earned rewards are kept.");
            });
        }
        else
        {
            checkbox.interactable=Service.Eligible(view.task);
            checkbox.onClick.AddListener(()=> { if(CommitQuickAdd()) CompleteForDate(view.task.id,null,checkbox.transform as RectTransform); });
        }
        var button=row.GetComponent<Button>() ?? row.AddComponent<Button>(); button.onClick.RemoveAllListeners(); button.onClick.AddListener(()=>SelectTask(view.Key));
        BindTaskContext(row,view); BindTaskContext(checkbox.gameObject,view);
        var background=row.GetComponent<Image>(); if(background) background.color=view.Key==SelectedKey ? new Color32(179,235,255,255) : Color.white;
    }
    static void FitRewardWidth(TMP_Text label)
    {
        if (!label) return;
        var layout = label.GetComponent<LayoutElement>();
        label.textWrappingMode = TextWrappingModes.NoWrap;
        layout.minWidth = layout.preferredWidth = Mathf.Max(37, Mathf.Ceil(label.GetPreferredValues(label.text).x) + 2);
    }
    private string ScheduleText(TaskView view) => ScheduleText(view, false);
    private string ScheduleText(TaskView view, bool shortDate)
    {
        if(view.IsHistory && DateTime.TryParse(view.history.completedUtc,out var completed)) return "Completed " + completed.ToLocalTime().ToString("d MMM yyyy HH:mm",System.Globalization.CultureInfo.InvariantCulture);
        if(!view.task.scheduled) return "No schedule";
        TaskService.TryDate(view.task.date, out var date);
        string prefix = view.Completed ? "Done today | " : "";
        if (view.task.daily)
        {
            var next = TaskRepeat.Next(view.task, Service.LocalNow);
            if (!next.HasValue) return "Repeat ended";
            if (next.Value > Service.LocalNow.Date) prefix = next.Value == date ? "Starts " : "Next ";
            date = next.Value;
        }
        return (shortDate ? "" : prefix) + date.ToString(shortDate ? "d MMM" : "d MMM yyyy", System.Globalization.CultureInfo.InvariantCulture);
    }
    public void SelectTask(string key) {
        if(!CommitQuickAdd(false,()=>SelectTask(key)) || !PrepareToDiscardDraft(()=>SelectTask(key))) return;
        outsideClickSelection=null; CancelDraft();
        if(!visible.Any(view=>view.Key==key)) RevealFilteredTask(key);
        SelectedKey=key; detailsRoot.gameObject.SetActive(true); Refresh();
        if(SelectedKey==key && (calendar==null || !calendar.Active)) rows?.RevealTask(key);
    }
    private void RevealFilteredTask(string key)
    {
        // Dashboard links explicitly request a task. Clear only the current filters
        // that hide that target; ordinary tab navigation never clears filters.
        var data=Service.TaskSnapshot;
        var available=CurrentTab==TaskTab.Todo ? QueryTodo(data) : Service.QuerySnapshot(data,CurrentTab);
        var target=available.FirstOrDefault(view=>view.Key==key);
        if(target==null) return;
        if(difficultyFilter.HasValue && difficultyFilter.Value!=target.task.difficulty) difficultyFilter=null;
        tagFilters.RemoveWhere(id=>!target.task.tagIds.Contains(id));
        var matches=CurrentTab==TaskTab.Todo ? QueryTodo(data,search.text) : Service.QuerySnapshot(data,CurrentTab,search.text);
        if(!matches.Any(view=>view.Key==key)) search.SetTextWithoutNotify("");
    }
    private void RenderDetails(TaskView view)
    {
        detailsRoot.gameObject.SetActive(!editing && view!=null);
        if(view==null) return;
        details.Render(view, ScheduleText, Service, BeginEdit, CompleteSelected,
            ConfirmDeleteTask,
            message=>Notify(message,true));

    }
    internal static void SpaceSchedule(TMP_Text date)
    {
        date.textWrappingMode=TextWrappingModes.NoWrap;
        var size=date.GetComponent<LayoutElement>() ?? date.gameObject.AddComponent<LayoutElement>();
        size.minWidth=size.preferredWidth=Mathf.Ceil(date.GetPreferredValues().x); size.flexibleWidth=0;
        var layout=date.transform.parent.GetComponent<HorizontalLayoutGroup>();
        if(layout) {
            layout.childControlWidth=true; layout.childForceExpandWidth=false; layout.spacing=16;
            var icon=date.transform.parent.Find("ScheduleIcon");
            if(icon) {
                var iconSize=icon.GetComponent<LayoutElement>() ?? icon.gameObject.AddComponent<LayoutElement>();
                iconSize.minWidth=iconSize.preferredWidth=20; iconSize.flexibleWidth=0;
                var image=icon.GetComponent<Image>(); if(image) image.preserveAspect=true;
            }
        }
    }
    public void CompleteSelected(string id) => CompleteForDate(id, null);
    public void CompleteForDate(string id, string expectedDay, RectTransform origin = null)
    {
        if(!origin) {
            var selected=EventSystem.current?EventSystem.current.currentSelectedGameObject:null;
            if(selected && selected.transform.IsChildOf(transform))origin=selected.transform as RectTransform;
            else if(detailsRoot.gameObject.activeInHierarchy && SelectedKey==id)origin=detailsRoot;
            else origin=listContent.Cast<Transform>().FirstOrDefault(t=>t.gameObject.activeInHierarchy && t.name=="Task_"+id) as RectTransform;
        }
        Action complete=async ()=>
        {
            if (expectedDay != null && expectedDay != TaskService.DateKey(Service.LocalNow)) { Notify("The day has changed. Select today to complete this daily task.",true); Refresh(); return; }
            if(!pendingCompletions.Add(id)) return;
            var before=Service.Query(TaskTab.Daily).Concat(Service.Query(TaskTab.Todo)).FirstOrDefault(v=>v.task.id==id);
            if(!rewardFlight)rewardFlight=GetComponentInParent<Canvas>().rootCanvas.GetComponentInChildren<RewardFlightUI>(true);
            rewardFlight?.SetRewardOrigin(origin);
            bool saved;
            OperationResult<TaskCompletion> completion;
            try {completion=await Service.CompleteAsync(id,true); saved=completion.Succeeded;}finally {pendingCompletions.Remove(id);rewardFlight?.SetRewardOrigin(null);}
            if (!this || !isActiveAndEnabled) return;
            if(!saved) Notify(Service.LastError,true);
            else {
                if(before==null || before.Completed) { Notify("Task already completed. No additional rewards."); return; }
                SettingsAudio.Instance?.PlayTaskComplete();
                if(before.occurrence.rewardGranted) Notify("Task completed again. Previous rewards are kept.");
                else if(Service.CloudEnabled) Notify("Task saved. Rewards settle when synced.");
                else {
                    var receipt=completion.Value;
                    Notify(receipt==null || receipt.experience==0 && receipt.fishCoins==0 && receipt.tickets==0
                        ? "Task completed. Daily task reward limit reached."
                        : $"Task completed. +{receipt.experience} EXP, +{receipt.fishCoins} Fish Coins." + (receipt.tickets > 0 ? " +1 Ticket." : ""));
                }
            }
        };
        if(Service.HasIncompleteSubtasks(id)) Confirm("Complete remaining subtasks?","Some subtasks are unfinished. Confirm to complete them all and collect the task rewards.",complete); else complete();
    }
    public void BeginAdd()
    {
        if(quickInput) { quickInput.Select(); quickInput.ActivateInputField(); return; }
        if(!PrepareToDiscardDraft(BeginAdd)) return;
        CancelDraft();
        if ((PhoneListActive || (Application.platform == RuntimePlatform.Android && compactTaskLayout)) && !TutorialOwnsInput)
        {
            OpenDraft(NewQuickDraft(), Array.Empty<string>(), "Add Task");
            return;
        }
        quickDraft=NewQuickDraft();
        var row=Instantiate(inlineTaskTemplate,listContent); row.name="QuickAddTask"; row.SetActive(true);
        TaskUIBuilder.Height(row.GetComponent<RectTransform>(),80); TaskUIBuilder.Flex(row.transform);
        quickInput=row.GetComponentInChildren<TMP_InputField>(true);
        quickSaveButton=row.transform.Find("QuickAddSaveButton")?.GetComponent<Button>();
        quickInput.characterLimit=100; quickInput.lineType=TMP_InputField.LineType.SingleLine;
        TaskUIBuilder.BlueCaret(quickInput);
        quickInput.SetTextWithoutNotify("");
        RefreshQuickSchedule();
        row.transform.Find("Title/SecondRow/Tags").gameObject.SetActive(false);
        if (PhoneListActive) LayoutPhoneQuickAdd(MobileDesignTokens.Units(listContent));
        quickInput.onSubmit.RemoveAllListeners(); quickInput.onDeselect.RemoveAllListeners();
        quickInput.onValueChanged.AddListener(UpdateQuickSaveButton);
        // Some Android keyboards report Done when Back just hides the IME.
        // In the phone guide, keep the draft until the highlighted Save tap.
        bool guide = PhoneListActive && TutorialOwnsInput;
        if (guide) quickInput.restoreOriginalTextOnEscape = false;
        quickInput.onSubmit.AddListener(_ =>
        {
            if (quickInput && (!guide || quickInput.touchScreenKeyboard == null)) SubmitQuickTask();
        });
        if (!PhoneListActive) TaskContextTarget.Bind(quickInput.gameObject, OpenQuickAddContext);
        if (quickSaveButton) quickSaveButton.onClick.AddListener(SubmitQuickTask);
        UpdateQuickSaveButton(quickInput.text);
        quickInput.onDeselect.AddListener(_=> {
            if(refocusQuick || ContextOpen || TutorialOwnsInput) return;
            if(quickInput && quickInput.wasCanceled) CancelQuickAdd();
            else if(!PointerOverAdd())
            {
                // Selection is updated after TMP's deselect event. Give Save its own submit.
                if (EventSystem.current && EventSystem.current.alreadySelecting) pendingQuickBlur = true;
                else CommitQuickAdd();
            }
        });
        Refresh(); quickInput.Select(); quickInput.ActivateInputField();
    }
    private void LayoutPhoneQuickAdd(float unit)
    {
        var row = (RectTransform)quickInput.transform.parent;
        row.Find("Image").gameObject.SetActive(false);
        row.Find("Title").gameObject.SetActive(false);
        TaskUIBuilder.Height(row, 60 * unit);
        MobileTheme.Surface(row.GetComponent<Image>(), 22 * unit, Color.white);
        MobileTheme.Pill(quickInput.GetComponent<Image>(), 48 * unit, MobileTheme.Mist);
        MobileTheme.Pill(quickSaveButton.image, 48 * unit, MobileTheme.Action);
        var layout = row.GetComponent<HorizontalLayoutGroup>();
        layout.childControlHeight = true;
        layout.padding = new RectOffset(6, 6, 6, 6);
        layout.spacing = 6 * unit;
        TaskUIBuilder.Flex(quickInput.transform);
        quickInput.textComponent.fontSize = 16 * unit;
        if (quickInput.placeholder is TMP_Text hint)
        {
            hint.text = "Task name";
            hint.fontSize = 16 * unit;
        }
        var button = (RectTransform)quickSaveButton.transform;
        var size = TaskUIBuilder.Height(button, 48 * unit);
        size.minWidth = size.preferredWidth = 72 * unit;
        size.flexibleWidth = 0;
        quickSaveButton.GetComponentInChildren<TMP_Text>(true).fontSize = 16 * unit;
    }
    private QuestTask NewQuickDraft() => new QuestTask
    {
        title = "",
        difficulty = TaskDifficulty.Normal,
        daily = CurrentTab == TaskTab.Daily,
        scheduled = CurrentTab == TaskTab.Today || CurrentTab == TaskTab.Daily,
        date = TaskService.DateKey(Service.LocalNow),
        tagIds = tagFilters.ToList()
    };
    private void RefreshQuickSchedule()
    {
        var date = quickInput.transform.parent.Find("Title/SecondRow/DateTime").GetComponent<TMP_Text>();
        date.text = ScheduleText(new TaskView { task=quickDraft, occurrence=new TaskOccurrence() });
        SpaceSchedule(date);
    }
    private void SubmitQuickTask()
    {
        pendingQuickBlur = false;
        CommitQuickAdd(true);
    }

    private void UpdateQuickSaveButton(string title)
    {
        if (quickSaveButton)
            quickSaveButton.interactable = !committingQuick && !string.IsNullOrWhiteSpace(title);
    }

    private bool PointerOverAdd()
    {
        var device = UnityEngine.InputSystem.Pointer.current;
        if (!EventSystem.current || device == null) return false;
        var pointer = new PointerEventData(EventSystem.current) { position = device.position.ReadValue() };
        var hits=new List<RaycastResult>(); EventSystem.current.RaycastAll(pointer,hits);
        if(hits.Count==0) return false;
        for(var t=hits[0].gameObject.transform; t && t!=listContent; t=t.parent)
            if(t.name=="AddTask") return true;
        return false;
    }
    public bool CommitQuickAdd(bool continueAdding=false, Action afterSaved=null)
    {
        if (TutorialOwnsInput && !continueAdding || !quickInput) return true;
        if (committingQuick) return false;
        if (string.IsNullOrWhiteSpace(quickInput.text)) { if (continueAdding) refocusQuick=true; else CancelQuickAdd(); return true; }
        _ = CommitQuickAddAsync(continueAdding, afterSaved); return false;
    }
    private async System.Threading.Tasks.Task<bool> CommitQuickAddAsync(bool continueAdding, Action afterSaved)
    {
        // Reviewing guide steps can move keyboard focus or revisit tabs. Only
        // explicit submission saves the draft while the tutorial owns input.
        if(TutorialOwnsInput && !continueAdding) return true;
        if(!quickInput || committingQuick) return true;
        if(string.IsNullOrWhiteSpace(quickInput.text)) {
            if(continueAdding) refocusQuick=true; else CancelQuickAdd(); return true;
        }
        quickDraft.title=quickInput.text.Trim(); committingQuick=true;
        UpdateQuickSaveButton(quickInput.text);
        var input=quickInput; input.interactable=false;
        var result=await Service.UpsertAsync(quickDraft,Array.Empty<string>());
        bool saved=result.Succeeded; string id=result.Value;
        if (!this) return saved;
        committingQuick=false;
        if(input)input.interactable=true;
        if(input && input==quickInput) UpdateQuickSaveButton(input.text);
        if(!isActiveAndEnabled || input!=quickInput) return saved;
        if(!saved) { pendingRefresh=false; refocusQuick=continueAdding; Notify(Service.LastError,true); return false; }
        // Keep the saved row in sight for the next tutorial step on a single-pane screen.
        SelectedKey = PhoneListActive ? null : id;
        if(continueAdding && !PhoneListActive) {
            quickDraft=NewQuickDraft(); quickInput.SetTextWithoutNotify("");
            RefreshQuickSchedule();
            UpdateQuickSaveButton(quickInput.text);
            pendingRefresh=true; refocusQuick=true;
        } else CancelQuickAdd();
        // The phone guide confirms the save beside the row. A second notice
        // would cover that same row on a short landscape screen.
        if (!PhoneListActive || !TutorialOwnsInput) Notify("Task saved.");
        afterSaved?.Invoke(); return true;
    }
    public void CancelQuickAdd()
    {
        if(!quickInput) return;
        CloseTaskContext();
        var row=quickInput.transform.parent.gameObject;
        quickInput.onValueChanged.RemoveListener(UpdateQuickSaveButton);
        quickInput.onSubmit.RemoveAllListeners(); quickInput.onDeselect.RemoveAllListeners();
        if (quickSaveButton) quickSaveButton.onClick.RemoveListener(SubmitQuickTask);
        quickInput=null; quickSaveButton=null; quickDraft=null; pendingQuickBlur=false; refocusQuick=false;
        row.SetActive(false); Destroy(row); pendingRefresh=true;
    }
    private void BeginEdit(TaskView view) => OpenDraft(view.task,view.occurrence.completedSubtaskIds,"Edit Task");
    private void OpenDraft(QuestTask task,IEnumerable<string> done,string title)
    {
        if(!PrepareToDiscardDraft(()=>OpenDraft(task,done,title))) return;
        editing=true; detailsRoot.gameObject.SetActive(false); editor.gameObject.SetActive(true);
        editSnapshot=Service.CaptureEdit(task,done);
        editor.LoadDraft(PlayerDataStore.Copy(task),Service.TagCatalog,done);
        savedDraftState=ReadDraftState(); draftRevision++;
        editor.transform.Find("Header/Heading").GetComponent<TMP_Text>().text=title;
        editor.transform.Find("Footer/Actions/SaveChangesButton").GetComponentInChildren<TMP_Text>().text=string.IsNullOrEmpty(task.id) ? "Add Task" : "Save Changes";
    }
    public async void SaveDraft()
    {
        if(savingDraft || !Service.IsReady) return;
        var draft=editor.ReadDraft(out var done);
        if (calendar && calendar.Active && !calendar.ValidateDraftDate(draft)) return;
        savingDraft=true; int revision=draftRevision;
        OperationResult<string> saved;
        try { saved = await Service.UpsertAsync(draft,done,editSnapshot); } finally { savingDraft=false; }
        if (!this || !isActiveAndEnabled || revision!=draftRevision) return;
        if(!saved.Succeeded) { Notify(saved.Message,true); return; }
        string id=saved.Value;
        // Calendar owns its drawer selection independently of the retained List selection.
        if(!calendar || !calendar.Active) SelectedKey=id;
        CancelDraft();
        if (calendar && calendar.Active) calendar.FollowSaved(draft, id);
        Refresh(); Notify("Task saved.");
    }
    private void RequestCancelDraft()
    {
        if (!MobileMainNavigation.UseAdaptiveLayout || PrepareToDiscardDraft(null)) CancelDraft();
    }

    public void CancelDraft()
    {
        CloseTaskContext(); StopContextFocus();
        savedDraftState=null; editSnapshot=null; draftRevision++;
        editing=false; editor.datePicker.overlay.SetActive(false); editor.timePicker.overlay.SetActive(false);
        editor.gameObject.SetActive(false);
        if (calendar && calendar.Active) calendar.EndEdit();
        else if(Service!=null) RenderDetails(visible.FirstOrDefault(v=>v.Key==SelectedKey));
    }
    private List<TaskView> QueryTodo(PlayerData data, string text = "", TaskDifficulty? difficulty = null, IEnumerable<string> tags = null)
    {
        return Service.QuerySnapshot(data,TaskTab.Todo,text,difficulty,tags)
            .Concat(Service.QuerySnapshot(data,TaskTab.Daily,text,difficulty,tags).Where(view => !view.Completed)).ToList();
    }
    internal void DismissListNotice()
    {
        if (resultNotice && resultNotice.gameObject.activeSelf) resultNotice.Dismiss();
    }

    private void EmptyAction(bool filtered)
    {
        if (!filtered)
        {
            if (CurrentTab == TaskTab.History) SelectTab(TaskTab.Today);
            else BeginAdd();
            return;
        }
        difficultyFilter = null;
        tagFilters.Clear();
        phoneControls.ClearSearch();
        Refresh();
    }

    private void RenderDateGroups()
    {
        foreach(var group in visible.GroupBy(view => TaskDateGroups.Classify(view.task,Service.LocalNow)).OrderBy(group => group.Key))
        {
            RenderTagHeading("date_"+group.Key,TaskDateGroups.Caption(group.Key),group.Count());
            foreach(var task in group) RenderRow(task);
        }
    }
    private void RenderTagGroups(List<QuestTag> tags)
    {
        foreach(var tag in tags) {
            var tasks=visible.Where(view=>view.task.tagIds.Contains(tag.id)).ToList();
            if(tasks.Count==0) continue;
            RenderTagHeading(tag.id,tag.name,tasks.Count,tag.colorHex);
            foreach(var task in tasks) RenderRow(task);
        }
        var untagged=visible.Where(view=>view.task.tagIds.Count==0).ToList();
        if(untagged.Count>0) {
            RenderTagHeading("untagged","No Tags",untagged.Count);
            foreach(var task in untagged) RenderRow(task);
        }
    }
    private void RenderTagHeading(string id,string caption,int count,string colorHex=null)
    {
        rowGroup = id;
        float units = PhoneListActive ? MobileDesignTokens.Units(listContent) : 0;
        float height = units > 0 ? 34 * units : 42;
        rows.Add("heading/"+id, "heading", height, () => {
            var header=ui.Row(listContent,"Group heading",42,10);
            var source=detailsRoot.Find("ScrollRect/Content/Tags/Title/Icon");
            var icon=Instantiate(source.gameObject,header); icon.SetActive(true);
            var size=TaskUIBuilder.Height(icon.GetComponent<RectTransform>(),26);
            size.minWidth=size.preferredWidth=26; size.flexibleWidth=0;
            foreach(var button in icon.GetComponents<Button>()) { button.onClick.RemoveAllListeners(); button.enabled=false; }
            ui.Text(header,"",22,TaskUIBuilder.Ink);
            return header.gameObject;
        }, header => {
            header.name="TagGroup_"+id;
            var icon=header.transform.GetChild(0).GetComponent<Image>();
            icon.color=colorHex!=null ? TagColors.Background(colorHex) : detailsRoot.Find("ScrollRect/Content/Tags/Title/Icon").GetComponent<Image>().color;
            var label = header.GetComponentInChildren<TMP_Text>();
            label.text=caption+" ("+count+")";
            if (units > 0)
            {
                TaskUIBuilder.Height((RectTransform)header.transform, height);
                var size = TaskUIBuilder.Height(icon.rectTransform, 17 * units);
                size.minWidth = size.preferredWidth = 17 * units;
                TaskUIBuilder.Height(label.rectTransform, 24 * units);
                label.fontSize = 15 * units;
                label.textWrappingMode = TextWrappingModes.NoWrap;
                label.overflowMode = TextOverflowModes.Ellipsis;
            }
        });
    }
    private void ShowFilters()
    {
        if(!CommitQuickAdd()) return;
        filters.Show(difficultyFilter,tagFilters,Service.TagCatalog,(difficulty,tags)=> {
            difficultyFilter=difficulty; tagFilters.Clear(); tagFilters.UnionWith(tags); Refresh();
        });
    }
}
