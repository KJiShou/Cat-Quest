using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Visibility affects presentation only. Hidden Focus/reward cards do not stop domain services.
public sealed class DashboardVisibilityUI : MonoBehaviour
{
    public GameObject tasks, dailyRewards, focus, ranking, character, topRow, bottomRow, emptyState;
    SqlitePlayerService service;
    int applied = -1;
    bool homeOverlay;
    VerticalLayoutGroup layout;
    LayoutElement bottomSizing;
    bool originalExpand;
    float originalFlex;
    ScrollRect portraitScroll;
    GameObject[] cards;
    Transform[] originalParents;
    int[] originalOrder;
    LayoutElement[] cardSizing;
    float[] originalHeights;
    bool portrait;
    bool mobilePortrait = true;
    float layoutUnits;
    HorizontalLayoutGroup landscapeRow;
    VerticalLayoutGroup landscapeLeft, landscapeRight, verticalCards;
    readonly System.Collections.Generic.Dictionary<TMP_Text, (float size, float min, float max, bool auto)> fonts = new();
    static readonly float[] PortraitHeights = { 250, 220, 316, 130, 150 };
    static readonly float[] LandscapeHeights = { 202, 168, 300, 130, 125 };

    void Awake()
    {
        layout = GetComponent<VerticalLayoutGroup>();
        bottomSizing = bottomRow.GetComponent<LayoutElement>();
        originalExpand = layout.childForceExpandHeight;
        originalFlex = bottomSizing.flexibleHeight;
    }

    void OnEnable()
    {
        service = GameDataManager.EnsureInstance().Service;
        service.Changed += Refresh;
        applied = -1;
        Refresh();
    }
    void OnDisable()
    {
        if (service != null) service.Changed -= Refresh;
        layout.childForceExpandHeight = originalExpand;
        bottomSizing.flexibleHeight = originalFlex;
    }
    public void SetHomeOverlay(bool visible)
    {
        homeOverlay = visible;
        if (isActiveAndEnabled)
        {
            applied = -1;
            Refresh();
        }
    }

    public void RevealDailyRewards()
    {
        if (!portraitScroll || !dailyRewards.activeInHierarchy) return;
        var content = portraitScroll.content;
        LayoutRebuilder.ForceRebuildLayoutImmediate(content);
        float travel = content.rect.height - portraitScroll.viewport.rect.height;
        if (travel <= 0) return;
        var target = (RectTransform)dailyRewards.transform;
        float top = content.InverseTransformPoint(target.TransformPoint(new Vector3(0, target.rect.yMax))).y;
        portraitScroll.verticalNormalizedPosition = 1 - Mathf.Clamp01((content.rect.yMax - top) / travel);
    }

    public bool PrepareToReturnToHome(System.Action retry)
    {
        var taskCard = tasks.GetComponentInChildren<DashboardTasksUI>();
        return !taskCard || taskCard.PrepareToLeavePage(retry);
    }

    void Refresh()
    {
        var saved = service.Settings;
        int mask = (saved.hideDashboardTasks ? 1 : 0) | (saved.hideDashboardDailyRewards ? 2 : 0)
            | (saved.hideDashboardFocus ? 4 : 0) | (saved.hideDashboardRanking ? 8 : 0) | (saved.hideDashboardCharacter ? 16 : 0);
        if (mask == applied) return;
        applied = mask;
        // On a phone, Home owns the task summary. Opening Rewards explicitly
        // must work even when the player has hidden its Home shortcut.
        tasks.SetActive(!portrait && !saved.hideDashboardTasks);
        dailyRewards.SetActive(portrait || !saved.hideDashboardDailyRewards);
        focus.SetActive(!saved.hideDashboardFocus);
        ranking.SetActive(!saved.hideDashboardRanking && !MobileMainNavigation.UseAdaptiveLayout);
        character.SetActive(!portrait && !homeOverlay && !saved.hideDashboardCharacter);
        bool hasTop = tasks.activeSelf || dailyRewards.activeSelf || character.activeSelf;
        topRow.SetActive(!homeOverlay && hasTop);
        bottomRow.SetActive(!homeOverlay && (!saved.hideDashboardFocus || ranking.activeSelf));
        emptyState.SetActive(!homeOverlay && !hasTop && saved.hideDashboardFocus && !ranking.activeSelf);
        // The quick-action row keeps its authored height when no top cards remain.
        layout.childForceExpandHeight = hasTop && originalExpand;
        bottomSizing.flexibleHeight = hasTop ? originalFlex : 0;
        LayoutRebuilder.MarkLayoutForRebuild((RectTransform)transform);
    }

