using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// The task presenter owns browsing and settlement. This prefab only arranges phone controls.
public sealed class PhoneTaskControls : MonoBehaviour
{
    public Button searchToggle, more, add, home, backdrop, tags, history;
    public RectTransform menu;
    public GameObject rowTemplate;
    public PhoneTaskEmptyState emptyTemplate;
    TaskSystemUI owner;
    readonly RectTransform[] dots = new RectTransform[3];
    TaskDialogKeyboard menuKeyboard;
    RectTransform searchBox, viewBar, switchFrame;
    TMP_Text pageTitle;
    Transform headingIcon;
    Image searchIcon;
    Image listFrame, filterFace;
    Sprite magnifier;
    TaskTabsLayout tabsLayout;
    LayoutElement headingLayout, headingRow, filterLayout, viewLayout;
    Vector2 viewHeight;
    readonly List<System.Action> restore = new();
    Vector2 rowHeights, filterWidths;
    float headingWidth,headingMin;
    bool portrait, searching;
    bool inlineToolbar;
    RectTransform toolbar;
    Transform listPanel;
    int toolbarIndex;
    float toolbarWidth, toolbarFlex;
    float units;
    readonly Dictionary<TMP_Text,(float size,float min,float max,bool auto)> headingStyle = new();
    public bool Active => portrait;
    public bool MenuOpen => backdrop.gameObject.activeInHierarchy;
    public bool TypingQuickTitle => portrait && owner.QuickAddInput && MobileKeyboard.Height > 0;

