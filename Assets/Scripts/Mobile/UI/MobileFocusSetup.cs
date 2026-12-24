using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Hosts the real Focus controls while setup is displayed over the phone home.
public sealed class MobileFocusSetup : MonoBehaviour
{
    [SerializeField] internal RectTransform card, modes, timer, focusSlider, rest, tagPicker, rewards, notice, action;
    [SerializeField] internal RectTransform insightsSlot;
    [SerializeField] internal TMP_Text progressText, noticeText;
    [SerializeField] internal ModeTab[] modeTabs;
    [SerializeField] private Button close, backdrop, tagEntry, tagBackdrop;
    [SerializeField] private CanvasGroup cardInput;
    [SerializeField] internal Vector2 tagListSize;
    [SerializeField] private CanvasGroup options;
    private FocusPanelUI panel;
    private FocusStatisticsUI statistics;
    private TutorialController tutorial;
    private bool GuideActive => tutorial && (tutorial.panel.activeSelf || tutorial.helpPanel.activeSelf);
    private MobileMainNavigation navigation;
    private Canvas canvas;
    private Rect lastSafe, lastRootRect;
    private bool fitPending;
    private Vector2 originalSize;
    private VerticalLayoutGroup columns;
    private RectTransform timeColumn, actionColumn;
    private Transform spacer;
    private bool split;
    private float lastHeight;
    private Selectable[] keyboardOrder;

    [System.Serializable]
    internal sealed class ModeTab
    {
        [SerializeField] internal Image face;
        [SerializeField] internal RectTransform icon, label;
        [SerializeField] private Outline border;
        [SerializeField] private Color idleColor;
        [SerializeField] private Color selectedColor;
        [SerializeField] private float idleInset;

        internal void Refresh(bool selected)
        {
            var offset = face.rectTransform.offsetMax;
            offset.y = selected ? 0 : -idleInset;
            face.rectTransform.offsetMax = offset;
            face.color = selected ? selectedColor : idleColor;
            border.enabled = false;
        }
    }

    internal void Bind(FocusPanelUI owner, MobileMainNavigation mobile, Canvas rootCanvas)
    {
        panel = owner;
        statistics = owner.GetComponentInChildren<FocusStatisticsUI>(true);
        navigation = mobile;
        canvas = rootCanvas;
        tutorial = canvas.GetComponentInChildren<TutorialController>(true);
        originalSize = card.rect.size;
        timeColumn = (RectTransform)timer.parent;
        actionColumn = (RectTransform)action.parent;
        columns = timeColumn.parent.GetComponent<VerticalLayoutGroup>();
        spacer = columns.transform.Find("Flexible Space");
        close.onClick.AddListener(Dismiss);
        backdrop.onClick.AddListener(Dismiss);
        tagEntry.onClick.AddListener(panel.ToggleQuests);
        tagBackdrop.onClick.AddListener(panel.CloseQuests);
        keyboardOrder = new Selectable[] { close, statistics ? statistics.open : null, panel.pomodoroMode, panel.stopwatchMode, panel.countdownMode,
            panel.focusDecrease, panel.focusDuration, panel.focusIncrease, panel.restDecrease, panel.restDuration,
            panel.restIncrease, tagEntry, panel.start };
    }

    internal void Open()
    {
        fitPending = true;
        transform.SetAsLastSibling();
        // A tutorial can request Focus before its controls are mounted in LateUpdate.
        // Keep its spotlight above the sheet and let it own keyboard input.
        if (tutorial) tutorial.transform.SetAsLastSibling();
        gameObject.SetActive(true);
        UpdateLayout();
        if (EventSystem.current) EventSystem.current.SetSelectedGameObject(null);
    }

    internal void SetTagListOpen(bool visible)
    {
        if (tagBackdrop.gameObject.activeSelf == visible) return;
        tagBackdrop.gameObject.SetActive(visible);
        if (visible) FitTagList();
        cardInput.interactable = cardInput.blocksRaycasts = !visible;
        if (!EventSystem.current) return;
        EventSystem.current.SetSelectedGameObject(null);
    }

    private void FitTagList()
    {
        float contentHeight = (panel.questList.childCount + 1) * 70 + 24;
        panel.questPopup.sizeDelta = new Vector2(tagListSize.x, Mathf.Clamp(contentHeight, 166, tagListSize.y));
        float fit = Mathf.Min(card.localScale.x, card.localScale.x * card.rect.height / panel.questPopup.rect.height);
        panel.questPopup.localScale = Vector3.one * fit;
        panel.questPopup.localPosition = card.localPosition;
    }

