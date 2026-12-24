using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Presentation only. All task writes go through TaskSystemUI and its existing services.
public sealed class TaskCalendarUI : MonoBehaviour
{
    public Button listMode, calendarMode, previous, next, today, monthButton, add, filter, clear, noDateButton;
    public Sprite selectedViewSprite, neutralButtonSprite, todayButtonSprite;
    public Image listViewIcon, calendarViewIcon, filterIcon;
    public GameObject filterActiveMark;
    public TMP_Text monthLabel, noDateLabel, filterLabel;
    public TMP_Text noDateCount;
    public TMP_InputField search;
    public Toggle showCompleted;
    public GameObject listHeader, listBody;
    public RectTransform monthPanel, grid, drawer, drawerBody;
    public GridLayoutGroup gridLayout;
    public CanvasGroup monthInteraction;
    public Button backdrop, back, close;
    public TMP_Text drawerTitle, emptyLabel;
    public RectTransform rows, detailRoot;
    public ScrollRect rowScroll;
    public GameObject rowTemplate;
    public Button undo, drawerAdd;
    public TaskCalendarDayUI[] days;
    public TaskDatePicker jumpPicker;
    public TaskDisplayMode Mode { get; private set; }
    public bool Active => Mode == TaskDisplayMode.Calendar;
    public DateTime SelectedDate { get; private set; }
    public DateTime Month { get; private set; }
    public SqlitePlayerService Service => owner.Service;
    public bool DrawerOpen => drawer.gameObject.activeSelf;
    // The date, add button, group heading and two rows need about 285 dp.
    // On a short landscape screen give the open day the header and dock space.
    internal bool NeedsFullHeightDay => Active && DrawerOpen && MobileDesignTokens.IsShortLandscape;
    TaskSystemUI owner;
    TaskDetailsPresenter details;
    TaskCalendarResult result;
    TaskListViewport drawerRows;
    DateTime boundMonth, boundToday;
    long boundVersion = -1;
    int boundCellHeight = -1;
    TaskDifficulty? boundDifficulty;
    string boundSearch;
    bool boundCompleted;
    readonly HashSet<string> boundTags = new HashSet<string>();
    TaskDifficulty? difficulty;
    readonly HashSet<string> tags = new HashSet<string>();
    CalendarTaskItem selected;
    bool noDate, initialized, refreshing, loadingNoDate;
    int cellHeight = -1;
    Vector2 lastSize;
    RectTransform compactMonthViewport, compactMonthContent, compactWeekdays;
    ScrollRect monthScroll;
    float controlsWidth, controlsHeight, controlsUnits, drawerUnits;
    bool clearVisible, startAtFirstRow;
    float savedScroll = 1;
    RectTransform editRect;
    Transform editParent;
    int editIndex;
    Vector2 editMin, editMax, editPivot, editPosition, editSize;
    GameObject returnFocus;
    bool returningFromModal;
    string editDay;
    int queryGeneration;
    bool refreshAgain;
    string pendingFollowId;