    public void Bind(TaskSystemUI tasks)
    {
        owner = tasks;
        menuKeyboard = backdrop.gameObject.AddComponent<TaskDialogKeyboard>();
        more.GetComponentInChildren<TMP_Text>(true).enabled = false;
        for (int i = 0; i < dots.Length; i++)
        {
            var dot = TaskUIBuilder.Rect(more.transform, "Dot");
            var face = dot.gameObject.AddComponent<Image>();
            face.raycastTarget = false;
            MobileTheme.Circle(face, TaskUIBuilder.Ink);
            dots[i] = dot;
        }
        headingLayout = owner.listHeading.GetComponent<LayoutElement>();
        headingRow = owner.listHeading.transform.parent.GetComponent<LayoutElement>();
        this.toolbar = (RectTransform)headingRow.transform;
        listPanel = this.toolbar.parent;
        toolbarIndex = this.toolbar.GetSiblingIndex();
        toolbarWidth = headingRow.preferredWidth;
        toolbarFlex = headingRow.flexibleWidth;
        rowHeights = new Vector2(headingRow.minHeight,headingRow.preferredHeight);
        filterLayout = owner.filterButton.GetComponent<LayoutElement>();
        filterWidths = new Vector2(filterLayout.minWidth,filterLayout.preferredWidth);
        headingWidth = headingLayout.preferredWidth;
        headingMin = headingLayout.minWidth;
        tabsLayout = tasks.tabButtons[0].GetComponentInParent<TaskTabsLayout>(true);
        var toolbar = tasks.filterButton.transform.parent;
        var space = toolbar.GetComponent<LayoutElement>();
        float min = space.minWidth, preferred = space.preferredWidth, flex = space.flexibleWidth;
        restore.Add(() => { space.minWidth = min; space.preferredWidth = preferred; space.flexibleWidth = flex; });
        searchBox = (RectTransform)tasks.search.transform.parent;
        headingIcon = owner.listHeading.transform.parent.Find("RawImage");
        searchIcon = searchToggle.transform.Find("Icon").GetComponent<Image>();
        magnifier = searchIcon.sprite;
        viewBar = (RectTransform)tasks.calendar.listMode.transform.parent;
        viewLayout = viewBar.GetComponent<LayoutElement>();
        viewHeight = new Vector2(viewLayout.minHeight, viewLayout.preferredHeight);
        pageTitle = viewBar.Find("Title").GetComponent<TMP_Text>();
        switchFrame = (RectTransform)viewBar.Find("ModeSwitchFrame");
        foreach (var view in new[] { owner.calendar.calendarMode, owner.calendar.listMode })
            if (view.TryGetComponent<ControlHint>(out var hint)) hint.enabled = false;
        listFrame = transform.parent.Find("background").GetComponent<Image>();
        filterFace = owner.filterButton.transform.GetChild(0).GetComponent<Image>();
        Capture((RectTransform)filterFace.transform.Find("Icon"));
        CaptureFace(filterFace);
        CaptureFace(switchFrame.GetComponent<Image>());
        CaptureFace(owner.calendar.listMode.image);
        CaptureFace(owner.calendar.calendarMode.image);
        CaptureFace(owner.search.GetComponent<Image>());
        CaptureFace(owner.search.transform.Find("InnerFrame").GetComponent<Image>());
        var page = owner.GetComponent<VerticalLayoutGroup>();
        float gap = page.spacing;
        float pad = page.padding.top;
        float labelHeight = owner.listHeading.rectTransform.sizeDelta.y;
        restore.Add(() =>
        {
            page.spacing = gap;
            page.padding.top = Mathf.RoundToInt(pad);
            owner.listHeading.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, labelHeight);
            listFrame.enabled = true;
        });
        Capture(pageTitle.rectTransform);
        Capture(switchFrame);
        Capture((RectTransform)tasks.calendar.listMode.transform);
        Capture((RectTransform)tasks.calendar.calendarMode.transform);
        Capture(tasks.calendar.listViewIcon.rectTransform);
        Capture(tasks.calendar.calendarViewIcon.rectTransform);
        Capture((RectTransform)tasks.search.transform);
        float oldSearchHeight = searchBox.sizeDelta.y;
        var searchLayout = searchBox.GetComponent<LayoutElement>();
        var searchWidths = new Vector3(searchLayout.minWidth, searchLayout.preferredWidth, searchLayout.flexibleWidth);
        var wrap = owner.listHeading.textWrappingMode;
        restore.Add(() => {
            searchLayout.minWidth = searchWidths.x;
            searchLayout.preferredWidth = searchWidths.y;
            searchLayout.flexibleWidth = searchWidths.z;
            owner.listHeading.textWrappingMode = wrap;
        });
        restore.Add(() => searchBox.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, oldSearchHeight));
        searchToggle.transform.SetParent(toolbar,false);
        searchToggle.transform.SetSiblingIndex(tasks.filterButton.transform.GetSiblingIndex());
        more.transform.SetParent(toolbar,false);
        home.transform.SetParent(viewBar,false);
        add.transform.SetParent(viewBar,false);
        searchToggle.onClick.AddListener(() => SetSearch(!searching));
        more.onClick.AddListener(OpenMenu);
        backdrop.onClick.AddListener(() => CloseMenu(true));
        tags.onClick.AddListener(() => Choose(TaskTab.Tags));
        history.onClick.AddListener(() => Choose(TaskTab.History));
        add.onClick.AddListener(tasks.BeginAdd);
        home.onClick.AddListener(tasks.ReturnToTaskList);
        SetVisible(false);
    }

    void CaptureFace(Image image)
    {
        var sprite = image.sprite;
        var color = image.color;
        var type = image.type;
        var scale = image.pixelsPerUnitMultiplier;
        var preserve = image.preserveAspect;
        var padding = image.raycastPadding;
        restore.Add(() =>
        {
            image.sprite = sprite;
            image.type = type;
            image.color = color;
            image.pixelsPerUnitMultiplier = scale;
            image.preserveAspect = preserve;
            image.raycastPadding = padding;
        });
    }

    void Capture(RectTransform rect)
    {
        var min = rect.anchorMin;
        var max = rect.anchorMax;
        var pivot = rect.pivot;
        var size = rect.sizeDelta;
        var point = rect.anchoredPosition;
        restore.Add(() => {
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.pivot = pivot;
            rect.sizeDelta = size;
            rect.anchoredPosition = point;
        });
    }

    public void Present(bool enabled, float scale, bool list)
    {
        if (enabled != portrait)
        {
            portrait = enabled;
            SetVisible(enabled);
            tabsLayout.SetPhone(enabled);
            owner.calendar.RefreshViewButtons();
        }
        // Fit the toolbar beside the tabs even when a landscape cutout reduces the safe width.
        // A third header row leaves less than one task visible on short phones.
        const float inlineWidth = 248 + 3 * 76 + 24; // Toolbar, tabs and outer padding in dp.
        bool inline = enabled && Screen.safeArea.width > Screen.safeArea.height &&
            Screen.safeArea.width >= inlineWidth * MobileMainNavigation.DisplayDensity;
        if (inlineToolbar != inline)
        {
            inlineToolbar = inline;
            toolbar.SetParent(inline ? tabsLayout.transform.parent : listPanel, false);
            if (!inline) toolbar.SetSiblingIndex(toolbarIndex);
            headingRow.preferredWidth = toolbarWidth;
            headingRow.flexibleWidth = toolbarFlex;
            units = 0;
            ShowSearch(searching);
        }
        if (!enabled) return;
        bool detail = !list && !owner.calendar.Active;
        bool showAdd = list && owner.CurrentTab != TaskTab.History && !owner.QuickAddInput;
        bool typingSearch = (owner.search.isFocused || owner.calendar.search.isFocused) && MobileKeyboard.Height > 0;
        viewBar.gameObject.SetActive(!owner.IsEditing && !owner.calendar.NeedsFullHeightDay && !TypingQuickTitle && !typingSearch);
        toolbar.gameObject.SetActive(!TypingQuickTitle);
        add.gameObject.SetActive(showAdd);
        home.gameObject.SetActive(detail);
        switchFrame.gameObject.SetActive(!detail);
        owner.calendar.listMode.gameObject.SetActive(!detail);
        owner.calendar.calendarMode.gameObject.SetActive(!detail);
        pageTitle.text = detail ? "Task details" : owner.calendar.Active ? "Calendar" : "Tasks";
        if (list && !searching && !string.IsNullOrEmpty(owner.search.text)) ShowSearch(true);
        if (!Mathf.Approximately(units,scale))
        {
            units = scale;
            var page = owner.GetComponent<VerticalLayoutGroup>();
            page.spacing = (MobileDesignTokens.IsPortrait ? 7 : 3) * units;
            page.padding.top = Mathf.RoundToInt((MobileDesignTokens.IsPortrait ? 8 : 2) * units);
            listFrame.enabled = false;
            MobileDesignTokens.EnlargeText(pageTitle, 25*units, headingStyle);
            MobileDesignTokens.EnlargeText(owner.listHeading, 17*units, headingStyle);
            owner.listHeading.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 34 * units);
            viewLayout.minHeight = viewLayout.preferredHeight = 56*units;
            TaskUIBuilder.Flex(owner.filterButton.transform.parent);
            TaskUIBuilder.Flex(searchBox);
            headingLayout.minWidth = headingLayout.preferredWidth = 110*units;
            if (inlineToolbar)
            {
                headingRow.preferredWidth = 248 * units;
                headingRow.flexibleWidth = 0;
                headingLayout.minWidth = headingLayout.preferredWidth = 94 * units;
            }
            owner.listHeading.textWrappingMode = TextWrappingModes.NoWrap;
            headingRow.minHeight = Mathf.Max(rowHeights.x,52*units);
            headingRow.preferredHeight = Mathf.Max(rowHeights.y,52*units);
            filterLayout.minWidth = filterLayout.preferredWidth = 48*units;
            SizeButton(searchToggle,48);
            SizeButton(more,48);
            MobileTheme.Pill(switchFrame.GetComponent<Image>(), 50 * units, Color.white);
            MobileTheme.Circle(add.image, MobileTheme.Action, true);
            MobileTheme.Circle(home.image, Color.white);
            MobileTheme.Circle(searchToggle.image, Color.clear);
            MobileTheme.Circle(filterFace, Color.clear);
            var funnel = (RectTransform)filterFace.transform.Find("Icon");
            Box(funnel, .5f, 0, 23);
            MobileDesignTokens.MinimumHitArea(filterFace, 48 * units, 6 * units);
            MobileTheme.Circle(more.image, Color.clear);
            MobileTheme.Pill(owner.search.GetComponent<Image>(), 44 * units, Color.white);
            MobileTheme.Pill(owner.search.transform.Find("InnerFrame").GetComponent<Image>(), 42 * units, Color.white);
            MobileTheme.Surface(menu.GetComponent<Image>(), 20 * units, Color.white);
            MobileTheme.Pill(tags.image, 44 * units, MobileTheme.Mist);
            MobileTheme.Pill(history.image, 44 * units, MobileTheme.Mist);
            Box((RectTransform)add.transform, 1, -26, 48);
            Box((RectTransform)home.transform, 0, 24, 48);
            searchBox.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 46*units);
            TaskUIBuilder.Stretch((RectTransform)owner.search.transform, 3*units, 3*units, 2*units, 2*units);
            foreach(var icon in new[]{owner.calendar.listViewIcon,owner.calendar.calendarViewIcon})
                Box(icon.rectTransform, .5f, 0, 23);
            menu.sizeDelta = new Vector2(154,112)*units;
            MobilePopupLayout.Place(tags.transform, 6 * units, 6 * units, 142 * units, 48 * units);
            MobilePopupLayout.Place(history.transform, 6 * units, 58 * units, 142 * units, 48 * units);
            MobileTheme.Lift(menu.GetComponent<Image>(), 3 * units);
            foreach(var label in menu.GetComponentsInChildren<TMP_Text>(true)) label.fontSize = 17*units;
            for (int i = 0; i < dots.Length; i++)
                Box(dots[i], .5f, (i - 1) * 9, 5.5f);
        }
        float right = showAdd ? 60 : 2;
        Box(switchFrame, 1, -right-50, 50, 100);
        Box((RectTransform)owner.calendar.listMode.transform, 1, -right-74, 42);
        Box((RectTransform)owner.calendar.calendarMode.transform, 1, -right-26, 42);
        Box(pageTitle.rectTransform, 0, detail ? 134 : 66, 48, detail ? 170 : 122);
        if(MenuOpen) PositionMenu();
    }

    void Box(RectTransform rect, float anchor, float x, float height, float width = 0)
    {
        rect.pivot = Vector2.one * .5f;
        rect.anchorMin = rect.anchorMax = new Vector2(anchor,.5f);
        rect.anchoredPosition = new Vector2(x * units, 0);
        rect.sizeDelta = new Vector2(width > 0 ? width : height, height) * units;
    }

    void SizeButton(Button button,float dp)
    {
        var rect = (RectTransform)button.transform;
        rect.sizeDelta = Vector2.one * (dp*units);
        var layout = button.GetComponent<LayoutElement>();
        layout.minWidth = layout.preferredWidth = dp*units;
    }
    void SetVisible(bool value)
    {
        searchToggle.gameObject.SetActive(value);
        more.gameObject.SetActive(value);
        home.gameObject.SetActive(false);
        add.gameObject.SetActive(value);
        if (!value) {
            foreach(var reset in restore) reset();
            viewLayout.minHeight = viewHeight.x;
            viewLayout.preferredHeight = viewHeight.y;
            viewBar.gameObject.SetActive(true);
            toolbar.gameObject.SetActive(true);
            switchFrame.gameObject.SetActive(true);
            owner.calendar.listMode.gameObject.SetActive(true);
            owner.calendar.calendarMode.gameObject.SetActive(true);
            pageTitle.text = "Tasks";
            MobileDesignTokens.RestoreTextStyles(headingStyle);
            headingRow.minHeight = rowHeights.x;
            headingRow.preferredHeight = rowHeights.y;
            filterLayout.minWidth = filterWidths.x;
            filterLayout.preferredWidth = filterWidths.y;
            headingLayout.preferredWidth = headingWidth;
            headingLayout.minWidth = headingMin;
            units = 0;
        }
        ShowSearch(false);
        CloseMenu(false);
    }
    void ShowSearch(bool value)
    {
        searching=value;
        searchBox.gameObject.SetActive(!portrait || value);
        owner.listHeading.gameObject.SetActive(!value);
        headingIcon.gameObject.SetActive(!value && (!portrait || !inlineToolbar && Screen.safeArea.width >= MobileMainNavigation.DisplayDensity*350));
        if (portrait) {
            owner.filterButton.gameObject.SetActive(!value);
            more.gameObject.SetActive(!value);
        }
        else owner.filterButton.gameObject.SetActive(true);
        searchIcon.sprite = value ? owner.calendar.clear.transform.Find("ActionIcon").GetComponent<Image>().sprite : magnifier;
    }
    public void ClearSearch()
    {
        owner.search.DeactivateInputField();
        owner.search.SetTextWithoutNotify("");
        ShowSearch(false);
    }
    internal bool CloseSearchIfOpen()
    {
        if (!searching) return false;
        SetSearch(false);
        return true;
    }
    void SetSearch(bool value)
    {
        CloseMenu(false);
        ShowSearch(value);
        if(value) {owner.search.Select(); owner.search.ActivateInputField();}
        else {owner.search.DeactivateInputField(); owner.search.text = ""; searchToggle.Select();}
    }
    void OpenMenu()
    {
        if(MenuOpen) {CloseMenu(true);return;}
        backdrop.gameObject.SetActive(true);
        PositionMenu();
        tags.GetComponentInChildren<TMP_Text>().color = owner.CurrentTab == TaskTab.Tags ? TaskUIBuilder.Blue : TaskUIBuilder.Ink;
        history.GetComponentInChildren<TMP_Text>().color = owner.CurrentTab == TaskTab.History ? TaskUIBuilder.Blue : TaskUIBuilder.Ink;
        if (UnityEngine.EventSystems.EventSystem.current)
            UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null);
        menuKeyboard.Open(new[] { tags, history }, () => CloseMenu(true), focusFirst: false);
    }
    void PositionMenu()
    {
        var button = (RectTransform)more.transform;
        bool shortScreen = Screen.safeArea.height / MobileMainNavigation.DisplayDensity < 330;
        menu.position = button.TransformPoint(new Vector3(button.rect.xMax, button.rect.yMin + (shortScreen ? 10 : -2) * units));
    }
    void Choose(TaskTab tab)
    {
        CloseMenu(true);
        owner.SelectTab(tab);
    }
    public void CloseMenu(bool restoreFocus)
    {
        if(!backdrop || !backdrop.gameObject.activeSelf) return;
        backdrop.gameObject.SetActive(false);
        if (restoreFocus && more.isActiveAndEnabled && UnityEngine.InputSystem.Keyboard.current is { } keyboard &&
            (keyboard.escapeKey.wasPressedThisFrame || keyboard.enterKey.wasPressedThisFrame ||
             keyboard.spaceKey.wasPressedThisFrame))
            more.Select();
    }
    void OnDisable(){ CloseMenu(false); }
}