    public void SetMobileLayout(bool enabled, bool isPortrait, float units)
    {
        if (!layout || (portrait == enabled && (!enabled ||
            (mobilePortrait == isPortrait && Mathf.Approximately(layoutUnits, units))))) return;
        if (!portraitScroll) CreatePortraitLayout();
        portraitScroll.StopMovement();
        portrait = enabled;
        applied = -1;
        if (isActiveAndEnabled) Refresh();
        mobilePortrait = isPortrait;
        layoutUnits = units;
        var padding = Mathf.RoundToInt(MobileDesignTokens.CardPadding * units);
        float gap = MobileDesignTokens.CardGap * units;
        verticalCards.padding = new RectOffset(padding, padding, padding, padding);
        verticalCards.spacing = gap;
        landscapeRow.spacing = gap;
        landscapeLeft.spacing = landscapeRight.spacing = gap;
        layout.enabled = !enabled;
        portraitScroll.gameObject.SetActive(enabled);
        var heights = isPortrait ? PortraitHeights : LandscapeHeights;
        for (int i = 0; i < cards.Length; i++)
        {
            var card = cards[i].transform;
            var mobileParent = isPortrait ? portraitScroll.content
                : (RectTransform)(cards[i] == dailyRewards ? landscapeLeft.transform : landscapeRight.transform);
            card.SetParent(enabled ? mobileParent : originalParents[i], false);
            if (!enabled) card.SetSiblingIndex(originalOrder[i]);
            cardSizing[i].preferredHeight = enabled ? heights[i] * units : originalHeights[i];
        }
        landscapeRow.gameObject.SetActive(enabled && !isPortrait);
        emptyState.transform.SetParent(enabled ? portraitScroll.content : transform, false);
        if (enabled)
        {
            foreach (var card in new[] { dailyRewards, focus })
            {
                var face = card.transform.Find("background").GetComponent<Image>();
                MobileTheme.Surface(face, 25 * units, Color.white);
                MobileTheme.Lift(face, 3 * units);
                foreach (var label in card.GetComponentsInChildren<TMP_Text>(true))
                    MobileDesignTokens.EnlargeText(label, MobileDesignTokens.FontCaption * units, fonts);
            }
            MobileTheme.Bounds(dailyRewards.transform.Find("DailyRewardRibbon"), .02f, .867f, .98f, .986f);
            foreach (var goal in dailyRewards.GetComponentsInChildren<DailyGoalUI>(true))
                goal.LayoutMobile(units);
            var quickStart = focus.GetComponent<FocusPanelUI>();
            var timer = quickStart.timer;
            MobileTheme.Bounds(timer.transform, .21f, .37f, .60f, .70f);
            MobilePopupLayout.FitText(timer, 27 * units, 20 * units);
            MobileTheme.Bounds(quickStart.status.transform, .21f, .66f, .97f, .94f);
            MobilePopupLayout.FitText(quickStart.status, 17 * units, 14 * units);
            MobileTheme.Bounds(quickStart.start.transform.parent, .585f, .312f, .965f, .682f);
            MobileTheme.Pill(quickStart.start.image, 48 * units, MobileTheme.Action);
            MobilePopupLayout.FitText(quickStart.start.GetComponentInChildren<TMP_Text>(true), 14 * units, 12 * units);
            foreach (var text in focus.GetComponentsInChildren<TMP_Text>(true))
                if (text.transform.parent == focus.transform && text != timer && text != quickStart.status)
                {
                    MobileTheme.Bounds(text.transform, .21f, .045f, .97f, .36f);
                    MobilePopupLayout.FitText(text, 14 * units, 12 * units);
                    text.color = TaskUIBuilder.ScheduleInk;
                }
        }
        else MobileDesignTokens.RestoreTextStyles(fonts);
        if (enabled) LayoutRebuilder.MarkLayoutForRebuild(portraitScroll.content);
        else LayoutRebuilder.MarkLayoutForRebuild((RectTransform)transform);
    }

