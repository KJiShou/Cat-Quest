using TMPro;
using UnityEngine;
using UnityEngine.UI;

// The mobile controls route to the same page and progression checks as the sidebar.
public sealed class MobileMainNavigation : MonoBehaviour
{
    [SerializeField] private MainMenuNavigation navigation;
    [SerializeField] private Canvas canvas;
    [SerializeField] private RectTransform bar;
    [SerializeField] private GameObject morePanel;
    [SerializeField] private SidebarNavigationButton[] primary;
    [SerializeField] private SidebarNavigationButton more;
    [SerializeField] private SettingsLauncher settings;
    [SerializeField] private TMP_Text notice;

    [SerializeField] private MobileHomeUI home;
    private bool showingDailyRewards;
    private bool revealDailyRewards;
    private bool homeFocusSetup;
    private CanvasGroup homeInput;
    public bool IsHomeFocusSetup => homeFocusSetup && compact;
    internal bool QuickDeparture { get; private set; }
    internal MobileHomeUI FocusDepartureHome => IsHomeFocusSetup || QuickDeparture ? home : null;
    private string mobileSession;
    internal bool ShowingTraining { get; set; }

    private static float androidDensity;
    private bool compact;
    private DashboardVisibilityUI dashboard;
    private FocusStatisticsUI statistics;
    private TutorialController tutorial;
    private EquipmentModalSurface[] equipmentDialogs;
    private RectTransform topInfo;
    private float headerWidth, headerUnits;
    private bool topInfoVisible;
    private float labelUnits;
    private bool tallDock;
    private bool headerSettingsActive;
    private Image sky, clouds;
    private Color skyColor;
    private GameObject noticePanel;
    public bool IsCompact => compact;
    public bool IsPortraitPhone => compact && Screen.safeArea.height >= Screen.safeArea.width;
    public bool IsLandscapePhone => compact && Screen.safeArea.width > Screen.safeArea.height;
    public float ContentBottom { get; private set; }
    internal RectTransform ProfileName { get; private set; }
    internal bool ShowingTaskList => navigation && navigation.CurrentPage == MainMenuPage.Tasks
        && !navigation.taskSystem.IsEditing && navigation.taskSystem.listContent.gameObject.activeInHierarchy;
    public static float DisplayDensity => androidDensity > 0 ? androidDensity : androidDensity = GetDisplayDensity();
    public static bool UseAdaptiveLayout =>
#if UNITY_EDITOR
        PreviewInEditor;
#else
        Application.platform == RuntimePlatform.Android || Application.platform == RuntimePlatform.IPhonePlayer;
#endif

#if UNITY_EDITOR
    public static bool PreviewInEditor { get; set; }
#if UNITY_ANDROID || UNITY_IOS
        = true;
#endif
#endif

    private void Awake()
    {
        if (!UseAdaptiveLayout) return;
        noticePanel = notice.transform.parent.gameObject;
        // Retain the illustrated clouds. A pale base under them keeps dark
        // text legible between cards, including at narrow portrait crops.
        var background = transform.Find("Background");
        clouds = background.Find("Image").GetComponent<Image>();
        skyColor = clouds.color;
        if (!background.TryGetComponent(out sky)) sky = background.gameObject.AddComponent<Image>();
        sky.raycastTarget = false;
        sky.color = new Color32(224, 236, 255, 255);
        sky.enabled = false;
        dashboard = navigation.pages[(int)MainMenuPage.Dashboard].GetComponent<DashboardVisibilityUI>();
        tutorial = canvas.GetComponentInChildren<TutorialController>(true);
        statistics = navigation.pages[(int)MainMenuPage.Focus].GetComponentInChildren<FocusStatisticsUI>(true);
        if (home)
        {
            if (!home.TryGetComponent(out homeInput)) homeInput = home.gameObject.AddComponent<CanvasGroup>();
            home.Bind(dashboard.character.GetComponentInChildren<CharacterHomePreview>(true), Navigate, OpenToday,
                OpenHomeSettings, OpenDailyRewards, canvas.GetComponentInChildren<MailInboxPanel>(true));
        }
        var catHome = navigation.pages[(int)MainMenuPage.CatHome];
        equipmentDialogs = canvas.GetComponentsInChildren<EquipmentModalSurface>(true);
        if (catHome && !catHome.GetComponent<EquipmentPortraitLayout>())
            catHome.AddComponent<EquipmentPortraitLayout>();
        // Keep the authored drawer in the prefab, outside the phone navigation.
        morePanel.SetActive(false);
        more.transform.parent.gameObject.SetActive(false);
        headerSettingsActive = settings && settings.gameObject.activeSelf;
        for (int i = 0; i < primary.Length; i++)
        {
            var slot = (RectTransform)primary[i].transform.parent;
            slot.anchorMin = new Vector2(i / (float)primary.Length, 0);
            slot.anchorMax = new Vector2((i + 1f) / primary.Length, 1);
        }
        topInfo = navigation.pages[0].transform.parent.Find("TopInfo") as RectTransform;
        topInfoVisible = topInfo && topInfo.gameObject.activeSelf;
        primary[0].onClick.AddListener(OpenDashboard);
        primary[1].onClick.AddListener(OpenTasks);
        primary[2].onClick.AddListener(OpenFocus);
    }

