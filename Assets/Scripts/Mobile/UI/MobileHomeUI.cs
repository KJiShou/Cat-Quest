using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class MobileHomeUI : MonoBehaviour
{
    [SerializeField] private RectTransform safeContent;
    [SerializeField] private CharacterHomePreview forest;
    [SerializeField] private TMP_Text fishCoins, tickets;
    [SerializeField] private Button tasks, focus, boss, equipment, leaderboard, settings, dailyRewards, inbox;
    [SerializeField] private GameObject dailyRewardsBadge, inboxBadge;
    [SerializeField] private Button addTask;
    [SerializeField] private TMP_Text todayTitle, nextTask, resumeLabel, bossLabel;
    [SerializeField] private TMP_Text[] shortcutLabels;
    [SerializeField] private Image settingsIcon;
    public Sprite SettingsIcon => settingsIcon.sprite;
    private string nextTaskKey;
    private FocusController timer;
    private FocusPhase displayedPhase;
    private int displayedSecond = -1;
    private SqlitePlayerService service;
    private Rect lastSafeArea;
    private float lastUnits;
    private Vector2Int lastScreenSize;
    internal MobileHomeCat Cat { get; private set; }

    public Button SettingsButton => settings;

    public void Bind(CharacterHomePreview source, System.Action<MainMenuPage> navigate,
        System.Action<string, bool> openToday,
        UnityEngine.Events.UnityAction openSettings, UnityEngine.Events.UnityAction openDailyRewards,
        MailInboxPanel mailbox)
    {
        forest.BindSharedStageFrom(source);
        Cat = gameObject.AddComponent<MobileHomeCat>();
        Cat.Bind(forest);
        tasks.onClick.AddListener(() => openToday(nextTaskKey, false));
        addTask.onClick.AddListener(() => openToday(null, true));
        focus.onClick.AddListener(() => navigate(MainMenuPage.Focus));
        boss.onClick.AddListener(() => navigate(MainMenuPage.Boss));
        equipment.onClick.AddListener(() => navigate(MainMenuPage.CatHome));
        leaderboard.gameObject.SetActive(AppPlatform.WindowsDesktop);
        settings.onClick.AddListener(openSettings);
        dailyRewards.onClick.AddListener(openDailyRewards);
        if (mailbox) mailbox.BindMobileEntry(inbox, inboxBadge);
        else inbox.gameObject.SetActive(false);
    }

    public RectTransform GetTarget(MainMenuPage page)
    {
        Button button = page switch
        {
            // Today opens one task when it has a preview. The Tasks tour
            // needs the list, so let navigation highlight its dock button.
            MainMenuPage.Tasks => null,
            MainMenuPage.Focus => focus,
            MainMenuPage.Boss => boss,
            MainMenuPage.CatHome => equipment,
            MainMenuPage.Leaderboard => leaderboard,
            _ => null
        };
        return button && button.gameObject.activeInHierarchy ? (RectTransform)button.transform : null;
    }

    private void OnEnable()
    {
        service = GameDataManager.EnsureInstance().Service;
        timer = FocusRunner.EnsureInstance().Controller;
        displayedSecond = -1;
        RefreshTimer();
        service.Changed += Refresh;
        Refresh();
    }

    private void OnDisable()
    {
        if (service != null) service.Changed -= Refresh;
    }

    private void Refresh()
    {
        fishCoins.text = service.FishCoins.ToString();
        tickets.text = service.Tickets.ToString();
        dailyRewards.gameObject.SetActive(!service.Settings.hideDashboardDailyRewards);
        dailyRewardsBadge.SetActive(CanClaim(service.CurrentTaskGoal) || CanClaim(DailyRewardGoal.Focus25Minutes));
        bossLabel.text = service.CanAccess(ProgressionFeature.Boss) ? "Boss" : "Boss Lv.5";
        tasks.gameObject.SetActive(!service.Settings.hideDashboardTasks);
        addTask.gameObject.SetActive(tasks.gameObject.activeSelf);
        addTask.interactable = tasks.interactable = service.IsReady;
        if (!service.IsReady || !tasks.gameObject.activeSelf) return;
        var today = service.Query(TaskTab.Today);
        var first = today.Find(row => !row.Completed);
        int pending = 0;
        foreach (var row in today) if (!row.Completed) pending++;
        nextTaskKey = first?.Key;
        todayTitle.text = pending == 0 ? "Today" :
            $"Today  <size=78%><color=#32689E>{pending} left</color></size>";
        nextTask.text = first != null ? first.task.title : service.DailyGoalProgress(DailyRewardGoal.FirstQuest) > 0
            ? "All caught up!" : "Tap + to plan your day";
        nextTask.color = first != null && service.IsOverdue(first) ? TaskUIBuilder.Overdue : TaskUIBuilder.ScheduleInk;
    }

    // A running session can be reopened without starting another timer.
    private void Update() => RefreshTimer();

    private void RefreshTimer()
    {
        var phase = timer.Phase;
        bool active = phase is FocusPhase.Focusing or FocusPhase.Resting or FocusPhase.Saving;
        int second = active ? Mathf.FloorToInt((float)timer.DisplaySeconds) : 0;
        if (phase == displayedPhase && displayedSecond == second) return;
        displayedPhase = phase;
        displayedSecond = second;
        focus.gameObject.SetActive(active);
        if (!active) return;
        string label = phase == FocusPhase.Resting ? "Rest" : "Focus";
        resumeLabel.text = phase == FocusPhase.Saving ? "Saving…" :
            label + "  " + FocusController.FormatTime(timer.DisplaySeconds, timer.CountsUp);
    }

    private bool CanClaim(DailyRewardGoal goal) => service.IsReady &&
        service.DailyGoalProgress(goal) >= TaskService.DailyGoalTarget(goal) && !service.DailyGoalClaimed(goal);

    public void UpdateSafeArea()
    {
        var screenSize = new Vector2Int(Screen.width, Screen.height);
        var safe = Screen.safeArea;
        float u = MobileDesignTokens.Units(safeContent);
        if (screenSize.x <= 0 || screenSize.y <= 0 || safe.width <= 0 || safe.height <= 0 ||
            (screenSize == lastScreenSize && safe == lastSafeArea && Mathf.Approximately(u, lastUnits))) return;
        lastScreenSize = screenSize;
        lastSafeArea = safe;
        lastUnits = u;
        var parent = (RectTransform)transform.parent;
        var canvas = GetComponentInParent<Canvas>().rootCanvas;
        var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        var screen = (RectTransform)transform;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, Vector2.zero, camera, out var min);
        RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, screenSize, camera, out var max);
        screen.offsetMin = min - parent.rect.min;
        screen.offsetMax = max - parent.rect.max;
        safeContent.anchorMin = new Vector2(safe.xMin / screenSize.x, safe.yMin / screenSize.y);
        safeContent.anchorMax = new Vector2(safe.xMax / screenSize.x, safe.yMax / screenSize.y);

        float width = safe.width / MobileMainNavigation.DisplayDensity;
        float height = safe.height / MobileMainNavigation.DisplayDensity;
        bool wide = width > height;
        var hud = (RectTransform)settings.transform.parent;
        float hudHeight = 58;
        hud.anchorMin = Vector2.up;
        hud.anchorMax = Vector2.one;
        hud.offsetMin = Vector2.down * ((hudHeight + 6) * u);
        hud.offsetMax = Vector2.down * (6 * u);
        LayoutHeader(hud, width, u);

        float side = wide ? Mathf.Clamp(height * .18f, 54, 68) : Mathf.Clamp(width * .19f, 62, 72);
        float top = hudHeight + (wide ? 10 : 21);
        PlaceShortcut(equipment, false, false);
        PlaceShortcut(boss, false, true);
        PlaceShortcut(inbox, true, false);
        PlaceShortcut(dailyRewards, true, true);
        foreach (var label in shortcutLabels)
        {
            MobilePopupLayout.FitText(label, Mathf.Min(14, side * .215f) * u, 10 * u);
            MobileTheme.Pill(label.transform.parent.Find("Caption").GetComponent<Image>(),
                side * .2772f * u, new Color32(20, 45, 77, 245));
        }

        float bottom = MobileDesignTokens.DockInset(wide) + (wide ? 5 : 7);
        float cardHeight = wide ? 64 : 76;
        float right = wide ? Mathf.Max(14, width - Mathf.Clamp(width * .47f, 274, 342) - 14) : 14;
        var card = (RectTransform)tasks.transform;
        card.anchorMin = Vector2.zero;
        card.anchorMax = Vector2.right;
        card.offsetMin = new Vector2(14, bottom) * u;
        card.offsetMax = new Vector2(-right, bottom + cardHeight) * u;
        MobileTheme.Surface(todayTitle.transform.parent.GetComponent<Image>(), 25 * u, Color.white);
        MobileTheme.Pill(resumeLabel.transform.parent.GetComponent<Image>(), 48 * u, Color.white);
        var add = (RectTransform)addTask.transform;
        add.sizeDelta = Vector2.one * (48 * u);
        add.anchoredPosition = new Vector2(-right - (wide ? 9 : 12), bottom + cardHeight * .5f) * u;
        var resume = (RectTransform)focus.transform;
        bool beside = wide && right >= 184;
        resume.sizeDelta = new Vector2(164, 48) * u;
        resume.anchoredPosition = new Vector2(wide ? width * .5f - 96 : 0,
            beside ? bottom + 8 : bottom + (tasks.gameObject.activeSelf ? cardHeight + 10 : 0)) * u;
        MobilePopupLayout.FitText(todayTitle, 19 * u, 15 * u);
        nextTask.fontSize = 15 * u;
        resumeLabel.fontSize = 16 * u;

        void PlaceShortcut(Button button, bool atRight, bool second)
        {
            var rect = (RectTransform)button.transform;
            rect.anchorMax = rect.anchorMin = rect.pivot = atRight ? Vector2.one : Vector2.up;
            rect.sizeDelta = Vector2.one * (side * u);
            float x = 9 + (wide && second ? side + 9 : 0);
            float y = top + (!wide && second ? side + 14 : 0);
            rect.anchoredPosition = new Vector2(atRight ? -x : x, -y) * u;
        }
    }

    private void LayoutHeader(RectTransform hud, float width, float u)
    {
        // Keep the avatar and text at the same physical size after rotation.
        // Only the space between the profile and currency plates should grow.
        var profile = GetComponent<CatStatusUI>();
        float end = Mathf.Min(192, width * .49f);
        var name = profile.playerName.transform.parent;
        var xp = profile.experience.transform.parent;
        MobilePopupLayout.Place(hud.Find("Avatar Slot"), 10 * u, 0, 50 * u, 50 * u);
        MobilePopupLayout.Place(name, 36 * u, 3 * u, (end - 36) * u, 25 * u);
        MobilePopupLayout.Place(xp, 40 * u, 27 * u, (end - 34) * u, 20 * u);
        MobilePopupLayout.Place(profile.level.transform.parent, 17 * u, 39 * u, 43 * u, 18 * u);
        TaskUIBuilder.Stretch(profile.playerName.rectTransform, 25 * u, 8 * u);
        TaskUIBuilder.Stretch(profile.experience.rectTransform, 21 * u, 6 * u);
        TaskUIBuilder.Stretch((RectTransform)profile.experienceBar.transform, 14 * u, 4 * u, 3 * u, 3 * u);
        MobilePopupLayout.FitText(profile.playerName, 17 * u, 12 * u);
        MobilePopupLayout.FitText(profile.experience, 12 * u, 10 * u);
        MobilePopupLayout.FitText(profile.level, 12 * u, 9 * u);
        profile.playerName.overflowMode = TextOverflowModes.Ellipsis;
        profile.playerName.textWrappingMode = TextWrappingModes.NoWrap;
        float balanceWidth = Mathf.Min(120, width - end - 78);
        Balance(fishCoins, 3);
        Balance(tickets, 30);
        MobilePopupLayout.Place(settings.transform, (width - 52) * u, 8 * u, 40 * u, 40 * u);
        var face = settings.GetComponent<Image>();
        MobileTheme.Circle(face, Color.white);
        MobileTheme.Bounds(settingsIcon.transform, .16f, .16f, .84f, .84f);
        MobileDesignTokens.MinimumHitArea(face, 48 * u, 4 * u);

        void Balance(TMP_Text value, float y)
        {
            var plate = value.transform.parent;
            MobilePopupLayout.Place(plate, (width - 60 - balanceWidth) * u, y * u, balanceWidth * u, 24 * u);
            MobilePopupLayout.Place(plate.Find("Icon"), 6 * u, 2 * u, 20 * u, 20 * u);
            TaskUIBuilder.Stretch(value.rectTransform, 29 * u, 9 * u);
            MobilePopupLayout.FitText(value, 15 * u, 11 * u);
        }
    }
}
