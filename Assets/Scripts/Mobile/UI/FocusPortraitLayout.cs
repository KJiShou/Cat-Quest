using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Keep the authored stage clip and controls. In landscape the timer and action
// stay with the scene so the user can start without scrolling back up.
internal sealed class FocusPortraitLayout
{
    private readonly FocusPanelUI page;
    private readonly RectTransform scene, training, backing, settings, modes, picker;
    private readonly RectTransform summary, allowances, tickets, insights;
    private readonly FocusStatisticsUI statistics;
    private readonly RectTransform[] actions;
    private readonly ScrollRect scroll;
    private readonly RectTransform viewport, content;
    private readonly int questPopupIndex;
    private readonly Canvas canvas;
    private readonly MobileMainNavigation navigation;
    private readonly List<Placement> placements = new();
    private readonly List<Placement> controlPlacements = new();
    private readonly Dictionary<TMP_Text, (float size, float min, float max, bool auto)> fonts = new();
    private MobileFocusSetup setup;
    private CanvasGroup pageSurface;
    private readonly FocusScenePreview stagePreview;
    private MobileFocusTrainingUI trainingScreen;
    private MobileHomeUI departureHome;
    private readonly List<Placement> trainingPlacements = new();
    private float originalStageWidth;
    private Vector2 originalStageOffset;
    private TMP_Text stopLabel;
    private string originalStopText;
    private readonly List<Placement> setupPlacements = new();
    private readonly Dictionary<Graphic, Color> setupColors = new();
    private readonly Toggle[] modeTabs;
    private readonly List<(Graphic graphic, bool enabled)> hiddenTabGraphics = new();
    private int selectedTab;
    private string rewardHeading, tagPlaceholder;
    private ColorBlock tagFieldColors;
    private bool portrait;
    private bool lastIsPortrait;
    private int layoutState = -1;
    private float lastWidth, lastHeight, lastUnits;

    private sealed class Placement
    {
        public readonly RectTransform Rect;
        public readonly Transform Parent;
        public readonly int Index;
        private readonly Vector2 min, max, offsetMin, offsetMax, pivot;
        private readonly Vector3 scale;

        public Placement(RectTransform rect)
        {
            Rect = rect;
            Parent = rect.parent;
            Index = rect.GetSiblingIndex();
            min = rect.anchorMin;
            max = rect.anchorMax;
            offsetMin = rect.offsetMin;
            offsetMax = rect.offsetMax;
            pivot = rect.pivot;
            scale = rect.localScale;
        }

        public void Restore()
        {
            if (Rect.parent != Parent) Rect.SetParent(Parent, false);
            Rect.SetSiblingIndex(Index);
            Rect.localScale = scale;
            Rect.pivot = pivot;
            Rect.anchorMin = min;
            Rect.anchorMax = max;
            Rect.offsetMin = offsetMin;
            Rect.offsetMax = offsetMax;
        }
    }

