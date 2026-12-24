using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

// Owns an isolated editing draft. The controller commits it through TaskService.
public class EditTaskDetailsUI : MonoBehaviour
{
    public TMP_InputField taskTitle;
    public TMP_InputField description;
    public TMP_Text characterCount;
    public Button clearTitle;
    public Button addSubtask;
    public RectTransform subtaskContent;
    public GameObject subtaskTemplate;
    public TMP_Dropdown difficulty;
    public Image difficultyBadge;
    public Sprite[] difficultySprites;
    public TMP_Dropdown tagSelection;
    public TaskTagSelection tagMultiSelection;
    public RectTransform tagContent;
    public GameObject tagTemplate;
    public Sprite tagTintSprite;
    public ScrollRect subtaskScroll;
    public ScrollRect formScroll;
    public LayoutElement formContentMinimum;
    // Retained binding to the inactive authored control; schedules now use dates only.
    public TaskTimePicker timePicker;
    public TaskDatePicker datePicker;
    public TMP_Dropdown repeatChoice, repeatUnit;
    public TMP_InputField repeatInterval, repeatUntil;
    public TMP_Dropdown repeatDays;
    public GameObject customRepeatEndRow;
    public GameObject customRepeatRow;
    public Toggle dailyToggle;
    private string editingId;
    private bool initialized;
    private readonly Dictionary<GameObject, string> rowIds = new Dictionary<GameObject, string>();
    private readonly Dictionary<GameObject, string> chipIds = new Dictionary<GameObject, string>();
    private readonly HashSet<string> selectedTagIds = new HashSet<string>();
    private List<QuestTag> tagCatalog = new List<QuestTag>();

    private string weekdayLabel;
    private int legacyMinuteOfDay;
    private Coroutine pendingSubtaskScroll;
    private LayoutElement descriptionFieldSize;
    private string lastDescriptionText;
    private int lastDescriptionCaret;
    private LayoutElement tagSelectionSize;
    private TMP_InputField submittedSubtask;
    private MobileFormColumn titleColumn, scheduleColumn;
    private TMP_Dropdown[] choices;
    private Canvas mobileCanvas;

    private float choiceUnitsPerDp;
    private GameObject mobileHeader;
    private VerticalLayoutGroup formLayout;
    private LayoutElement footerLayout;
    private int formRightPadding;
    private bool shortNotes;
    private GameObject lastKeyboardField;
    private float lastKeyboardViewportHeight;

    private void LateUpdate()
    {
        if (MobileMainNavigation.UseAdaptiveLayout) UpdateMobileForm();
        if (repeatDays.gameObject.activeInHierarchy && weekdayLabel != null && repeatDays.captionText.text != weekdayLabel)
            repeatDays.captionText.text = weekdayLabel;
        if (submittedSubtask)
        {
            var submitted = submittedSubtask; submittedSubtask = null;
            AdvanceSubtask(submitted);
        }
        float height = formScroll.viewport.rect.height;
        if (Mathf.Abs(formContentMinimum.minHeight - height) > .1f)
            formContentMinimum.minHeight = height;
        if (!MobileMainNavigation.UseAdaptiveLayout) ResizeDescription();
        if (tagSelection.captionText.gameObject.activeSelf && tagSelection.captionText.text != "Add tags...")
            tagSelection.captionText.text = "Add tags...";
        float tagHeight = Mathf.Max(48, MobileDesignTokens.ListRowHeight * choiceUnitsPerDp,
            LayoutUtility.GetPreferredHeight(tagContent) + Mathf.Max(16, 12 * choiceUnitsPerDp));
        if (choiceUnitsPerDp > 0)
        {
            tagSelectionSize.minHeight = tagHeight;
            if (scheduleColumn && !scheduleColumn.enabled)
                SetMobileFormHeight(scheduleColumn.transform, tagHeight + 28 * choiceUnitsPerDp);
        }
        if (Mathf.Abs(tagSelectionSize.preferredHeight - tagHeight) > .1f)
            tagSelectionSize.preferredHeight = tagHeight;
        if (!MobileMainNavigation.UseAdaptiveLayout) FollowDescriptionCaret();
    }

