using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Draft selections survive switching panels; only Apply/Clear changes the task query.
public sealed class TaskFilterDialog : MonoBehaviour
{
    public Button difficultyTab, tagsTab, apply, clear, close, backdrop;
    public TMP_Text difficultyLabel, tagsLabel;
    public GameObject difficultyFocus, tagsFocus;
    public GameObject difficultyPanel, tagsPanel, emptyTags;
    public Toggle[] difficultyOptions; // Any, Easy, Normal, Hard.
    public RectTransform tagContent;
    public Toggle tagTemplate;
    public ScrollRect tagScroll;
    readonly HashSet<string> selectedTags = new HashSet<string>();
    TaskDifficulty? selectedDifficulty;
    Action<TaskDifficulty?, HashSet<string>> commit;
    GameObject returnSelection;

    void Awake()
    {
        difficultyTab.onClick.AddListener(() => SelectPanel(false));
        tagsTab.onClick.AddListener(() => SelectPanel(true));
        apply.onClick.AddListener(() => Commit(false));
        clear.onClick.AddListener(() => Commit(true));
        close.onClick.AddListener(Dismiss);
        backdrop.onClick.AddListener(Dismiss);
        for (int i = 0; i < difficultyOptions.Length; i++)
        {
            int index = i;
            difficultyOptions[i].onValueChanged.AddListener(on => {
                if (!on) return;
                selectedDifficulty = index == 0 ? (TaskDifficulty?)null : (TaskDifficulty)(index - 1);
                for (int j = 0; j < difficultyOptions.Length; j++)
                    difficultyOptions[j].SetIsOnWithoutNotify(j == index);
                UpdateLabels();
            });
        }
    }

    public void Show(TaskDifficulty? difficulty, IEnumerable<string> tags, List<QuestTag> catalog,
        Action<TaskDifficulty?, HashSet<string>> onApply)
    {
        returnSelection = EventSystem.current ? EventSystem.current.currentSelectedGameObject : null;
        selectedDifficulty = difficulty;
        selectedTags.Clear(); selectedTags.UnionWith(tags);
        selectedTags.RemoveWhere(id => !catalog.Exists(t => t.id == id));
        commit = onApply;
        foreach (Transform child in tagContent)
            if (child != tagTemplate.transform) { child.gameObject.SetActive(false); Destroy(child.gameObject); }
        foreach (var tag in catalog)
        {
            var option = Instantiate(tagTemplate, tagContent);
            option.name = "Tag_" + tag.id;
            var chip = option.transform.Find("TagColor").gameObject;
            chip.GetComponentInChildren<TMP_Text>(true).text = tag.name;
            TagColors.Apply(chip, tag.colorHex, chip.GetComponent<Image>().sprite);
            option.SetIsOnWithoutNotify(selectedTags.Contains(tag.id));
            option.onValueChanged.AddListener(on => {
                if (on) selectedTags.Add(tag.id); else selectedTags.Remove(tag.id);
                UpdateLabels();
            });
            option.gameObject.SetActive(true);
        }
        emptyTags.SetActive(catalog.Count == 0);
        for (int i = 0; i < difficultyOptions.Length; i++)
            difficultyOptions[i].SetIsOnWithoutNotify(i == (difficulty.HasValue ? (int)difficulty.Value + 1 : 0));
        gameObject.SetActive(true); transform.SetAsLastSibling();
        if (MobileMainNavigation.UseAdaptiveLayout) FitPhone();
        SelectPanel(false); UpdateLabels();
        tagScroll.verticalNormalizedPosition = 1;
        if (EventSystem.current) EventSystem.current.SetSelectedGameObject(difficultyTab.gameObject);
    }