    public FocusPortraitLayout(FocusPanelUI page, FocusScenePreview preview)
    {
        this.page = page;
        stagePreview = preview;
        scene = (RectTransform)preview.transform.parent;
        training = (RectTransform)scene.parent;
        backing = training.Find("TimerBacking") as RectTransform;
        modes = (RectTransform)page.pomodoroMode.transform.parent;
        modeTabs = new[] { page.pomodoroMode, page.stopwatchMode, page.countdownMode };
        settings = (RectTransform)modes.parent;
        picker = (RectTransform)page.questSearch.transform.parent;
        summary = (RectTransform)page.rewards.transform.parent.parent;
        allowances = (RectTransform)page.rewardAllowanceBar.transform.parent;
        tickets = (RectTransform)page.ticketProgressCard.transform;
        statistics = page.GetComponentInChildren<FocusStatisticsUI>(true);
        insights = statistics ? (RectTransform)statistics.open.transform : null;
        actions = new[] { (RectTransform)page.start.transform.parent, (RectTransform)page.endEarly.transform.parent,
            (RectTransform)page.endRest.transform.parent, (RectTransform)page.retry.transform.parent };
        canvas = page.GetComponentInParent<Canvas>().rootCanvas;
        navigation = canvas.GetComponentInChildren<MobileMainNavigation>(true);
        questPopupIndex = page.questPopup.GetSiblingIndex();

        foreach (var rect in new[] { scene, backing, page.timer.rectTransform, settings, picker, summary,
            allowances, tickets, insights, modes, (RectTransform)page.focusDurationCard.transform,
            (RectTransform)page.restDurationCard.transform })
            if (rect) placements.Add(new Placement(rect));
        foreach (var action in actions) placements.Add(new Placement(action));
        if (insights)
        {
            controlPlacements.Add(new Placement((RectTransform)insights.Find("Icon")));
            controlPlacements.Add(new Placement((RectTransform)insights.Find("Text")));
        }
        foreach (var mode in modeTabs)
        {
            controlPlacements.Add(new Placement((RectTransform)mode.transform.Find("ModeIcon")));
            controlPlacements.Add(new Placement((RectTransform)mode.transform.Find("Text")));
            controlPlacements.Add(new Placement((RectTransform)mode.transform.Find("Description")));
        }
        foreach (var value in new[] { page.fishReward, page.rewards, page.ticketReward })
            controlPlacements.Add(new Placement(value.rectTransform));
        foreach (var slider in new[] { page.focusDuration, page.restDuration })
        {
            controlPlacements.Add(new Placement((RectTransform)slider.transform.parent));
            controlPlacements.Add(new Placement((RectTransform)slider.transform));
        }
        foreach (var step in new[] { page.focusDecrease, page.focusIncrease, page.restDecrease, page.restIncrease })
        {
            controlPlacements.Add(new Placement((RectTransform)step.transform));
            controlPlacements.Add(new Placement((RectTransform)step.transform.Find("Icon")));
        }

        var container = new GameObject("Focus Controls Viewport", typeof(RectTransform),
            typeof(RectMask2D), typeof(Image), typeof(ScrollRect));
        container.layer = training.gameObject.layer;
        viewport = (RectTransform)container.transform;
        viewport.SetParent(training, false);
        container.GetComponent<Image>().color = Color.clear;
        scroll = container.GetComponent<ScrollRect>();
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.viewport = viewport;
        content = new GameObject("Focus Controls", typeof(RectTransform)).GetComponent<RectTransform>();
        content.gameObject.layer = container.layer;
        content.SetParent(viewport, false);
        content.anchorMin = Vector2.up;
        content.anchorMax = Vector2.one;
        content.pivot = new Vector2(.5f, 1);
        content.offsetMin = content.offsetMax = Vector2.zero;
        scroll.content = content;
        container.SetActive(false);
    }

