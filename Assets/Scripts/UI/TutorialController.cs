using System;
using System.Collections;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Observes committed domain state. Never completes tasks, grants rewards or confirms battle entry.
[DefaultExecutionOrder(-300)]
public sealed class TutorialController : MonoBehaviour
{
    public MainMenuNavigation navigation;
    public TaskSystemUI tasks;
    public FocusPanelUI focusPage;
    public BossPageUI bossPage;
    public SettingsPanelUI settings;
    public LevelUpCelebrationUI celebration;
    public RewardFlightUI rewards;
    public GameObject panel, helpPanel, helpBackdrop;
    public TaskDialogKeyboard helpKeyboard;
    public Button helpBackdropButton;
    public RectTransform card, highlight;
    public StoryDialogueView dialogue;
    public CharacterHomePreview mentor;
    public Button next, later, skip, helpClose; // later is retained only for serialized compatibility; hidden.
    public Button back;
    public TutorialSpotlight spotlight;
    public Button typingShield;
    public RectTransform pointer;
    LeaderboardPanelUI leaderboard;
    FocusStatisticsUI focusStatistics;
    PetWidgetToggle petWidget;
    RectTransform privacyTarget;
    EquipmentPageUI equipmentPage;
    Button observedButton;
    string queuedAction;
    bool advancingFromTarget, ownsAccount, ownsSettings;
    public Button[] topics;
    public TMP_Text nextLabel;
    public GameObject[] blockers;
    SqlitePlayerService service;
    FocusController focus;
    Coroutine typing;
    TutorialProgress progress;
    PlayerData snapshot;
    bool dirty = true, taskSnapshotDirty = true;
    string shown, manualTopic;
    int manualIndex, settingsStep;
    bool snoozed, focused = true, changing, ownsStagePicker;
    float pollAt, noticeUntil;
    RectTransform target;
    bool revealTarget, compactTaskTip;
    TaskContextMenu taskMenuPreview;
    readonly Vector3[] corners = new Vector3[4];
    // Keep persisted step identities; only their teaching order changes.
    static readonly int[] DesktopTaskOrder = { 5, 6, 7, 28, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 0, 1, 2, 3, 4, 27, 8 };
    static readonly int[] PhoneTaskOrder = { 5, 6, 7, 0, 4, 27, 8 };
    MobileMainNavigation mobile;
    bool Phone => mobile && mobile.IsCompact;
    int[] TaskPageOrder => Phone ? PhoneTaskOrder : DesktopTaskOrder;
    static readonly int[] DesktopFocusOrder = { 0, 1, 2, 3, 4, 5, 7, 8, 6 };
    static readonly int[] PhoneFocusOrder = { 0, 1, 2, 3, 4, 5, 6 };
    int[] FocusOrder => Phone ? PhoneFocusOrder : DesktopFocusOrder;
    int TaskPagePosition
    {
        get
        {
            int index = Array.IndexOf(TaskPageOrder, Mathf.Clamp(progress.taskPageStep, 0, 28));
            // An in-progress desktop menu walkthrough resumes at the list overview.
            return index < 0 ? Array.IndexOf(TaskPageOrder, 0) : index;
        }
    }
    int FocusPosition => Mathf.Max(0, Array.IndexOf(FocusOrder, Mathf.Clamp(progress.focusStep, 0, 8)));
    public bool IsTyping => typing != null;
    public string CurrentTopic => shown;
    public RectTransform CurrentTarget => target;

