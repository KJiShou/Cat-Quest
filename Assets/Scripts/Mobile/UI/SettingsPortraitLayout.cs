using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Reflows the authored Settings and tag controls on phones.
[DisallowMultipleComponent]
public sealed class SettingsPortraitLayout : MonoBehaviour
{
    private RectTransform card, header, viewport, content;
    private ScrollRect scroll;
    private Canvas canvas;
    private Rect lastSafeArea;
    private float lastUnits;
    private int lastVisible;

    private static readonly string[] Rows =
    {
        "Alarm_Group(Clone)", "Sound_Group(Clone)", "Music_Group(Clone)", "CloudSync", "ReduceMotion",
        "PauseMusicWhenUnfocused", "PreloadPetWidget", "Account", "TagManage", "AI",
        "ImportBackup", "ExportBackup", "AppUpdates", "DefaultTaskTab", "DashboardRanking",
        "DashboardComponents", "SignOut", "Status"
    };
    private readonly RectTransform[] rows = new RectTransform[Rows.Length];

    public void Prepare(RectTransform popup)
    {
        if (!popup) return;
        if (!card)
        {
            card = popup;
            canvas = card.GetComponentInParent<Canvas>().rootCanvas;
            header = card.Find("TopBar") as RectTransform;
            content = new TaskUIBuilder(null, null).ScrollContent(card, "Settings scroll area");
            viewport = (RectTransform)content.parent;
            scroll = viewport.GetComponent<ScrollRect>();
            TaskUIBuilder.Stretch(viewport);
            for (int i = 0; i < Rows.Length; i++)
            {
                rows[i] = card.Find(Rows[i]) as RectTransform;
                if (rows[i] && Rows[i] is "AI" or "Alarm_Group(Clone)" or "ImportBackup"
                    or "ExportBackup" or "DashboardRanking")
                    rows[i].gameObject.SetActive(false);
                if (rows[i] && Rows[i] == "AppUpdates" && Application.platform != RuntimePlatform.Android)
                    rows[i].gameObject.SetActive(false);
                if (rows[i] && Rows[i] == "Account")
                    rows[i].GetComponentInChildren<TMP_Text>(true).text = "Edit name";
                if (Rows[i] == "DashboardComponents" && rows[i])
                {
                    rows[i].Find("Leaderboard").gameObject.SetActive(false);
                    rows[i].Find("Character").gameObject.SetActive(false);
                    rows[i].Find("Label").GetComponent<TMP_Text>().text = "Home and rewards";
                }
                if (rows[i]) rows[i].SetParent(content, false);
            }
            header.SetAsLastSibling();
        }
        Layout();
    }

    private void LateUpdate()
    {
        if (card && card.gameObject.activeInHierarchy) Layout();
    }

    // Keep the cloud state machine and authored controls shared with desktop.
    // The Settings sheet owns the phone entry and sign-out rows.
    internal static void PrepareCloud(RectTransform popup, CloudPanelView view, bool tall)
    {
        var bar = popup.Find("TopBar");
        var title = bar.Find("Text_Title").GetComponent<TMP_Text>();
        int closeSize = tall ? 132 : 104;
        int height = tall ? 154 : 114;
        MobileTheme.Surface(popup.GetComponent<Image>(), tall ? 82 : 58, Color.white);
        if (popup.Find("TopFrame01") is RectTransform plate) plate.gameObject.SetActive(false);
        if (bar.Find("Icon_PopupTitle") is RectTransform logo) logo.gameObject.SetActive(false);
        MobileTheme.Surface(bar.GetComponent<Image>(), 48, Color.clear);
        MobilePopupLayout.Place(bar, 0, 0, 1120, height);
        MobilePopupLayout.Place(title.transform, 158, 12, 804, height - 20);
        title.color = MobileTheme.Navy;
        MobilePopupLayout.FitText(title, tall ? 60 : 48, 35);
        MobileTheme.TintStates(view.Close);
        MobileTheme.Circle(view.Close.image, MobileTheme.Mist);
        MobilePopupLayout.Place(view.Close.transform, 1096 - closeSize, 12, closeSize, closeSize);
        float inset = closeSize * .28f;
        MobilePopupLayout.Place(view.Close.transform.Find("Icon_Close"), inset, inset,
            closeSize - 2 * inset, closeSize - 2 * inset);
        foreach (var button in new[] { view.Primary, view.Secondary, view.Tertiary })
        {
            MobileTheme.TintStates(button);
            MobileTheme.Pill(button.image, ((RectTransform)button.transform).sizeDelta.y,
                button == view.Primary ? MobileTheme.Action : MobileTheme.Mist);
            var label = button.GetComponentInChildren<TMP_Text>(true);
            label.color = MobileTheme.Navy;
            MobilePopupLayout.FitText(label, tall ? 46 : 35, tall ? 34 : 27);
        }
        MobileTheme.Surface(view.Field.image, 38, MobileTheme.Mist);
        MobileTheme.Surface(view.Field.transform.Find("InnerFrame").GetComponent<Image>(), 36, MobileTheme.Mist);
        TaskUIBuilder.Stretch(view.Field.textViewport, 28, 28, 6, 6);
        view.Field.textComponent.color = MobileTheme.Navy;
        if (view.Field.placeholder is TMP_Text placeholder)
        {
            placeholder.color = MobileTheme.Muted;
            placeholder.fontSize = tall ? 40 : 30;
        }
    }