    public void Update()
    {
        bool setupRequested = navigation && navigation.IsHomeFocusSetup;
        var phase = page.Controller.Phase;
        bool activeSession = phase is FocusPhase.Focusing or FocusPhase.Resting or FocusPhase.Saving;
        // A reward shortcut has no settings sheet. Hold the forest while the
        // start is saved, then take the same departure as the normal entry.
        bool quick = navigation && navigation.QuickDeparture;
        if (quick && !IsTrainingOpen && phase == FocusPhase.Saving)
        {
            HidePageSurface();
            return;
        }
        if (quick && !IsTrainingOpen && (phase != FocusPhase.Focusing || !navigation.IsCompact))
        {
            navigation.LeaveHomeFocusSetup();
            if (pageSurface) SetPageSurfaceVisible(true);
            quick = false;
        }
        // A high-density phone can cross the compact breakpoint on rotation.
        // Keep the same full-screen session independent of the setup layout.
        bool starting = phase == FocusPhase.Saving && page.Controller.OperationPending && !IsTrainingOpen;
        if (activeSession && navigation && !starting)
        {
            if (!IsTrainingOpen) OpenTraining((setupRequested || quick) && phase == FocusPhase.Focusing);
            if (IsTrainingOpen)
            {
                if (trainingPlacements.Count > 0) FitTrainingStage();
                return;
            }
        }
        else if (IsTrainingOpen) CloseTraining();
        if (setupRequested && phase is FocusPhase.Focusing or FocusPhase.Resting)
        {
            navigation.LeaveHomeFocusSetup();
            setupRequested = false;
        }
        if (setupRequested)
        {
            if (portrait) Switch(false);
            if (!IsSetupOpen) OpenSetup();
            if (setup)
            {
                setup.focusSlider.gameObject.SetActive(page.focusDurationCard.activeSelf);
                setup.rest.gameObject.SetActive(page.restDurationCard.activeSelf);
                RefreshModeTabs();
                setup.UpdateLayout();
                return;
            }
            navigation.LeaveHomeFocusSetup();
        }
        CloseSetup();

        bool compact = navigation && navigation.IsCompact;
        if (compact != portrait) Switch(compact);
        if (!portrait) return;

        bool isPortrait = navigation.IsPortraitPhone;
        float units = MobileMainNavigation.DisplayDensity / Mathf.Max(.01f, canvas.scaleFactor);
        var size = training.rect.size;
        int state = (page.focusDurationCard.activeSelf ? 1 : 0) | (page.restDurationCard.activeSelf ? 2 : 0)
            | (tickets.gameObject.activeSelf ? 4 : 0);
        if (layoutState == state && lastIsPortrait == isPortrait && Mathf.Approximately(size.x, lastWidth)
            && Mathf.Approximately(size.y, lastHeight) && Mathf.Approximately(units, lastUnits)) return;
        layoutState = state;
        lastIsPortrait = isPortrait;
        lastWidth = size.x;
        lastHeight = size.y;
        lastUnits = units;

        float gap = MobileDesignTokens.CardGap * units;
        bool pinTimer = !isPortrait && size.y >= 204 * units && size.x >= 480 * units;
        float stageWidth = Mathf.Clamp(size.x * .42f, 220 * units, 420 * units);
        float timerHeight = (pinTimer ? 54 : 68) * units;
        float actionHeight = (pinTimer ? 54 : 60) * units;
        float spacing = pinTimer ? 8 * units : gap;
        float stageBottom = pinTimer ? timerHeight + actionHeight + 3 * spacing : 0;
        if (isPortrait)
        {
            float sceneHeight = Mathf.Min(size.x * .58f, size.y * .34f, 250 * units);
            Place(scene, 0, sceneHeight, 0);
            viewport.anchorMin = Vector2.zero;
            viewport.anchorMax = Vector2.one;
            viewport.offsetMin = Vector2.zero;
            viewport.offsetMax = new Vector2(0, -sceneHeight - gap);
        }
        else
        {
            scene.anchorMin = Vector2.zero;
            scene.anchorMax = new Vector2(0, 1);
            scene.offsetMin = new Vector2(0, stageBottom);
            scene.offsetMax = new Vector2(stageWidth, 0);
            viewport.anchorMin = Vector2.zero;
            viewport.anchorMax = Vector2.one;
            viewport.offsetMin = new Vector2(stageWidth + gap, 0);
            viewport.offsetMax = Vector2.zero;
        }

        void PlaceSessionControl(RectTransform rect, float top, float height)
        {
            var parent = pinTimer ? training : content;
            if (rect.parent != parent) rect.SetParent(parent, false);
            if (pinTimer)
                MobilePopupLayout.Place(rect, spacing, size.y - stageBottom + spacing + top,
                    stageWidth - 2 * spacing, height);
            else Place(rect, top, height, gap);
        }
        if (backing) PlaceSessionControl(backing, 0, timerHeight);
        PlaceSessionControl(page.timer.rectTransform, 0, timerHeight);
        foreach (var action in actions) PlaceSessionControl(action, timerHeight + spacing, actionHeight);
        float y = pinTimer ? spacing : timerHeight + actionHeight + 2 * spacing;

        float settingsHeight = (80 + (state & 1) * 96 + ((state & 2) != 0 ? 96 : 0)) * units;
        Place(settings, y, settingsHeight, gap);
        Place(modes, 0, 68 * units, 0);
        float optionTop = 80 * units;
        if (page.focusDurationCard.activeSelf)
        {
            Place((RectTransform)page.focusDurationCard.transform, optionTop, 88 * units, 0);
            optionTop += 96 * units;
        }
        if (page.restDurationCard.activeSelf)
            Place((RectTransform)page.restDurationCard.transform, optionTop, 88 * units, 0);
        FitSlider(page.focusDuration, page.focusDecrease, page.focusIncrease, units);
        FitSlider(page.restDuration, page.restDecrease, page.restIncrease, units);
        y += settingsHeight + gap;

        Place(picker, y, 56 * units, gap);
        y += 56 * units + gap;
        Place(summary, y, 128 * units, gap);
        y += 128 * units + gap;
        Place(allowances, y, 92 * units, gap);
        y += 92 * units + gap;
        if (tickets.gameObject.activeSelf)
        {
            Place(tickets, y, 68 * units, gap);
            y += 68 * units + gap;
        }
        if (insights)
        {
            Place(insights, y, MobileDesignTokens.PrimaryButtonHeight * units, gap);
            MobilePopupLayout.Place(insights.Find("Icon"), 18 * units, 16 * units, 23 * units, 23 * units);
            y += MobileDesignTokens.PrimaryButtonHeight * units + gap;
        }
        content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, y);

