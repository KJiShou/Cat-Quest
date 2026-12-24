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
    [SerializeField] private Button dismiss;
    [SerializeField] private Button[] secondary;
    [SerializeField] private SettingsLauncher settings;
    [SerializeField] private Button settingsButton;
    [SerializeField] private TMP_Text notice;

    [SerializeField] private MobileHomeUI home;
    private bool showingDailyRewards;
    private bool revealDailyRewards;
    private bool homeFocusSetup;
    private MainMenuPage focusOrigin;
    private bool focusFromRewards;
    private CanvasGroup homeInput;
    public bool IsHomeFocusSetup => homeFocusSetup && IsPortraitPhone;
    internal bool QuickDeparture { get; private set; }
    internal MobileHomeUI FocusDepartureHome => IsHomeFocusSetup || QuickDeparture ? home : null;
    private string mobileSession;
    internal bool ShowingTraining { get; set; }

    private static float androidDensity;
    private bool compact;
    private DashboardVisibilityUI dashboard;
    private FocusStatisticsUI statistics;
    private EquipmentModalSurface[] equipmentDialogs;
    private RectTransform destinations;
    private int destinationCount;
    private RectTransform topInfo;
    private float headerWidth, headerUnits;
    private bool topInfoVisible;
    private RectTransform[] destinationRows;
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
        destinations = (RectTransform)secondary[0].transform.parent.parent;
        destinations.anchorMin = destinations.anchorMax = new Vector2(.5f, 0);
        destinations.pivot = new Vector2(.5f, 0);
        // Account sign-in and the chat client are native desktop integrations.
        // Keep their authored buttons and bindings for supported builds.
        int available = AppPlatform.WindowsDesktop ? secondary.Length : 2;
        destinationCount = available + (settingsButton ? 1 : 0);
        destinationRows = new RectTransform[destinationCount];
        headerSettingsActive = settings && settings.gameObject.activeSelf;
        for (int i = 0; i < secondary.Length; i++)
        {
            if (i < available) ArrangeDestination(secondary[i], i);
            else secondary[i].transform.parent.gameObject.SetActive(false);
        }
        if (settingsButton) ArrangeDestination(settingsButton, available);
        topInfo = navigation.pages[0].transform.parent.Find("TopInfo") as RectTransform;
        topInfoVisible = topInfo && topInfo.gameObject.activeSelf;
        SetIcon(more, navigation.taskSystem.calendar.listViewIcon.sprite);
        if (settingsButton && home) SetIcon(settingsButton, home.SettingsIcon);
        primary[0].onClick.AddListener(OpenDashboard);
        primary[1].onClick.AddListener(OpenTasks);
        primary[2].onClick.AddListener(OpenFocus);
        more.onClick.AddListener(ToggleMore);
        dismiss.onClick.AddListener(CloseMore);
        secondary[0].onClick.AddListener(OpenBoss);
        secondary[1].onClick.AddListener(OpenCatHome);
        secondary[2].onClick.AddListener(OpenLeaderboard);
        secondary[3].onClick.AddListener(OpenChat);
        if (settingsButton) settingsButton.onClick.AddListener(OpenSettings);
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
        bool next = boss || width < 600 * density || heightPixels < 480 * density;
        bool isPortrait = width < heightPixels;
        if (compact != next)
        {
            compact = next;
            sky.enabled = compact;
            clouds.color = compact ? new Color(1, 1, 1, .28f) : skyColor;
            CloseMore();
        }
        if (!compact) showingDailyRewards = false;
        if (!compact || !isPortrait) homeFocusSetup = false;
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
        if (settings && settingsButton && headerSettingsActive)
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
        if (!showBar && IsMoreOpen) CloseMore();
        if (bar.gameObject.activeSelf != showBar) bar.gameObject.SetActive(showBar);
        float height = MobileDesignTokens.DockInset(!isPortrait) * units;
        if (compact)
        {
            float dockHeight = (isPortrait ? MobileDesignTokens.BottomBarBaseHeight : 56f) * units;
            float edge = (isPortrait ? 12 : 7) * units;
            float inset = Mathf.Max(12 * units, (safeContainer.rect.width - 430 * units) * .5f);
            var low = new Vector2(inset, edge);
            var high = new Vector2(-inset, edge + dockHeight);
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
                SizeTab(more, units, dockHeight, isPortrait);
                for (int i = 0; i < destinationRows.Length; i++)
                    SizeDestination(destinationRows[i].GetComponentInChildren<SidebarNavigationButton>(true), units);
                MobileTheme.Surface(destinations.GetComponent<Image>(), 26 * units, Color.white);
                MobileTheme.Surface(noticePanel.GetComponent<Image>(), 21 * units, Color.white);
            }
            float dp = density / scale;
            int columns = Mathf.Min(3, destinationCount);
            int rowCount = Mathf.CeilToInt(destinationCount / (float)columns);
            float rowHeight = 106 * dp;
            float halfGap = 6 * dp;
            for (int i = 0; i < destinationRows.Length; i++)
            {
                var row = destinationRows[i];
                int column = i % columns;
                int index = i / columns;
                row.anchorMin = new Vector2(column / (float)columns, 1 - (index + 1) / (float)rowCount);
                row.anchorMax = new Vector2((column + 1) / (float)columns, 1 - index / (float)rowCount);
                var lower = new Vector2(column == 0 ? 2 * halfGap : halfGap, 2 * halfGap);
                var upper = new Vector2(column == columns - 1 ? -2 * halfGap : -halfGap, -2 * halfGap);
                if (row.offsetMin != lower) row.offsetMin = lower;
                if (row.offsetMax != upper) row.offsetMax = upper;
            }
            var drawerSize = new Vector2(
                Mathf.Max(1, Mathf.Min(safeContainer.rect.width - 24 * dp, 390 * dp)),
                Mathf.Max(1, Mathf.Min(rowHeight * rowCount, safeContainer.rect.height - height - 24 * dp)));
            var drawerPosition = Vector2.up * (height + MobileDesignTokens.SpacingS * dp);
            if (destinations.sizeDelta != drawerSize) destinations.sizeDelta = drawerSize;
            if (destinations.anchoredPosition != drawerPosition) destinations.anchoredPosition = drawerPosition;
        }
        ContentBottom = reserveBar ? height : keyboardInset;
        if (morePanel.activeSelf && UiInput.BackPressed) CloseMore();
        return compact;
    }

    public bool IsMoreOpen => morePanel.activeInHierarchy;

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

    private static void SetIcon(Button button, Sprite sprite)
    {
        var image = button.transform.Find("Icon").GetComponent<Image>();
        image.sprite = sprite;
        image.color = Color.white;
        image.enabled = true;
        image.preserveAspect = true;
        image.raycastTarget = false;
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

    private static void SizeDestination(SidebarNavigationButton button, float units)
    {
        var label = button.GetComponentInChildren<TMP_Text>(true);
        var icon = (RectTransform)button.transform.Find("Icon");
        icon.anchorMin = new Vector2(.14f, .415f);
        icon.anchorMax = new Vector2(.86f, .90f);
        icon.offsetMin = icon.offsetMax = Vector2.zero;
        label.alignment = TextAlignmentOptions.Center;
        label.rectTransform.anchorMin = new Vector2(.02f, .075f);
        label.rectTransform.anchorMax = new Vector2(.98f, .40f);
        label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
        MobilePopupLayout.FitText(label, 15 * units, 12 * units);
        MobileTheme.Surface(button.image, 22 * units, MobileTheme.Mist);
        if (button.TryGetComponent<Shadow>(out var shadow)) shadow.enabled = false;
        button.SetPhoneAppearance(label, MobileTheme.Mist, TaskUIBuilder.Ink);
    }

    private void ArrangeDestination(Button button, int index)
    {
        var row = (RectTransform)button.transform.parent;
        float top = 1f - (float)index / destinationCount;
        row.anchorMin = new Vector2(0, top - 1f / destinationCount);
        row.anchorMax = new Vector2(1, top);
        destinationRows[index] = row;
    }

    public RectTransform GetVisibleTarget(MainMenuPage page)
    {
        if (home && home.isActiveAndEnabled && home.GetTarget(page) is { } target) return target;
        if (!bar.gameObject.activeInHierarchy) return null;
        int index = (int)page;
        return (RectTransform)(index < primary.Length ? primary[index] : more).transform;
    }

    internal void OpenDashboard()
    {
        if (showingDailyRewards && !dashboard.PrepareToReturnToHome(OpenDashboard)) return;
        showingDailyRewards = false;
        Navigate(MainMenuPage.Dashboard);
        UpdateHome(navigation.CurrentPage);
    }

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
        if (navigation.CurrentPage == MainMenuPage.Tasks && !IsMoreOpen)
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
    private void OpenBoss() => Navigate(MainMenuPage.Boss);
    private void OpenCatHome() => Navigate(MainMenuPage.CatHome);
    private void OpenLeaderboard() => Navigate(MainMenuPage.Leaderboard);
    private void OpenChat() => Navigate(MainMenuPage.Chat);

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
        LeaveHomeFocusSetup();
        if (focusFromRewards) OpenDailyRewards();
        else if (!navigation.ShowPage(focusOrigin)) navigation.ShowPage(MainMenuPage.Dashboard);
        var target = primary[2].transform;
        if (UnityEngine.EventSystems.EventSystem.current && target && target.gameObject.activeInHierarchy)
            UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(target.gameObject);
    }

    private void Navigate(MainMenuPage page)
    {
        MobileDesignTokens.TriggerTapHaptic();
        HideNotice();
        CloseMore();
        if (navigation.CurrentPage == page) return;
        if (page == MainMenuPage.Focus && IsPortraitPhone && home)
        {
            var phase = FocusRunner.EnsureInstance().Controller.Phase;
            homeFocusSetup = phase is FocusPhase.Ready or FocusPhase.Finished or FocusPhase.Interrupted;
            focusOrigin = navigation.CurrentPage;
            focusFromRewards = showingDailyRewards;
        }
        if (!navigation.ShowPage(page)) homeFocusSetup = false;
    }

    private void OpenSettings()
    {
        MobileDesignTokens.TriggerTapHaptic();
        CloseMore();
        // The header button can be hidden on phones. The drawer remains the focus origin.
        settings.OpenFrom(more.gameObject);
    }

    private void ToggleMore()
    {
        MobileDesignTokens.TriggerTapHaptic();
        bool show = !morePanel.activeSelf;
        morePanel.SetActive(show);
        RefreshSelection(navigation.CurrentPage);
        if (show) secondary[0].Select();
    }

    private void CloseMore()
    {
        if (!morePanel.activeSelf) return;
        morePanel.SetActive(false);
        RefreshSelection(navigation.CurrentPage);
        if (more.isActiveAndEnabled) more.Select();
    }

    private void RefreshSelection(MainMenuPage page)
    {
        if (page != MainMenuPage.Focus) homeFocusSetup = QuickDeparture = false;
        UpdateHome(page);
        int index = (int)page;
        for (int i = 0; i < primary.Length; i++) primary[i].SetPageSelected(!IsMoreOpen && i == index);
        more.SetPageSelected(IsMoreOpen || index >= primary.Length);
        var menuIcon = more.transform.Find("Icon").GetComponent<Image>();
        menuIcon.color = IsMoreOpen || index >= primary.Length ? Color.white : TaskUIBuilder.Ink;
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