    private void OnEnable()
    {
        if (!UseAdaptiveLayout) return;
        navigation.PageChanged += RefreshSelection;
        navigation.AccessDenied += ShowNotice;
        RefreshSelection(navigation.CurrentPage);
    }

    private void OnDisable()
    {
        if (!UseAdaptiveLayout) return;
        navigation.PageChanged -= RefreshSelection;
        navigation.AccessDenied -= ShowNotice;
    }

    public bool UpdateViewport(RectTransform safeContainer)
    {
        float scale = Mathf.Max(0.01f, canvas.scaleFactor);
        float density = DisplayDensity;
        float units = density / scale;
        float width = safeContainer.rect.width * scale;
        float heightPixels = safeContainer.rect.height * scale;
        bool boss = navigation.CurrentPage == MainMenuPage.Boss;
        // Use the same phone breakpoint through rotation, including wide foldables.
        bool next = boss || Mathf.Min(width, heightPixels) < 600 * density;
        bool isPortrait = width < heightPixels;
        if (compact != next)
        {
            compact = next;
            sky.enabled = compact;
            clouds.color = compact ? new Color(1, 1, 1, .28f) : skyColor;
        }
        if (!compact) showingDailyRewards = homeFocusSetup = false;
        bool showHome = UpdateHome(navigation.CurrentPage);
        if (dashboard) dashboard.SetMobileLayout(next && !showHome, isPortrait, units);
        if (showHome) home.UpdateSafeArea();
        if (revealDailyRewards)
        {
            revealDailyRewards = false;
            if (showingDailyRewards) dashboard.RevealDailyRewards();
        }
        float keyboardHeight = MobileKeyboard.Height;
        float keyboardInset = Mathf.Max(0, keyboardHeight - Screen.safeArea.yMin) / scale;
        if (settings && headerSettingsActive)
        {
            bool showHeaderSettings = !compact;
            if (settings.gameObject.activeSelf != showHeaderSettings)
                settings.gameObject.SetActive(showHeaderSettings);
        }
        bool tasks = navigation.CurrentPage == MainMenuPage.Tasks;
        bool fullHeightTask = tasks && (navigation.taskSystem.IsEditing ||
            (navigation.taskSystem.calendar && navigation.taskSystem.calendar.NeedsFullHeightDay));
        bool showHeader = !compact || (!boss && !tasks && !showHome && navigation.CurrentPage != MainMenuPage.Focus);
        if (topInfoVisible && topInfo.gameObject.activeSelf != showHeader) topInfo.gameObject.SetActive(showHeader);
        if (topInfoVisible && showHeader && (headerWidth != width || !Mathf.Approximately(headerUnits, units)))
            FitStatusHeader(width, units);
        bool viewingStats = statistics && statistics.panel.activeInHierarchy;
        bool reserveBar = compact && !boss && !FocusDepartureHome && !ShowingTraining && !fullHeightTask && keyboardHeight <= 0;
        // The equipment popups live below the navigation in the canvas.
        // Leave their page inset intact so closing a popup keeps the scroll position.
        bool showBar = reserveBar && !viewingStats && !EquipmentDialogOpen();
        if (bar.gameObject.activeSelf != showBar) bar.gameObject.SetActive(showBar);
        float height = MobileDesignTokens.DockInset(!isPortrait) * units;
        if (compact)
        {
            float dockHeight = (isPortrait ? MobileDesignTokens.BottomBarBaseHeight : 56f) * units;
            float edge = (isPortrait ? 12 : 7) * units;
            float inset = Mathf.Max(12 * units, (safeContainer.rect.width - 430 * units) * .5f);
            bool besideInventory = !isPortrait && navigation.CurrentPage == MainMenuPage.CatHome;
            float right = inset;
            if (besideInventory)
            {
                float leftWidth = safeContainer.rect.width - EquipmentPortraitLayout.LandscapePanelWidth(safeContainer.rect.width, units) - 10 * units;
                inset = Mathf.Max(10 * units, (leftWidth - 400 * units) * .5f);
                right = safeContainer.rect.width - leftWidth + inset;
            }
            var low = new Vector2(inset, edge);
            var high = new Vector2(-right, edge + dockHeight);
            if (bar.offsetMin != low) bar.offsetMin = low;
            if (bar.offsetMax != high) bar.offsetMax = high;
            if (!Mathf.Approximately(labelUnits, units) || tallDock != isPortrait)
            {
                labelUnits = units;
                tallDock = isPortrait;
                var face = bar.GetComponent<Image>();
                MobileTheme.Pill(face, dockHeight, Color.white);
                MobileTheme.Lift(face, 3 * units);
                foreach (var button in primary) SizeTab(button, units, dockHeight, isPortrait);
                MobileTheme.Surface(noticePanel.GetComponent<Image>(), 21 * units, Color.white);
            }
        }
        ContentBottom = reserveBar ? height : keyboardInset;
        return compact;
    }