    async void Start()
    {
        service = GameDataManager.EnsureInstance().Service;
        focus = FocusRunner.EnsureInstance().Controller;
        var ready=await GameDataManager.Instance.Ready;
        if (!this || !ready.Succeeded) { if (this) enabled = false; return; }
        var initialized = await service.InitializeTutorialAsync();
        if (!this) return;
        if (!initialized.Succeeded) { enabled = false; return; }
        progress = service.Tutorial; snapshot = service.TaskSnapshot; taskSnapshotDirty = false;
        service.RecordsChanged += RecordsChanged;
        if(!ReadAlready("reward"))RefreshLatestCompletion();
        var canvas = navigation.GetComponentInParent<Canvas>();
        mobile = navigation.GetComponent<MobileMainNavigation>();
        leaderboard = canvas.GetComponentInChildren<LeaderboardPanelUI>(true);
        focusStatistics = canvas.GetComponentInChildren<FocusStatisticsUI>(true);
        petWidget = canvas.GetComponentInChildren<PetWidgetToggle>(true);
        equipmentPage = navigation.pages[(int)MainMenuPage.CatHome].GetComponentInChildren<EquipmentPageUI>(true);
        privacyTarget = settings.accountPage.GetComponentsInChildren<RectTransform>(true).FirstOrDefault(r => r.name == "Privacy");
        typingShield.onClick.AddListener(CompleteTyping);
        next.onClick.AddListener(Continue); skip.onClick.AddListener(Skip);
        if(back) back.onClick.AddListener(GoBack);
        if(later) later.gameObject.SetActive(false);
        helpClose.onClick.AddListener(CloseHelp);
        if(helpBackdropButton) helpBackdropButton.onClick.AddListener(CloseHelp);
        for(int i = 0; i < topics.Length; i++) { int index = i; topics[i].onClick.AddListener(() => OpenTopic(index)); }
        navigation.PageChanged += PageChanged; navigation.AccessDenied += LockedNotice;
        panel.SetActive(false); helpPanel.SetActive(false); highlight.gameObject.SetActive(false);
    }
    TaskCompletion latestCompletion;
    int completionQuery;
    void RecordsChanged(System.Collections.Generic.IReadOnlyCollection<PlayerRecordKind> kinds)
    {
        if(kinds==null || kinds.Contains(PlayerRecordKind.Tasks) || kinds.Contains(PlayerRecordKind.Occurrences) || kinds.Contains(PlayerRecordKind.Tags) || kinds.Contains(PlayerRecordKind.History)) { taskSnapshotDirty=true; dirty=true; }
        if(kinds==null || kinds.Contains(PlayerRecordKind.Tutorial)) dirty=true;
        if((kinds==null || kinds.Contains(PlayerRecordKind.History)) && progress!=null && !ReadAlready("reward")) RefreshLatestCompletion();
    }
    async void RefreshLatestCompletion()
    {
        int request=++completionQuery;
        var result=await service.QueryHistoryPageAsync(registerVisibleReceipts:false);
        if(!this || request!=completionQuery || !result.Succeeded)return;
        latestCompletion=result.Value.Rows.FirstOrDefault()?.history;dirty=true;
    }
    void OnDestroy()
    {
        if(typingShield) typingShield.onClick.RemoveListener(CompleteTyping);
        Observe(null);
        if(service != null) {service.RecordsChanged -= RecordsChanged;}
        completionQuery++;
        if(navigation) { navigation.PageChanged -= PageChanged; navigation.AccessDenied -= LockedNotice; }
        next.onClick.RemoveListener(Continue); skip.onClick.RemoveListener(Skip);
        if(back) back.onClick.RemoveListener(GoBack);
        helpClose.onClick.RemoveListener(CloseHelp);
        if(helpBackdropButton) helpBackdropButton.onClick.RemoveListener(CloseHelp);
    }
    void OnDisable() { Hide(); }
    void OnApplicationFocus(bool value) { focused = value; if(!value) Hide(); }
    void PageChanged(MainMenuPage page) {
        bool openingTaskGuide = Phone && shown == "task-open" && page == MainMenuPage.Tasks;
        Hide(); pollAt = 0;
        if (openingTaskGuide) StartCoroutine(tasks.OpenTodayWhenReady(null, false));
        // A temporary snooze of the Focus/help explanation must not suppress a newly visited guide.
        // Explicit Skip remains persisted in progress.dismissed.
        if(focus != null && focus.Phase == FocusPhase.Focusing
            && (page == MainMenuPage.Boss || page == MainMenuPage.Leaderboard)) snoozed = false;
    }
    bool savingProgress;
    async System.Threading.Tasks.Task<bool> Save(Action<TutorialProgress> edit)
    {
        if (savingProgress || !service.IsReady) return false;
        savingProgress=true;
        try {
            var candidate = service.Tutorial; edit(candidate);
            var result=await service.SaveTutorialAsync(candidate);
            if (!this) return result.Succeeded;
            if(!result.Succeeded) { Show("error", result.Message + " Your tasks are safe. Try again.", null, "Retry"); return false; }
            progress = service.Tutorial; return true;
        } finally { savingProgress=false; }
    }
    async void Read(string topic) { await Save(p => { if(!p.read.Contains(topic)) p.read.Add(topic); }); }
    bool ReadAlready(string topic) => progress.read.Contains(topic);
    bool Busy()
    {
        return !focused || (settings && settings.gameObject.activeInHierarchy && !ownsAccount && !ownsSettings)
            || (celebration && (celebration.IsShowing || celebration.PendingCount > 0))
            || (rewards && rewards.IsAnimating) || (tasks && tasks.gameObject.activeInHierarchy && tasks.TutorialBlocked)
            || blockers.Any(b => b && b.activeInHierarchy && !(ownsStagePicker && b == bossPage.stagePicker))
            || service.HasActiveBattle;
    }
    async void Update()
    {
        if (savingProgress || progress==null) return;
        if(queuedAction != null) {
            string key = queuedAction; queuedAction = null;
            if(key == shown && !IsTyping) {
                if(key == "boss-step-2") ownsStagePicker = bossPage.stagePicker.activeSelf;
                advancingFromTarget = true; Continue(); advancingFromTarget = false;
            }
        }
        // Task quick-add replaces its button with an input. Refresh the allowed target before the input shield handles keyboard focus.
        if(panel && panel.activeSelf && shown == "task-page-6") { target = progress != null && progress.taskStep == 3 ? tasks.TutorialTaskTarget(progress.taskId) : tasks.TutorialAddTarget; Position(false); }
        if(service == null || Time.unscaledTime < pollAt) return;
        pollAt = Time.unscaledTime + .25f;
        if(dirty) { if(taskSnapshotDirty) { snapshot = service.TaskSnapshot; taskSnapshotDirty=false; } progress = service.Tutorial; dirty = false; }
        if(focus.Phase == FocusPhase.Focusing && !ReadAlready("focus") && !progress.dismissed && navigation.CurrentPage == MainMenuPage.Focus)
        { Read("focus"); Hide(); Show("focus-running", "Your training has started. Switching pages or apps will keep the timer running. Time to focus!", null, "Got it"); noticeUntil = Time.unscaledTime + 6; return; }
        if(Busy()) { Hide(); return; }
        if(helpPanel.activeSelf) return;
        if(manualTopic != null) { if(!panel.activeSelf) { if(manualTopic == "settings") ShowSettings(); else if(manualTopic == "equipment") ShowEquipment(); else if(manualTopic == "inbox") ShowInbox(); else if(manualIndex == 1) ShowFocus(); else if(manualIndex == 3) ShowBoss(); else if(manualIndex == 4) ShowLeaderboard(); else OpenTopic(manualIndex); } return; }
        if(shown == "focus-running") return;
        if(shown is "locked" or "error") return;
        if(focus.Phase is FocusPhase.Focusing or FocusPhase.Saving or FocusPhase.Resting
            && navigation.CurrentPage != MainMenuPage.Boss && navigation.CurrentPage != MainMenuPage.Leaderboard) { Hide(); return; }
        if(snoozed || progress.dismissed) { Hide(); return; }
        if(shown != null && !shown.StartsWith("task-") && !shown.StartsWith("focus-step-") && !shown.StartsWith("boss-step-") && !shown.StartsWith("leaderboard-step-")) return;
        if(progress.taskStep < 4)
        {
            if(progress.taskStep == 0) { Show("task-0", Phone ? "Welcome, {playerName}! Give your cat a goal. Let's add one thing you want to do today." : "Welcome, {playerName}. Let us grow stronger, one real task at a time. I will help you write your first task.", null, "Let's begin", true); return; }
            if(navigation.CurrentPage != MainMenuPage.Tasks) { Show("task-open", Phone ? "Tap Tasks to open your list." : "Open Tasks to write down something you want to do.", navigation.GetVisibleTarget(MainMenuPage.Tasks), "Open Tasks"); return; }
            if(progress.taskStep == 1 && !await Save(p => p.taskStep = 2)) return;
            ShowTasks(); return;
        }
        if(!ReadAlready("reward") && latestCompletion!=null)
        {
            var receipt = latestCompletion;
            Show("reward", receipt.experience == 0 && receipt.fishCoins == 0 ? "Task complete and recorded. Today's task reward allowance is used up. Your work still counts." : $"Well done. This task earned {receipt.experience} EXP and {receipt.fishCoins} Fish Coins. EXP grows your cat. Fish Coins can upgrade equipment.", null, "Got it"); return;
        }
        int level = service.RewardLevel;
        if((progress.announcedLevel < 2 && level >= 2) || (progress.announcedLevel < 5 && level >= 5))
        {
            if (Phone)
            {
                string feature = progress.announcedLevel < 2 ? "Focus" : "Boss battles";
                Show("unlock", $"You reached Lv. {level}! {feature} unlocked.", null, "Take a look");
                return;
            }
            Show("unlock", progress.announcedLevel < 2 && level >= 5 ? "Your progress has opened Focus, Boss battles and the Leaderboard! Let us begin with Focus." : level >= 5 ? "You have reached Lv.5! Boss battles and the Leaderboard are now open. Explore either when you are ready." : "You have reached Lv.2! Focus is now open. I can show you how to start a training session.", null, "Take a look"); return;
        }
        if(navigation.CurrentPage == MainMenuPage.Focus && !ReadAlready("focus")) { ShowFocus(); return; }
        if(navigation.CurrentPage == MainMenuPage.Boss && !ReadAlready("boss")) { ShowBoss(); return; }
        if(navigation.CurrentPage == MainMenuPage.Leaderboard && !ReadAlready("leaderboard")) { ShowLeaderboard(); return; }
        bool claimed = service.EquipmentUnlocked;
        if(!ReadAlready("equipment") && claimed) { ShowEquipment(); return; }
        if(!ReadAlready("daily") && navigation.CurrentPage == MainMenuPage.Dashboard && ((service.DailyGoalProgress(service.CurrentTaskGoal) >= TaskService.DailyGoalTarget(service.CurrentTaskGoal) && !service.DailyGoalClaimed(service.CurrentTaskGoal)) || (service.DailyGoalProgress(DailyRewardGoal.Focus25Minutes) >= 25 && !service.DailyGoalClaimed(DailyRewardGoal.Focus25Minutes))))
        { Show("daily", "A Daily Reward is ready. Use Claim on the completed goal to collect it. Your first claim also opens equipment management.", null, "Got it"); return; }
        Hide();
    }
    async void ShowTasks()
    {
        int step = Mathf.Clamp(progress.taskPageStep, 0, 28);
        // An unfinished older guide also gets to useful work before the tab tour.
        // This changes explanation progress only; drafts and saved tasks stay intact.
        if(progress.taskStep < 3 && step != 5 && (step != 6 || (Phone && !tasks.QuickAddInput))) {
            if(!await Save(p => p.taskPageStep = 5)) return;
            step = 5;
        }
        if(step == 5 && !tasks.TutorialAddTarget) {
            if(tasks.calendar) tasks.calendar.SetMode(TaskDisplayMode.List);
            tasks.SelectTab(TaskTab.Today);
        }

        if (Phone)
        {
            ShowPhoneTasks(PhoneTaskOrder[TaskPagePosition]);
            return;
        }
        if(step >= 9 && step <= 26) { ShowTaskMenuGuide(step); return; }
        RectTransform anchor; string text;
        switch(step)
        {
            case 0: anchor = tasks.tabButtons[0].transform as RectTransform;
                text = "Today brings together today's work, including due Daily Tasks and overdue Todo. Click Today to open the list."; break;
            case 1: anchor = tasks.tabButtons[1].transform as RectTransform;
                text = "Daily Tasks repeat. Complete each day's task only after doing the work. An unfinished daily occurrence becomes Missed at the daily reset. It does not earn completion rewards. Click Daily Tasks to open the list."; break;
            case 2: anchor = tasks.tabButtons[2].transform as RectTransform;
                text = "Todo is for one-off work. An overdue Todo stays active until you complete or delete it, so unfinished work does not disappear at midnight. Click Todo to open it."; break;
            case 3: anchor = tasks.tabButtons[3].transform as RectTransform;
                text = "Tags help organize related tasks, such as study or exercise. You can also use these tags to label your Focus sessions once Focus opens at Lv.2. Click Tags to open the list."; break;
            case 4: anchor = tasks.search.transform as RectTransform;
                text = "Search looks at task titles, descriptions and tags. Use Filter to narrow by difficulty or tags. Check the current tab, Search and Filter if you cannot find a task."; break;
            case 5: anchor = tasks.TutorialAddTarget;
                text = progress.taskStep == 3
                    ? "The + button creates a real task. Your task is already saved, so you can continue reviewing the guide without creating another one."
                    : tasks.QuickAddInput ? "The task name field is already open. Continue to finish writing and save your task. Saving does not mark the work complete."
                    : "The + button creates a real task. Choose something small you actually want to do. Click the highlighted + button to open the task name field. This does not save or complete any work."; break;
            case 6:
                anchor = progress.taskStep == 3 ? tasks.TutorialTaskTarget(progress.taskId) : tasks.TutorialAddTarget;
                text = progress.taskStep == 3 ? "Your task has been saved. No completion rewards have been granted. Press Continue when you are ready to learn how to mark work complete." : "Write your real task and press Enter to save it. During this step, clicking away keeps the draft open. Continue appears after a successful save."; break;
            case 7:
                anchor = tasks.TutorialCompletionTarget(progress.taskId);
                text = anchor ? "This checkbox marks the task complete. Use it only after you have actually done the work. The tutorial will not tick it for you. Real completion earns rewards within the daily allowance." : "Your saved task is outside this view or was removed. Find it using its tab, Search or filters after the guide. Only mark a task complete after doing the work."; break;
            case 27: anchor = tasks.calendar ? tasks.calendar.calendarMode.transform as RectTransform : null;
                text = "Switch to Calendar to browse tasks by date, or use No Date for unscheduled Todo. Select a day to see its tasks or add one for that date. Future Daily entries are previews."; break;
            case 28: anchor = tasks.TutorialAddTarget;
                text = "Outside this guide, Enter or the save icon saves the quick title. Clicking away also saves a nonempty title. Right-click the input to apply difficulty, date or tags to the draft, or choose Edit info for the full form."; break;
            default: anchor = tasks.tabButtons[4].transform as RectTransform;
                text = "History keeps completed work, even at the reward cap. Eligible entries offer Undo. Completing the restored task again does not pay twice. Click History to see your records."; break;
        }
        Show("task-page-" + step + (step == 6 && progress.taskStep == 3 ? "-saved" : ""), text, anchor, "Continue");
        next.interactable = !RequiresTargetClick() && (step != 6 || progress.taskStep == 3);
    }
    void ShowPhoneTasks(int step)
    {
        bool saved = progress.taskStep == 3;
        var (anchor, text) = step switch
        {
            5 => (tasks.TutorialAddTarget, saved ? "Tap + whenever you want to add another task." :
                tasks.QuickAddInput ? "Your draft is still here. Continue to finish it." : "Tap + to add a task. Start with something small."),
            6 when saved => (tasks.TutorialTaskTarget(progress.taskId), "Saved! Tap the task later to edit it, add notes or set a date."),
            6 => (tasks.TutorialAddTarget, "Give your task a name, then tap Save."),
            7 => (tasks.TutorialCompletionTarget(progress.taskId), "When you finish the task, tick its box to earn rewards for your cat."),
            0 => ((RectTransform)tasks.tabButtons[0].transform, "Today shows what's due. Use Daily for routines and Todo for one-off tasks."),
            4 => (tasks.TutorialSearchTarget, "Tap the magnifying glass to search titles, notes and tags."),
            27 => ((RectTransform)tasks.calendar.calendarMode.transform, "Open the calendar to plan ahead. Tap a date to see its tasks or add one."),
            _ => (tasks.TutorialMoreTarget, "Find Tags and History here. You can undo eligible completions in History.")
        };
        Show("task-page-" + step + (step == 6 && saved ? "-saved" : ""), text, anchor, step == 8 ? "Done" : "Continue");
    }
    void ShowTaskMenuGuide(int step)
    {
        if(!taskMenuPreview) {
            var template = Resources.Load<TaskContextMenu>("TaskContextMenu");
            if(template) {
                taskMenuPreview = Instantiate(template, transform);
                var task = snapshot.tasks.FirstOrDefault(t => t.id == progress.taskId)
                    ?? new QuestTask { title = "Example task" };
                taskMenuPreview.Show(task, service.TagCatalog, service.LocalNow, true,
                    new Vector2(Screen.width * .08f, Screen.height * .88f), null, null);
                taskMenuPreview.transform.SetAsFirstSibling();
            }
        }
        var menu = taskMenuPreview;
        var section = (step >= 12 && step <= 15) || step == 26 ? TaskContextAction.Difficulty
            : step == 17 ? TaskContextAction.Tags
            : step >= 19 && step <= 23 ? TaskContextAction.ChooseDate : TaskContextAction.Edit;
        if(menu && shown != "task-page-" + step) menu.ShowTutorialPanel(section);
        RectTransform anchor = menu ? menu.panel : null;
        string text;
        switch(step) {
            case 9:
                text = "Right-click an active task to open this menu. With a task focused, Shift plus F10 or the Menu key also works. This is a safe preview: Continue explains each button without changing your task."; break;
            case 10: anchor = menu ? menu.edit.transform as RectTransform : null;
                text = "Edit task opens the full editor for the name, description, subtasks and repeat settings. Save keeps your changes; Cancel leaves the task unchanged. Editing does not complete the work."; break;
            case 11: anchor = menu ? menu.difficulty.transform as RectTransform : null;
                text = "Change difficulty opens three choices. Choose the effort that fits your real task. The change is only saved when you press Save."; break;
            case 12: anchor = menu ? menu.difficultyOptions[0].transform as RectTransform : null;
                text = "Easy is for a small, straightforward task. Selecting it changes the draft difficulty. It does not save or grant a reward yet."; break;
            case 13: anchor = menu ? menu.difficultyOptions[1].transform as RectTransform : null;
                text = "Medium is for a task that needs a moderate amount of effort. Difficulty is your choice; select the level that fits the work."; break;
            case 14: anchor = menu ? menu.difficultyOptions[2].transform as RectTransform : null;
                text = "Hard is for more demanding work. Difficulty affects completion rewards within your daily allowance. Selecting Hard does not complete the task."; break;
            case 15: anchor = menu ? menu.save.transform as RectTransform : null;
                text = "Save applies the selected difficulty to this task. If saving fails, your choices stay open so you can retry. Editing does not grant completion rewards."; break;
            case 16: anchor = menu ? menu.tags.transform as RectTransform : null;
                text = "Add or remove tags opens your tag collection. Tags organize your tasks and help you find related work."; break;
            case 17: anchor = menu ? menu.tagsPanel.transform as RectTransform : null;
                text = "Select a tag to add it, and select it again to remove it. You can choose several tags. Save applies your choices. If the list is empty, create tags in Settings first."; break;
            case 18: anchor = menu ? menu.schedule.transform as RectTransform : null;
                text = "Schedule opens the date controls. Choose a shortcut or a calendar day, then Save schedule to apply it. For repeating tasks this changes the repeat start date."; break;
            case 19: anchor = menu ? menu.today.transform as RectTransform : null;
                text = "Today selects today's date. It is a shortcut for scheduling the task today. You still need Save schedule to keep the change."; break;
            case 20: anchor = menu ? menu.tomorrow.transform as RectTransform : null;
                text = "Tomorrow selects the next day's date. It does not mark the task complete or move any earned rewards."; break;
            case 21: anchor = menu ? menu.datePicker.calendar.transform as RectTransform : null;
                text = "The left and right arrows move between months. Press a numbered day to choose that date. Your selected date is a draft until you press Save schedule."; break;
            case 22: anchor = menu ? menu.clearDate.transform as RectTransform : null;
                text = "Clear date removes the schedule when you save. For a repeating task, saving also stops repetition. Read that label before saving. Existing completed history stays intact."; break;
            case 23: anchor = menu ? menu.save.transform as RectTransform : null;
                text = "Save schedule applies the chosen date, or clears it if you selected No date. Other task details and current subtask progress are preserved."; break;
            case 24: anchor = menu ? menu.complete.transform as RectTransform : null;
                text = "Complete task records finished work, just like the checkbox. Use it only after doing the task. It is disabled when completion is unavailable, including future repeating-task previews. This guide will not press it."; break;
            case 25: anchor = menu ? menu.delete.transform as RectTransform : null;
                text = "Delete task asks you to confirm before removing it. Deleting a repeating task also stops future repeats. Completed history and earned rewards remain. You can cancel the confirmation."; break;
            default: anchor = menu ? menu.back.transform as RectTransform : null;
                text = "Cancel returns from a submenu without saving its choices. Escape, clicking outside, or leaving Tasks closes the menu and discards unsaved choices. Continue to explore the task tabs."; break;
        }
        Show("task-page-" + step, text, anchor, "Continue");
    }
    void ShowFocus()
    {
        if(!service.CanAccess(ProgressionFeature.Focus)) { Show("focus-locked", "Focus unlocks at Lv.2. Complete real tasks to grow your cat. Once open, I will walk you through the timer, one step at a time.", null, "Continue"); return; }
        int step = FocusOrder[FocusPosition];
        RectTransform anchor;
        string text;
        switch(step)
        {
            case 0:
                anchor = focusPage.pomodoroMode.transform as RectTransform;
                text = "Pomodoro helps you work on one thing at a time, with a planned break afterward. The default is 25 minutes of focus followed by 5 minutes of Rest. Press Continue when you are ready."; break;
            case 1:
                anchor = focusPage.pomodoroMode.transform.parent as RectTransform;
                text = "Choose the timer that suits your work. Pomodoro pairs focus with a break. Countdown works toward a set duration. Stopwatch counts up. You can choose a mode here, then press Continue."; break;
            case 2:
                anchor = focusPage.focusDurationCard.activeInHierarchy
                    ? (focusPage.focusDuration.transform.IsChildOf(focusPage.focusDurationCard.transform)
                        ? focusPage.focusDurationCard.transform as RectTransform
                        : focusPage.focusDuration.transform.parent as RectTransform)
                    : focusPage.timer.rectTransform;
                text = focusPage.focusDurationCard.activeInHierarchy ? "Set how long you want to focus. Use the time controls to choose a realistic work period, then press Continue." : "Stopwatch counts up, so it does not need a target duration. Press Continue to see what comes next."; break;
            case 3:
                anchor = focusPage.restDurationCard.activeInHierarchy ? focusPage.restDurationCard.transform as RectTransform : focusPage.timer.transform as RectTransform;
                text = focusPage.restDurationCard.activeInHierarchy ? "Set your Rest time here. In Pomodoro, Rest starts after your completed Focus session is saved. Rest gives no EXP, Fish Coins or Tickets." : "This mode does not use the Pomodoro break settings. Rest itself gives no EXP, Fish Coins or Tickets."; break;
            case 4:
                anchor = focusPage.questDropdown.transform.parent as RectTransform;
                text = "Use tags to label what you are working on and review your Focus time later. Tags are optional. Focus never marks a task complete for you. Press Continue when you are ready."; break;
            case 5:
                anchor = focusPage.start.transform as RectTransform;
                text = "End Focus saves earned time and rewards, including progress toward the daily Focus goal. Each session earns one Ticket per full 25 minutes, up to the daily cap. Cancelling or interrupting gives no rewards."; break;
            case 7:
                anchor = focusStatistics && focusStatistics.open && focusStatistics.open.IsInteractable() ? focusStatistics.open.transform as RectTransform : null;
                text = "Open Insights to review saved Focus time by day, week, month or year. Select a tag to see time spent on that activity, or choose All Tags for the full view."; break;
            case 8:
                anchor = petWidget ? petWidget.transform.parent as RectTransform : null;
                text = "On Windows, turn on Pet Widget in the header to keep the timer visible while you work in another app. You can pin, move or resize the window. Closing it keeps Focus running in Cat Quest."; break;
            default:
                anchor = focusPage.start.transform as RectTransform;
                text = "You are ready. Click Start Focus in the highlighted area to begin. Switching pages or apps will keep it running. Skip this guide if you are not ready to start."; break;
        }
        if (Phone)
        {
            text = step switch
            {
                0 => "Pomodoro pairs a focus session with a break. Try 25 minutes of work and 5 minutes of rest.",
                1 => "Choose Pomodoro, Stopwatch to count up, or Countdown to work toward a time limit.",
                2 => focusPage.focusDurationCard.activeInHierarchy ? "Adjust your focus time here." : "Stopwatch counts up without a time limit.",
                3 => focusPage.restDurationCard.activeInHierarchy ? "Choose a break length. Rest starts after your Pomodoro is saved." : "Only Pomodoro schedules a break.",
                4 => "Choose a tag to track how you spend your time. You can also leave it blank.",
                5 => "End Focus saves your time and earned rewards. Every full 25 minutes earns a ticket, up to the daily limit.",
                _ => "Tap Start Focus when you're ready. You can return to a running timer from Home."
            };
        }
        Show("focus-step-" + step, text, anchor, Phone && step == 6 ? "Done" : "Continue");
    }
    void ShowEquipment()
    {
        if(!service.EquipmentUnlocked) { Show("equipment-locked", "Claim a completed Daily Reward on the Dashboard to unlock equipment management. Opening a chest in Cat Home's Shop also unlocks it. A chest costs one Boss Ticket.", null, "Continue"); return; }
        if(navigation.CurrentPage != MainMenuPage.CatHome) {
            Show("equipment-open", "Equipment management is open! Cat Home is where you review, equip and upgrade your gear. Press Continue to visit it. I will explain each part without spending your Fish Coins or changing your equipment.", navigation.GetVisibleTarget(MainMenuPage.CatHome), "Continue"); return;
        }
        int step = Mathf.Clamp(progress.equipmentStep, 0, 6);
        RectTransform anchor; string text;
        switch(step) {
            case 0: anchor = equipmentPage.TutorialBackpack;
                text = "Your Backpack starts empty. You can challenge Bosses from Lv.5. Each normal Boss unlocks its Weapon at 5 wins, Body Armour at 10 and Head Accessory at 15. Claim each piece in the stage selector."; break;
            case 1: anchor = equipmentPage.TutorialSlots;
                text = "Your cat has three equipment slots. A Weapon improves ATK, Body Armour improves DEF, and a Head Accessory improves attack speed. You can wear one item in each slot. Empty slots mean you have not equipped an item there yet."; break;
            case 2: anchor = equipmentPage.TutorialFilters;
                text = "Use the Backpack categories to view all equipment or only Head, Weapon or Body items. A category can be empty even when you own other gear. Return to All to see everything you have collected."; break;
            case 3: anchor = equipmentPage.TutorialBackpack;
                text = "After this guide, select an owned item to inspect its stats and set information. Equip puts it in its matching slot, replacing the item worn there. Unequip returns it to the Backpack; it does not delete the item."; break;
            case 4: anchor = equipmentPage.TutorialBackpack;
                text = "In an owned item's details, select Upgrade and choose a target level. The popup shows the total Fish Coin cost before confirmation. Your Cat Level and available Fish Coins limit how far you can upgrade."; break;
            case 5: anchor = equipmentPage.TutorialAutoSelect;
                text = "Auto Select equips the loadout expected to perform best against your current target Boss. It considers abilities and set bonuses, so the chosen gear can show lower Power. It spends no currency."; break;
            default: anchor = equipmentPage.TutorialSlots;
                text = "Wear two or three pieces from the same Boss set to activate its bonuses. For more gear, open Shop in Cat Home. One chest draw costs one Boss Ticket. The information button shows the odds and duplicate rewards."; break;
        }
        if (Phone)
            text = step switch
            {
                0 => "Your gear lives here. Earn pieces from Boss wins or open a chest in Shop.",
                1 => "Equip one item per slot to improve attack, defence and speed.",
                2 => "Use the tabs to see all gear, head accessories, weapons or armour.",
                3 => "Tap an item to check its stats. Choose Equip to wear it.",
                4 => "Tap Upgrade on an item to review the cost. You choose how many levels to buy.",
                5 => "Auto Select equips the best combination for your current Boss.",
                _ => "Wear two or three pieces from one Boss set to earn bonuses."
            };
        Show("equipment-step-" + step, text, anchor, Phone && step == 6 ? "Done" : "Continue");
    }
    void ShowBoss()
    {
        if(!service.CanAccess(ProgressionFeature.Boss)) { Show("boss-locked", "Boss battles unlock at Lv.5. Focus can earn tickets. Confirming entry spends one ticket. Later bosses also require previous victories and higher levels.", null, "Continue"); return; }
        int step = Mathf.Clamp(progress.bossStep, 0, 6);
        if(step >= 3 && step <= 5 && !bossPage.stagePicker.activeSelf) { bossPage.ShowStages(); ownsStagePicker = true; }
        RectTransform anchor; string text;
        switch(step)
        {
            case 0: anchor = bossPage.bossTitle.transform as RectTransform;
                text = "This is your selected Boss. Earn Boss Tickets from Focus and daily missions, or use the plus next to the ticket balance to trade 100 Fish Coins per Ticket. Tickets also pay for chest draws in Cat Home."; break;
            case 1: anchor = bossPage.Mobile ? (RectTransform)bossPage.arena.transform : bossPage.catHealth;
                text = "Your cat's level and equipped gear affect its battle stats. Watch its health during combat. Weapon, Body and Head equipment improve ATK, DEF and attack speed respectively."; break;
            case 2: anchor = bossPage.stageButton.transform as RectTransform;
                text = "Use the stage selector to review the bosses and your progress. Click the highlighted stage selector to look inside. Opening the selector does not spend a Ticket."; break;
            case 3: anchor = bossPage.stageChoices[1].transform as RectTransform;
                text = "Later bosses have extra requirements. Boss 2 needs a Boss 1 victory and Lv.10. Boss 3 needs a Boss 2 victory and Lv.20. Skipping this guide does not bypass these conditions."; break;
            case 4: anchor = bossPage.Mobile ? bossPage.Mobile.RewardArea : bossPage.masteryBars[0].transform.parent as RectTransform;
                text = "Each normal Boss has its own fixed mastery rewards: 5 wins unlock the Weapon, 10 wins the Body Armour, and 15 wins the Head Accessory. Open the reward chests here to claim earned pieces."; break;
            case 5: anchor = bossPage.masterChoice.transform as RectTransform;
                text = "Your first Boss 3 victory opens Master Stage. It cycles through stronger bosses, and only victory advances the stage. Master Stage does not grant normal-boss mastery equipment."; break;
            default: anchor = bossPage.action.transform as RectTransform;
                text = "Click Challenge to review entry. Only your confirmation spends one Boss Ticket. A valid defeat still uses it. Focus can earn Tickets under its limits. The guide never confirms for you. Skip if you are not ready."; break;
        }
        if (Phone)
            text = step switch
            {
                0 => "Earn Boss Tickets from Focus and daily rewards. Tap + by your tickets to buy more with Fish Coins.",
                1 => "Your level and gear affect your health, attack, defence and speed.",
                2 => "Tap Stages & Gear to preview bosses and rewards. Browsing costs no tickets.",
                3 => "Beat the previous boss and reach the required level to open the next stage.",
                4 => "Win 5, 10 and 15 times to unlock the weapon, armour and head accessory. Tap Claim to collect each piece.",
                5 => "Beat the third boss to open the Master Stage.",
                _ => "Tap Challenge to review the fight. One ticket is spent when you confirm."
            };
        Show("boss-step-" + step, text, anchor, Phone && step == 6 ? "Done" : "Continue");
    }
    void ShowLeaderboard()
    {
        if(!service.CanAccess(ProgressionFeature.Leaderboard)) { Show("leaderboard-locked", "The Leaderboard opens at Lv.5. Display names and sharing are optional. The guide never turns on uploads.", null, "Continue"); return; }
        if(!settings.gameObject.activeSelf) { settings.Open(gameObject); settings.OpenAccount(); ownsAccount = true; }
        settings.TutorialOwnsInput = true;
        if(leaderboard) leaderboard.TutorialOwnsInput = true;
        transform.SetAsLastSibling();
        int step = Mathf.Clamp(progress.leaderboardStep, 0, 2);
        RectTransform anchor = step == 0 ? (RectTransform)settings.playerName.transform : step == 1 ? (RectTransform)settings.upload.transform : privacyTarget;
        string text = step == 0 ? "Choose your public name and sign in with Google to see five rankings. Chests Opened counts Equipment Chests from the Cat Home Shop. Ten draws count as ten."
            : step == 1 ? "Turn on statistics sharing here to publish your results. You can browse without sharing. Turning sharing off stops uploads and requests removal of your listing."
            : "Your chosen display name, game totals and equipped gear are shared. Private tasks, schedules, tags and detailed history stay on this computer. Continue closes this explanation without changing your privacy choices.";
        Show("leaderboard-step-" + step, text, anchor, "Continue");
    }
    public void OpenHelp()
    {
        if(service == null) return;
        if(settings && settings.gameObject.activeInHierarchy) settings.Close(); manualTopic = null; Hide(); helpPanel.SetActive(true);
        if(helpBackdrop) helpBackdrop.SetActive(true);
        helpPanel.transform.SetAsLastSibling();
        if (Phone) LayoutPhoneHelp();
        if(helpKeyboard) helpKeyboard.Open(topics.Where(t => t.isActiveAndEnabled).Concat(new[]{helpClose}).ToArray(),CloseHelp);
    }
    bool tallHelp;
    void LayoutPhoneHelp()
    {
        tallHelp = MobileDesignTokens.IsPortrait;
        var sheet = (RectTransform)helpPanel.transform;
        float width = tallHelp ? 800 : 1080;
        sheet.sizeDelta = new Vector2(width, tallHelp ? 992 : 570);
        MobileTheme.Surface(sheet.GetComponent<Image>(), 64, Color.white);
        var title = sheet.Find("Heading").GetComponent<TMP_Text>();
        sheet.Find("GuideHeader").gameObject.SetActive(false);
        MobilePopupLayout.Place(title.transform, 24, 16, width - 48, 90);
        MobilePopupLayout.FitText(title, 49, 38);
        topics[4].gameObject.SetActive(false);
        int position = 0;
        foreach (var button in topics.Concat(new[] {helpClose}))
        {
            if (!button.gameObject.activeSelf) continue;
            int col = tallHelp ? 0 : position % 2, row = tallHelp ? position : position / 2;
            MobilePopupLayout.Place(button.transform, 32 + 518 * col, 136 + 140 * row, tallHelp ? 736 : 498, 120);
            MobileTheme.TintStates(button);
            MobileTheme.Pill(button.image, 120, button == helpClose ? MobileTheme.Mist : MobileTheme.Sky);
            var text = button.GetComponentInChildren<TMP_Text>(true);
            MobilePopupLayout.FitText(text, 38, 29);
            TaskUIBuilder.Stretch(text.rectTransform, 10, 10);
            position++;
        }
        MobilePopupLayout.Apply(sheet, preferredWidth: tallHelp ? 390 : 530);
    }
    public void CloseHelp() { manualTopic = null; helpPanel.SetActive(false); if(helpBackdrop) helpBackdrop.SetActive(false); snoozed = true; }
    public async void OpenTopic(int index)
    {
        helpPanel.SetActive(false); if(helpBackdrop) helpBackdrop.SetActive(false); Hide(); manualTopic = "help"; manualIndex = index;
        if(index == 0)
        {
            manualTopic = null;
            if(await Save(p => { p.dismissed = false; if(p.taskStep >= 4) { p.taskStep = 0; p.taskPageStep = 0; p.taskId = null; } })) { snoozed = false; pollAt = 0; }
            return;
        }
        if(index == 1) { if(!await Save(p => p.focusStep = 0)) return; if(service.CanAccess(ProgressionFeature.Focus) && !navigation.ShowPage(MainMenuPage.Focus)) { manualTopic = null; return; } ShowFocus(); }
        else if(index == 2) ShowRewards();
        else if(index == 3) { if(!await Save(p => p.bossStep = 0)) return; if(service.CanAccess(ProgressionFeature.Boss) && !navigation.ShowPage(MainMenuPage.Boss)) { manualTopic = null; return; } ShowBoss(); }
        else if(index == 5) { manualTopic = "settings"; settingsStep = 0; ShowSettings(); }
        else { if(!await Save(p => p.leaderboardStep = 0)) return; if(service.CanAccess(ProgressionFeature.Leaderboard) && !navigation.ShowPage(MainMenuPage.Leaderboard)) { manualTopic = null; return; } ShowLeaderboard(); }
    }
    void ShowRewards()
    {
        if (Phone) { Show("help-rewards", "Tap Rewards on Home to claim your daily goals. The first claim unlocks equipment management.", null, "Continue"); return; }
        Show("help-rewards", "On Dashboard, claim one Boss Ticket after one task, then three more after three distinct task occurrences. The 25-minute Focus goal has its own claim. Your first Daily Reward claim opens equipment management.", null, "Continue");
    }
    void ShowInbox()
    {
        if (Phone) { Show("help-inbox", "Tap Inbox on Home to read mail and claim gifts. Deleting a letter also removes any unclaimed gift.", null, "Continue"); return; }
        Show("help-inbox", "Open the mailbox in the header to read announcements and claim gifts. You can delete a letter from the list or its details. Deleting a letter also removes its unclaimed gift.", null, "Continue");
    }
    void ShowSettings()
    {
        if(!settings.gameObject.activeSelf) settings.Open(gameObject);
        ownsSettings = true;
        settings.TutorialOwnsInput = true;
        transform.SetAsLastSibling();
        if (Phone)
        {
            var (control, hint) = settingsStep switch
            {
                0 => (settings.sound.transform.parent, "Adjust sound effects and music separately. Tap a speaker to mute it."),
                1 => (settings.reduceMotion.transform.parent, "Turn on Reduce motion for fewer decorative effects."),
                2 => (settings.tagsButton.transform, "Manage tags for tasks and Focus. Choose a name and colour for each tag."),
                3 => (settings.defaultTaskTabs[0].transform.parent, "Choose which tab to open when you first visit Tasks."),
                _ => (settings.showDashboardTasks.transform.parent, "Choose which cards appear on Home and Rewards. Hiding a card keeps its data.")
            };
            Show("help-settings-" + settingsStep, hint, (RectTransform)control, settingsStep == 4 ? "Done" : "Continue");
            return;
        }
        RectTransform anchor; string text;
        switch(settingsStep)
        {
            case 0: anchor = settings.notifications.transform.parent as RectTransform;
                text = "Notification controls Windows reminders when Focus or Rest finishes. Preload pet at startup gets the widget ready in the background on your next launch."; break;
            case 1: anchor = settings.sound.transform.parent as RectTransform;
                text = "Sound controls effects, feedback and mentor dialogue. Use the slider to set the volume, or click the sound icon to mute or unmute."; break;
            case 2: anchor = settings.music.transform.parent as RectTransform;
                text = "Music has its own volume and mute controls. Enable Pause music when unfocused to silence background music while you use another app."; break;
            case 3: anchor = settings.dashboardRankings[0].transform.parent as RectTransform;
                text = "Choose which ranking appears on your Dashboard. Pick Chests Opened to show the Equipment Chest ranking. Sharing is managed separately in Account."; break;
            case 4: anchor = settings.defaultTaskTabs[0].transform.parent as RectTransform;
                text = "Choose the starting Tasks tab for each launch: Today, Daily Tasks or Todo. Later visits keep your current tab, search, filters and scroll position."; break;
            case 5: anchor = settings.showDashboardTasks.transform.parent.parent as RectTransform;
                text = "These switches show or hide individual Dashboard cards. Hiding a card does not delete its data or stop an active Focus session. Reduce motion limits decorative effects without changing your progress."; break;
            case 6: anchor = settings.tagsButton.transform as RectTransform;
                text = "Manage tags opens your tag collection. Add tags, rename them and choose their colours here. Tasks and Focus use those same tag colours."; break;
            case 7: anchor = settings.accountButton.transform as RectTransform;
                text = "Account manages your display name, sign-in and optional leaderboard uploads. Sharing is your choice. Your private tasks and detailed history stay local."; break;
            case 8: anchor = settings.aiButton.transform as RectTransform;
                text = "Connect ChatGPT in AI to use Chat. Review and confirm suggested tasks or edits, and choose the difficulty yourself. Manual Tasks work offline."; break;
            default: anchor = settings.exportBackup.transform as RectTransform;
                text = "Export saves a JSON backup. Import asks before replacing local progress and keeps a recovery copy. Finish active sessions before importing."; break;
        }
        Show("help-settings-" + settingsStep, text, anchor, "Continue");
    }
    void FinishSettingsGuide()
    {
        manualTopic = null; Hide(); snoozed = true;
        settings.Open(gameObject);
    }
    bool CanGoBack => progress != null && shown != null && (
        (manualTopic == "settings" && settingsStep > 0)
        || shown == "help-inbox"
        || (shown.StartsWith("task-page-") && TaskPagePosition > 0)
        || (shown.StartsWith("focus-step-") && FocusPosition > 0)
        || (shown.StartsWith("equipment-step-") && progress.equipmentStep > 0)
        || (shown.StartsWith("boss-step-") && progress.bossStep > 0)
        || (shown.StartsWith("leaderboard-step-") && progress.leaderboardStep > 0));
    public async void GoBack()
    {
        if(!panel.activeSelf || !CanGoBack) return;
        // Rewind explanation progress only; keep real tasks, sessions and rewards committed.
        if(manualTopic == "settings") { settingsStep--; Hide(); ShowSettings(); return; }
        if(shown == "help-inbox") { manualTopic = "help"; Hide(); ShowRewards(); return; }
        Action show;
        if(shown.StartsWith("task-page-")) {
            int previous = TaskPageOrder[TaskPagePosition - 1];
            if(!await Save(p => p.taskPageStep = previous)) return; show = ShowTasks;
        } else if(shown.StartsWith("focus-step-")) {
            int previous = FocusOrder[FocusPosition - 1];
            if(!await Save(p => p.focusStep = previous)) return; show = ShowFocus;
        } else if(shown.StartsWith("equipment-step-")) {
            if(!await Save(p => p.equipmentStep--)) return; show = ShowEquipment;
        } else if(shown.StartsWith("boss-step-")) {
            if(!await Save(p => p.bossStep--)) return; show = ShowBoss;
        } else {
            if(!await Save(p => p.leaderboardStep--)) return; show = ShowLeaderboard;
        }
        Hide(); show();
    }
    public async void Continue()
    {
        if (savingProgress) return;
        if(typing != null) { CompleteTyping(); return; }
        if(RequiresTargetClick() && !advancingFromTarget) return;
        if(manualTopic == "settings") {
            if(settingsStep < (Phone ? 4 : 9)) { settingsStep++; ShowSettings(); }
            else FinishSettingsGuide();
            return;
        }
        if(shown == "help-rewards") {
            manualTopic = "inbox"; ShowInbox(); return;
        }
        if(shown == "help-inbox") {
            if(!await Save(p => p.equipmentStep = 0)) return;
            manualTopic = "equipment"; Hide(); ShowEquipment(); return;
        }
        if(shown == "equipment-open") {
            if(navigation.ShowPage(MainMenuPage.CatHome)) ShowEquipment();
            return;
        }
        if(shown != null && shown.StartsWith("equipment-step-")) {
            if(progress.equipmentStep < 6) { if(!await Save(p => p.equipmentStep++)) return; Hide(); ShowEquipment(); }
            else { if(!await Save(p => { if(!p.read.Contains("equipment")) p.read.Add("equipment"); })) return; manualTopic = null; Hide(); }
            return;
        }
        if(shown != null && shown.StartsWith("focus-step-"))
        {
            int position = FocusPosition;
            if(position < FocusOrder.Length - 1) { if(!await Save(p => p.focusStep = FocusOrder[position + 1])) return; Hide(); ShowFocus(); }
            else { if(!await Save(p => { if(!p.read.Contains("focus")) p.read.Add("focus"); })) return; manualTopic = null; Hide(); }
            return;
        }
        if(shown != null && shown.StartsWith("task-page-"))
        {
            if(progress.taskPageStep == 6 && progress.taskStep != 3) return;
            if(TaskPagePosition < TaskPageOrder.Length - 1) {
                int following = TaskPageOrder[TaskPagePosition + 1];
                if(!await Save(p => p.taskPageStep = following)) return;
                if(!advancingFromTarget) Hide();
                ShowTasks();
            } else { if(!await Save(p => { p.taskStep = 4; if(!p.read.Contains("tasks"))p.read.Add("tasks"); }))return; Hide(); }
            return;
        }
        if(shown != null && shown.StartsWith("boss-step-"))
        {
            if(progress.bossStep < 6) { if(!await Save(p => p.bossStep++)) return; Hide(); ShowBoss(); }
            else { if(!await Save(p => { if(!p.read.Contains("boss"))p.read.Add("boss"); }))return; manualTopic=null;Hide(); }
            return;
        }
        if(shown != null && shown.StartsWith("leaderboard-step-")) {
            if(progress.leaderboardStep < 2) { if(!await Save(p => p.leaderboardStep++)) return; Hide(); ShowLeaderboard(); }
            else { if(!await Save(p => { if(!p.read.Contains("leaderboard"))p.read.Add("leaderboard"); }))return; manualTopic=null;Hide(); }
            return;
        }
        if(manualTopic != null) { manualTopic = null; Hide(); snoozed = true; return; }
        string key = shown;
        if(key == "task-0") { if(!await Save(p => { p.taskStep = 1; p.taskPageStep = 5; })) return; }
        else if(key == "task-open") { navigation.ShowPage(MainMenuPage.Tasks); return; }
        else if(key == "task-missing") { if(!await Save(p => { p.taskStep = 2; p.taskId = null; })) return; }
        else if(key == "task-saved") { if(!await Save(p => { p.taskStep = 4; if(!p.read.Contains("tasks")) p.read.Add("tasks"); })) return; }
        else if(key == "unlock")
        {
            bool focusFirst = progress.announcedLevel < 2;
            if(!await Save(p => p.announcedLevel = service.RewardLevel)) return;
            Hide(); navigation.ShowPage(focusFirst ? MainMenuPage.Focus : MainMenuPage.Boss); return;
        }
        else if(key == "focus-start") { Hide(); return; }
        else if(key is "reward" or "daily" or "equipment" or "boss" or "leaderboard") { if(!await Save(p => { if(!p.read.Contains(key)) p.read.Add(key); })) return; }
        Hide(); pollAt = Time.unscaledTime + .5f;
    }
    public async void Skip() { if(await Save(p => p.dismissed = true)) { if(ownsSettings) { FinishSettingsGuide(); return; } snoozed = true; manualTopic = null; Hide(); } }
    void LockedNotice(string message) { if(!Busy()) Show("locked", message + ". Complete tasks to grow your cat. You can read the guide in Settings > Tutorial.", null, "Got it"); }
    void Show(string key, string text, RectTransform anchor, string button, bool welcome = false)
    {
        if(tasks && key.StartsWith("task-page-")) tasks.TutorialOwnsInput = true;
        target = anchor;
        if(shown == key && panel.activeSelf) { Position(welcome); return; }
        StopTalking(); shown = key; panel.SetActive(true); panel.transform.SetAsLastSibling();
        revealTarget = Phone && anchor;
        next.interactable = true; nextLabel.text = Phone ? button : "Continue";
        dialogue.Show("Master Loke", text.Replace("{playerName}", (string.IsNullOrWhiteSpace(GameDataManager.Instance.GetUsername()) ? "apprentice" : GameDataManager.Instance.GetUsername())));
        Position(welcome);
        var animator = mentor.CharacterAnimator;
        if(animator) { animator.updateMode = AnimatorUpdateMode.UnscaledTime; animator.Play("sensei-talk", 0, 0); }
        float voiceDuration = SettingsAudio.EnsureInstance()?.PlayDialogue(this, text, false) ?? 0;
        typing = StartCoroutine(dialogue.Reveal(.025f, () => { typing = null; SettingsAudio.Instance?.StopDialogue(this); dialogue.Complete(); Idle(); RefreshInput(); }, voiceDuration));
        RefreshInput();
    }
    void Position(bool welcome)
    {
        var root = (RectTransform)transform;
        float unit = Phone ? MobileDesignTokens.Units(root) : 1;
        Rect bounds = root.rect;
        bool enteringTitle = Phone && tasks.QuickAddInput && MobileKeyboard.Height > 0;
        if (Phone)
        {
            var safe = Screen.safeArea;
            if (enteringTitle) safe.yMin = Mathf.Max(safe.yMin, MobileKeyboard.Height);
            bounds.xMin += safe.xMin * unit / MobileMainNavigation.DisplayDensity;
            bounds.yMin += safe.yMin * unit / MobileMainNavigation.DisplayDensity;
            bounds.xMax -= (Screen.width - safe.xMax) * unit / MobileMainNavigation.DisplayDensity;
            bounds.yMax -= (Screen.height - safe.yMax) * unit / MobileMainNavigation.DisplayDensity;
        }
        // With a tall landscape keyboard, only the highlighted field and
        // its Save button fit. Restore the guide as soon as there is room.
        bool showCard = !enteringTitle || bounds.height >= 268 * unit;
        if (card.gameObject.activeSelf != showCard) card.gameObject.SetActive(showCard);
        if (!showCard) bounds = root.rect;
        // Keep the newly saved row, including its date and rewards, visible
        // while explaining the task and its checkbox on short phones.
        compactTaskTip = Phone && (shown is "task-page-6-saved" or "task-page-7")
            && bounds.width >= 440 * unit && bounds.height < 380 * unit;
        float width = Phone ? Mathf.Min((compactTaskTip ? 500 : 412) * unit, bounds.width - 24 * unit)
            : Mathf.Min(welcome ? 940 : 660, root.rect.width - 32);
        bool equipmentGuide = shown != null && shown.StartsWith("equipment-");
        if (Phone)
        {
            dialogue.body.enableAutoSizing = true;
            dialogue.body.fontSizeMax = 15 * unit;
            dialogue.body.fontSizeMin = 12 * unit;
        }
        float height = 112 * unit;
        if (!compactTaskTip)
        {
            float textHeight = dialogue.body.GetPreferredValues(dialogue.body.text, width - (Phone ? 90 * unit : 205), Mathf.Infinity).y;
            height = Phone ? Mathf.Min(bounds.height - 24 * unit, Mathf.Max(164 * unit, textHeight + 122 * unit)) :
                Mathf.Min(root.rect.height - 32, Mathf.Max(equipmentGuide ? 280 : 260, textHeight + 150));
        }
        card.sizeDelta = new Vector2(width, height);
        if (Phone) LayoutPhoneDialogue(unit, width, height);
        bool top = false;
        bool targetInteractive = RequiresTargetClick() || (!Phone && shown == "task-page-4") || (shown == "task-page-6" && progress.taskStep != 3) || (shown != null && (shown == "focus-step-1" || shown == "focus-step-2" || shown == "focus-step-3" || shown == "focus-step-6"));
        if(spotlight) spotlight.Show(target, targetInteractive && (!IsTyping || shown == "task-page-6"), next, skip, back);
        highlight.gameObject.SetActive(target && target.gameObject.activeInHierarchy);
        if(target && target.gameObject.activeInHierarchy)
        {
            target.GetWorldCorners(corners);
            Vector2 min = root.InverseTransformPoint(corners[0]), max = root.InverseTransformPoint(corners[2]);
            highlight.anchorMin = highlight.anchorMax = root.pivot;
            float padding = manualTopic == "settings" ? 20 : 5;
            highlight.pivot = Vector2.zero; highlight.anchoredPosition = min - Vector2.one * padding;
            highlight.sizeDelta = max - min + Vector2.one * (padding * 2);
            top = min.y < -root.rect.height * .12f;
        }
        if(pointer) {
            bool point = showCard && target && target.gameObject.activeInHierarchy && (targetInteractive || RequiresTargetClick());
            pointer.gameObject.SetActive(point);
            if(point) {
                Vector2 min = root.InverseTransformPoint(corners[0]), max = root.InverseTransformPoint(corners[2]);
                bool below = min.y > root.rect.yMin + 90;
                pointer.anchorMin = pointer.anchorMax = root.pivot;
                pointer.anchoredPosition = new Vector2(Mathf.Clamp((min.x+max.x)*.5f, root.rect.xMin+40, root.rect.xMax-40), below ? min.y-40 : max.y+40);
                pointer.localRotation = Quaternion.Euler(0,0,below?0:180);
            }
        }
        RefreshInput();
        if(tasks && tasks.gameObject.activeInHierarchy && tasks.TutorialNoticeVisible) top = true;
        card.anchorMin = card.anchorMax = welcome ? new Vector2(.5f, 0) : new Vector2(1, top ? 1 : 0);
        card.pivot = welcome ? new Vector2(.5f, 0) : new Vector2(1, top ? 1 : 0);
        card.anchoredPosition = new Vector2(welcome ? 0 : -16, top ? -95 : 18);
        if(target && target.gameObject.activeInHierarchy) PlaceBesideTarget(root, bounds, width, height);
        else if (Phone)
        {
            card.anchorMin = card.anchorMax = root.pivot;
            card.pivot = new Vector2(.5f, 0);
            card.anchoredPosition = new Vector2(bounds.center.x,
                bounds.yMin + Mathf.Min(bounds.height - height - 12 * unit, 86 * unit));
        }
    }
    void LayoutPhoneDialogue(float unit, float width, float height)
    {
        var label = card.Find("Label");
        MobileTheme.Surface(card.GetComponent<Image>(), 24 * unit, Color.white);
        MobileTheme.Pill(label.GetComponent<Image>(), 26 * unit, MobileTheme.Apricot);
        dialogue.body.color = dialogue.speaker.color = TaskUIBuilder.Ink;
        dialogue.speaker.enableAutoSizing = false;
        dialogue.speaker.fontSize = (compactTaskTip ? 14 : 16) * unit;
        if (compactTaskTip)
        {
            MobilePopupLayout.Place(mentor.transform, 32 * unit, 0, 58 * unit, 78 * unit);
            MobilePopupLayout.Place(label, 10 * unit, 74 * unit, 102 * unit, 26 * unit);
            MobilePopupLayout.Place(dialogue.speaker.transform, 13 * unit, 74 * unit, 96 * unit, 26 * unit);
            MobilePopupLayout.Place(dialogue.body.transform, 122 * unit, 8 * unit, width - 138 * unit, 42 * unit);
            return;
        }
        MobilePopupLayout.Place(mentor.transform, 9 * unit, 10 * unit, 58 * unit, 78 * unit);
        MobilePopupLayout.Place(label, 68 * unit, 10 * unit, 130 * unit, 26 * unit);
        MobilePopupLayout.Place(dialogue.speaker.transform, 72 * unit, 10 * unit, 116 * unit, 26 * unit);
        MobilePopupLayout.Place(dialogue.body.transform, 70 * unit, 40 * unit, width - 90 * unit, height - 111 * unit);
    }
    void PlaceBesideTarget(RectTransform root, Rect bounds, float width, float height)
    {
        // Highlight only the checkbox, but leave its whole task readable.
        if (Phone && shown == "task-page-7")
        {
            var row = target.GetComponentInParent<TaskRowBindings>();
            if (row) ((RectTransform)row.transform).GetWorldCorners(corners);
        }
        Vector2 min = root.InverseTransformPoint(corners[0]), max = root.InverseTransformPoint(corners[2]);
        var targetRect = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        Vector2 best = default;
        float bestScore = float.PositiveInfinity;
        for(int side = compactTaskTip ? 2 : 0; side < 4; side++) {
            float gap = 24;
            // Wide task rows put the card below their pointing arrow. Reserve
            // that arrow's existing extent so it cannot cover the nameplate.
            if(pointer && pointer.gameObject.activeSelf &&
                ((side == 2 && pointer.anchoredPosition.y < min.y) || (side == 3 && pointer.anchoredPosition.y > max.y)))
                gap = Mathf.Max(gap, Mathf.Abs(pointer.anchoredPosition.y - (side == 2 ? min.y : max.y))
                    + pointer.rect.height * Mathf.Abs(pointer.localScale.y) * .5f + 12);
            Vector2 candidate = side == 0 ? new Vector2(max.x + gap, (min.y + max.y - height) * .5f)
                : side == 1 ? new Vector2(min.x - gap - width, (min.y + max.y - height) * .5f)
                : side == 2 ? new Vector2((min.x + max.x - width) * .5f, min.y - gap - height)
                : new Vector2((min.x + max.x - width) * .5f, max.y + gap);
            var position = new Vector2(Mathf.Clamp(candidate.x, bounds.xMin + 16, bounds.xMax - width - 16),
                Mathf.Clamp(candidate.y, bounds.yMin + 16, bounds.yMax - height - 16));
            var placed = new Rect(position, new Vector2(width, height));
            float overlap = Mathf.Max(0, Mathf.Min(placed.xMax, targetRect.xMax) - Mathf.Max(placed.xMin, targetRect.xMin))
                * Mathf.Max(0, Mathf.Min(placed.yMax, targetRect.yMax) - Mathf.Max(placed.yMin, targetRect.yMin));
            float score = overlap * 1000 + (position - candidate).sqrMagnitude;
            if(score < bestScore) { bestScore = score; best = position; }
        }
        card.anchorMin = card.anchorMax = root.pivot;
        card.pivot = Vector2.zero;
        card.anchoredPosition = best;
    }
    void LateUpdate()
    {
        if (Phone && helpPanel.activeSelf && tallHelp != MobileDesignTokens.IsPortrait) LayoutPhoneHelp();
        if(!panel || !panel.activeSelf) return;
        if (revealTarget && target && target.gameObject.activeInHierarchy)
        {
            revealTarget = false;
            // Settings and the backpack are scrollable on a phone. Reveal the
            // current control once, after its containing layout has been bound.
            foreach (var scroll in target.GetComponentsInParent<ScrollRect>())
            {
                if (!scroll.vertical || !scroll.content || !scroll.viewport || !target.IsChildOf(scroll.content)) continue;
                float excess = scroll.content.rect.height - scroll.viewport.rect.height;
                if (excess <= 0) continue;
                Vector2 center = scroll.viewport.InverseTransformPoint(target.TransformPoint(target.rect.center));
                scroll.StopMovement();
                scroll.verticalNormalizedPosition = Mathf.Clamp01(scroll.verticalNormalizedPosition +
                    (center.y - scroll.viewport.rect.center.y) / excess);
            }
        }
        if(shown == "task-page-6") target = progress != null && progress.taskStep == 3 ? tasks.TutorialTaskTarget(progress.taskId) : tasks.TutorialAddTarget;
        Position(shown == "task-0");
    }
    bool RequiresTargetClick() => shown == "task-open" ||
        (!Phone && shown is "task-page-0" or "task-page-1" or "task-page-2" or "task-page-3" or "task-page-8") ||
        (shown == "task-page-5" && progress.taskStep != 3 && !tasks.QuickAddInput) ||
        shown == "boss-step-2" || (!Phone && shown is "boss-step-6" or "focus-step-6");
    void Observe(Button button)
    {
        if(observedButton == button) return;
        if(observedButton) observedButton.onClick.RemoveListener(TargetPressed);
        observedButton = button;
        if(observedButton) observedButton.onClick.AddListener(TargetPressed);
    }
    void TargetPressed()
    {
        if(IsTyping) return;
        if(shown == "boss-step-6" && !bossPage.confirmation.activeSelf) return;
        if(shown == "task-page-5" && !tasks.QuickAddInput) return;
        queuedAction = shown;
    }
    void RefreshInput()
    {
        if(typingShield) { typingShield.gameObject.SetActive(IsTyping && panel.activeSelf); if(typingShield.gameObject.activeSelf)typingShield.transform.SetAsLastSibling(); }
        bool waitingForAction = RequiresTargetClick() || (shown == "task-page-6" && progress.taskStep != 3);
        next.gameObject.SetActive(!waitingForAction);
        next.interactable = !waitingForAction;
        if(back) back.gameObject.SetActive(CanGoBack);
        if (Phone)
        {
            float unit = MobileDesignTokens.Units(card);
            float edge = (compactTaskTip ? 122 : 12) * unit;
            float side = 68 * unit;
            float end = card.rect.width - 12 * unit;
            PositionPhoneAction(skip, edge, side, unit);
            if (back && back.gameObject.activeSelf)
            {
                PositionPhoneAction(back, edge + side + 6 * unit, side, unit);
                edge += side + 6 * unit;
            }
            float primary = Mathf.Min(154 * unit, end - edge - side - 6 * unit);
            PositionPhoneAction(next, end - primary, primary, unit);
        }
        else
        {
            float x = 28;
            PositionAction(back,ref x); PositionAction(next,ref x); PositionAction(skip,ref x);
        }
        Observe(RequiresTargetClick() && target ? target.GetComponent<Button>() : null);
    }
    void PositionPhoneAction(Button button, float x, float width, float unit)
    {
        if (!button || !button.gameObject.activeSelf) return;
        MobilePopupLayout.Place(button.transform, x, card.rect.height - 60 * unit, width, 48 * unit);
        MobileTheme.TintStates(button);
        MobileTheme.Pill(button.image, 48 * unit, button == next ? MobileTheme.Action : MobileTheme.Mist);
        var label = button.GetComponentInChildren<TMP_Text>();
        label.enableAutoSizing = true;
        label.fontSizeMin = 12 * unit;
        label.fontSizeMax = 15 * unit;
        TaskUIBuilder.Stretch(label.rectTransform, 3 * unit, 3 * unit);
    }
    static void PositionAction(Button button, ref float x)
    {
        if(!button || !button.gameObject.activeSelf) return;
        var rect=(RectTransform)button.transform;
        rect.anchoredPosition=new Vector2(x,rect.anchoredPosition.y);
        x+=rect.rect.width+14;
    }
    public void CompleteTyping() { if(!IsTyping)return; StopTalking();dialogue.Complete();Position(shown == "task-0"); }
    void Idle() { var animator = mentor ? mentor.CharacterAnimator : null; if(animator && animator.isActiveAndEnabled && animator.gameObject.activeInHierarchy && !animator.GetCurrentAnimatorStateInfo(0).IsName("sensei-idle")) animator.Play("sensei-idle", 0, 0); }
    void StopTalking() { SettingsAudio.Instance?.StopDialogue(this); if(typing != null) StopCoroutine(typing); typing = null; Idle(); }
    void Hide() { if(taskMenuPreview) { taskMenuPreview.Dismiss(); Destroy(taskMenuPreview.gameObject); taskMenuPreview = null; } Observe(null); queuedAction=null; if(typingShield)typingShield.gameObject.SetActive(false); if(pointer)pointer.gameObject.SetActive(false); if(ownsSettings && settings) { settings.TutorialOwnsInput=false; settings.Close(); ownsSettings=false; } if(ownsAccount && settings) { settings.TutorialOwnsInput=false; settings.Close(); ownsAccount=false; } if(leaderboard)leaderboard.TutorialOwnsInput=false; if(ownsStagePicker && bossPage) { bossPage.stagePicker.SetActive(false); ownsStagePicker=false; } if(spotlight) spotlight.Dismiss(); if(typing != null || (panel && panel.activeSelf)) StopTalking(); shown = null; target = null; if(panel) panel.SetActive(false); if(highlight) highlight.gameObject.SetActive(false); if(tasks) tasks.TutorialOwnsInput=false; }
}
