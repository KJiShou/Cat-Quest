using TMPro;
using UnityEngine;
using UnityEngine.UI;
using System.Linq;

// Keep the authored controls even when a bind temporarily hides the tick or tag chip.
internal sealed class TaskRowBindings : MonoBehaviour
{
    public TMP_Text title, schedule, fish, experience;
    public Transform tick, tags, difficulty;
    static Transform AuthoredControl(Transform row, string name)
    {
        return TaskUIBuilder.Find(row,name) ?? row.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>t.name==name);
    }
    public static TaskRowBindings For(GameObject row)
    {
        if (row.TryGetComponent<TaskRowBindings>(out var cached)) return cached;
        cached = row.AddComponent<TaskRowBindings>();
        cached.title = TaskUIBuilder.Find(row.transform,"TaskName").GetComponent<TMP_Text>();
        cached.schedule = TaskUIBuilder.Find(row.transform,"DateTime").GetComponent<TMP_Text>();
        cached.tick = AuthoredControl(row.transform,"Tick");
        cached.tags = AuthoredControl(row.transform,"Tags");
        cached.difficulty = TaskUIBuilder.Find(row.transform,"Normal_Difficulty");
        foreach (var text in row.GetComponentsInChildren<TMP_Text>(true)) {
            if (text.name == "FishNum") cached.fish = text;
            else if (text.name == "FishNum (1)") cached.experience = text;
        }
        return cached;
    }

    public void FitPhoneRow(float units, bool complete)
    {
        MobileTheme.Surface(GetComponent<Image>(), 20 * units, Color.white);
        MobileTheme.Lift(GetComponent<Image>(), 2 * units);
        MobileTheme.TintStates(GetComponent<Button>());
        MobilePopupLayout.FitText(title, 17 * units, 15 * units);
        var label = difficulty.GetComponentInChildren<TMP_Text>(true);
        MobilePopupLayout.FitText(label, 12 * units, 10 * units);
        label.color = TaskUIBuilder.Ink;
        var line = schedule.transform.parent.GetComponent<HorizontalLayoutGroup>();
        line.spacing = 4 * units;
        line.childControlHeight = true;
        line.childForceExpandHeight = false;
        TaskUIBuilder.Height(schedule.rectTransform, 22 * units);
        var icon = (RectTransform)line.transform.Find("ScheduleIcon");
        var layout = TaskUIBuilder.Height(icon, 14 * units);
        layout.minWidth = layout.preferredWidth = 14 * units;
        var box = tick.parent.GetComponent<Image>();
        if (box.TryGetComponent<Button>(out var checkButton)) MobileTheme.TintStates(checkButton);
        if (complete) MobileTheme.Circle(box, MobileTheme.Navy);
        else MobileTheme.CheckRing(box, new Color32(108, 145, 187, 255));
        tick.GetComponent<Image>().preserveAspect = true;
        // Keep a fixed column for amounts. Percentage widths squash the round
        // icons and can put the completion time under the fish count.
        var column = (RectTransform)title.transform.parent;
        TaskUIBuilder.Stretch(column, 45 * units, 9 * units, 4 * units, 4 * units);
        TaskUIBuilder.Stretch(title.rectTransform, 0, 65 * units, 0, 32 * units);
        TaskUIBuilder.Stretch((RectTransform)line.transform, 0, 93 * units, 34 * units, 2 * units);
        var scheduleWidth = schedule.GetComponent<LayoutElement>();
        scheduleWidth.minWidth = 0;
        schedule.overflowMode = TextOverflowModes.Ellipsis;
        MobilePopupLayout.FitText(schedule, 13 * units, 11 * units);
        PlaceRight((RectTransform)difficulty, 10, 22, 59, 23, units);
        PlaceRight((RectTransform)transform.Find("FishIcon"), 81, 55, 17, 17, units);
        PlaceRight((RectTransform)transform.Find("FishIcon (1)"), 34, 55, 17, 17, units);
        PlaceRight(fish.rectTransform, 53, 55, 27, 22, units);
        PlaceRight(experience.rectTransform, 6, 55, 27, 22, units);
        MobilePopupLayout.FitText(fish, 13 * units, 10 * units);
        MobilePopupLayout.FitText(experience, 13 * units, 10 * units);
        var check = (RectTransform)tick.parent;
        check.anchorMin = check.anchorMax = new Vector2(0, .5f);
        check.pivot = Vector2.one * .5f;
        check.sizeDelta = Vector2.one * (23 * units);
        check.anchoredPosition = Vector2.right * (23 * units);
        MobileDesignTokens.MinimumHitArea(box, 48 * units, 15 * units);
    }

    static void PlaceRight(RectTransform rect, float right, float y, float width, float height, float units)
    {
        rect.anchorMin = rect.anchorMax = Vector2.one;
        rect.pivot = Vector2.one * .5f;
        rect.sizeDelta = new Vector2(width, height) * units;
        rect.anchoredPosition = new Vector2(-right - width * .5f, -y) * units;
    }

    public void ApplyMobileSizing()
    {
        float units = MobileDesignTokens.Units(transform);
        if (units <= 0) return;
        MobileDesignTokens.MinimumFont(title, MobileDesignTokens.FontSubhead * units);
        MobileDesignTokens.MinimumFont(schedule, MobileDesignTokens.FontCaption * units);
        MobileDesignTokens.MinimumFont(fish, MobileDesignTokens.FontCaption * units);
        MobileDesignTokens.MinimumFont(experience, MobileDesignTokens.FontCaption * units);
        if (tick && tick.parent.TryGetComponent<UnityEngine.UI.Image>(out var box))
            MobileDesignTokens.MinimumHitArea(box, MobileDesignTokens.MinTouchTarget * units, 12 * units);
    }
}