    internal bool EquipmentDialogOpen()
    {
        if (equipmentDialogs == null) return false;
        foreach (var surface in equipmentDialogs)
            if (surface && surface.isActiveAndEnabled) return true;
        return false;
    }

    private void FitStatusHeader(float pixels, float u)
    {
        headerWidth = pixels;
        headerUnits = u;
        var group = navigation.tickets.transform.parent.parent.GetComponent<HorizontalLayoutGroup>();
        var profile = group.GetComponentInChildren<CatStatusUI>(true);
        ProfileName = profile.playerName.rectTransform;
        var info = (RectTransform)profile.playerName.transform.parent;
        float width = Mathf.Min(pixels / DisplayDensity - 32, 370);
        float nameWidth = width * .395f;
        float scale = nameWidth * u / info.rect.width;
        // Reuse the authored SimpleCasual status plates and reserve a flexible
        // gap between the profile and the balances, including on large tablets.
        group.GetComponent<LayoutElement>().minWidth = 0;
        group.padding.left = group.padding.right = Mathf.RoundToInt(10 * u);
        group.spacing = 4 * u;
        group.childScaleWidth = true;
        group.transform.Find("Pet_Widget").gameObject.SetActive(false);
        group.transform.Find("Space").gameObject.SetActive(false);
        TaskUIBuilder.Flex(group.transform.Find("UserProfileGap"));
        TaskUIBuilder.Height(topInfo, 56 * u);
        var slot = profile.GetComponent<LayoutElement>();
        slot.minWidth = slot.preferredWidth = nameWidth * u;
        info.localScale = Vector3.one * scale;
        MobilePopupLayout.FitText(profile.playerName, 56, 41);
        profile.playerName.textWrappingMode = TextWrappingModes.NoWrap;
        profile.playerName.overflowMode = TextOverflowModes.Ellipsis;
        MobilePopupLayout.Place(profile.playerName.transform, 174, 0, 322, 80);
        MobilePopupLayout.Place(profile.experienceBar.transform, 130, 84, 366, 78);
        profile.experience.color = TaskUIBuilder.Ink;
        TaskUIBuilder.Stretch(profile.experience.rectTransform);
        MobilePopupLayout.FitText(profile.experience, 43, 32);
        var badge = (RectTransform)profile.level.transform.parent;
        MobilePopupLayout.Place(badge, 34, 115, 144, 62);
        TaskUIBuilder.Stretch(profile.level.rectTransform, 4, 4);
        MobilePopupLayout.FitText(profile.level, 40, 32);
        FitBalance(navigation.fishCoins, .255f, 302);
        FitBalance(navigation.tickets, .35f, 380);

        void FitBalance(TMP_Text label, float fraction, float authoredWidth)
        {
            var plate = (RectTransform)label.transform.parent;
            var layout = plate.GetComponent<LayoutElement>();
            layout.minWidth = layout.preferredWidth = authoredWidth;
            float factor = width * fraction * u / authoredWidth;
            plate.localScale = Vector3.one * factor;
            plate.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 108);
            MobileTheme.Pill(plate.GetComponent<Image>(), 108, Color.white);
            plate.GetComponent<HorizontalLayoutGroup>().enabled = false;
            var icon = (RectTransform)plate.GetChild(0);
            icon.anchorMin = icon.anchorMax = new Vector2(0, .5f);
            icon.pivot = Vector2.one * .5f;
            icon.sizeDelta = Vector2.one * 85;
            icon.anchoredPosition = Vector2.right * 56;
            TaskUIBuilder.Stretch(label.rectTransform, 100, label == navigation.tickets ? 90 : 16);
            label.alignment = TextAlignmentOptions.Center;
            label.enableAutoSizing = true;
            label.fontSizeMin = 32;
            label.fontSizeMax = 56;
            if (plate.Find("AddBossTicket") is RectTransform plus)
            {
                plus.sizeDelta = Vector2.one * 84;
                plus.anchoredPosition = Vector2.left * 54;
                MobileTheme.Circle(plus.GetComponent<Image>(), MobileTheme.Sky);
                MobileDesignTokens.MinimumHitArea(plus.GetComponent<Image>(), 48 * u / factor, 64);
            }
        }
    }

    private static void SizeTab(SidebarNavigationButton button, float units, float height, bool portrait)
    {
        var row = (RectTransform)button.transform.parent;
        row.offsetMin = new Vector2(4, 0) * units;
        row.offsetMax = new Vector2(-4, 0) * units;
        float padding = portrait ? 6 : 4;
        TaskUIBuilder.Stretch((RectTransform)button.transform, 1 * units, 1 * units, padding * units, padding * units);
        MobileTheme.Pill(button.image, height - 2 * padding * units, Color.clear);
        if (button.TryGetComponent<Shadow>(out var shadow)) shadow.enabled = false;
        var icon = (RectTransform)button.transform.Find("Icon");
        icon.anchorMin = new Vector2(.23f, .415f);
        icon.anchorMax = new Vector2(.77f, .90f);
        icon.offsetMin = icon.offsetMax = Vector2.zero;
        var label = button.GetComponentInChildren<TMP_Text>(true);
        label.rectTransform.anchorMin = new Vector2(.04f, .045f);
        label.rectTransform.anchorMax = new Vector2(.96f, .43f);
        label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
        label.enableAutoSizing = false;
        label.fontSize = (portrait ? 13.5f : 12) * units;
        button.SetPhoneAppearance(label, Color.clear, TaskUIBuilder.Ink);
    }

    public RectTransform GetVisibleTarget(MainMenuPage page)
    {
        if (home && home.isActiveAndEnabled && home.GetTarget(page) is { } target) return target;
        if (!bar.gameObject.activeInHierarchy) return null;
        int index = (int)page;
        return (RectTransform)(index >= 0 && index < primary.Length ? primary[index] : primary[0]).transform;
    }

    internal void OpenDashboard()
    {
        if (showingDailyRewards && !dashboard.PrepareToReturnToHome(OpenDashboard)) return;
        showingDailyRewards = false;
        Navigate(MainMenuPage.Dashboard);
        UpdateHome(navigation.CurrentPage);
    }