        MobileTheme.Surface(training.GetComponent<Image>(), 26 * units, Color.white);
        if (backing) MobileTheme.Pill(backing.GetComponent<Image>(), timerHeight, MobileTheme.Mist);
        MobileTheme.Surface(modes.GetComponent<Image>(), 21 * units, MobileTheme.Mist);
        foreach (var mode in modeTabs)
            MobileTheme.Surface(mode.GetComponent<Image>(), 18 * units, Color.white);
        foreach (var section in new[] { allowances, tickets, insights })
            if (section) MobileTheme.Surface(section.GetComponent<Image>(), 18 * units, MobileTheme.Mist);
        foreach (var input in new[] { page.focusDurationCard, page.restDurationCard })
            StyleLength(input.transform, units);
        StyleSessionControls(units);
        foreach (var button in new[] { page.endEarly, page.endRest, page.retry })
            MobileTheme.Pill(button.image, 58 * units, button == page.endEarly ? MobileTheme.Danger : MobileTheme.Action);
        Enlarge(page.timer, MobileDesignTokens.FontTimer * units);
        page.timer.fontSizeMin = 24 * units;
        foreach (var action in actions) Enlarge(action, MobileDesignTokens.FontSubhead * units);
        foreach (var section in new[] { settings, picker, summary, allowances, tickets, insights })
            if (section) Enlarge(section, MobileDesignTokens.FontBody * units);
        MobilePopupLayout.FitText(page.rewardAllowanceLabel, 16 * units, 12 * units);
        MobilePopupLayout.FitText(page.ticketAllowanceLabel, 16 * units, 12 * units);
        foreach (var toggle in modeTabs)
        {
            var label = toggle.transform.Find("Text").GetComponent<TMP_Text>();
            var hint = toggle.transform.Find("Description").GetComponent<TMP_Text>();
            MobileTheme.Bounds(toggle.transform.Find("ModeIcon"), .32f, .60f, .68f, .97f);
            MobileTheme.Bounds(label.transform, .015f, .315f, .985f, .61f);
            MobileTheme.Bounds(hint.transform, .02f, .068f, .98f, .318f);
            label.fontSizeMin = 11 * units;
            label.fontSizeMax = 14 * units;
            hint.fontSizeMin = 10 * units;
            hint.fontSizeMax = 11 * units;
        }
    }

    private bool IsTrainingOpen => trainingScreen && trainingScreen.gameObject.activeSelf;

    private static void FitSlider(Slider slider, Button decrease, Button increase, float u)
    {
        var controls = (RectTransform)slider.transform.parent;
        Place(controls, 36 * u, 48 * u, 5 * u);
        var rail = (RectTransform)slider.transform;
        Place(rail, 17 * u, 14 * u, 49 * u);
        MobileDesignTokens.MinimumHitArea(slider.targetGraphic, 44 * u, 15 * u);
        foreach (var step in new[] { decrease, increase })
        {
            var button = (RectTransform)step.transform;
            bool plus = step == increase;
            button.anchorMin = button.anchorMax = new Vector2(plus ? 1 : 0, .5f);
            button.pivot = Vector2.one * .5f;
            button.sizeDelta = Vector2.one * (36 * u);
            button.anchoredPosition = Vector2.right * ((plus ? -24 : 24) * u);
            ((RectTransform)button.Find("Icon")).sizeDelta = new Vector2(18, plus ? 18 : 4) * u;
            MobileDesignTokens.MinimumHitArea(step.image, 48 * u, 6 * u);
        }
    }

    private static void StyleLength(Transform length, float units)
    {
        MobileTheme.Surface(length.Find("Face").GetComponent<Image>(), 18 * units, MobileTheme.Mist);
        var shade = length.Find("Shadow").GetComponent<Image>();
        MobileTheme.Surface(shade, 18 * units, MobileTheme.Shade);
    }

    private void StyleSessionControls(float unit)
    {
        MobileTheme.Pill(page.start.image, 56 * unit, MobileTheme.Action);
        MobileTheme.Pill(picker.GetComponent<Image>(), 50 * unit, MobileTheme.Mist);
        MobileTheme.Pill(page.questSearch.image, 46 * unit, page.questSearch.image.color);
        MobileTheme.Circle(page.questDropdown.image, Color.clear);
        MobileTheme.Surface(summary.Find("Face").GetComponent<Image>(), 20 * unit, Color.clear);
        MobileTheme.Surface(summary.Find("Shadow").GetComponent<Image>(), 20 * unit, Color.clear);
        foreach (var value in new[] { page.fishReward, page.rewards, page.ticketReward })
        {
            MobileTheme.Surface(value.transform.parent.GetComponent<Image>(), 20 * unit, MobileTheme.Mist);
            MobileTheme.Bounds(value.transform, .01f, .015f, .99f, .397f);
            MobilePopupLayout.FitText(value, 16 * unit, 12 * unit);
        }
    }

    private void OpenTraining(bool playDeparture)
    {
        if (!trainingScreen)
        {
            var prefab = Resources.Load<MobileFocusTrainingUI>("UI/MobileFocusTraining");
            if (!prefab) return;
            trainingScreen = Object.Instantiate(prefab, canvas.transform, false);
        }

        CloseSetup();
        if (portrait) Switch(false);
        HidePageSurface();
        departureHome = playDeparture ? navigation.FocusDepartureHome : null;
        navigation.ShowingTraining = true;
        trainingScreen.Open(page, departureHome, ShowTraining);
    }

    private void ShowTraining()
    {
        navigation.LeaveHomeFocusSetup();
        departureHome = null;
        originalStageWidth = stagePreview.horizontalHalfWidth;
        originalStageOffset = stagePreview.framingOffset;
        FitTrainingStage();
        Mount(scene, trainingScreen.scene, trainingPlacements);
        if (backing) Mount(backing, trainingScreen.timer, trainingPlacements);
        Mount(page.timer.rectTransform, trainingScreen.timer, trainingPlacements);
        if (backing)
            MobileTheme.Pill(backing.GetComponent<Image>(), trainingScreen.timer.rect.height, new Color32(255, 255, 255, 234));
        for (int i = 1; i < actions.Length; i++)
        {
            Mount(actions[i], trainingScreen.action, trainingPlacements);
            Enlarge(actions[i], 46);
        }
        var confirmation = (RectTransform)page.cancelConfirmation.transform;
        Mount(confirmation, (RectTransform)trainingScreen.transform, trainingPlacements);
        stopLabel = page.endEarly.GetComponentInChildren<TMP_Text>(true);
        originalStopText = stopLabel.text;
        stopLabel.text = "End Focus";
        foreach (var button in new[] { page.endEarly, page.endRest, page.retry })
            MobileTheme.Pill(button.image, trainingScreen.action.rect.height, Color.white);
        Enlarge(page.timer, 58);
    }

    private void FitTrainingStage()
    {
        bool narrow = MobileDesignTokens.IsPortrait;
        stagePreview.horizontalHalfWidth = narrow ? 4.5f : originalStageWidth;
        stagePreview.framingOffset = originalStageOffset + (narrow ? new Vector2(-1.8f, .85f) : Vector2.zero);
    }

    public void CloseTraining()
    {
        if (!IsTrainingOpen)
        {
            if (navigation && navigation.QuickDeparture)
            {
                navigation.LeaveHomeFocusSetup();
                if (pageSurface) SetPageSurfaceVisible(true);
            }
            return;
        }
        if (departureHome) departureHome.Cat.ResetPose();
        departureHome = null;
        navigation.LeaveHomeFocusSetup();
        navigation.ShowingTraining = false;
        page.cancelConfirmation.Dismiss();
        if (trainingPlacements.Count > 0)
        {
            Restore(trainingPlacements);
            stagePreview.horizontalHalfWidth = originalStageWidth;
            stagePreview.framingOffset = originalStageOffset;
            stopLabel.text = originalStopText;
            MobileDesignTokens.RestoreTextStyles(fonts);
        }
        trainingScreen.gameObject.SetActive(false);
        SetPageSurfaceVisible(true);
    }

    private void HidePageSurface()
    {
        if (!pageSurface) pageSurface = page.gameObject.AddComponent<CanvasGroup>();
        SetPageSurfaceVisible(false);
    }

    private void SetPageSurfaceVisible(bool visible)
    {
        pageSurface.alpha = visible ? 1 : 0;
        pageSurface.interactable = pageSurface.blocksRaycasts = visible;
    }

    private static void Restore(List<Placement> moved)
    {
        moved.Sort((left, right) => left.Index.CompareTo(right.Index));
        foreach (var placement in moved) placement.Restore();
        moved.Clear();
    }

    public bool IsSetupOpen => setup && setup.gameObject.activeSelf;

    public void SetTagListOpen(bool visible)
    {
        if (IsSetupOpen) setup.SetTagListOpen(visible);
    }

    private void OpenSetup()
    {
        if (!setup)
        {
            var prefab = Resources.Load<MobileFocusSetup>("UI/MobileFocusSetup");
            if (!prefab) return;
            setup = Object.Instantiate(prefab, canvas.transform, false);
            setup.Bind(page, navigation, canvas);
        }

        var startLabel = page.start.GetComponentInChildren<TMP_Text>(true);
        TintForSetup(page.timer, TaskUIBuilder.Ink);
        TintForSetup(startLabel, TaskUIBuilder.Ink);
        rewardHeading = page.rewardTitle.text;
        if (statistics && setup.insightsSlot)
        {
            // Keep the existing Insights action and data. Its full-screen
            // panel must sit above the setup sheet while the page is hidden.
            Mount(insights, setup.insightsSlot);
            Mount((RectTransform)statistics.panel.transform, (RectTransform)setup.transform);
            setupPlacements.Add(new Placement((RectTransform)insights.Find("Icon")));
            setupPlacements.Add(new Placement((RectTransform)insights.Find("Text")));
            MobileTheme.Pill(statistics.open.image, 52, MobileTheme.Mist);
            MobileTheme.Bounds(insights.Find("Icon"), .08f, .26f, .28f, .74f);
            MobileTheme.Bounds(insights.Find("Text"), .29f, .03f, .96f, .97f);
            Enlarge(insights.Find("Text").GetComponent<TMP_Text>(), 21);
        }
        Mount(modes, setup.modes);
        MountModeTabs();
        Mount(page.timer.rectTransform, setup.timer);
        Mount((RectTransform)page.focusDuration.transform.parent, setup.focusSlider);
        Mount((RectTransform)page.restDurationCard.transform, setup.rest);
        var restControls = (RectTransform)page.restDuration.transform.parent;
        setupPlacements.Add(new Placement(restControls));
        restControls.anchorMin = Vector2.zero;
        restControls.anchorMax = new Vector2(1, .60f);
        restControls.offsetMin = new Vector2(4, 4);
        restControls.offsetMax = new Vector2(-4, 0);
        StyleLength(page.restDurationCard.transform, 1);
        Mount(picker, setup.tagPicker);
        tagFieldColors = page.questSearch.colors;
        var pickerColors = tagFieldColors;
        pickerColors.disabledColor = Color.white;
        page.questSearch.colors = pickerColors;
        var placeholder = (TMP_Text)page.questSearch.placeholder;
        tagPlaceholder = placeholder.text;
        if (page.Controller.Options.tagNames.Count == 0) placeholder.text = "Choose a tag";
        Mount(summary, setup.rewards);
        Mount(actions[0], setup.action);
        StyleSessionControls(1.24f);
        Enlarge(startLabel, 26);
        Enlarge(placeholder, 21);
        Enlarge(page.questSearch.textComponent, 21);
        Enlarge(page.restDurationLabel, 22);
        MobileTheme.Surface(page.questPopup.GetComponent<Image>(), 28, Color.white);
        setupPlacements.Add(new Placement(page.questPopup));
        page.questPopup.SetParent(setup.transform, false);
        page.questPopup.anchorMin = page.questPopup.anchorMax = new Vector2(.5f, .5f);
        page.questPopup.pivot = new Vector2(.5f, .5f);
        page.questPopup.anchoredPosition = Vector2.zero;
        page.questPopup.sizeDelta = setup.tagListSize;
        page.rewardTitle.text = "Estimated rewards";
        Enlarge(page.timer, 62);
        foreach (var value in new[] { page.fishReward, page.rewards, page.ticketReward })
        {
            var rect = value.rectTransform;
            setupPlacements.Add(new Placement(rect));
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = new Vector2(1, .46f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            Enlarge(value, 22);
        }
        HidePageSurface();
        page.restDurationLabel.text = FocusController.FormatTime(page.Controller.RestSeconds, false);
        setup.Open();
    }

    private void MountModeTabs()
    {
        for (int i = 0; i < modeTabs.Length; i++)
        {
            var toggle = modeTabs[i];
            var tab = setup.modeTabs[i];
            TintForSetup(toggle.GetComponent<Image>(), Color.clear);
            toggle.targetGraphic = tab.face;
            Mount((RectTransform)toggle.transform.Find("ModeIcon"), tab.icon);
            Mount((RectTransform)toggle.transform.Find("Text"), tab.label);
            Enlarge(tab.label, 19);
            HideTabGraphic(toggle.graphic);
            HideTabGraphic(toggle.transform.Find("Description").GetComponent<TMP_Text>());
        }
        selectedTab = -2;
        RefreshModeTabs();
    }

    private void HideTabGraphic(Graphic graphic)
    {
        hiddenTabGraphics.Add((graphic, graphic.enabled));
        graphic.enabled = false;
    }

    private void RefreshModeTabs()
    {
        int selected = System.Array.FindIndex(modeTabs, tab => tab.isOn);
        if (selected == selectedTab) return;
        selectedTab = selected;
        for (int i = 0; i < modeTabs.Length; i++)
            setup.modeTabs[i].Refresh(i == selected);
    }

    private void TintForSetup(Graphic graphic, Color color)
    {
        setupColors.Add(graphic, graphic.color);
        graphic.color = color;
    }

    private void Mount(RectTransform control, RectTransform target)
        => Mount(control, target, setupPlacements);

    private static void Mount(RectTransform control, RectTransform target, List<Placement> moved)
    {
        moved.Add(new Placement(control));
        control.SetParent(target, false);
        control.anchorMin = Vector2.zero;
        control.anchorMax = Vector2.one;
        control.offsetMin = control.offsetMax = Vector2.zero;
    }

    public void DismissSetup()
    {
        if (IsSetupOpen) setup.Dismiss();
    }

    public void CloseSetup()
    {
        if (!IsSetupOpen) return;
        page.CloseQuests();
        if (UnityEngine.EventSystems.EventSystem.current &&
            UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject is { } selected &&
            selected.transform.IsChildOf(setup.transform))
            UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null);
        foreach (var toggle in modeTabs) toggle.targetGraphic = toggle.GetComponent<Image>();
        foreach (var (graphic, enabled) in hiddenTabGraphics) graphic.enabled = enabled;
        hiddenTabGraphics.Clear();
        Restore(setupPlacements);
        MobileDesignTokens.RestoreTextStyles(fonts);
        foreach (var entry in setupColors) entry.Key.color = entry.Value;
        setupColors.Clear();
        page.restDurationLabel.text = page.Controller.Options.restMinutes + " min";
        page.rewardTitle.text = rewardHeading;
        page.questSearch.colors = tagFieldColors;
        ((TMP_Text)page.questSearch.placeholder).text = page.Controller.Options.tagNames.Count == 0
            ? tagPlaceholder : string.Join(", ", page.Controller.Options.tagNames);
        SetPageSurfaceVisible(true);
        setup.gameObject.SetActive(false);
    }

    public void Dispose()
    {
        if (setup) Object.Destroy(setup.gameObject);
        if (trainingScreen) Object.Destroy(trainingScreen.gameObject);
    }

    private void Switch(bool enabled)
    {
        portrait = enabled;
        layoutState = -1;
        if (enabled)
        {
            viewport.gameObject.SetActive(true);
            foreach (var placement in placements)
            {
                var rect = placement.Rect;
                if (rect != scene && placement.Parent != settings) rect.SetParent(content, false);
            }
            page.questPopup.SetAsLastSibling();
            scroll.verticalNormalizedPosition = 1;
            return;
        }
        scroll.StopMovement();
        foreach (var placement in controlPlacements) placement.Restore();
        placements.Sort((left, right) => left.Index.CompareTo(right.Index));
        foreach (var placement in placements) placement.Restore();
        page.questPopup.SetSiblingIndex(questPopupIndex);
        MobileDesignTokens.RestoreTextStyles(fonts);
        viewport.gameObject.SetActive(false);
    }

    private static void Place(RectTransform rect, float top, float height, float inset)
    {
        rect.anchorMin = Vector2.up;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(inset, -top - height);
        rect.offsetMax = new Vector2(-inset, -top);
    }

    private void Enlarge(RectTransform rect, float size)
    {
        foreach (var label in rect.GetComponentsInChildren<TMP_Text>(true)) Enlarge(label, size);
    }

    private void Enlarge(TMP_Text label, float size)
        => MobileDesignTokens.EnlargeText(label, size, fonts);
}