    private void Awake() => Initialize();
    private void Initialize()
    {
        if (initialized) return;
        initialized = true;
        if (MobileMainNavigation.UseAdaptiveLayout)
        {
            mobileHeader = transform.Find("Header").gameObject;
            formLayout = GetComponent<VerticalLayoutGroup>();
            formRightPadding = formLayout.padding.right;
            footerLayout = transform.Find("Footer").GetComponent<LayoutElement>();
            titleColumn = MobileFormColumn.Attach(formScroll.content.Find("TitleAndDifficulty"));
            scheduleColumn = MobileFormColumn.Attach(formScroll.content.Find("ScheduleAndTags"));
            choices = new[] { difficulty, tagSelection, repeatChoice, repeatUnit, repeatDays };
            var canvas = GetComponentInParent<Canvas>();
            mobileCanvas = canvas ? canvas.rootCanvas : null;
        }
        else
        {
            var descriptionField = description.transform.parent;
            descriptionFieldSize = descriptionField.GetComponent<LayoutElement>();
            description.gameObject.AddComponent<TaskDescriptionScroll>().FormScroll = formScroll;
            // The section takes its height from the label and input frame.
            descriptionField.parent.GetComponent<LayoutElement>().preferredHeight = -1;
        }
        tagSelectionSize = TaskUIBuilder.Height((RectTransform)tagContent.parent,48);
        tagContent.parent.GetComponent<VerticalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
        foreach (var input in GetComponentsInChildren<TMP_InputField>(true)) TaskUIBuilder.BlueCaret(input);
        clearTitle.onClick.AddListener(() => taskTitle.text = string.Empty);
        description.onValueChanged.AddListener(UpdateCount);
        addSubtask.onClick.AddListener(AddSubtask);
        difficulty.options[1].text = "Medium";
        difficulty.onValueChanged.AddListener(UpdateDifficulty);
        UpdateDifficulty(difficulty.value);
        tagMultiSelection.SelectionChanged += SetTag;
        foreach (Transform chip in tagContent)
            if (chip.name == "TagChip") BindTag(chip.gameObject);
        foreach (Transform row in subtaskContent) BindRemove(row.gameObject);
        RefreshTags();
        UpdateCount(description.text);
        dailyToggle.onValueChanged.AddListener(enabled => {
            repeatChoice.SetValueWithoutNotify(enabled ? 1 : 0);
            UpdateSchedule();
        });
        repeatChoice.onValueChanged.AddListener(choice => {
            dailyToggle.SetIsOnWithoutNotify(choice != 0);
            UpdateSchedule();
        });
        repeatDays.gameObject.AddComponent<TaskTagSelection>().BindMask(repeatDays);
        repeatDays.onValueChanged.AddListener(UpdateWeekdayLabel);
        repeatUnit.onValueChanged.AddListener(_ => UpdateSchedule());
        datePicker.DateSelected += UpdateRepeatLabels;
        datePicker.DateCleared += () =>
        {
            repeatChoice.SetValueWithoutNotify(0);
            dailyToggle.SetIsOnWithoutNotify(false);
            UpdateSchedule();
        };
    }


    public bool DismissMobileSelection()
    {
        if (choices == null || !isActiveAndEnabled) return false;
        foreach (var choice in choices)
        {
            if (!choice || !choice.IsExpanded) continue;
            choice.Hide();
            return true;
        }
        if (!datePicker.overlay.activeSelf) return false;
        datePicker.overlay.SetActive(false);
        datePicker.dateButton.Select();
        return true;
    }

    private void UpdateMobileForm()
    {
        SizeMobileOptions();
        bool typing = MobileKeyboard.Height > 0;
        var form = ((RectTransform)transform).rect;
        bool showHeader = !typing || form.height >= 244 * choiceUnitsPerDp;
        if (mobileHeader && mobileHeader.activeSelf != showHeader) mobileHeader.SetActive(showHeader);
        bool portrait = Screen.safeArea.width < Screen.safeArea.height;
        // A landscape keyboard with a suggestion strip can leave less than
        // two rows. Keep the actions beside the scrollable form in that case.
        bool beside = typing && !portrait && form.height < 170 * choiceUnitsPerDp
            && form.width >= 460 * choiceUnitsPerDp;
        PositionFormActions(beside, beside && form.height < 94 * choiceUnitsPerDp);
        bool stack = portrait || (beside && form.width < 580 * choiceUnitsPerDp);
        if (titleColumn) titleColumn.UseColumn(stack, MobileDesignTokens.SpacingS * choiceUnitsPerDp);
        if (scheduleColumn) scheduleColumn.UseColumn(stack, MobileDesignTokens.SpacingS * choiceUnitsPerDp);
        if (choices != null)
        {
            foreach (var choice in choices)
            {
                if (!choice || !choice.IsExpanded) continue;
                var list = choice.transform.Find("Dropdown List") as RectTransform;
                if (list && !list.TryGetComponent<MobilePopupLayout>(out _))
                    MobilePopupLayout.ShowChoices(list, choiceUnitsPerDp);
            }
        }

        var selected = EventSystem.current ? EventSystem.current.currentSelectedGameObject : null;
        if (!typing || !selected || !selected.TryGetComponent<TMP_InputField>(out var input)
            || !input.transform.IsChildOf(formScroll.content))
        {
            lastKeyboardField = null;
            return;
        }
        var viewport = formScroll.viewport;
        if (lastKeyboardField == selected && Mathf.Approximately(lastKeyboardViewportHeight, viewport.rect.height)) return;
        lastKeyboardField = selected;
        lastKeyboardViewportHeight = viewport.rect.height;
        // Include the label when it fits, and the description counter even
        // when the keyboard leaves room only for the field itself.
        var focus = input.transform;
        if (input == taskTitle || input == description)
        {
            var group = (RectTransform)focus.parent.parent;
            focus = group.rect.height <= viewport.rect.height ? group : focus.parent;
        }
        var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(viewport, focus);
        float scrollRange = formScroll.content.rect.height - viewport.rect.height;
        if (scrollRange <= 0) return;
        float padding = Mathf.Clamp((viewport.rect.height - bounds.size.y) * .5f, 0, 6 * choiceUnitsPerDp);
        float shift = bounds.size.y >= viewport.rect.height ? viewport.rect.yMax - bounds.max.y
            : bounds.min.y < viewport.rect.yMin ? viewport.rect.yMin - bounds.min.y + padding
            : bounds.max.y > viewport.rect.yMax ? viewport.rect.yMax - bounds.max.y - padding : 0;
        formScroll.verticalNormalizedPosition = Mathf.Clamp01(formScroll.verticalNormalizedPosition - shift / scrollRange);
    }