#if UNITY_ANDROID && !UNITY_EDITOR
    // A dialog that handled Back earlier in this frame must keep its parent page.
    private bool CanLeaveOnBack => compact && !TouchScreenKeyboard.visible
        && TaskDialogKeyboard.LastDismissFrame != Time.frameCount && !EquipmentDialogOpen()
        && !(tutorial && (tutorial.panel.activeInHierarchy || tutorial.helpPanel.activeInHierarchy
            || (tutorial.celebration && tutorial.celebration.IsShowing)));

    internal bool CanLeaveTasksOnBack => navigation.CurrentPage == MainMenuPage.Tasks && CanLeaveOnBack;

    private void Update()
    {
        if (!UiInput.BackPressed || !CanLeaveOnBack) return;
        if (navigation.CurrentPage == MainMenuPage.CatHome || showingDailyRewards)
            OpenDashboard();
        else if (navigation.CurrentPage == MainMenuPage.Boss)
        {
            var boss = navigation.pages[(int)MainMenuPage.Boss].GetComponent<BossPageUI>();
            var back = boss.Mobile ? boss.Mobile.back : null;
            if (back && back.IsActive() && back.IsInteractable()) back.onClick.Invoke();
        }
    }
#endif

    private bool UpdateHome(MainMenuPage page)
    {
        if (!home) return false;
        if (page != MainMenuPage.Dashboard) showingDailyRewards = false;
        bool setup = FocusDepartureHome && page == MainMenuPage.Focus;
        bool show = compact && (setup || (page == MainMenuPage.Dashboard && !showingDailyRewards));
        homeInput.interactable = !setup;
        homeInput.blocksRaycasts = !setup;
        if (home.gameObject.activeSelf == show) return show;
        dashboard.SetHomeOverlay(show);
        home.gameObject.SetActive(show);
        if (show && !setup && mobileSession != null)
        {
            var timer = FocusRunner.EnsureInstance().Controller;
            if (timer.LastResult?.id == mobileSession && !timer.OperationPending)
            {
                mobileSession = null;
                if (timer.Phase is FocusPhase.Finished or FocusPhase.Resting)
                    home.Cat.ReturnHome(timer.LastResult.status == FocusSessionStatus.Completed);
                else if (timer.Phase == FocusPhase.Interrupted)
                    ShowNotice(timer.Message);
            }
        }
        return show;
    }

    private void OpenHomeSettings()
    {
        MobileDesignTokens.TriggerTapHaptic();
        settings.OpenFrom(home.SettingsButton.gameObject);
    }

    internal void OpenDailyRewards()
    {
        MobileDesignTokens.TriggerTapHaptic();
        if (navigation.CurrentPage != MainMenuPage.Dashboard && !navigation.ShowPage(MainMenuPage.Dashboard)) return;
        revealDailyRewards = showingDailyRewards = true;
        UpdateHome(navigation.CurrentPage);
    }
    private void OpenTasks()
    {
        if (navigation.CurrentPage == MainMenuPage.Tasks)
            navigation.taskSystem.ReturnToTaskList();
        Navigate(MainMenuPage.Tasks);
    }

    private void OpenToday(string key, bool create)
    {
        Navigate(MainMenuPage.Tasks);
        if (navigation.CurrentPage == MainMenuPage.Tasks)
            StartCoroutine(navigation.taskSystem.OpenTodayWhenReady(key, create));
    }

    private void OpenFocus() => Navigate(MainMenuPage.Focus);
    internal void PrepareQuickDeparture()
    {
        if (!compact || !home || UiMotion.Reduced) return;
        QuickDeparture = true;
        UpdateHome(navigation.CurrentPage);
    }

    internal void TrackMobileSession(string id) => mobileSession = id;

    internal void LeaveHomeFocusSetup()
    {
        if (!homeFocusSetup && !QuickDeparture) return;
        QuickDeparture = false;
        homeFocusSetup = false;
        UpdateHome(navigation.CurrentPage);
    }

    internal void CloseHomeFocusSetup()
    {
        if (IsHomeFocusSetup) OpenDashboard();
    }

    private void Navigate(MainMenuPage page)
    {
        MobileDesignTokens.TriggerTapHaptic();
        HideNotice();
        if (navigation.CurrentPage != page) navigation.ShowPage(page);
    }

    private void RefreshSelection(MainMenuPage page)
    {
        // Only mount the sheet after unlock, draft and pending-save checks succeed.
        if (page != MainMenuPage.Focus) homeFocusSetup = QuickDeparture = false;
        else if (compact && home && !QuickDeparture)
        {
            var phase = FocusRunner.EnsureInstance().Controller.Phase;
            homeFocusSetup = phase is FocusPhase.Ready or FocusPhase.Finished or FocusPhase.Interrupted;
        }
        UpdateHome(page);
        int index = (int)page;
        if (index >= primary.Length) index = 0;
        for (int i = 0; i < primary.Length; i++) primary[i].SetPageSelected(i == index);
    }

    private void ShowNotice(string message)
    {
        if (!compact) return;
        notice.text = message;
        noticePanel.SetActive(true);
        CancelInvoke(nameof(HideNotice));
        Invoke(nameof(HideNotice), 3f);
    }

    internal void HideNotice()
    {
        CancelInvoke(nameof(HideNotice));
        noticePanel.SetActive(false);
    }

    private static float GetDisplayDensity()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
            using var resources = activity.Call<AndroidJavaObject>("getResources");
            using var metrics = resources.Call<AndroidJavaObject>("getDisplayMetrics");
            return Mathf.Max(.5f, metrics.Get<float>("density"));
        }
        catch (AndroidJavaException)
        {
            return Screen.dpi > 0 ? Screen.dpi / 160f : 1;
        }
#else
        return 2;
#endif
    }
}
