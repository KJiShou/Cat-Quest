using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Populates the original information panel without replacing its designed hierarchy.
public sealed class TaskDetailsPresenter
{
    private readonly RectTransform root;
    private readonly Transform body, tags, subtasks;
    private readonly GameObject tagTemplate, subtaskTemplate;
    private readonly TMP_Text title, description, schedule, fish, xp;
    private readonly Button complete, edit, delete, reviewEdits;
    private readonly Sprite tagTintSprite;
    private TaskView currentView;
    private float mobileUnits;
    private bool compactDetails;
    private readonly Canvas canvas;
    public TaskDetailsPresenter(RectTransform root, TaskUIBuilder ui, Sprite tagTintSprite=null)
    {
        this.root=root;
        canvas = root.GetComponentInParent<Canvas>(true)?.rootCanvas;
        this.tagTintSprite=tagTintSprite;
        body=root.Find("ScrollRect/Content");
        title=body.Find("Title/GameObject/Title").GetComponent<TMP_Text>();
        var titleLayout=title.transform.parent.GetComponent<HorizontalLayoutGroup>();
        titleLayout.childControlWidth=titleLayout.childControlHeight=true;
        titleLayout.childForceExpandWidth=titleLayout.childForceExpandHeight=false;
        titleLayout.childAlignment=TextAnchor.MiddleLeft; titleLayout.spacing=12;
        TaskUIBuilder.Flex(title.transform);
        title.textWrappingMode=TextWrappingModes.Normal;
        description=body.Find("Description/Title").GetComponent<TMP_Text>();
        description.alignment=TextAlignmentOptions.TopLeft;
        description.textWrappingMode=TextWrappingModes.Normal;
        description.overflowMode=TextOverflowModes.Overflow;
        TaskUIBuilder.Flex(description.transform);
        schedule=body.Find("Schedule/GameObject/Title (2)").GetComponent<TMP_Text>();
        tags=body.Find("Tags/Tags"); subtasks=body.Find("SubTasks/TaskList");
        var templates=TaskUIBuilder.Rect(root,"DetailTemplates"); templates.gameObject.SetActive(false);
        var ignore=templates.gameObject.AddComponent<LayoutElement>(); ignore.ignoreLayout=true;
        tagTemplate=UnityEngine.Object.Instantiate(tags.GetChild(0).gameObject,templates);
        subtaskTemplate=UnityEngine.Object.Instantiate(subtasks.GetChild(0).gameObject,templates);
        var oldLayout=tags.GetComponent<LayoutGroup>();
        var tagPadding=oldLayout ? oldLayout.padding : new RectOffset(70,20,0,0);
        if(oldLayout) UnityEngine.Object.DestroyImmediate(oldLayout);
        var wrap=tags.gameObject.AddComponent<WrapLayoutGroup>(); wrap.spacing=new Vector2(10,8); wrap.padding=tagPadding;
        var tagSection=tags.parent.GetComponent<VerticalLayoutGroup>();
        if(tagSection) { tagSection.childControlWidth=true; tagSection.childForceExpandWidth=true; tagSection.childControlHeight=true; tagSection.childForceExpandHeight=false; tagSection.padding.bottom=12; }
        TaskUIBuilder.Flex(tags);
        fish=body.Find("Rewards/RewardsItem/FishCoins/Text (TMP)").GetComponent<TMP_Text>();
        xp=body.Find("Rewards/RewardsItem/EXP/Text (TMP)").GetComponent<TMP_Text>();
        complete=root.Find("Button/CompleteQuest").GetComponentInChildren<Button>(true);
        edit=root.Find("Button/Edit Button").GetComponentInChildren<Button>(true);
        delete=root.Find("Button/DeleteButton").GetComponentInChildren<Button>(true);
        if (MobileMainNavigation.UseAdaptiveLayout && AppPlatform.CloudSupported && !DemoProfile.IsActive)
        {
            var settings = root.root.GetComponentInChildren<SettingsLauncher>(true);
            if (settings)
            {
                reviewEdits = ui.Button(body, "Review task edits", "Review conflicting edits");
                reviewEdits.transform.SetSiblingIndex(body.Find("Title").GetSiblingIndex() + 1);
                reviewEdits.gameObject.SetActive(false);
                reviewEdits.onClick.AddListener(() =>
                {
                    if (settings && currentView != null)
                        settings.ReviewTask(reviewEdits.gameObject, currentView.task.id);
                });
            }
        }
        // Content scrolls inside the original viewport; clipping content itself would hide long lists.
        var contentMask=body.GetComponent<RectMask2D>(); if(contentMask) UnityEngine.Object.Destroy(contentMask);
        var scroll=root.Find("ScrollRect").GetComponent<ScrollRect>();
        scroll.content=(RectTransform)body; scroll.viewport=(RectTransform)scroll.transform; scroll.horizontal=false;
        // Let a swipe start in the whitespace between labels as well.
        if (MobileMainNavigation.UseAdaptiveLayout && !scroll.GetComponent<Graphic>())
            ui.Image(scroll.transform, Color.clear).raycastTarget = true;
        if(!scroll.GetComponent<RectMask2D>()) scroll.gameObject.AddComponent<RectMask2D>();
        var fitter=body.GetComponent<ContentSizeFitter>() ?? body.gameObject.AddComponent<ContentSizeFitter>();
        fitter.verticalFit=ContentSizeFitter.FitMode.PreferredSize;
        var contentSize=body.GetComponent<LayoutElement>(); if(contentSize) contentSize.ignoreLayout=true;
        var rect=(RectTransform)body; rect.anchorMin=new Vector2(0,1); rect.anchorMax=Vector2.one;
        rect.pivot=new Vector2(.5f,1); rect.anchoredPosition=Vector2.zero; rect.sizeDelta=Vector2.zero;
        var glow=root.Find("ScrollRect/BottomGlow"); if(glow) glow.gameObject.SetActive(false);
    }
    public void Render(TaskView view, Func<TaskView,string> scheduleText, SqlitePlayerService service,
        Action<TaskView> onEdit, Action<string> onComplete, Action<string> onDelete, Action<string> error, bool readOnly = false)
    {
        currentView=view;
        ApplyMobileSizing();
        TaskUIBuilder.Clear(tags); TaskUIBuilder.Clear(subtasks);
        title.text=view==null ? "Task Details" : view.task.title;
        description.text=view==null ? "Select a task to view its details." : view.task.description;
        var descriptionLayout=description.transform.parent.GetComponent<HorizontalLayoutGroup>();
        descriptionLayout.childControlWidth=true;
        descriptionLayout.childControlHeight=true;
        descriptionLayout.childForceExpandHeight=false;
        foreach(Transform section in body)
        {
            if (reviewEdits && section == reviewEdits.transform)
                section.gameObject.SetActive(view != null && !view.IsHistory && service.CloudEnabled &&
                    service.CloudConflicts.Any(c => c.kind == "Tasks" && c.target == view.task.id));
            else section.gameObject.SetActive(view!=null || section.name=="Title" || section.name=="Description");
        }
        description.transform.parent.gameObject.SetActive(!string.IsNullOrWhiteSpace(description.text));
        var difficulty=body.Find("Title/GameObject").GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>t.name.Contains("Difficulty"));
        if(difficulty) {
            difficulty.gameObject.SetActive(view!=null);
            if(view!=null) {
                var system=root.GetComponentInParent<TaskSystemUI>(true);
                TaskUIBuilder.DifficultyBadge(difficulty,view.task.difficulty,system.editor.difficultySprites);
                if (mobileUnits > 0) difficulty.GetComponentInChildren<TMP_Text>(true).color = TaskUIBuilder.Ink;
                SizeDifficulty(difficulty);
            }
        }
        root.Find("Button").gameObject.SetActive(view!=null && !view.IsHistory);
        complete.onClick.RemoveAllListeners(); edit.onClick.RemoveAllListeners(); delete.onClick.RemoveAllListeners();
        if(view==null) return;
        schedule.text=scheduleText(view);
        RefreshScheduleColor(service);
        for(int i=0;i<view.tagNames.Count;i++) {
            var chip=UnityEngine.Object.Instantiate(tagTemplate,tags); chip.SetActive(true);
            if (mobileUnits > 0) TaskUIBuilder.LayoutTag(chip,view.tagNames[i], 14 * mobileUnits, 28 * mobileUnits);
            else TaskUIBuilder.LayoutTag(chip,view.tagNames[i]);
            TagColors.Apply(chip,view.tagColors!=null && i<view.tagColors.Count ? view.tagColors[i] : TagColors.DefaultHex,tagTintSprite);
        }
        body.Find("Tags").gameObject.SetActive(view.tagNames.Count>0);
        foreach(var sub in view.task.subtasks) {
            var row=UnityEngine.Object.Instantiate(subtaskTemplate,subtasks); row.SetActive(true); row.name="Subtask_"+sub.id;
            row.GetComponentInChildren<TMP_Text>(true).text=sub.title;
            var toggle=row.GetComponentInChildren<Toggle>(true); toggle.onValueChanged.RemoveAllListeners();
            if (mobileUnits > 0) FitSubtask((RectTransform)row.transform);
            toggle.SetIsOnWithoutNotify(view.Completed || view.occurrence.completedSubtaskIds.Contains(sub.id));
            toggle.interactable=!readOnly && !view.IsHistory && !view.Completed && service.Eligible(view.task);
            toggle.onValueChanged.AddListener(async value=> {
                toggle.interactable=false;
                bool saved=!(view.task.daily && view.occurrence.day != TaskService.DateKey(service.LocalNow)) && (await service.SetSubtaskAsync(view.task.id,sub.id,value)).Succeeded;
                if(!toggle || !toggle.gameObject.activeInHierarchy)return;
                toggle.interactable=true;
                if(!saved) {error(service.LastError ?? "The day has changed. Reopen today’s task.");toggle.SetIsOnWithoutNotify(!value);}
            });
        }
        body.Find("SubTasks").gameObject.SetActive(view.task.subtasks.Count>0);
        var reward = service.PreviewReward(view);
        fish.text=reward.fishCoins.ToString();
        xp.text=reward.experience.ToString();
        complete.interactable=!readOnly && !view.Completed && service.Eligible(view.task);
        delete.interactable = !readOnly;
        complete.onClick.AddListener(()=>onComplete(view.task.id)); edit.onClick.AddListener(()=>onEdit(view)); delete.onClick.AddListener(()=>onDelete(view.task.id));
        LayoutRebuilder.MarkLayoutForRebuild((RectTransform)body);
    }
    private void ApplyMobileSizing()
    {
        if (!canvas || !MobileMainNavigation.UseAdaptiveLayout) return;
        float units = MobileDesignTokens.Dp(1, MobileMainNavigation.DisplayDensity, canvas.scaleFactor);
        // A short day sheet can leave less space than a full page in landscape.
        // Measure the scroll viewport, excluding the fixed action buttons.
        float available = ((RectTransform)body.parent).rect.height;
        bool compact = MobileDesignTokens.IsShortLandscape || available < 285 * units;
        if (Mathf.Approximately(units, mobileUnits) && compact == compactDetails) return;
        mobileUnits = units;
        compactDetails = compact;
        if (reviewEdits)
        {
            float height = 48 * units;
            var rect = (RectTransform)reviewEdits.transform;
            TaskUIBuilder.Height(rect, height);
            // The original details layout controls widths only.
            rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
            MobileTheme.Pill(reviewEdits.image, height, MobileTheme.Sky);
            MobilePopupLayout.FitText(reviewEdits.GetComponentInChildren<TMP_Text>(true), 16 * units, 12 * units);
        }
        if (body.TryGetComponent<VerticalLayoutGroup>(out var layout))
        {
            layout.spacing = (compact ? 7 : 12) * units;
            int edge = Mathf.RoundToInt(10 * units);
            int vertical = compact ? Mathf.RoundToInt(6 * units) : edge;
            layout.padding = new RectOffset(edge, edge, vertical, vertical);
        }
        if (root.Find("background") is RectTransform frame)
            MobileTheme.Surface(frame.GetComponent<Image>(), 24 * units, Color.white);
        foreach (var section in new[] { body.Find("Tags/Title"), body.Find("SubTasks/SubTasksTitle") })
        {
            TaskUIBuilder.Height((RectTransform)section, 30 * units);
            section.Find("Icon").GetComponent<RectTransform>().sizeDelta = Vector2.one * (20 * units);
            ConfigureLabel(section.GetComponentInChildren<TMP_Text>(true), 135, units);
        }
        foreach (Transform tag in tags)
        {
            var caption = tag.GetComponentInChildren<TMP_Text>(true);
            if (caption) TaskUIBuilder.LayoutTag(tag.gameObject, caption.text, 14 * units, 28 * units);
        }
        // Only resize bound rows. The prefab also contains illustrative
        // placeholders before Render replaces them with the task subtasks.
        foreach (RectTransform row in subtasks)
            if (row.gameObject.activeSelf && row.name.StartsWith("Subtask_", StringComparison.Ordinal))
                FitSubtask(row);
        MobileDesignTokens.MinimumFont(title, MobileDesignTokens.FontTitle * units);
        MobileDesignTokens.MinimumFont(description, MobileDesignTokens.FontBody * units);

        var scheduleRow = (RectTransform)body.Find("Schedule");
        var scheduleLabels = (RectTransform)schedule.transform.parent;
        scheduleRow.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, (compact ? 48 : 56) * units);
        scheduleLabels.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, (compact ? 46 : 52) * units);
        scheduleLabels.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 218 * units);
        ConfigureLabel(scheduleLabels.Find("Title (1)").GetComponent<TMP_Text>(), 218, units);
        ConfigureLabel(schedule, 218, units);
        MobilePopupLayout.FitText(schedule, 16 * units, 12 * units);
        var scheduleIcon = (RectTransform)scheduleRow.Find("ScheduleIcon");
        scheduleIcon.sizeDelta = Vector2.one * (20 * units);

        var rewardTitle = (RectTransform)body.Find("Rewards/Title");
        rewardTitle.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 158 * units);
        rewardTitle.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 28 * units);
        ConfigureLabel(rewardTitle.Find("Text").GetComponent<TMP_Text>(), 110, units);
        var rewardRow = (RectTransform)fish.transform.parent.parent;
        rewardRow.sizeDelta = (compact ? new Vector2(184, 36) : new Vector2(156, 58)) * units;
        var rewards = (RectTransform)rewardTitle.parent;
        float rewardHeight = (compact ? 70 : 94) * units;
        TaskUIBuilder.Height(rewards, rewardHeight);
        rewards.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, rewardHeight);
        rewardTitle.Find("Icon").GetComponent<RectTransform>().sizeDelta = Vector2.one * (20 * units);
        foreach (var label in new[] { fish, xp })
        {
            var plate = (RectTransform)label.transform.parent;
            plate.sizeDelta = (compact ? new Vector2(82, 34) : new Vector2(56, 56)) * units;
            MobileTheme.Surface(plate.GetComponent<Image>(), 16 * units, MobileTheme.Mist);
            MobilePopupLayout.Place(plate.Find("ItemIcon"), (compact ? 7 : 15) * units, 4 * units, 26 * units, 26 * units);
            if (compact) MobilePopupLayout.Place(label.transform, 33 * units, 4 * units, 44 * units, 26 * units);
            else MobilePopupLayout.Place(label.transform, 2 * units, 28 * units, 52 * units, 26 * units);
            MobilePopupLayout.FitText(label, 16 * units, 12 * units);
            label.textWrappingMode = TextWrappingModes.NoWrap;
        }

        var actions = (RectTransform)complete.transform.parent.parent;
        var group = actions.GetComponent<HorizontalLayoutGroup>();
        group.childControlWidth = group.childControlHeight = true;
        group.childForceExpandWidth = group.childForceExpandHeight = false;
        group.spacing = 8 * units;
        int padding = Mathf.RoundToInt(8 * units);
        group.padding = new RectOffset(padding, padding, padding, padding);
        TaskUIBuilder.Height(actions, 64 * units);
        foreach (var button in new[] { complete, edit, delete })
        {
            var slot = TaskUIBuilder.Height((RectTransform)button.transform.parent, 48 * units);
            slot.minWidth = slot.preferredWidth = (button == complete ? 130 : 48) * units;
            slot.flexibleWidth = button == complete ? 1 : 0;
            TaskUIBuilder.Stretch((RectTransform)button.transform);
            MobileTheme.TintStates(button);
            if (button == complete) MobileTheme.Pill(button.image, 48 * units, MobileTheme.Action);
            else
            {
                MobileTheme.Circle(button.image, button == edit ? MobileTheme.Sky : MobileTheme.Danger);
                if (button.transform.Find(button == edit ? "Icon" : "Image") is RectTransform icon)
                    TaskUIBuilder.Stretch(icon, 11 * units, 11 * units, 11 * units, 11 * units);
            }
            MobileDesignTokens.MinimumFont(button.GetComponentInChildren<TMP_Text>(true), MobileDesignTokens.FontBody * units);
        }
        var difficulty = title.transform.parent.GetComponentsInChildren<Transform>(true)
            .FirstOrDefault(item => item.name.Contains("Difficulty"));
        if (difficulty) SizeDifficulty(difficulty);
        LayoutRebuilder.MarkLayoutForRebuild((RectTransform)body);
    }

    private void FitSubtask(RectTransform row)
    {
        var toggle = row.GetComponentInChildren<Toggle>(true);
        var label = row.GetComponentInChildren<TMP_Text>(true);
        float u = mobileUnits;
        var group = row.GetComponent<HorizontalLayoutGroup>();
        group.childAlignment = TextAnchor.MiddleLeft;
        group.spacing = 10 * u;
        group.padding.left = Mathf.RoundToInt(12 * u);
        var slot = TaskUIBuilder.Height((RectTransform)toggle.transform, 23 * u);
        slot.minWidth = slot.preferredWidth = 23 * u;
        MobileTheme.SubtaskToggle(toggle, u);
        MobileDesignTokens.MinimumHitArea(toggle.targetGraphic, 48 * u, 12.5f * u);
        label.fontSize = 15 * u;
        label.color = TaskUIBuilder.Ink;
        label.enableAutoSizing = false;
        label.textWrappingMode = TextWrappingModes.Normal;
        TaskUIBuilder.Flex(label.transform);
        var size = row.GetComponent<LayoutElement>() ?? row.gameObject.AddComponent<LayoutElement>();
        size.minHeight = 48 * u;
    }

    private static void ConfigureLabel(TMP_Text label, float width, float units)
    {
        MobileDesignTokens.MinimumFont(label, MobileDesignTokens.FontBody * units);
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width * units);
        label.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 24 * units);
    }

    private void SizeDifficulty(Transform badge)
    {
        var size = TaskUIBuilder.Height((RectTransform)badge, Mathf.Max(34, 30 * mobileUnits));
        size.minWidth = size.preferredWidth = Mathf.Max(80, 62 * mobileUnits);
        size.flexibleWidth = 0;
        MobileDesignTokens.MinimumFont(badge.GetComponentInChildren<TMP_Text>(true), MobileDesignTokens.FontCaption * mobileUnits);
    }

    public void RefreshScheduleColor(SqlitePlayerService service)
    {
        if(currentView!=null) schedule.color=service.IsOverdue(currentView) ? TaskUIBuilder.Overdue : TaskUIBuilder.ScheduleInk;
    }
    public void RefreshLayout()
    {
        if (!root.gameObject.activeInHierarchy || title.rectTransform.rect.width <= 0) return;
        ApplyMobileSizing();
        float height = Mathf.Max(50,title.GetPreferredValues(title.text,title.rectTransform.rect.width,0).y);
        var row = (RectTransform)title.transform.parent;
        var section = (RectTransform)row.parent;
        if (Mathf.Abs(section.rect.height-height)>.1f)
        {
            TaskUIBuilder.Height(title.rectTransform,height);
            TaskUIBuilder.Height(row,height); TaskUIBuilder.Height(section,height);
            row.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,height);
            section.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,height);
            LayoutRebuilder.MarkLayoutForRebuild((RectTransform)body);
        }
        var descriptionSection=(RectTransform)description.transform.parent;
        float descriptionWidth=((RectTransform)body).rect.width-body.GetComponent<VerticalLayoutGroup>().padding.horizontal;
        if(descriptionSection.gameObject.activeSelf && descriptionWidth>0 && Mathf.Abs(descriptionSection.rect.width-descriptionWidth)>.1f)
        {
            descriptionSection.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,descriptionWidth);
            LayoutRebuilder.MarkLayoutForRebuild((RectTransform)body);
        }
        if(descriptionSection.gameObject.activeSelf && description.rectTransform.rect.width>0)
        {
            float textHeight=description.GetPreferredValues(description.text,description.rectTransform.rect.width,0).y;
            float descriptionHeight=textHeight+descriptionSection.GetComponent<HorizontalLayoutGroup>().padding.vertical+16;
            TaskUIBuilder.Height(description.rectTransform,textHeight);
            TaskUIBuilder.Height(descriptionSection,descriptionHeight);
            if(Mathf.Abs(descriptionSection.rect.height-descriptionHeight)>.1f)
            {
                descriptionSection.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,descriptionHeight);
                LayoutRebuilder.MarkLayoutForRebuild((RectTransform)body);
            }
        }
        // The original content layout reads section RectTransforms rather than controlling their height.
        var tagSection = (RectTransform)tags.parent;
        float tagHeight = Mathf.Max(100,tagSection.GetComponent<VerticalLayoutGroup>().preferredHeight);
        if (tagSection.gameObject.activeSelf && Mathf.Abs(tagSection.rect.height-tagHeight)>.1f)
        {
            tagSection.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,tagHeight);
            LayoutRebuilder.MarkLayoutForRebuild((RectTransform)body);
        }
    }
}