    void FitPhone()
    {
        var card = (RectTransform)apply.transform.parent;
        card.sizeDelta = new Vector2(640, 744);
        card.Find("TopFrame02").gameObject.SetActive(false);
        MobileTheme.Surface(card.GetComponent<Image>(), 54, Color.white);
        MobileTheme.Lift(card.GetComponent<Image>(), 6);
        var heading = card.Find("Text_Title").GetComponent<TMP_Text>();
        MobilePopupLayout.Place(heading.transform, 72, 14, 496, 76);
        MobilePopupLayout.FitText(heading, 42, 35);
        heading.color = TaskUIBuilder.Ink;
        MobilePopupLayout.Place(close.transform, 548, 12, 78, 78);
        MobileTheme.Circle(close.image, MobileTheme.Mist);
        close.transform.Find("Icon_Close").GetComponent<RectTransform>().sizeDelta = Vector2.one * 34;
        var tabs = difficultyTab.transform.parent;
        MobilePopupLayout.Place(tabs, 30, 105, 580, 96);
        MobileTheme.Pill(tabs.GetComponent<Image>(), 96, MobileTheme.Mist);
        MobileTheme.Lift(tabs.GetComponent<Image>(), 2);
        MobilePopupLayout.Place(difficultyTab.transform, 8, 8, 280, 80);
        MobilePopupLayout.Place(tagsTab.transform, 292, 8, 280, 80);
        MobilePopupLayout.FitText(difficultyLabel, 32, 26);
        MobilePopupLayout.FitText(tagsLabel, 32, 26);
        MobilePopupLayout.Place(difficultyPanel.transform, 42, 219, 556, 374);
        MobilePopupLayout.Place(tagsPanel.transform, 42, 219, 556, 374);
        foreach (var panel in new[] { difficultyPanel.transform, tagContent })
        {
            var column = panel.GetComponent<VerticalLayoutGroup>();
            column.spacing = 6;
            column.childForceExpandHeight = false;
            foreach (RectTransform row in panel)
            {
                if (!row.TryGetComponent<Toggle>(out var toggle)) continue;
                TaskUIBuilder.Height(row, 88);
                var box = (RectTransform)row.Find("Box");
                var slot = TaskUIBuilder.Height(box, 44);
                slot.preferredWidth = slot.minWidth = 44;
                MobileTheme.Circle(box.GetComponent<Image>(), MobileTheme.Sky);
                var mark = (RectTransform)box.Find("Check");
                TaskUIBuilder.Stretch(mark, 7, 7, 7, 7);
                MobileTheme.Circle(mark.GetComponent<Image>(), MobileTheme.Navy);
                row.GetComponent<HorizontalLayoutGroup>().spacing = 20;
                var text = toggle.GetComponentInChildren<TMP_Text>(true);
                text.fontSize = 32;
                text.enableAutoSizing = false;
                TaskUIBuilder.Height(text.rectTransform, 62);
            }
        }
        var empty = emptyTags.GetComponentInChildren<TMP_Text>(true);
        if (empty) MobilePopupLayout.FitText(empty, 32, 26);
        MobilePopupLayout.Place(clear.transform, 28, 612, 274, 104);
        MobilePopupLayout.Place(apply.transform, 320, 612, 292, 104);
        foreach (var button in new[] { clear, apply })
        {
            MobileTheme.Pill(button.image, 104, button == apply ? MobileTheme.Action : MobileTheme.Mist);
            MobilePopupLayout.FitText(button.GetComponentInChildren<TMP_Text>(true), 34, 28);
        }
        MobilePopupLayout.Apply(card, preferredWidth: 340);
    }

    void LayoutTags()
    {
        foreach (Transform child in tagContent)
        {
            if (child == tagTemplate.transform) continue;
            var chip = child.Find("TagColor").gameObject;
            var label = chip.GetComponentInChildren<TMP_Text>(true);
            label.ForceMeshUpdate();
            if (MobileMainNavigation.UseAdaptiveLayout) TaskUIBuilder.LayoutTag(chip, label.text, 30, 60);
            else TaskUIBuilder.LayoutTag(chip, label.text);
            var size = chip.GetComponent<LayoutElement>();
            size.minWidth = 0;
            size.preferredWidth = Mathf.Min(size.preferredWidth, 440);
            label.overflowMode = TextOverflowModes.Ellipsis;
        }
    }

    void SelectPanel(bool tags)
    {
        difficultyPanel.SetActive(!tags); tagsPanel.SetActive(tags);
        if (tags) LayoutTags();
        if (MobileMainNavigation.UseAdaptiveLayout)
        {
            difficultyFocus.SetActive(false);
            tagsFocus.SetActive(false);
            difficultyLabel.color = tags ? MobileTheme.Muted : Color.white;
            tagsLabel.color = tags ? Color.white : MobileTheme.Muted;
            MobileTheme.Pill(difficultyTab.image, 80, tags ? Color.clear : MobileTheme.Navy);
            MobileTheme.Pill(tagsTab.image, 80, tags ? MobileTheme.Navy : Color.clear);
            return;
        }
        difficultyFocus.SetActive(!tags); tagsFocus.SetActive(tags);
        difficultyLabel.color = tags ? new Color32(193,201,208,255) : new Color32(88,121,255,255);
        tagsLabel.color = tags ? new Color32(88,121,255,255) : new Color32(193,201,208,255);
    }
    void UpdateLabels()
    {
        difficultyLabel.text = selectedDifficulty.HasValue ? "Difficulty (1)" : "Difficulty";
        tagsLabel.text = selectedTags.Count > 0 ? "Tags (" + selectedTags.Count + ")" : "Tags";
    }
    void Commit(bool reset)
    {
        var action = commit;
        var difficulty = reset ? null : selectedDifficulty;
        var tags = reset ? new HashSet<string>() : new HashSet<string>(selectedTags);
        Dismiss(); action?.Invoke(difficulty, tags);
    }
    public void Dismiss()
    {
        commit = null;
        gameObject.SetActive(false);
        if (EventSystem.current && returnSelection && returnSelection.activeInHierarchy)
            EventSystem.current.SetSelectedGameObject(returnSelection);
        returnSelection = null;
    }
    void Update() { if (!MobileMainNavigation.UseAdaptiveLayout && UiInput.BackPressed) Dismiss(); }
}