    public void Initialize(TaskSystemUI system)
    {
        if (initialized) return;
        initialized = true; owner = system;
        SelectedDate = Service.LocalNow.Date; Month = new DateTime(SelectedDate.Year, SelectedDate.Month, 1);
        if (MobileMainNavigation.UseAdaptiveLayout)
        {
            // The authored grid includes sample dates and counts. Keep them
            // out of the first frame while the local calendar query runs.
            noDateCount.text = "...";
            clear.gameObject.SetActive(false);
            if (filterActiveMark) filterActiveMark.SetActive(false);
            foreach (var cell in days) cell.gameObject.SetActive(false);
        }
        details = new TaskDetailsPresenter(detailRoot, new TaskUIBuilder(owner.font, owner.roundedSprite), owner.tagTintSprite);
        listMode.onClick.AddListener(() => SetMode(TaskDisplayMode.List));
        calendarMode.onClick.AddListener(() => SetMode(TaskDisplayMode.Calendar));
        previous.onClick.AddListener(() => ChangeMonth(-1)); next.onClick.AddListener(() => ChangeMonth(1));
        today.onClick.AddListener(() => SelectDate(Service.LocalNow.Date, false, false));
        jumpPicker.DateSelected += date => SelectDate(date, false, false);
        add.onClick.AddListener(AddTask); drawerAdd.onClick.AddListener(AddTask);
        noDateButton.onClick.AddListener(OpenNoDate);
        filter.onClick.AddListener(() => owner.ShowCalendarFilters(difficulty, tags, (d, t) => { difficulty = d; tags.Clear(); tags.UnionWith(t); Refresh(); }));
        clear.onClick.AddListener(ClearFilters);
        search.onValueChanged.AddListener(_ => Refresh()); showCompleted.onValueChanged.AddListener(_ => Refresh());
        back.onClick.AddListener(Back); close.onClick.AddListener(CloseDrawer);
        backdrop.onClick.AddListener(() => { if (!owner.IsEditing) CloseDrawer(); });
        undo.onClick.AddListener(() => { if (selected?.view.history != null) owner.CalendarUndo(selected.view.history.id); });
        drawer.gameObject.SetActive(false); detailRoot.gameObject.SetActive(false);
        SetMode(TaskDisplayMode.List);
    }
    public void SetMode(TaskDisplayMode mode)
    {
        if (!initialized || owner.IsEditing || owner.HasTaskModal || !owner.CommitQuickAdd(false, () => SetMode(mode))) return;
        if (owner.PhoneListActive && mode != Mode) owner.DismissListNotice();
        ++queryGeneration;
        owner.CancelDraft(); owner.detailsRoot.gameObject.SetActive(false);
        Mode = mode;
        listHeader.SetActive(!Active); listBody.SetActive(!Active); gameObject.SetActive(Active);
        RefreshViewButtons();
        if (Active)
        {
            // Activating the picker runs its Awake and writes its sample date
            // into our shared month label. Bind the real date before awaiting I/O.
            if (result == null && MobileMainNavigation.UseAdaptiveLayout)
            {
                jumpPicker.LoadValue(SelectedDate);
                monthLabel.text = "Loading...";
            }
            Refresh();
            RevealSelectedWeek();
        }
        else owner.Refresh();
    }
    internal void RefreshViewButtons()
    {
        StyleViewButton(listMode, !Active);
        StyleViewButton(calendarMode, Active);
    }
    void StyleViewButton(Button button, bool selectedView)
    {
        if (owner && owner.PhoneListActive)
        {
            MobileTheme.Circle(button.image, selectedView ? MobileTheme.Navy : Color.clear);
            MobileDesignTokens.MinimumHitArea(button.image, 48 * MobileDesignTokens.Units(button.transform), 12);
        }
        else
        {
            button.image.sprite = selectedView ? selectedViewSprite : neutralButtonSprite;
            button.image.type = Image.Type.Sliced;
            button.image.color = selectedView ? Color.white : new Color32(231,239,250,255);
        }
        var icon = button == listMode ? listViewIcon : calendarViewIcon;
        if (icon) icon.color = selectedView ? Color.white : TaskUIBuilder.Ink;
        button.transform.Find("TabFocus").gameObject.SetActive(false);
    }
    public async void Refresh()
    {
        if (!initialized || !Active || !isActiveAndEnabled || Service == null || !Service.IsReady) return;
        if (refreshing) { ++queryGeneration; refreshAgain = true; return; }
        int generation = ++queryGeneration;
        var ownerService = Service;
        refreshAgain = false;
        refreshing = true;
        try
        {
            var catalog = Service.TagCatalog;
            tags.RemoveWhere(id => !catalog.Any(t => t.id == id));
            int leading = ((int)Month.DayOfWeek + 6) % 7;
            var first = Month.AddDays(-Math.Min(leading, (Month - DateTime.MinValue).Days));
            var last = first.AddDays(Math.Min(41, (DateTime.MaxValue.Date - first).Days));
            var localDay = Service.LocalNow.Date;
            bool changed = result == null || boundVersion != Service.ReadVersion || boundToday != localDay ||
                boundMonth != Month || boundDifficulty != difficulty || boundSearch != search.text ||
                boundCompleted != showCompleted.isOn || !boundTags.SetEquals(tags);
            if (changed) {
                var requestedMonth = Month; var requestedDifficulty = difficulty;
                string requestedSearch = search.text; bool requestedCompleted = showCompleted.isOn;
                string[] requestedTags = tags.ToArray();
                var response = await ownerService.QueryCalendarAsync(first, last, requestedSearch, requestedDifficulty, requestedTags, requestedCompleted);
                if (!this || !isActiveAndEnabled || !Active || generation != queryGeneration || Service != ownerService) return;
                if (!response.Succeeded)
                {
                    if (result == null && MobileMainNavigation.UseAdaptiveLayout)
                        monthLabel.text = Month.ToString("MMMM yyyy", CultureInfo.InvariantCulture);
                    owner.Notify(response.Message, true);
                    return;
                }
                if (response.Version != ownerService.ReadVersion) { refreshAgain = true; return; }
                result = response.Value;
                boundVersion = response.Version; boundToday = localDay; boundMonth = requestedMonth;
                boundDifficulty = requestedDifficulty; boundSearch = requestedSearch; boundCompleted = requestedCompleted;
                boundTags.Clear(); boundTags.UnionWith(requestedTags);
            }
            jumpPicker.LoadValue(SelectedDate);
            monthLabel.text = Month.ToString("MMMM yyyy", CultureInfo.InvariantCulture);
            bool isToday = SelectedDate == Service.LocalNow.Date;
            if (controlsUnits > 0)
                MobileTheme.Pill(today.image, 44 * controlsUnits, isToday ? MobileTheme.Action : MobileTheme.Mist);
            else
            {
                today.image.sprite = isToday ? todayButtonSprite : neutralButtonSprite;
                today.image.color = isToday ? Color.white : new Color32(220,239,255,255);
            }
            previous.interactable = Month.Year > 1 || Month.Month > 1;
            next.interactable = Month.Year < 9999 || Month.Month < 12;
            noDateCount.text = result.noDateTotalCount.ToString();
            if (controlsUnits > 0) LayoutNoDateCount(controlsUnits);
            else
            {
                float badgeWidth = Mathf.Max(26, noDateCount.GetPreferredValues(noDateCount.text).x + 12);
                var badge = (RectTransform)noDateCount.transform.parent;
                badge.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, badgeWidth);
                noDateLabel.rectTransform.offsetMax = new Vector2(-badgeWidth - 16, noDateLabel.rectTransform.offsetMax.y);
                noDateButton.GetComponent<LayoutElement>().preferredWidth = Mathf.Max(155, noDateLabel.preferredWidth + badgeWidth + 32);
            }
            filterLabel.text = "Filter" + (difficulty.HasValue || tags.Count > 0 ? " · On" : "");
            if (filterActiveMark) filterActiveMark.SetActive(difficulty.HasValue || tags.Count > 0);
            clear.gameObject.SetActive(HasFilters);
            if (changed || boundCellHeight != cellHeight) {
                boundCellHeight = cellHeight;
                int i = 0;
                foreach (var day in result.days.Values) {
                    days[i].gameObject.SetActive(true); days[i++].Bind(this, day.date, day, Month.Month, cellHeight);
                }
                for (; i < days.Length; i++) days[i].gameObject.SetActive(false);
            } else {
                foreach (var cell in days)
                    if (cell.gameObject.activeSelf) cell.selection.gameObject.SetActive(cell.Date == SelectedDate);
            }
            bool followingSaved = pendingFollowId != null;
            if (followingSaved) { selected = CurrentItems.FirstOrDefault(i => i.view.task.id == pendingFollowId); pendingFollowId = null; }
            if (DrawerOpen && !owner.IsEditing) {
                RenderDrawer();
                if (followingSaved && selected == null) emptyLabel.text = "Task saved, but hidden by the current filters.";
            }
            if (owner.IsEditing) owner.editor.RefreshCatalog(Service.TagCatalog);
        }
        finally {
            refreshing = false;
            if (this && isActiveAndEnabled && Active && refreshAgain) Refresh();
        }
    }
    bool HasFilters => !string.IsNullOrWhiteSpace(search.text) || difficulty.HasValue || tags.Count > 0;
    public void ClearFilters() { difficulty = null; tags.Clear(); search.SetTextWithoutNotify(""); Refresh(); }
    public void ChangeMonth(int offset)
    {
        if (owner.IsEditing || owner.HasTaskModal) return;
        if ((offset < 0 && Month.Year == 1 && Month.Month == 1) || (offset > 0 && Month.Year == 9999 && Month.Month == 12)) return;
        Month = Month.AddMonths(offset); SelectedDate = new DateTime(Month.Year, Month.Month, Math.Min(SelectedDate.Day, DateTime.DaysInMonth(Month.Year, Month.Month)));
        RevealSelectedWeek();
        selected = null; noDate = false; pendingFollowId = null; Refresh();
    }
    public void SelectDate(DateTime date, bool daily = false, bool open = true)
    {
        if (owner.IsEditing || owner.HasTaskModal) return;
        SelectedDate = date.Date; Month = new DateTime(date.Year, date.Month, 1); noDate = false; selected = null; pendingFollowId = null; savedScroll = 1;
        RevealSelectedWeek();
        if (open) OpenDrawer();
        Refresh();
        if (daily) { Canvas.ForceUpdateCanvases(); rowScroll.verticalNormalizedPosition = 0; }
    }
    void OpenDrawer()
    {
        if (owner.PhoneListActive) owner.DismissListNotice();
        if (!DrawerOpen) returnFocus = EventSystem.current ? EventSystem.current.currentSelectedGameObject : null;
        startAtFirstRow = selected == null;
        drawer.gameObject.SetActive(true); Layout();
    }
    public void OpenNoDate() { if (owner.IsEditing) return; noDate = true; selected = null; savedScroll = 1; OpenDrawer(); Refresh(); }
    public void OpenItem(CalendarTaskItem item)
    {
        if (owner.IsEditing || owner.HasTaskModal) return;
        savedScroll = rowScroll.verticalNormalizedPosition;
        if (item.date.HasValue) { SelectedDate = item.date.Value; Month = new DateTime(SelectedDate.Year, SelectedDate.Month, 1); }
        noDate = !item.date.HasValue; selected = item; OpenDrawer(); Refresh();
    }
    List<CalendarTaskItem> CurrentItems => result == null ? new List<CalendarTaskItem>() : noDate ? result.noDate : result.days.TryGetValue(SelectedDate, out var day) ? day.items : new List<CalendarTaskItem>();
    void RenderDrawer()
    {
        var items = CurrentItems;
        if (startAtFirstRow)
        {
            rowScroll.StopMovement();
            savedScroll = 1;
            startAtFirstRow = false;
        }
        else if (selected == null && rowScroll.gameObject.activeInHierarchy) savedScroll = rowScroll.verticalNormalizedPosition;
        if (selected != null) selected = items.FirstOrDefault(i => i.Key == selected.Key);
        drawerTitle.text = noDate ? "No Date" : SelectedDate.ToString("ddd, d MMM yyyy", CultureInfo.InvariantCulture);
        back.gameObject.SetActive(selected != null);
        drawerAdd.gameObject.SetActive(selected == null);
        drawerBody.offsetMin = new Vector2(8, selected == null ? 64 : 8);
        detailRoot.gameObject.SetActive(selected != null); rowScroll.gameObject.SetActive(selected == null);
        undo.gameObject.SetActive(selected?.view.history != null && Service.CanUndoCompletion(selected.view.history.id));
        if (selected != null)
        {
            var item = selected;
            bool preview = item.kind == CalendarTaskKind.Preview;
            string prefix = MobileMainNavigation.UseAdaptiveLayout ? "" : "Scheduled ";
            details.Render(item.view, v => preview ? "Daily preview · " + item.date.Value.ToString("d MMM yyyy", CultureInfo.InvariantCulture)
                : v.IsHistory ? owner.CalendarSchedule(v) : noDate ? "No schedule" : prefix + SelectedDate.ToString("d MMM yyyy", CultureInfo.InvariantCulture),
                Service, _ => owner.CalendarEdit(item), _ => Complete(item), owner.CalendarDelete, message => owner.Notify(message, true), preview);
            return;
        }
        if (drawerRows == null) {
            TaskUIBuilder.Clear(rows);
            drawerRows = new TaskListViewport(rows);
        }
        drawerRows.Begin();
        float u = MobileDesignTokens.Units(rows);
        float headingHeight = u > 0 ? 32*u : 36;
        emptyLabel.gameObject.SetActive(items.Count == 0);
        emptyLabel.text = HasFilters ? "No matching tasks. Clear filters to see all tasks."
            : u <= 0 ? "No tasks scheduled. Select + to add a task."
            : noDate ? "No unscheduled tasks." : "No tasks for this day.";
        bool? lastDaily = null;
        foreach (var item in items)
        {
            if (!noDate && lastDaily != item.view.task.daily) {
                string label = item.view.task.daily ? "Daily" : "Todo";
                drawerRows.Add("heading/"+label, "heading", headingHeight, ()=>Instantiate(emptyLabel,rows).gameObject,
                    go=>{
                        var text = go.GetComponent<TMP_Text>();
                        text.text = label;
                        if (u > 0) text.alignment = TextAlignmentOptions.Left;
                        MobileDesignTokens.MinimumFont(text, 15*u);
                        TaskUIBuilder.Height((RectTransform)go.transform, headingHeight);
                    });
                lastDaily = item.view.task.daily;
            }
            var rowRect=(RectTransform)rowTemplate.transform;
            float height=LayoutUtility.GetPreferredHeight(rowRect);
            if (u > 0) height = 62*u;
            drawerRows.Add("task/"+item.Key, "task", height>0 ? height : rowRect.rect.height,
                ()=>Instantiate(rowTemplate,rows), row=>BindDrawerRow(row,item));
        }
        if (!noDate && SelectedDate < Service.LocalNow.Date && items.Count > 0)
        {
            int missed = result.days.TryGetValue(SelectedDate, out var day) ? day.missed : 0;
            string footer = "Daily: saved records only." + (missed > 0 ? " " + missed + " missed." : "") + (HasFilters ? " Missed totals are hidden while filtering." : "");
            float footerHeight = u > 0 ? 72 * u : 64;
            drawerRows.Add("footer","footer",footerHeight,()=>Instantiate(emptyLabel,rows).gameObject,
                go=>{ go.GetComponent<TMP_Text>().text=footer; TaskUIBuilder.Height((RectTransform)go.transform,footerHeight); });
        }
        if (items.Count == 0 && !noDate && SelectedDate < Service.LocalNow.Date)
        {
            emptyLabel.text += u > 0 ? "\nOnly recorded daily tasks are shown." : " Daily: saved records only.";
            if (result.days.TryGetValue(SelectedDate, out var past) && past.missed > 0)
                emptyLabel.text += " " + past.missed + " missed.";
        }
        drawerRows.Update(true);
        Canvas.ForceUpdateCanvases(); rowScroll.verticalNormalizedPosition = savedScroll;
    }
    void BindDrawerRow(GameObject row, CalendarTaskItem item)
    {
        row.name = "CalendarTask_" + item.view.task.id;
        var bindings=TaskRowBindings.For(row);
        float u = MobileDesignTokens.Units(row.transform);
        if (u > 0)
        {
            TaskUIBuilder.Height((RectTransform)row.transform, 62*u);
            var titleColumn = (RectTransform)bindings.title.transform.parent;
            titleColumn.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 56*u);
            TaskUIBuilder.Height(titleColumn, 56*u);
            TaskUIBuilder.Height(bindings.title.rectTransform, 28*u);
            TaskUIBuilder.Height((RectTransform)bindings.schedule.transform.parent, 24*u);
            bindings.title.textWrappingMode = TextWrappingModes.NoWrap;
            bindings.title.overflowMode = TextOverflowModes.Ellipsis;
            bindings.title.fontSize = 16*u;
            bindings.schedule.fontSize = 13*u;
            var box = (RectTransform)bindings.tick.parent;
            var size = TaskUIBuilder.Height(box, 22*u);
            size.minWidth = size.preferredWidth = 30*u;
            box.sizeDelta = new Vector2(30, 22)*u;
            MobileTheme.Surface(row.GetComponent<Image>(), 17 * u, new Color32(239, 246, 255, 255));
            if (item.view.Completed) MobileTheme.Circle(box.GetComponent<Image>(), MobileTheme.Navy);
            else MobileTheme.CheckRing(box.GetComponent<Image>(), MobileTheme.Muted);
            MobileDesignTokens.MinimumHitArea(box.GetComponent<Image>(), 48*u, 14*u);
        }
        var title=bindings.title; title.text = item.view.task.title;
        var schedule=bindings.schedule;
        schedule.text = item.kind == CalendarTaskKind.Preview ? "Daily · Preview" : item.view.Completed ? "Completed" : item.view.task.daily ? "Daily · Today" : Service.IsOverdue(item.view) ? "Overdue" : "Todo";
        schedule.text += " / " + TaskService.DifficultyName(item.view.task.difficulty);
        TaskSystemUI.SpaceSchedule(schedule);
        if (u > 0)
        {
            var icon = (RectTransform)schedule.transform.parent.Find("ScheduleIcon");
            icon.sizeDelta = Vector2.one * (14 * u);
            var size = icon.GetComponent<LayoutElement>();
            size.minWidth = size.preferredWidth = 14 * u;
        }
        schedule.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, u > 0 ? 22*u : 28);
        schedule.color = Service.IsOverdue(item.view) ? TaskUIBuilder.Overdue : TaskUIBuilder.ScheduleInk;
        var tick=bindings.tick; tick.gameObject.SetActive(item.view.Completed);
        var check = tick.parent.GetComponent<Button>(); check.onClick.RemoveAllListeners();
        check.interactable = item.kind != CalendarTaskKind.Preview && (!item.view.Completed || Service.CanUndoCompletion(item.view.history?.id));
        check.onClick.AddListener(() => { if (item.view.Completed) owner.CalendarUndo(item.view.history.id); else Complete(item); });
        var button = row.GetComponent<Button>(); button.onClick.RemoveAllListeners(); button.onClick.AddListener(() => OpenItem(item));
        owner.BindTaskContext(row, item.view, item); owner.BindTaskContext(check.gameObject, item.view, item);
    }
    public void BindTaskContext(GameObject target, CalendarTaskItem item) => owner.BindTaskContext(target, item.view, item);
    void Complete(CalendarTaskItem item)
    {
        if (item.kind != CalendarTaskKind.Task) return;
        owner.CompleteForDate(item.view.task.id, item.view.task.daily ? TaskService.DateKey(item.date.Value) : null);
    }
    public void AddTask()
    {
        if (owner.IsEditing || owner.HasTaskModal) return;
        OpenDrawer(); StartEdit();
        owner.CalendarDraft(new QuestTask { scheduled = !noDate, date = TaskService.DateKey(SelectedDate), difficulty = TaskDifficulty.Normal }, Array.Empty<string>());
    }
    public void StartEdit()
    {
        editDay = TaskService.DateKey(Service.LocalNow);
        drawerBody.offsetMin = new Vector2(8, 8);
        editRect = (RectTransform)owner.editor.transform; editParent = editRect.parent; editIndex = editRect.GetSiblingIndex();
        editMin = editRect.anchorMin; editMax = editRect.anchorMax; editPivot = editRect.pivot; editPosition = editRect.anchoredPosition; editSize = editRect.sizeDelta;
        editRect.SetParent(drawerBody, false); TaskUIBuilder.Stretch(editRect);
        rowScroll.gameObject.SetActive(false); detailRoot.gameObject.SetActive(false); undo.gameObject.SetActive(false); back.gameObject.SetActive(false);
        drawerAdd.gameObject.SetActive(false);
        if (MobileMainNavigation.UseAdaptiveLayout) monthInteraction.alpha = 0;
        monthInteraction.interactable = false; listMode.interactable = calendarMode.interactable = false;
    }
    public bool ValidateDraftDate(QuestTask draft)
    {
        if (!draft.daily || editDay == TaskService.DateKey(Service.LocalNow)) return true;
        owner.Notify("The day has changed. Cancel and reopen this daily task before saving.", true); return false;
    }
    public void EndEdit()
    {
        if (editParent && editRect)
        {
            editRect.SetParent(editParent, false); editRect.SetSiblingIndex(editIndex);
            editRect.anchorMin = editMin; editRect.anchorMax = editMax; editRect.pivot = editPivot; editRect.anchoredPosition = editPosition; editRect.sizeDelta = editSize;
            editParent = null;
        }
        if (MobileMainNavigation.UseAdaptiveLayout) monthInteraction.alpha = 1;
        monthInteraction.interactable = true; listMode.interactable = calendarMode.interactable = true;
        if (Active && result != null && DrawerOpen) RenderDrawer();
    }
    public void FollowSaved(QuestTask task, string id)
    {
        selected = null;
        if (task.daily) SelectedDate = TaskRepeat.Next(task, Service.LocalNow) ?? Date(task.date);
        else if (task.scheduled) SelectedDate = Date(task.date);
        noDate = !task.daily && !task.scheduled;
        Month = new DateTime(SelectedDate.Year, SelectedDate.Month, 1); pendingFollowId = id; Refresh();
    }
    static DateTime Date(string value) => TaskService.TryDate(value, out var date) ? date : DateTime.Today;
    public void Back() {
        if (owner.IsEditing) { if(owner.PrepareToDiscardDraft(null)) owner.CancelDraft(); }
        else { selected = null; RenderDrawer(); }
    }
    public void CloseDrawer()
    {
        if (owner.HasTaskModal) return;
        if (!owner.PrepareToDiscardDraft(CloseDrawer)) return;
        if (owner.IsEditing) owner.CancelDraft();
        drawer.gameObject.SetActive(false); selected = null; Layout();
        if (EventSystem.current) EventSystem.current.SetSelectedGameObject(returnFocus && returnFocus.activeInHierarchy ? returnFocus : today.gameObject);
    }
    void LateUpdate()
    {
        if (!initialized || !Active) return;
        Layout(); details.RefreshLayout();
        if (DrawerOpen && rowScroll.gameObject.activeInHierarchy) drawerRows?.Update();
        if (DrawerOpen && noDate && selected == null && !refreshing && !loadingNoDate && result?.noDateNextCursor != null && rowScroll.verticalNormalizedPosition < .15f) LoadMoreNoDate();
    }
    async void LoadMoreNoDate()
    {
        if (loadingNoDate || result == null || Service == null) return;
        loadingNoDate = true;
        int generation = queryGeneration; var ownerService = Service; var target = result;
        try {
            var response = await ownerService.QueryNoDatePageAsync(target.noDateNextCursor, boundSearch, boundDifficulty, boundTags, boundCompleted, appendVisible:true);
            if (!this || !isActiveAndEnabled || !Active || !DrawerOpen || !noDate || generation != queryGeneration || result != target || Service != ownerService) return;
            if (!response.Succeeded) { target.noDateNextCursor = null; owner.Notify(response.Message, true); return; }
            if (response.Version != boundVersion) { Refresh(); return; }
            Vector2 position = rowScroll.content.anchoredPosition;
            target.noDate.AddRange(response.Value.Rows); target.noDateNextCursor = response.Value.NextCursor;
            RenderDrawer();
            rowScroll.content.anchoredPosition = position; drawerRows?.Update(true);
        }
        finally { loadingNoDate = false; }
    }
    void Layout()
    {
        var bounds = ((RectTransform)transform).rect;
        float scale = GetComponentInParent<Canvas>().rootCanvas.scaleFactor;
        float units = MobileDesignTokens.Units(grid);
        bool overlay = units > 0 || bounds.width < 1200 || bounds.width * scale < 1200;
        bool mobileBottomSheet = units > 0 && (bounds.width < bounds.height || owner.IsEditing);
        float width = units > 0 ? Mathf.Min(342 * units, bounds.width - 16 * units)
            : overlay ? Mathf.Min(480 / scale, bounds.width - 32) : Mathf.Max(400, 400 / scale);
        if (mobileBottomSheet)
        {
            drawer.anchorMin = Vector2.zero; drawer.anchorMax = new Vector2(1, owner.IsEditing ? 1 : .88f);
            drawer.offsetMin = new Vector2(12 * units, 0); drawer.offsetMax = new Vector2(-12 * units, 0);
        }
        else
        {
            drawer.anchorMin = new Vector2(1, 0); drawer.anchorMax = Vector2.one;
            drawer.offsetMin = new Vector2(-width, 0); drawer.offsetMax = Vector2.zero;
        }
        monthPanel.offsetMax = new Vector2(DrawerOpen && !overlay ? -width - 16 : 0, 0);
        backdrop.gameObject.SetActive(DrawerOpen && overlay && !(units > 0 && owner.IsEditing));
        if (units > 0)
        {
            EnsureCompactMonth();
            LayoutMonthControls(units);
            if (DrawerOpen) LayoutDayControls(units);
        }
        var size = compactMonthViewport ? compactMonthViewport.rect.size : grid.rect.size;
        if ((size - lastSize).sqrMagnitude < .1f) return;
        lastSize = size;
        float columnGap = units > 0 ? 2 * units : gridLayout.spacing.x;
        float cellWidth = (size.x - 6 * columnGap) / 7;
        float rowHeight = (size.y - 10) / 6;
        if (compactMonthContent)
        {
            rowHeight = Mathf.Max(48 * units, (size.y - 5 * columnGap) / 6);
            gridLayout.spacing = new Vector2(columnGap, columnGap);
            compactMonthContent.sizeDelta = new Vector2(size.x, 6 * rowHeight + 5 * columnGap);
        }
        gridLayout.cellSize = new Vector2(Mathf.Max(1, cellWidth), Mathf.Max(1, rowHeight));
        RevealSelectedWeek();
        int newHeight = Mathf.FloorToInt(gridLayout.cellSize.y);
        if (newHeight != cellHeight) { cellHeight = newHeight; Refresh(); }
    }
    private void RevealSelectedWeek()
    {
        if (!monthScroll) return;
        // Only reposition on date/month changes or a resize. Ordinary refreshes
        // (e.g. updating the query) must not fight the user's scrolling.
        int leading = ((int)Month.DayOfWeek + 6) % 7;
        int row = (leading + SelectedDate.Day - 1) / 7;
        float height = gridLayout.cellSize.y;
        float center = row * (height + gridLayout.spacing.y) + height * .5f;
        float viewport = compactMonthViewport.rect.height;
        float travel = Mathf.Max(0, compactMonthContent.rect.height - viewport);
        monthScroll.StopMovement();
        compactMonthContent.anchoredPosition = Vector2.up * Mathf.Clamp(center - viewport * .5f, 0, travel);
    }

    private void LayoutDayControls(float u)
    {
        // The editor brings its own heading, close button and rounded surface.
        // Restore the day controls on return without rebuilding the selected day.
        bool showDay = !owner.IsEditing;
        if (drawerTitle.gameObject.activeSelf != showDay)
        {
            drawerTitle.gameObject.SetActive(showDay);
            close.gameObject.SetActive(showDay);
            drawer.Find("background").gameObject.SetActive(showDay);
        }
        drawerBody.offsetMin = showDay ? new Vector2(6, drawerAdd.gameObject.activeSelf ? 64 : 6) * u : Vector2.zero;
        drawerBody.offsetMax = showDay ? new Vector2(-6, -52) * u : Vector2.zero;
        if (!showDay) return;
        detailRoot.offsetMin = Vector2.up * (undo.gameObject.activeSelf ? 56 * u : 0);
        var header = drawerTitle.rectTransform;
        header.offsetMin = new Vector2(back.gameObject.activeSelf ? 50 : 10, -52) * u;
        if (Mathf.Approximately(drawerUnits, u)) return;
        drawerUnits = u;
        MobileTheme.Surface(drawer.Find("background").GetComponent<Image>(), 24 * u, Color.white);
        if (detailRoot.Find("background") is RectTransform nestedFrame)
            nestedFrame.gameObject.SetActive(false);
        MobileTheme.Pill(drawerAdd.image, 48 * u, MobileTheme.Action);
        var restore = (RectTransform)undo.transform;
        restore.offsetMin = new Vector2(5, 4) * u;
        restore.offsetMax = new Vector2(-5, 52) * u;
        MobileTheme.Pill(undo.image, 48 * u, MobileTheme.Sky);
        MobilePopupLayout.FitText(undo.GetComponentInChildren<TMP_Text>(true), 16 * u, 14 * u);
        foreach (var button in new[] { back, close })
        {
            MobileTheme.Circle(button.image, MobileTheme.Mist);
            var r = (RectTransform)button.transform;
            r.anchorMin = r.anchorMax = button == close ? Vector2.one : Vector2.up;
            r.pivot = Vector2.one * .5f;
            r.sizeDelta = Vector2.one * (44*u);
            r.anchoredPosition = new Vector2(button == close ? -26 : 26, -26)*u;
            MobileDesignTokens.MinimumFont(button.GetComponentInChildren<TMP_Text>(true), 20*u);
        }
        header.anchorMin = Vector2.up;
        header.anchorMax = Vector2.one;
        header.offsetMax = new Vector2(-50,0)*u;
        drawerTitle.enableAutoSizing = true;
        drawerTitle.fontSizeMin = 13 * u;
        drawerTitle.fontSizeMax = 17 * u;
        drawerTitle.alignment = TextAlignmentOptions.Center;
        MobileTheme.Surface(backdrop.image, 22 * u, backdrop.image.color);
        var action = (RectTransform)drawerAdd.transform;
        action.anchorMin = Vector2.zero;
        action.anchorMax = Vector2.right;
        action.offsetMin = new Vector2(10,10)*u;
        action.offsetMax = new Vector2(-10,58)*u;
        MobileDesignTokens.MinimumFont(drawerAdd.GetComponentInChildren<TMP_Text>(true), 16*u);
        TaskUIBuilder.Stretch(emptyLabel.rectTransform, 12 * u, 12 * u, 4 * u, 4 * u);
        emptyLabel.alignment = TextAlignmentOptions.Center;
        emptyLabel.textWrappingMode = TextWrappingModes.Normal;
        MobilePopupLayout.FitText(emptyLabel, 16 * u, 13 * u);
    }

    private void LayoutNoDateCount(float u)
    {
        var count = (RectTransform)noDateCount.rectTransform.parent;
        count.sizeDelta = new Vector2(Mathf.Max(22, noDateCount.preferredWidth / u + 6), 19) * u;
        count.anchoredPosition = Vector2.left * (4 * u);
        noDateLabel.rectTransform.offsetMax = new Vector2(-count.sizeDelta.x - 6 * u, 0);
    }

    // Keep all seven days on screen. On narrow phones the secondary filters
    // take their own line instead of squeezing the search field and month.
    private void LayoutMonthControls(float u)
    {
        if (!compactMonthViewport || monthPanel.rect.width <= 0) return;
        if (Mathf.Approximately(controlsUnits, u) && Mathf.Approximately(controlsWidth, monthPanel.rect.width)
            && Mathf.Approximately(controlsHeight, monthPanel.rect.height) && clearVisible == clear.gameObject.activeSelf) return;
        controlsUnits = u;
        controlsWidth = monthPanel.rect.width;
        controlsHeight = monthPanel.rect.height;
        clearVisible = clear.gameObject.activeSelf;
        MobileTheme.Surface(monthPanel.Find("background").GetComponent<Image>(), 22 * u, Color.white);
        MobileTheme.Circle(previous.image, MobileTheme.Mist);
        MobileTheme.Circle(next.image, MobileTheme.Mist);
        MobileTheme.Circle(filter.image, MobileTheme.Sky);
        MobileTheme.Circle(clear.image, MobileTheme.Mist);
        MobileTheme.Circle(add.image, MobileTheme.Action, true);
        MobileTheme.Pill(monthButton.image, 44 * u, Color.white);
        MobileTheme.Pill(today.image, 44 * u, SelectedDate == Service.LocalNow.Date ? MobileTheme.Action : MobileTheme.Mist);
        MobileTheme.Pill(noDateButton.image, 44 * u, MobileTheme.Mist);
        MobileTheme.Pill(search.GetComponent<Image>(), 44 * u, MobileTheme.Mist);
        MobileTheme.Pill(search.transform.Find("InnerFrame").GetComponent<Image>(), 42 * u, new Color32(242, 248, 255, 255));
        MobileTheme.CalendarCheck(showCompleted);
        var magnifier = (RectTransform)search.transform.Find("Icon_Pencil");
        magnifier.sizeDelta = Vector2.one * (17 * u);
        magnifier.anchoredPosition = Vector2.right * (17 * u);
        // On short, wide screens put the tools beside the month. Keep the
        // day names visible while a finger scrolls through the weeks.
        bool side = controlsWidth / u >= 588 && controlsHeight / u >= 202 && controlsHeight / u < 360;
        float width = side ? 250 : controlsWidth / u - 12;
        bool narrow = !side && width < 430;
        // On short landscape keyboards even two control rows may not fit.
        // Keep the query, filters and clear action together until dismissal.
        bool filtersOnly = !narrow && controlsHeight < 154 * u && MobileKeyboard.Height > 0;
        previous.transform.parent.gameObject.SetActive(!filtersOnly);
        compactWeekdays.gameObject.SetActive(!filtersOnly);
        compactMonthViewport.gameObject.SetActive(!filtersOnly);
        float total = filtersOnly ? 44 : side ? 188 : narrow ? 146 : 98;
        float top = side || filtersOnly ? (controlsHeight / u - total) * .5f : 4;
        var controls = (RectTransform)previous.transform.parent.parent;
        MobilePopupLayout.Place(controls, (side ? 10 : 6) * u, top * u, width * u, total * u);
        foreach (var line in new[] { previous.transform.parent, filter.transform.parent })
        {
            line.GetComponent<HorizontalLayoutGroup>().enabled = false;
            TaskUIBuilder.Stretch((RectTransform)line);
        }
        float end = width - (side ? 0 : narrow ? 48 : 116);
        Place(previous, 0, 0, 44);
        Place(monthButton, 48, 0, end - 100);
        Place(next, end - 48, 0, 44);
        Place(add, width - 44, side ? 3 : 0, 44);
        Place(today, side || narrow ? 0 : width - 116, side || narrow ? 2 : 0, side ? 120 : narrow ? 72 : 64);
        float split = side || narrow ? width : width - 224;
        int filterRow = filtersOnly ? 0 : 1;
        Place(search, 0, filterRow, split - (clearVisible ? 96 : 48));
        Place(filter, split - (clearVisible ? 92 : 44), filterRow, 44);
        Place(clear, split - 44, filterRow, 44);
        float completedWidth = narrow ? width - 186 : 112;
        Place(showCompleted, side ? 137 : narrow ? 80 : split + 6, side || narrow ? 2 : filterRow, completedWidth);
        Place(noDateButton, side ? 0 : width - 100, side ? 3 : narrow ? 2 : filterRow, side ? width - 52 : 100);
        var completedLabel = showCompleted.GetComponentInChildren<TMP_Text>(true);
        completedLabel.text = "Done";
        completedLabel.raycastTarget = false;
        completedLabel.fontSize = 14 * u;
        completedLabel.textWrappingMode = TextWrappingModes.NoWrap;
        TaskUIBuilder.Flex(completedLabel.transform);
        TaskUIBuilder.Height(completedLabel.rectTransform, 44 * u);
        var check = showCompleted.transform.Find("Box").GetComponent<LayoutElement>();
        const float boxSize = 20;
        check.minHeight = check.preferredHeight = check.minWidth = check.preferredWidth = boxSize * u;
        // The box sits at the left edge. Let one hit area cover its full
        // 44 dp row, including the gap and label, up to the next control.
        const float inset = (boxSize - 44) / 2;
        showCompleted.image.raycastPadding = new Vector4(0, inset, boxSize - completedWidth, inset) * u;
        MobilePopupLayout.FitText(monthLabel, 16 * u, 12 * u);
        today.GetComponentInChildren<TMP_Text>().fontSize = 14 * u;
        noDateLabel.fontSize = 14 * u;
        noDateCount.fontSize = 12 * u;
        LayoutNoDateCount(u);
        foreach (var button in new[] { previous, next, filter, add, clear })
        {
            // Restoring selection after closing a day must not leave a desktop
            // hover hint floating over the next sheet.
            if (button.TryGetComponent<ControlHint>(out var hoverHint)) hoverHint.enabled = false;
            var icon = (RectTransform)button.transform.Find("ActionIcon");
            icon.sizeDelta = Vector2.one * (20 * u);
            MobileDesignTokens.MinimumHitArea(button.targetGraphic, 48*u, 2*u);
        }
        search.textComponent.fontSize = 15 * u;
        var hint = (TMP_Text)search.placeholder;
        hint.fontSize = 15 * u;
        hint.text = "Search";
        TaskUIBuilder.Stretch(search.textViewport, 33*u, 10*u, 2*u, 2*u);
        float left = side ? width + 20 : 5;
        float head = side ? 6 : total;
        MobilePopupLayout.Place(compactWeekdays, left * u, head * u, controlsWidth - (left + 5) * u, 26 * u);
        TaskUIBuilder.Stretch(compactMonthViewport, left * u, 5 * u, (head + 26) * u, 6 * u);
        foreach (var heading in compactWeekdays.GetComponentsInChildren<TMP_Text>())
            MobileDesignTokens.MinimumFont(heading, 14 * u);

        void Place(Component control, float x, int row, float w)
        {
            var rect = (RectTransform)control.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
            rect.anchoredPosition = new Vector2(x, -row * 48) * u;
            rect.sizeDelta = new Vector2(w, 44) * u;
        }
    }

    private void EnsureCompactMonth()
    {
        if (compactMonthViewport) return;
        compactWeekdays = monthPanel.Find("Weekdays") as RectTransform;
        if (!compactWeekdays) return;
        compactMonthViewport = TaskUIBuilder.Rect(monthPanel, "Scrollable month");
        compactMonthViewport.gameObject.AddComponent<RectMask2D>();
        compactMonthViewport.gameObject.AddComponent<Image>().color = Color.clear;
        compactMonthContent = TaskUIBuilder.Rect(compactMonthViewport, "Month cells");
        compactMonthContent.anchorMin = compactMonthContent.anchorMax = compactMonthContent.pivot = Vector2.up;
        compactMonthContent.anchoredPosition = Vector2.zero;
        grid.SetParent(compactMonthContent, false);
        TaskUIBuilder.Stretch(grid);
        monthScroll = compactMonthViewport.gameObject.AddComponent<ScrollRect>();
        monthScroll.horizontal = false;
        monthScroll.viewport = compactMonthViewport;
        monthScroll.content = compactMonthContent;
        monthScroll.movementType = ScrollRect.MovementType.Clamped;
    }

    void Update()
    {
        if (!initialized || !Active) return;
        var pickerOverlay = jumpPicker.overlay.activeSelf ? jumpPicker.overlay : owner.IsEditing && owner.editor.datePicker.overlay.activeSelf ? owner.editor.datePicker.overlay : null;
        if (pickerOverlay) {
            if (UiInput.BackPressed) pickerOverlay.SetActive(false);
            returningFromModal = true; return;
        }
        bool dropdown = owner.IsEditing && (owner.editor.tagSelection.transform.Find("Dropdown List") || owner.editor.difficulty.transform.Find("Dropdown List"));
        bool modal = owner.HasTaskModal || dropdown;
        if (modal) { returningFromModal = true; return; }
        if (returningFromModal) { returningFromModal = false; return; }
        if (UiInput.BackPressed)
        {
            if (owner.IsEditing || selected != null) Back();
            else if (DrawerOpen) CloseDrawer();
#if UNITY_ANDROID && !UNITY_EDITOR
            else owner.BackFromTaskRoot();
#endif
            return;
        }
        if (owner.IsEditing) return;
        if (UiInput.TabPressed && EventSystem.current)
        {
            var options = GetComponentsInChildren<Selectable>().Where(s => s.IsInteractable()
                && (DrawerOpen ? s.transform.IsChildOf(drawer) : !s.transform.IsChildOf(drawer))
                && (!s.GetComponentInParent<TaskCalendarDayUI>() || s == days.FirstOrDefault(d => d.Date == SelectedDate)?.dateButton)).ToList();
            if (!DrawerOpen) { options.Insert(0, calendarMode); options.Insert(0, listMode); }
            if (options.Count > 0) {
                int index = options.FindIndex(s => s.gameObject == EventSystem.current.currentSelectedGameObject);
                int direction = UiInput.ShiftHeld ? -1 : 1;
                EventSystem.current.SetSelectedGameObject(options[(index + direction + options.Count) % options.Count].gameObject);
            }
            return;
        }
        if (DrawerOpen) return;
        var focused = EventSystem.current ? EventSystem.current.currentSelectedGameObject : null;
        if (focused && focused.GetComponentInParent<TMP_InputField>()) return;
        if (UiInput.PageUpPressed) ChangeMonth(-1);
        if (UiInput.PageDownPressed) ChangeMonth(1);
        var cell = focused ? focused.GetComponentInParent<TaskCalendarDayUI>() : null;
        var keyboard = UnityEngine.InputSystem.Keyboard.current;
        if (!cell || keyboard == null) return;
        int offset = keyboard.leftArrowKey.wasPressedThisFrame ? -1 : keyboard.rightArrowKey.wasPressedThisFrame ? 1 :
            keyboard.upArrowKey.wasPressedThisFrame ? -7 : keyboard.downArrowKey.wasPressedThisFrame ? 7 : 0;
        if (offset == 0 || (offset < 0 && cell.Date < DateTime.MinValue.AddDays(-offset)) || (offset > 0 && cell.Date > DateTime.MaxValue.AddDays(-offset))) return;
        SelectDate(cell.Date.AddDays(offset), false, false);
        var target = days.FirstOrDefault(d => d.Date == SelectedDate);
        if (target) EventSystem.current.SetSelectedGameObject(target.dateButton.gameObject);
    }
    void OnDisable() { ++queryGeneration; refreshAgain = false; pendingFollowId = null; if (jumpPicker && jumpPicker.overlay) jumpPicker.overlay.SetActive(false); }
}