    private void CreatePortraitLayout()
    {
        cards = new[] { character, tasks, dailyRewards, focus, ranking };
        cardSizing = new LayoutElement[cards.Length];
        originalParents = new Transform[cards.Length];
        originalOrder = new int[cards.Length];
        originalHeights = new float[cards.Length];
        for (int i = 0; i < cards.Length; i++)
        {
            originalParents[i] = cards[i].transform.parent;
            originalOrder[i] = cards[i].transform.GetSiblingIndex();
            cardSizing[i] = cards[i].GetComponent<LayoutElement>();
            originalHeights[i] = cardSizing[i].preferredHeight;
        }

        // Only the scroll viewport is created at runtime. Cards retain their authored content.
        var viewport = new GameObject("Portrait Dashboard Viewport", typeof(RectTransform),
            typeof(RectMask2D), typeof(Image), typeof(LayoutElement), typeof(ScrollRect));
        viewport.layer = gameObject.layer;
        viewport.transform.SetParent(transform, false);
        var rect = (RectTransform)viewport.transform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        viewport.GetComponent<Image>().color = Color.clear;
        viewport.GetComponent<LayoutElement>().ignoreLayout = true;
        portraitScroll = viewport.GetComponent<ScrollRect>();
        portraitScroll.viewport = rect;
        portraitScroll.horizontal = false;
        portraitScroll.movementType = ScrollRect.MovementType.Clamped;
        var body = new GameObject("Cards", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        body.layer = gameObject.layer;
        body.transform.SetParent(rect, false);
        var bodyRect = (RectTransform)body.transform;
        bodyRect.anchorMin = Vector2.up;
        bodyRect.anchorMax = Vector2.one;
        bodyRect.pivot = new Vector2(.5f, 1);
        bodyRect.offsetMin = bodyRect.offsetMax = Vector2.zero;
        var rows = verticalCards = body.GetComponent<VerticalLayoutGroup>();
        rows.padding = new RectOffset(24, 24, 16, 24);
        rows.spacing = 32;
        rows.childControlWidth = rows.childControlHeight = true;
        rows.childForceExpandWidth = true;
        rows.childForceExpandHeight = false;
        body.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        portraitScroll.content = bodyRect;

        var row = new GameObject("Landscape columns", typeof(RectTransform), typeof(HorizontalLayoutGroup));
        row.layer = gameObject.layer;
        row.transform.SetParent(bodyRect, false);
        landscapeRow = row.GetComponent<HorizontalLayoutGroup>();
        landscapeRow.childControlWidth = landscapeRow.childControlHeight = true;
        landscapeRow.childForceExpandWidth = true;
        landscapeRow.childForceExpandHeight = false;
        landscapeLeft = CreateColumn(row.transform, "Cat and Focus");
        landscapeRight = CreateColumn(row.transform, "Tasks and rewards");
        row.SetActive(false);
    }

    private VerticalLayoutGroup CreateColumn(Transform parent, string name)
    {
        var column = new GameObject(name, typeof(RectTransform), typeof(LayoutElement), typeof(VerticalLayoutGroup));
        column.layer = gameObject.layer;
        column.transform.SetParent(parent, false);
        var size = column.GetComponent<LayoutElement>();
        size.minWidth = size.preferredWidth = 0;
        size.flexibleWidth = 1;
        var group = column.GetComponent<VerticalLayoutGroup>();
        group.childControlWidth = group.childControlHeight = group.childForceExpandWidth = true;
        group.childForceExpandHeight = false;
        return group;
    }
}