    internal void Dismiss()
    {
        if (GuideActive || (statistics && statistics.HandlingInput)) return;
        if (panel.questPopup.gameObject.activeSelf) { panel.CloseQuests(); return; }
        if (panel.Controller.OperationPending || panel.Controller.Phase == FocusPhase.Saving) return;
        navigation.CloseHomeFocusSetup();
    }

    private void Update()
    {
        var keyboard = Keyboard.current;
        var events = EventSystem.current;
        if (GuideActive || (statistics && statistics.HandlingInput)) return;
        if (keyboard == null || !keyboard.tabKey.wasPressedThisFrame || !events) return;
        if (panel.questPopup.gameObject.activeSelf)
        {
            var tags = panel.questList.GetComponentsInChildren<Button>();
            if (tags.Length == 0) return;
            int index = System.Array.FindIndex(tags, tag => tag.gameObject == events.currentSelectedGameObject);
            int next = index < 0 ? 0 : (index + (keyboard.shiftKey.isPressed ? -1 : 1) + tags.Length) % tags.Length;
            events.SetSelectedGameObject(tags[next].gameObject);
            return;
        }

        var current = events.currentSelectedGameObject;
        if (current && !current.transform.IsChildOf(transform)) return;
        int direction = keyboard.shiftKey.isPressed ? -1 : 1;
        int count = keyboardOrder.Length;
        int start = System.Array.FindIndex(keyboardOrder, control => control && control.gameObject == current);
        if (start < 0 && direction < 0) start = 0;
        for (int step = 1; step <= count; step++)
        {
            var control = keyboardOrder[(start + direction * step + count) % count];
            if (!control || !control.isActiveAndEnabled || !control.IsInteractable()) continue;
            events.SetSelectedGameObject(control.gameObject);
            return;
        }
    }

    internal void UpdateLayout()
    {
        bool busy = panel.Controller.Phase == FocusPhase.Saving;
        options.interactable = !busy;
        close.interactable = !busy;
        progressText.gameObject.SetActive(busy);
        string message = busy ? "" : panel.allowance.text;
        if (noticeText.text != message) noticeText.text = message;
        notice.gameObject.SetActive(noticeText.text.Length > 0);

        var root = (RectTransform)transform;
        var safe = Screen.safeArea;
        bool wide = safe.width > safe.height;
        float height = wide ? 492 : originalSize.y - (focusSlider.gameObject.activeSelf ? 0 : 66) -
            (rest.gameObject.activeSelf ? 0 : 96);
        if (!fitPending && safe == lastSafe && root.rect == lastRootRect && Mathf.Approximately(lastHeight, height)) return;
        lastHeight = height;
        card.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
        card.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, wide ? 870 : originalSize.x);
        if (split != wide)
        {
            split = wide;
            columns.enabled = !wide;
            spacer.gameObject.SetActive(!wide);
            if (wide)
            {
                timeColumn.anchorMin = Vector2.zero;
                timeColumn.anchorMax = new Vector2(.5f, 1);
                timeColumn.offsetMin = Vector2.zero;
                timeColumn.offsetMax = Vector2.left * 12;
                actionColumn.anchorMin = new Vector2(.5f, 0);
                actionColumn.anchorMax = Vector2.one;
                actionColumn.offsetMin = Vector2.right * 12;
                actionColumn.offsetMax = Vector2.zero;
            }
        }
        fitPending = false;
        lastSafe = safe;
        lastRootRect = root.rect;
        var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        // Setup is modal. Leave a dismissible margin and use the remaining
        // safe area to keep the sliders and start action comfortably sized.
        Vector2 inset = Vector2.one * (14 * MobileMainNavigation.DisplayDensity);
        Vector2 lower = safe.min + inset;
        Vector2 upper = safe.max - inset;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(root, lower, camera, out var min)
            || !RectTransformUtility.ScreenPointToLocalPointInRectangle(root, upper, camera, out var max)) return;

        // The authored content heights and padding live in the prefab.
        LayoutRebuilder.ForceRebuildLayoutImmediate(card);
        var size = card.rect.size;
        float fit = Mathf.Min((max.x - min.x) / size.x, (max.y - min.y) / size.y);
        card.localScale = Vector3.one * fit;
        card.localPosition = (min + max) * .5f;
        if (tagBackdrop.gameObject.activeSelf) FitTagList();
    }
}