    internal static void PrepareSubpage(RectTransform popup, string view)
    {
        // A shared local width keeps the text and action sizes consistent
        // between the list, the colour picker and delete confirmation.
        popup.sizeDelta = new Vector2(800, view == "Tags" ? 820 : view == "TagEditor" ? 712 : 510);
        var bar = popup.Find("TopBar");
        MobileTheme.Surface(popup.GetComponent<Image>(), 68, Color.white);
        if (popup.Find("TopFrame01") is RectTransform plate) plate.gameObject.SetActive(false);
        if (bar.Find("Icon_PopupTitle") is RectTransform logo) logo.gameObject.SetActive(false);
        MobileTheme.Surface(bar.GetComponent<Image>(), 52, Color.clear);
        MobileTheme.Circle(bar.Find("Button_Close").GetComponent<Image>(), MobileTheme.Mist);
        MobilePopupLayout.Place(bar, 0, 0, 800, 110);
        MobilePopupLayout.Place(bar.Find("Text_Title"), 112, 24, 576, 82);
        MobilePopupLayout.Place(bar.Find("Button_Close"), 680, 12, 105, 105);
        if (view == "Account")
        {
            bar.Find("Text_Title").GetComponent<TMP_Text>().text = "Edit name";
            foreach (string part in new[] { "Identity", "Privacy", "UploadLabel" })
                popup.Find(part).gameObject.SetActive(false);
            var field = popup.Find("PlayerName").GetComponent<TMP_InputField>();
            field.characterLimit = 20;
            field.textComponent.richText = false;
            field.textComponent.color = TaskUIBuilder.Ink;
            var nameLabel = popup.Find("NameLabel").GetComponent<TMP_Text>();
            nameLabel.text = "Your name (up to 20 characters)";
            nameLabel.color = MobileTheme.Navy;
            MobilePopupLayout.Place(nameLabel.transform, 44, 123, 712, 57);
            MobilePopupLayout.Place(field.transform, 36, 188, 728, 108);
            MobileTheme.Surface(field.image, 38, MobileTheme.Mist);
            MobileTheme.Surface(field.transform.Find("InnerFrame").GetComponent<Image>(), 36, MobileTheme.Mist);
            TaskUIBuilder.Stretch(field.textViewport, 28, 28, 6, 6);
            var status = popup.Find("Status").GetComponent<TMP_Text>();
            MobilePopupLayout.Place(status.transform, 42, 304, 716, 72);
            status.alignment = TextAlignmentOptions.Center;
            MobilePopupLayout.FitText(status, 37, 28);
            var save = popup.Find("SaveName");
            MobilePopupLayout.Place(save, 36, 384, 728, 102);
            MobileTheme.Pill(save.GetComponent<Image>(), 102, MobileTheme.Action);
            save.GetComponentInChildren<TMP_Text>(true).color = TaskUIBuilder.Ink;
        }
        else if (view == "Tags")
        {
            MobilePopupLayout.Place(popup.Find("AddTag"), 36, 132, 728, 110);
            MobileTheme.Pill(popup.Find("AddTag").GetComponent<Image>(), 110, MobileTheme.Action);
            TaskUIBuilder.Stretch((RectTransform)popup.Find("TagScroll"), 34, 34, 264, 34);
            MobilePopupLayout.Place(popup.Find("EmptyTags"), 44, 414, 712, 100);
        }
        else if (view == "TagEditor")
        {
            MobilePopupLayout.Place(popup.Find("NameLabel"), 42, 118, 712, 52);
            MobilePopupLayout.Place(popup.Find("TagName"), 36, 180, 728, 106);
            MobilePopupLayout.Place(popup.Find("ColourLabel"), 42, 306, 712, 52);
            for (int i = 0; i < 6; i++)
                MobilePopupLayout.Place(popup.Find("Colour_" + i), 40 + i * 123, 362, 105, 96);
            var preview = (RectTransform)popup.Find("TagPreview");
            preview.anchoredPosition = Vector2.down * 148;
            preview.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 68);
            var name = popup.Find("TagName");
            MobileTheme.Surface(name.GetComponent<Image>(), 38, MobileTheme.Mist);
            MobileTheme.Surface(name.Find("InnerFrame").GetComponent<Image>(), 36, MobileTheme.Mist);
            MobileTheme.Pill(popup.Find("SaveTag").GetComponent<Image>(), 98, MobileTheme.Action);
            MobilePopupLayout.Place(popup.Find("Error"), 30, 538, 740, 55);
            MobilePopupLayout.Place(popup.Find("SaveTag"), 36, 596, 728, 98);
        }
        else
        {
            MobilePopupLayout.Place(popup.Find("Message"), 44, 122, 712, 210);
            MobilePopupLayout.Place(popup.Find("Cancel"), 36, 358, 352, 116);
            MobilePopupLayout.Place(popup.Find("Delete"), 412, 358, 352, 116);
            MobileTheme.Pill(popup.Find("Cancel").GetComponent<Image>(), 116, MobileTheme.Mist);
            MobileTheme.Pill(popup.Find("Delete").GetComponent<Image>(), 116, MobileTheme.Danger);
        }
        foreach (var label in popup.GetComponentsInChildren<TMP_Text>(true))
            if (view != "Account" || label.name != "Status")
                MobileDesignTokens.MinimumFont(label, label.name == "Text_Title" ? 50 : 38);
        if (view == "Account" || view == "TagEditor")
            MobilePopupLayout.ApplyInput(popup, 410, popup.Find("NameLabel"),
                popup.Find(view == "Account" ? "PlayerName" : "TagName"),
                popup.Find(view == "Account" ? "SaveName" : "SaveTag"));
        else MobilePopupLayout.Apply(popup, preferredWidth: 410);
    }

    internal static void FitTagRow(SettingsTagRow row)
    {
        TaskUIBuilder.Height((RectTransform)row.transform, 144);
        MobilePopupLayout.Place(row.chip.transform, 2, 6, Mathf.Min(310, ((RectTransform)row.chip.transform).rect.width), 72);
        MobilePopupLayout.Place(row.count.transform, 10, 76, 300, 60);
        row.count.alignment = TextAlignmentOptions.MidlineLeft;
        row.count.fontSize = 34;
        MobilePopupLayout.Place(row.edit.transform, 320, 16, 184, 112);
        MobilePopupLayout.Place(row.delete.transform, 516, 16, 204, 112);
        MobileTheme.Pill(row.edit.image, 112, MobileTheme.Sky);
        MobileTheme.Pill(row.delete.image, 112, MobileTheme.Danger);
        MobileDesignTokens.MinimumFont(row.edit.GetComponentInChildren<TMP_Text>(true), 38);
        MobileDesignTokens.MinimumFont(row.delete.GetComponentInChildren<TMP_Text>(true), 38);
    }

    private void Layout()
    {
        Rect safe = Screen.safeArea;
        float units = MobileDesignTokens.Units(card);
        if (units <= 0) return;
        int visible = 0;
        for (int i = 0; i < rows.Length; i++)
            if (rows[i] && rows[i].gameObject.activeSelf) visible |= 1 << i;
        if (safe == lastSafeArea && Mathf.Approximately(units, lastUnits) && visible == lastVisible) return;
        lastSafeArea = safe;
        lastUnits = units;
        lastVisible = visible;

        float inset = MobileDesignTokens.PopupInset * units;
        var parent = (RectTransform)card.parent;
        var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, safe.min, camera, out var min)
            || !RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, safe.max, camera, out var max)) return;
        float width = Mathf.Min(490 * units, max.x - min.x - 2 * inset);
        float height = Mathf.Min(680 * units, max.y - min.y - 2 * inset);
        if (width <= 0 || height <= 0) return;
        card.sizeDelta = new Vector2(width, height);
        MobileTheme.Surface(card.GetComponent<Image>(), 28 * units, Color.white);
        if (card.Find("TopFrame01") is RectTransform top) top.gameObject.SetActive(false);
        header.Find("Icon_PopupTitle").gameObject.SetActive(false);
        MobileTheme.Surface(header.GetComponent<Image>(), 22 * units, Color.clear);
        var center = (min + max) * .5f;
        if (safe.height > safe.width) center.y = min.y + height * .5f + inset;
        card.localPosition = new Vector3(center.x, center.y, card.localPosition.z);
        header.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
        float headerHeight = 58 * units;
        header.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, headerHeight);
        MobilePopupLayout.Place(header, 0, 0, width, headerHeight);
        var heading = header.Find("Text_Title").GetComponent<TMP_Text>();
        MobilePopupLayout.Place(heading.transform, 82 * units, 8 * units, width - 148 * units, 46 * units);
        MobilePopupLayout.FitText(heading, 22 * units, 18 * units);
        heading.color = TaskUIBuilder.Ink;
        if (header.Find("Button_Close") is RectTransform close)
        {
            MobilePopupLayout.Place(close, width - 51 * units, 10 * units, 40 * units, 40 * units);
            MobileTheme.Circle(close.GetComponent<Image>(), MobileTheme.Mist);
            MobileDesignTokens.MinimumHitArea(close.GetComponent<Image>(), 48 * units, 4 * units);
            MobilePopupLayout.Place(close.Find("Icon_Close"), 11 * units, 11 * units, 18 * units, 18 * units);
        }
        if (header.Find("TutorialHelp") is RectTransform help)
        {
            MobilePopupLayout.Place(help, 10 * units, 10 * units, 76 * units, 40 * units);
            MobileTheme.Pill(help.GetComponent<Image>(), 40 * units, MobileTheme.Mist);
            MobileDesignTokens.MinimumFont(help.GetComponentInChildren<TMP_Text>(true), 14 * units);
        }
        TaskUIBuilder.Stretch(viewport, inset, inset, headerHeight + 4 * units, inset);
        var list = content.GetComponent<VerticalLayoutGroup>();
        list.spacing = MobileDesignTokens.SpacingS * units;
        scroll.StopMovement();

        foreach (var row in rows)
        {
            if (!row || !row.gameObject.activeSelf) continue;
            if (row.name == "DefaultTaskTab" || row.name == "DashboardRanking" || row.name == "DashboardComponents")
                LayoutSection(row, units);
            else
                TaskUIBuilder.Height(row, 56 * units);
            if (row.name.EndsWith("_Group(Clone)")) LayoutAudioRow(row, units);
            if (row.name is "TagManage" or "Account" or "CloudSync" or "SignOut" or "AppUpdates")
            {
                Color color = row.name == "CloudSync" ? MobileTheme.Action :
                    row.name == "SignOut" ? MobileTheme.Mist : MobileTheme.Sky;
                MobileTheme.TintStates(row.GetComponent<Button>());
                MobileTheme.Pill(row.GetComponent<Image>(), 56 * units, color);
                row.GetComponentInChildren<TMP_Text>(true).color = MobileTheme.Navy;
            }
            foreach (var toggle in row.GetComponentsInChildren<SettingsToggleVisual>(true))
            {
                var track = (RectTransform)toggle.transform;
                track.anchorMin = track.anchorMax = new Vector2(1, .5f);
                track.pivot = Vector2.one * .5f;
                track.sizeDelta = new Vector2(96, 48);
                track.localScale = Vector3.one * (units * .5f);
                track.anchoredPosition = Vector2.left * (26 * units);
            }

            foreach (var label in row.GetComponentsInChildren<TMP_Text>(true))
                MobileDesignTokens.MinimumFont(label, MobileDesignTokens.FontBody * units);
            foreach (var control in row.GetComponentsInChildren<Selectable>(true))
                MobileDesignTokens.MinimumHitArea(control.targetGraphic,
                    MobileDesignTokens.MinTouchTarget * units, 18 * units);
        }
    }

    private static void LayoutAudioRow(RectTransform row, float units)
    {
        if (row.Find("IconFrame") is RectTransform icon)
        {
            Band(icon, 0, 0, 0, 32 * units, 32 * units);
            MobileTheme.Circle(icon.GetComponent<Image>(), MobileTheme.Mist);
            icon.Find("Icon").GetComponent<RectTransform>().sizeDelta = Vector2.one * (17 * units);
        }
        if (row.Find("Push Alarm") is RectTransform label)
            Band(label, 0, .39f, 38 * units, 0, 52 * units);
        if (row.Find("NotificationSwitch") is RectTransform toggle)
            Band(toggle, .78f, 1, 0, 0, 48 * units);
        if (row.Find("Value") is RectTransform value)
        {
            Band(value, .83f, 1, 0, 0, 48 * units);
            var text = value.GetComponent<TMP_Text>();
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.alignment = TextAlignmentOptions.MidlineRight;
        }
        var slider = row.GetComponentInChildren<Slider>(true);
        if (slider)
        {
            Band((RectTransform)slider.transform, .39f, .79f, 0, 0, 12 * units);
            var fillArea = slider.transform.Find("FillArea").GetComponent<Image>();
            TaskUIBuilder.Stretch(fillArea.rectTransform);
            MobileDesignTokens.MinimumHitArea(fillArea, 44 * units, 16 * units);
            // The slider drives the empty HandleArea. Its child is the visible thumb.
            var thumb = slider.GetComponent<SettingsSliderVisual>().handle;
            thumb.rectTransform.sizeDelta = Vector2.one * (22 * units);
            thumb.preserveAspect = true;
            MobileDesignTokens.MinimumHitArea(thumb, 44 * units, 12 * units);
        }
    }

    private static void Band(RectTransform rect, float left, float right, float leftInset, float rightInset, float height)
    {
        rect.anchorMin = new Vector2(left, .5f);
        rect.anchorMax = new Vector2(right, .5f);
        rect.offsetMin = new Vector2(leftInset, -height * .5f);
        rect.offsetMax = new Vector2(rightInset, height * .5f);
    }

    private static void LayoutSection(RectTransform row, float units)
    {
        int columns = row.name == "DefaultTaskTab" ? 3 : 1;
        float gap = MobileDesignTokens.SpacingS * units;
        float height = 56 * units;
        int index = 0;
        for (int i = 0; i < row.childCount; i++)
        {
            var child = (RectTransform)row.GetChild(i);
            if (child.name == "Label")
            {
                child.anchorMin = Vector2.up;
                child.anchorMax = Vector2.one;
                child.offsetMin = new Vector2(0, -42 * units);
                child.offsetMax = new Vector2(0, -8 * units);
                MobileDesignTokens.MinimumFont(child.GetComponent<TMP_Text>(), MobileDesignTokens.FontTitle * units);
                continue;
            }
            if (!child.gameObject.activeSelf) continue;
            int column = index % columns;
            float top = 44 * units + (index / columns) * (height + gap);
            child.anchorMin = new Vector2(column / (float)columns, 1);
            child.anchorMax = new Vector2((column + 1) / (float)columns, 1);
            child.offsetMin = new Vector2(column == 0 ? 0 : gap / 2, -top - height);
            child.offsetMax = new Vector2(column == 0 ? -gap / 2 : 0, -top);
            index++;
        }
        TaskUIBuilder.Height(row, 44 * units + ((index + columns - 1) / columns) * (height + gap));
    }
}