    private void PositionFormActions(bool beside, bool compactNotes)
    {
        float width = 230 * choiceUnitsPerDp;
        int padding = formRightPadding + (beside ? Mathf.CeilToInt(width + 12 * choiceUnitsPerDp) : 0);
        if (footerLayout.ignoreLayout == beside && formLayout.padding.right == padding && shortNotes == compactNotes) return;
        shortNotes = compactNotes;
        var footer = (RectTransform)footerLayout.transform;
        footerLayout.ignoreLayout = beside;
        footer.Find("Divider").gameObject.SetActive(!beside);
        formLayout.padding.right = padding;
        SizeNotes(choiceUnitsPerDp, beside);
        if (beside)
        {
            footer.anchorMin = footer.anchorMax = new Vector2(1, .5f);
            footer.sizeDelta = new Vector2(width, MobileDesignTokens.ListRowHeight * choiceUnitsPerDp);
            footer.anchoredPosition = new Vector2(-formRightPadding - width * .5f, 0);
        }
        LayoutRebuilder.MarkLayoutForRebuild((RectTransform)transform);
    }

    private void SizeNotes(float unit, bool beside)
    {
        float height = (shortNotes ? 52 : beside ? 78 : 96) * unit;
        var field = description.transform.parent;
        // On the smallest landscape phones the counter fits next to the
        // typed lines. Leave the usual space below them on taller screens.
        TaskUIBuilder.Stretch((RectTransform)description.transform, 4 * unit,
            (shortNotes ? 64 : 4) * unit, 4 * unit, (shortNotes ? 4 : 20) * unit);
        SetMobileFormHeight(field, height);
        SetMobileFormHeight(field.parent, (24 + MobileDesignTokens.SpacingXS) * unit + height);
    }

    private void SizeMobileOptions()
    {
        if (!mobileCanvas || choices == null || mobileCanvas.scaleFactor <= 0) return;
        float unitsPerDp = MobileMainNavigation.DisplayDensity / mobileCanvas.scaleFactor;
        if (Mathf.Approximately(choiceUnitsPerDp, unitsPerDp)) return;
        choiceUnitsPerDp = unitsPerDp;
        float body = MobileDesignTokens.FontBody * unitsPerDp;
        float fieldHeight = MobileDesignTokens.ListRowHeight * unitsPerDp;
        var bodyLayout = formScroll.content.GetComponent<VerticalLayoutGroup>();
        if (bodyLayout) bodyLayout.spacing = MobileDesignTokens.SpacingM * unitsPerDp;

        float captionHeight = 24 * unitsPerDp;
        float innerGap = MobileDesignTokens.SpacingXS * unitsPerDp;
        var contentRoot = formScroll.content;
        var titleGroup = contentRoot.Find("TitleAndDifficulty");
        var scheduleGroup = contentRoot.Find("ScheduleAndTags");
        foreach (var path in new[] { "TaskTitle", "Difficulty" })
        {
            var group = titleGroup.Find(path);
            SetMobileFormHeight(group.Find("Label"), captionHeight);
            SetMobileFormHeight(group, captionHeight + innerGap + fieldHeight);
            if (group.TryGetComponent<VerticalLayoutGroup>(out var column)) column.spacing = innerGap;
        }
        SetMobileFormHeight(titleGroup.Find("TaskTitle/TitleField"), fieldHeight);
        SetMobileFormHeight(titleGroup, captionHeight + innerGap + fieldHeight);
        SetMobileFormHeight(scheduleGroup.Find("Schedule/Label"), captionHeight);
        SetMobileFormHeight(scheduleGroup.Find("Tags/Label"), captionHeight);
        SetMobileFormHeight(scheduleGroup.Find("Schedule/Selectors"), fieldHeight);
        SetMobileFormHeight(scheduleGroup, captionHeight + innerGap + fieldHeight);
        SetMobileFormHeight(transform.Find("Footer/Actions"), fieldHeight);
        SetMobileFormHeight(transform.Find("Footer"), fieldHeight + 12 * unitsPerDp);
        var header = transform.Find("Header");
        SetMobileFormHeight(header, 48 * unitsPerDp);
        SetMobileFormHeight(header.Find("Heading"), 40 * unitsPerDp);
        MobileDesignTokens.MinimumFont(header.Find("Heading").GetComponent<TMP_Text>(), 21 * unitsPerDp);
        SizeIcon(header.Find("Icon"), 20);
        SizeIcon(header.Find("Close"), 48);
        SizeIcon(titleGroup.Find("TaskTitle/TitleField/ClearTitle"), 44);
        foreach (var label in new[] { scheduleGroup.Find("Schedule/Label"), scheduleGroup.Find("Tags/Label"),
                     contentRoot.Find("SubTasks/Label") })
        {
            SetMobileFormHeight(label, captionHeight);
            SetMobileFormHeight(label.Find("Text"), captionHeight);
            SizeIcon(label.Find("Icon"), 17);
        }
        SetMobileFormHeight(datePicker.dateLabel.transform, 30 * unitsPerDp);
        SetMobileFormHeight(contentRoot.Find("Options"), fieldHeight);
        var notes = contentRoot.Find("Description");
        SizeNotes(unitsPerDp, footerLayout.ignoreLayout);
        SetMobileFormHeight(notes.Find("Label"), captionHeight);
        var count = notes.Find("DescriptionField/CharacterCount").GetComponent<TMP_Text>();
        count.rectTransform.sizeDelta = new Vector2(90, 16) * unitsPerDp;
        count.rectTransform.anchoredPosition = new Vector2(-8, 3) * unitsPerDp;
        count.fontSize = 12 * unitsPerDp;
        SetMobileFormHeight(contentRoot.Find("SubTasks"), 206 * unitsPerDp);
        SetMobileFormHeight(contentRoot.Find("SubTasks/SubtaskViewport"), 116 * unitsPerDp);
        MobileTheme.Surface(transform.Find("background").GetComponent<Image>(), 24 * unitsPerDp, Color.white);
        MobileTheme.Surface(titleGroup.Find("TaskTitle/TitleField").GetComponent<Image>(), 17 * unitsPerDp, MobileTheme.Mist);
        MobileTheme.Surface(notes.Find("DescriptionField").GetComponent<Image>(), 17 * unitsPerDp, MobileTheme.Mist);
        MobileTheme.Surface(contentRoot.Find("SubTasks/SubtaskViewport").GetComponent<Image>(), 17 * unitsPerDp, MobileTheme.Mist);
        MobileTheme.Surface(taskTitle.image, 17 * unitsPerDp, Color.clear);
        MobileTheme.Surface(description.image, 17 * unitsPerDp, Color.clear);
        TaskUIBuilder.Stretch(taskTitle.textViewport, 14 * unitsPerDp, 3 * unitsPerDp, 4 * unitsPerDp, 4 * unitsPerDp);
        TaskUIBuilder.Stretch(description.textViewport, 10 * unitsPerDp, 10 * unitsPerDp, 4 * unitsPerDp, 2 * unitsPerDp);
        SizeIcon(datePicker.dateButton.transform.Find("Icon"), 18);
        var dateGroup = datePicker.dateButton.GetComponent<HorizontalLayoutGroup>();
        dateGroup.padding.left = Mathf.RoundToInt(13 * unitsPerDp);
        dateGroup.spacing = 7 * unitsPerDp;
        dateGroup.padding.right = Mathf.RoundToInt(9 * unitsPerDp);
        var dateArrow = dateGroup.transform.Find("ArrowContainer");
        SizeIcon(dateArrow, 16);
        var chevron = dateArrow.Find("Arrow").GetComponent<Image>();
        chevron.rectTransform.anchoredPosition = Vector2.zero;
        chevron.rectTransform.sizeDelta = new Vector2(10, 16) * unitsPerDp;
        chevron.color = MobileTheme.Navy;
        MobileTheme.Surface(tagContent.parent.GetComponent<Image>(), 17 * unitsPerDp, MobileTheme.Mist);
        var selectedTags = tagContent.parent.GetComponent<VerticalLayoutGroup>();
        int inset = Mathf.RoundToInt(6 * unitsPerDp);
        selectedTags.padding = new RectOffset(inset, 6 * inset, inset, inset);
        tagContent.GetComponent<WrapLayoutGroup>().spacing = Vector2.one * (6 * unitsPerDp);

        void SizeIcon(Transform control, float side)
        {
            var size = TaskUIBuilder.Height((RectTransform)control, side * unitsPerDp);
            size.preferredWidth = size.minWidth = side * unitsPerDp;
            if (control.TryGetComponent<Button>(out var button))
                MobileDesignTokens.MinimumFont(button.GetComponentInChildren<TMP_Text>(true), 22 * unitsPerDp);
        }
        var caption = difficulty.captionText;
        caption.textWrappingMode = TextWrappingModes.NoWrap;
        caption.overflowMode = TextOverflowModes.Ellipsis;
        caption.alignment = TextAlignmentOptions.MidlineLeft;
        if (caption.transform.parent != difficulty.transform)
            caption.rectTransform.SetParent(difficulty.transform, false);
        TaskUIBuilder.Stretch(caption.rectTransform, 46 * unitsPerDp, 30 * unitsPerDp);
        var badge = difficultyBadge.rectTransform;
        badge.anchorMin = badge.anchorMax = new Vector2(0, .5f);
        badge.pivot = new Vector2(.5f, .5f);
        badge.anchoredPosition = new Vector2(24 * unitsPerDp, 0);
        badge.sizeDelta = Vector2.one * 28 * unitsPerDp;

        foreach (var input in new[] { taskTitle, description, repeatInterval, repeatUntil })
        {
            if (!input) continue;
            MobileDesignTokens.MinimumHeight((RectTransform)input.transform, fieldHeight);
            MobileDesignTokens.MinimumFont(input.textComponent, body);
            MobileDesignTokens.MinimumFont(input.placeholder as TMP_Text, body);
        }

        foreach (var label in formScroll.content.GetComponentsInChildren<TMP_Text>(true))
        {
            if (label.name == "CharacterCount" || label.transform.IsChildOf(tagContent) ||
                label.transform.IsChildOf(subtaskContent)) continue;
            MobileDesignTokens.MinimumFont(label, body);
        }

        foreach (Transform chip in tagContent) if (chip.gameObject.activeSelf) SizeTag(chip.gameObject);
        foreach (var row in rowIds.Keys) if (row) SizeSubtask(row);
        foreach (var button in new[] { addSubtask, datePicker.dateButton,
            transform.Find("Footer/Actions/SaveChangesButton")?.GetComponent<Button>(),
            transform.Find("Footer/Actions/CancelButton")?.GetComponent<Button>() })
        {
            if (!button) continue;
            MobileTheme.TintStates(button);
            if (button == datePicker.dateButton) MobileTheme.Surface(button.image, 17 * unitsPerDp, MobileTheme.Mist);
            else MobileTheme.Pill(button.image, fieldHeight, button.name == "SaveChangesButton" ? MobileTheme.Action :
                button == addSubtask ? MobileTheme.Sky : MobileTheme.Mist);
            MobileDesignTokens.MinimumHeight((RectTransform)button.transform, fieldHeight);
            MobileDesignTokens.MinimumFont(button.GetComponentInChildren<TMP_Text>(true), body);
        }
        foreach (var choice in choices)
        {
            if (!choice || !choice.template) continue;
            MobileTheme.Surface(choice.image, 17 * unitsPerDp, MobileTheme.Mist);
            if (choice.captionText && choice != difficulty)
                TaskUIBuilder.Stretch(choice.captionText.rectTransform, 14 * unitsPerDp, 32 * unitsPerDp);
            MobileDesignTokens.MinimumHeight((RectTransform)choice.transform, fieldHeight);
            MobileDesignTokens.MinimumFont(choice.captionText, body);
            if (choice.transform.Find("Arrow") is RectTransform arrow)
            {
                arrow.anchoredPosition = Vector2.left * (17 * unitsPerDp);
                arrow.sizeDelta = new Vector2(10, 16) * unitsPerDp;
                arrow.GetComponent<Image>().color = MobileTheme.Navy;
            }
            var option = choice.template.GetComponentInChildren<Toggle>(true);
            if (!option) continue;
            var item = (RectTransform)option.transform;
            float height = MobileDesignTokens.MinTouchTarget * unitsPerDp;
            var line = item.GetComponent<HorizontalLayoutGroup>();
            if (line)
            {
                line.childAlignment = TextAnchor.MiddleLeft;
                line.childForceExpandHeight = false;
                line.spacing = 9 * unitsPerDp;
                line.padding.left = line.padding.right = Mathf.RoundToInt(12 * unitsPerDp);
            }
            MobileTheme.Surface(option.image, 14 * unitsPerDp, Color.white);
            var content = (RectTransform)item.parent;
            // TMP derives its row insets from the template item and content rects.
            content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, content.rect.height + height - item.rect.height);
            item.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
            var label = option.GetComponentInChildren<TMP_Text>(true);
            if (label)
            {
                CenterOptionGraphic(label.rectTransform);
                // The dropdown clones each row and its layout elements, including the height.
                TaskUIBuilder.Height(label.rectTransform, 44 * unitsPerDp);
                TaskUIBuilder.Flex(label.rectTransform, 1);
                label.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 44 * unitsPerDp);
                MobileDesignTokens.MinimumFont(label, body);
            }
            if (option.graphic is Image check)
            {
                CenterOptionGraphic(check.rectTransform);
                float edge = 20 * unitsPerDp;
                var box = TaskUIBuilder.Height(check.rectTransform, edge);
                box.flexibleWidth = 0;
                box.minWidth = box.preferredWidth = edge;
                check.rectTransform.sizeDelta = Vector2.one * edge;
                check.preserveAspect = true;
            }
            choice.template.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 254 * unitsPerDp);
        }
    }

    private static void SetMobileFormHeight(Transform target, float height)
    {
        if (target is RectTransform rect) TaskUIBuilder.Height(rect, height);
    }

    private static void CenterOptionGraphic(RectTransform graphic)
    {
        graphic.anchorMin = new Vector2(graphic.anchorMin.x, .5f);
        graphic.anchorMax = new Vector2(graphic.anchorMax.x, .5f);
        graphic.anchoredPosition = new Vector2(graphic.anchoredPosition.x, 0);
    }

    private void UpdateSchedule()
    {
        customRepeatRow.SetActive(repeatChoice.value == 6);
        customRepeatEndRow.SetActive(customRepeatRow.activeSelf);
        repeatDays.gameObject.SetActive(customRepeatRow.activeSelf && repeatUnit.value == (int)RepeatUnit.Weeks);
        if (dailyToggle.isOn && !datePicker.HasDate) datePicker.LoadValue(datePicker.SelectedDate);
        datePicker.noDateLabel.text = dailyToggle.isOn ? "No date � Turn off repeat" : "No date";
    }

    static readonly RepeatUnit[] Presets = { RepeatUnit.Days, RepeatUnit.Days, RepeatUnit.Weeks,
        RepeatUnit.MonthlyWeekday, RepeatUnit.Years, RepeatUnit.Weekdays };

    void UpdateWeekdayLabel(int mask)
    {
        var names = new List<string>();
        for (int day = 0; day < 7; day++)
            if ((mask & (1 << day)) != 0) names.Add(repeatDays.options[day].text);
        weekdayLabel = names.Count == 0 ? "Select days" : names.Count == 7 ? "All days" : string.Join(", ", names);
    }

    void UpdateRepeatLabels(System.DateTime start)
    {
        var labels = new List<string> { "Does not repeat" };
        for (int i = 1; i < Presets.Length; i++) labels.Add(TaskRepeat.Label(Presets[i], 1, start));
        labels.Add("Custom repeat...");
        int selected = repeatChoice.value;
        repeatChoice.ClearOptions();
        repeatChoice.AddOptions(labels);
        repeatChoice.SetValueWithoutNotify(selected);
        repeatChoice.RefreshShownValue();
    }

    public void LoadDraft(QuestTask task, List<QuestTag> tags, IEnumerable<string> completed)
    {
        Initialize(); submittedSubtask = null; editingId = task.id;
        selectedTagIds.Clear();
        selectedTagIds.UnionWith(task.tagIds);
        taskTitle.SetTextWithoutNotify(task.title ?? ""); description.SetTextWithoutNotify(task.description ?? ""); UpdateCount(description.text);
        difficulty.SetValueWithoutNotify((int)task.difficulty); UpdateDifficulty((int)task.difficulty);
        dailyToggle.SetIsOnWithoutNotify(task.daily);
        datePicker.LoadValue(TaskService.TryDate(task.date, out var date) ? date : System.DateTime.Today, task.scheduled || task.daily);
        UpdateRepeatLabels(datePicker.SelectedDate);
        int preset = System.Array.IndexOf(Presets, task.repeatUnit, 1);
        repeatChoice.SetValueWithoutNotify(!task.daily ? 0 : task.repeatInterval > 1 || task.repeatWeekdays != 0 || !string.IsNullOrEmpty(task.repeatUntil) || preset < 0 ? 6 : preset);
        repeatUnit.SetValueWithoutNotify((int)task.repeatUnit < 4 ? (int)task.repeatUnit : 0);
        repeatInterval.SetTextWithoutNotify(System.Math.Max(1, task.repeatInterval).ToString());
        repeatDays.SetValueWithoutNotify(task.repeatWeekdays != 0 ? task.repeatWeekdays : 1 << (((int)datePicker.SelectedDate.DayOfWeek + 6) % 7));
        UpdateWeekdayLabel(repeatDays.value);
        repeatUntil.SetTextWithoutNotify(task.repeatUntil ?? "");
        legacyMinuteOfDay = task.minuteOfDay;
        UpdateSchedule();
        LoadTagCatalog(tags);
        ClearChildren(subtaskContent); rowIds.Clear();
        var done = new HashSet<string>(completed ?? System.Array.Empty<string>());
        foreach (var subtask in task.subtasks) CreateSubtask(subtask.id, subtask.title, done.Contains(subtask.id));
        formScroll.verticalNormalizedPosition = 1; subtaskScroll.verticalNormalizedPosition = 1;
    }

    public QuestTask ReadDraft(out List<string> completed)
    {
        completed = new List<string>();
        var task = new QuestTask { id = editingId, title = taskTitle.text, description = description.text,
            difficulty = (TaskDifficulty)difficulty.value, daily = dailyToggle.isOn, scheduled = datePicker.HasDate,
            date = TaskService.DateKey(datePicker.SelectedDate), minuteOfDay = legacyMinuteOfDay };
        if (task.daily)
        {
            bool custom = repeatChoice.value == 6;
            task.repeatUnit = custom ? (RepeatUnit)repeatUnit.value : Presets[repeatChoice.value];
            if (custom && task.repeatUnit == RepeatUnit.Weeks)
                task.repeatWeekdays = repeatDays.value == 0 ? -1 : repeatDays.value;
            if (custom) task.repeatUntil = repeatUntil.text.Trim();
            task.repeatInterval = custom ? (int.TryParse(repeatInterval.text, out int n) && n > 0 ? n : -1) : 1;
        }
        foreach (Transform row in subtaskContent)
        {
            if (!row.gameObject.activeSelf) continue;
            string title = row.GetComponentInChildren<TMP_InputField>().text.Trim();
            if (title.Length == 0) continue;
            if (!rowIds.TryGetValue(row.gameObject, out var id)) rowIds[row.gameObject] = id = System.Guid.NewGuid().ToString("N");
            task.subtasks.Add(new QuestSubtask { id = id, title = title });
            if (row.GetComponentInChildren<Toggle>().isOn) completed.Add(id);
        }
        foreach (var tag in tagCatalog)
            if (selectedTagIds.Contains(tag.id)) task.tagIds.Add(tag.id);
        return task;
    }

    public void RefreshCatalog(List<QuestTag> tags)
    {
        if(tagCatalog.Count==tags.Count && tagCatalog.TrueForAll(old=>tags.Exists(tag=>tag.id==old.id && tag.name==old.name && tag.colorHex==old.colorHex))) return;
        // A catalog edit must not rebuild the form or lose blank unsaved subtasks/scroll position.
        LoadTagCatalog(tags);
    }
    private void LoadTagCatalog(List<QuestTag> tags)
    {
        tagCatalog = tags.ConvertAll(tag => new QuestTag { id = tag.id, name = tag.name, colorHex = tag.colorHex });
        selectedTagIds.RemoveWhere(id => !tagCatalog.Exists(tag => tag.id == id));
        if (tagSelection.IsExpanded) tagSelection.Hide();
        ClearChildren(tagContent); chipIds.Clear();
        tagSelection.ClearOptions(); tagSelection.AddOptions(tagCatalog.ConvertAll(tag => tag.name));
        tagMultiSelection.SetColors(tagCatalog.ConvertAll(tag => tag.colorHex), tagTintSprite);
        foreach (var tag in tagCatalog)
            if (selectedTagIds.Contains(tag.id)) CreateTagChip(tag);
        RefreshTags();
    }
    private static void ClearChildren(Transform parent)
    {
        foreach (Transform child in parent) { child.gameObject.SetActive(false); Destroy(child.gameObject); }
    }

    private void UpdateCount(string value) => characterCount.text = value.Length + "/500";

    private void ResizeDescription()
    {
        var viewport = description.textViewport;
        if (viewport.rect.width <= 0) return;

        // The input and viewport both stretch vertically inside the authored frame.
        float insets = -((RectTransform)description.transform).sizeDelta.y - viewport.sizeDelta.y;
        var label = description.textComponent;
        float textHeight = label.preferredHeight;
        float height = Mathf.Max(descriptionFieldSize.minHeight, Mathf.Ceil(textHeight + insets) + 1);
        if (descriptionFieldSize.preferredHeight != height)
            descriptionFieldSize.preferredHeight = height;

        // TMP may have scrolled to the caret before the layout expanded the viewport.
        Vector2 position = label.rectTransform.anchoredPosition;
        if (viewport.rect.height >= textHeight && position.y != 0)
        {
            position.y = 0;
            label.rectTransform.anchoredPosition = position;

            // TMP creates the caret as a sibling of the text. Reset its scroll offset too.
            var caret = label.rectTransform.parent.GetComponentInChildren<TMP_SelectionCaret>();
            if (caret)
            {
                var caretPosition = caret.rectTransform.anchoredPosition;
                caretPosition.y = position.y;
                caret.rectTransform.anchoredPosition = caretPosition;
            }
            description.ForceLabelUpdate();
        }
    }

    private void FollowDescriptionCaret()
    {
        if (!description.isFocused)
        {
            lastDescriptionText = null;
            return;
        }

        var label = description.textComponent;
        int caret = description.stringPosition;
        // Only follow edits or caret movement so the user can scroll while keeping focus.
        if (lastDescriptionText == label.text && lastDescriptionCaret == caret) return;
        lastDescriptionText = label.text;
        lastDescriptionCaret = caret;

        // Resolve the resized input and wrapped text before locating the active line.
        Canvas.ForceUpdateCanvases();
        ResizeDescription();
        label.ForceMeshUpdate();
        var text = label.textInfo;
        if (text.characterCount == 0) return;

        int character = 0;
        while (character < text.characterCount - 1 && text.characterInfo[character].index < caret)
            character++;
        var line = text.lineInfo[text.characterInfo[character].lineNumber];

        var viewport = formScroll.viewport;
        float hiddenHeight = formScroll.content.rect.height - viewport.rect.height;
        if (hiddenHeight <= 0) return;

        const float padding = 6;
        float top = viewport.InverseTransformPoint(label.rectTransform.TransformPoint(new Vector3(0, line.ascender))).y;
        float bottom = viewport.InverseTransformPoint(label.rectTransform.TransformPoint(new Vector3(0, line.descender))).y;
        float shift = bottom < viewport.rect.yMin + padding ? viewport.rect.yMin + padding - bottom
            : top > viewport.rect.yMax - padding ? viewport.rect.yMax - padding - top : 0;
        if (Mathf.Abs(shift) < .1f) return;

        formScroll.StopMovement();
        formScroll.verticalNormalizedPosition = Mathf.Clamp01(formScroll.verticalNormalizedPosition - shift / hiddenHeight);
    }

    private void UpdateDifficulty(int value)
    {
        difficultyBadge.sprite = difficultySprites[value];
        difficultyBadge.type = Image.Type.Simple;
        difficultyBadge.preserveAspect = true;
        difficulty.captionText.text = TaskService.DifficultyName((TaskDifficulty)value);
        difficulty.captionText.color = TaskUIBuilder.DifficultyColor((TaskDifficulty)value);
        difficulty.captionText.alignment = MobileMainNavigation.UseAdaptiveLayout
            ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.Center;
    }

    private void AddSubtask()
    {
        var row = CreateSubtask(System.Guid.NewGuid().ToString("N"), "", false);
        var input = row.GetComponentInChildren<TMP_InputField>();
        input.Select(); input.ActivateInputField();
        if (pendingSubtaskScroll != null) StopCoroutine(pendingSubtaskScroll);
        pendingSubtaskScroll = StartCoroutine(ScrollToNewSubtask());
    }
    private GameObject CreateSubtask(string id, string title, bool done)
    {
        var row = Instantiate(subtaskTemplate, subtaskContent);
        row.name = "Subtask";
        row.SetActive(true);
        rowIds[row] = id;
        row.GetComponentInChildren<Toggle>().SetIsOnWithoutNotify(done);
        var input = row.GetComponentInChildren<TMP_InputField>();
        TaskUIBuilder.BlueCaret(input);
        input.SetTextWithoutNotify(title);
        input.lineType = TMP_InputField.LineType.SingleLine;
        input.onSubmit.AddListener(_ => submittedSubtask = input);
        if (choiceUnitsPerDp > 0) SizeSubtask(row);
        BindRemove(row);
        return row;
    }

    private void SizeSubtask(GameObject row)
    {
        float u = choiceUnitsPerDp;
        TaskUIBuilder.Height((RectTransform)row.transform, 50 * u);
        var layout = row.GetComponent<HorizontalLayoutGroup>();
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.spacing = 5 * u;
        layout.padding.left = Mathf.RoundToInt(7 * u);
        var toggle = row.GetComponentInChildren<Toggle>(true);
        var slot = TaskUIBuilder.Height((RectTransform)toggle.transform, 23 * u);
        slot.minWidth = slot.preferredWidth = 23 * u;
        MobileTheme.SubtaskToggle(toggle, u);
        MobileDesignTokens.MinimumHitArea(toggle.targetGraphic, 44 * u, 9 * u);
        var input = row.GetComponentInChildren<TMP_InputField>(true);
        TaskUIBuilder.Height((RectTransform)input.transform, 44 * u);
        TaskUIBuilder.Flex(input.transform);
        MobileTheme.Surface(input.image, 14 * u, Color.white);
        TaskUIBuilder.Stretch(input.textViewport, 8 * u, 8 * u, 2 * u, 2 * u);
        foreach (var text in new[] { input.textComponent, input.placeholder as TMP_Text })
        {
            if (!text) continue;
            text.enableAutoSizing = false;
            text.fontSize = 15 * u;
            text.alignment = TextAlignmentOptions.MidlineLeft;
            text.textWrappingMode = TextWrappingModes.NoWrap;
        }
        var remove = (RectTransform)row.transform.Find("Remove");
        var width = TaskUIBuilder.Height(remove, 44 * u);
        width.minWidth = width.preferredWidth = 40 * u;
        var cross = remove.GetComponentInChildren<TMP_Text>(true);
        cross.fontSize = 22 * u;
        cross.color = MobileTheme.DangerInk;
        TaskUIBuilder.Stretch(cross.rectTransform);
    }

    private void AdvanceSubtask(TMP_InputField input)
    {
        if (!input.gameObject.activeInHierarchy || input.wasCanceled) return;
        var rows = subtaskContent.GetComponentsInChildren<TMP_InputField>();
        int index = System.Array.IndexOf(rows, input);
        if (index < 0) return;
        if (index + 1 < rows.Length) FocusSubtask(rows[index + 1]);
        else if (!string.IsNullOrWhiteSpace(input.text)) AddSubtask();
        else FocusSubtask(input);
    }
    private void FocusSubtask(TMP_InputField input)
    {
        input.Select(); input.ActivateInputField();
        Canvas.ForceUpdateCanvases();
        formScroll.StopMovement(); formScroll.verticalNormalizedPosition = 0;
        subtaskScroll.StopMovement();
        var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(subtaskScroll.viewport, input.transform);
        float shift = bounds.min.y < subtaskScroll.viewport.rect.yMin ? subtaskScroll.viewport.rect.yMin - bounds.min.y
            : bounds.max.y > subtaskScroll.viewport.rect.yMax ? subtaskScroll.viewport.rect.yMax - bounds.max.y : 0;
        var position = subtaskContent.anchoredPosition;
        position.y = Mathf.Clamp(position.y + shift, 0, Mathf.Max(0, subtaskContent.rect.height - subtaskScroll.viewport.rect.height));
        subtaskContent.anchoredPosition = position;
    }
    private void OnDisable()
    {
        lastDescriptionText = null;
        if (mobileHeader && !mobileHeader.activeSelf) mobileHeader.SetActive(true);
        lastKeyboardField = null;
        submittedSubtask = null;
        if (pendingSubtaskScroll != null) StopCoroutine(pendingSubtaskScroll);
        pendingSubtaskScroll = null;
    }

    private IEnumerator ScrollToNewSubtask()
    {
        yield return null;
        formContentMinimum.minHeight = formScroll.viewport.rect.height;
        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(GetComponent<RectTransform>());
        Canvas.ForceUpdateCanvases();
        formScroll.StopMovement();
        formScroll.verticalNormalizedPosition = 0;
        subtaskScroll.StopMovement();
        subtaskScroll.verticalNormalizedPosition = 0;
        yield return null;
        Canvas.ForceUpdateCanvases();
        formScroll.verticalNormalizedPosition = 0;
        subtaskScroll.verticalNormalizedPosition = 0;
        pendingSubtaskScroll = null;
    }

    private void BindRemove(GameObject row)
    {
        var toggle = row.GetComponentInChildren<Toggle>();
        var tick = toggle.transform.Find("On/On (1)").GetComponent<Image>();
        tick.enabled = toggle.isOn;
        toggle.onValueChanged.AddListener(value => tick.enabled = value);
        var remove = row.transform.Find("Remove").GetComponent<Button>();
        remove.onClick.RemoveAllListeners();
        remove.onClick.AddListener(() => { row.SetActive(false); Destroy(row); });
    }

    private void SetTag(int value, bool isSelected)
    {
        if (value < 0 || value >= tagCatalog.Count) return;
        var tag = tagCatalog[value];
        if (isSelected)
        {
            if (selectedTagIds.Add(tag.id)) CreateTagChip(tag);
        }
        else
        {
            selectedTagIds.Remove(tag.id);
            foreach (Transform existing in tagContent)
                if (chipIds.TryGetValue(existing.gameObject, out var id) && id == tag.id)
                {
                    chipIds.Remove(existing.gameObject);
                    existing.gameObject.SetActive(false); Destroy(existing.gameObject);
                }
        }
        RefreshTags();
    }
    private void CreateTagChip(QuestTag tag)
    {
        var chip = Instantiate(tagTemplate, tagContent);
        chip.name = "TagChip";
        chip.SetActive(true);
        chipIds[chip] = tag.id;
        chip.GetComponentInChildren<TMP_Text>().text = tag.name + " \u00D7";
        TagColors.Apply(chip, tag.colorHex, tagTintSprite);
        SizeTag(chip);
        BindTag(chip);
    }

    private void BindTag(GameObject chip)
    {
        var button = chip.GetComponent<Button>();
        button.onClick.RemoveAllListeners();
        button.onClick.AddListener(() =>
        {
            if (chipIds.TryGetValue(chip, out var id)) selectedTagIds.Remove(id);
            chipIds.Remove(chip);
            chip.SetActive(false); Destroy(chip); RefreshTags();
        });
    }

    private void SizeTag(GameObject chip)
    {
        var label = chip.GetComponentInChildren<TMP_Text>();
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.overflowMode = TextOverflowModes.Ellipsis;
        var size = chip.GetComponent<LayoutElement>();
        if (choiceUnitsPerDp > 0)
        {
            float u = choiceUnitsPerDp;
            TaskUIBuilder.LayoutTag(chip, label.text, 14 * u, 38 * u);
            size.minWidth = size.preferredWidth = Mathf.Min(184 * u, Mathf.Ceil(label.GetPreferredValues().x) + 21 * u);
            var face = chip.GetComponent<Image>();
            MobileTheme.Pill(face, 38 * u, face.color);
            MobileDesignTokens.MinimumHitArea(face, 44 * u, 3 * u);
        }
        else size.minWidth = size.preferredWidth = Mathf.Min(300, Mathf.Ceil(label.GetPreferredValues().x) + 24);
    }

    private void RefreshTags()
    {
        var selected = new List<int>();
        foreach (Transform chip in tagContent)
            if (chip.gameObject.activeSelf)
            {
                SizeTag(chip.gameObject);
            }
        for (int i = 0; i < tagCatalog.Count; i++)
            if (selectedTagIds.Contains(tagCatalog[i].id)) selected.Add(i);
        tagMultiSelection.SetSelection(selected);
        tagSelection.captionText.gameObject.SetActive(selected.Count == 0);
        tagSelection.captionText.text = "Add tags...";
        LayoutRebuilder.MarkLayoutForRebuild(tagContent);
    }

    private void OnDestroy()
    {
        if (tagMultiSelection) tagMultiSelection.SelectionChanged -= SetTag;
    }
}
