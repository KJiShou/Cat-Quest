using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class MobileBossUI
{
    public RectTransform heading, skipText, arrow;
    readonly Image[] portraits = new Image[3];
    RectTransform arena, background, root, dialog, screen;
    Canvas canvas;
    Rect lastSafe;
    Vector2 lastSize;
    float lastDensity;
    static Color Ink => TaskUIBuilder.Ink;

    static void Place(Transform t, float x, float y, float w, float h)
    {
        var r = (RectTransform)t;
        r.anchorMin = r.anchorMax = new Vector2(.5f, .5f);
        r.pivot = new Vector2(.5f, .5f);
        r.sizeDelta = new Vector2(w, h);
        r.anchoredPosition = new Vector2(x, y);
    }

    static void Text(TMP_Text label, float size, Color color)
    {
        label.alignment = TextAlignmentOptions.Center;
        label.color = color;
        label.margin = Vector4.zero;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.enableAutoSizing = true;
        label.fontSize = label.fontSizeMax = size;
        label.fontSizeMin = size * .73f;
        label.raycastTarget = false;
    }

    static TMP_Text ButtonFace(Button b, Color color, float size, Color ink, float radius)
    {
        MobileTheme.TintStates(b);
        var visual = b.transform.Find("ButtonVisual");
        var face = visual ? visual.GetComponent<Image>() : b.image;
        MobileTheme.Surface(face, radius, color);
        MobileTheme.Lift(face, 4);
        face.GetComponent<Shadow>().effectColor = color == MobileTheme.Action
            ? new Color32(14, 149, 213, 255) : new Color32(2, 21, 41, 65);
        var label = b.GetComponentInChildren<TMP_Text>(true);
        MobileTheme.Bounds(label.transform, .03f, .02f, .97f, .98f);
        Text(label, size, ink);
        return label;
    }

    void Mount()
    {
        canvas = page.GetComponentInParent<Canvas>().rootCanvas;
        root = (RectTransform)canvas.transform;
        screen = (RectTransform)page.transform;
        screen.GetComponent<LayoutElement>().ignoreLayout = true;
        arena = (RectTransform)page.arena.transform.parent;
        background = (RectTransform)arena.parent;
        background.GetComponent<Shadow>().enabled = false;
        background.GetComponent<Image>().color = new Color32(6, 21, 41, 255);
        arena.GetComponent<Mask>().enabled = false;
        arena.GetComponent<Image>().enabled = false;
        TaskUIBuilder.Stretch(background);
        TaskUIBuilder.Stretch(arena);
        TaskUIBuilder.Stretch((RectTransform)page.arena.transform);
        TaskUIBuilder.Stretch((RectTransform)transform);
        transform.SetSiblingIndex(page.arena.transform.GetSiblingIndex() + 1);
        page.bossBar.transform.SetParent(hud, false);
        page.stageButton.transform.SetParent(hud, false);
        page.action.transform.SetParent(hud, false);
        page.message.transform.SetParent(hud, false);
        var skip = page.skipUI.skip;
        skip.transform.SetParent(hud, false);
        skip.GetComponent<HorizontalLayoutGroup>().enabled = false;
        MobileTheme.TintStates(skip);
        MobileTheme.Pill(skip.image, 48, new Color32(14, 35, 59, 202));
        skip.transform.Find("Icon").GetComponent<Image>().color = Color.white;
        Place(skip.transform.Find("Icon"), 22, 0, 21, 21);
        skipText.SetParent(skip.transform, false);
        Place(skipText, -11, 0, 51, 30);
        Text(page.message, 15, Color.white);
        page.message.outlineColor = new Color32(9, 27, 46, 255);
        page.message.outlineWidth = .22f;
        page.message.textWrappingMode = TextWrappingModes.Normal;
        var stageText = ButtonFace(page.stageButton, new Color32(33, 69, 99, 250), 18, Color.white, 28);
        stageText.text = "Stages & Gear";
        MobileTheme.Bounds(stageText.transform, .22f, 0, .91f, 1);
        chest.transform.SetParent(page.stageButton.transform, false);
        Place(chest.transform, -81, 0, 38, 34);
        arrow.SetParent(page.stageButton.transform, false);
        Place(arrow, 92, 0, 13, 17);
        arrow.GetComponent<Image>().color = new Color32(163, 221, 255, 255);
        var edge = page.stageButton.gameObject.AddComponent<Outline>();
        edge.effectDistance = new Vector2(1.4f, 1.4f);
        edge.effectColor = new Color32(113, 172, 212, 160);
        badge.transform.SetParent(page.stageButton.transform, false);
        Place(badge.transform, 98, 22, 18, 18);
        ButtonFace(page.action, MobileTheme.Action, 22, Ink, 20);
        cost.transform.SetParent(page.actionLabel.transform.parent, false);
        Place(cost.transform, 71, 0, 62, 32);
        ConfigureHealth();
        ConfigurePicker();
        ConfigureConfirmation();
        Resize();
    }

    void ConfigureHealth()
    {
        var bar = (RectTransform)page.bossBar.transform;
        float s = bar.localScale.x;
        var title = page.bossTitle.transform.parent;
        title.GetComponent<Image>().enabled = false;
        page.bossTitle.transform.SetParent(hud, false);
        page.bossTitle.font = page.actionLabel.font;
        page.bossTitle.fontStyle = FontStyles.Bold;
        page.bossTitle.characterSpacing = 0;
        Text(page.bossTitle, 39, Color.white);
        page.bossTitle.outlineColor = new Color32(31, 32, 52, 255);
        page.bossTitle.outlineWidth = .29f;
        var shadow = page.bossTitle.gameObject.AddComponent<Shadow>();
        shadow.effectColor = new Color32(18, 32, 54, 220);
        shadow.effectDistance = Vector2.down * 2;
        var frame = bar.Find("IconFrame");
        frame.GetComponent<Image>().enabled = false;
        Place(frame, -128 / s, 0, 42 / s, 38 / s);
        TaskUIBuilder.Stretch((RectTransform)frame.Find("Icon"));
        var area = (RectTransform)page.bossBar.fillRect.parent;
        TaskUIBuilder.Stretch(area, 3 / s, 3 / s, 3 / s, 3 / s);
        Text(page.bossValue, 14 / s, Color.white);
        TaskUIBuilder.Stretch(page.bossValue.rectTransform);
        MobileTheme.Pill(bar.GetComponent<Image>(), 23 / s, Color.white);
        MobileTheme.Pill(area.GetComponent<Image>(), 17 / s, new Color32(59, 30, 48, 255));
        catValue.transform.SetParent(page.catHealth, false);
        var catFill = (RectTransform)page.catHealth.GetComponent<Slider>().fillRect.parent;
        TaskUIBuilder.Stretch(catFill, 5, 5, 5, 5);
        MobileTheme.Pill(page.catHealth.GetComponent<Image>(), 30, Color.white);
        MobileTheme.Pill(catFill.GetComponent<Image>(), 20, Ink);
    }

    void ConfigurePicker()
    {
        var picker = page.stagePicker;
        var shade = picker.GetComponent<Image>();
        shade.sprite = null;
        shade.color = new Color32(6, 21, 43, 178);
        shade.raycastTarget = true;
        TaskUIBuilder.Stretch((RectTransform)picker.transform);
        picker.transform.Find("Text").gameObject.SetActive(false);
        card.SetParent(picker.transform, false);
        receipt.transform.SetParent(picker.transform, false);
        TaskUIBuilder.Stretch((RectTransform)receipt.transform);
        page.closeStages.transform.SetParent(card, false);
        ButtonFace(page.closeStages, MobileTheme.Mist, 32, MobileTheme.Muted, 22).text = "×";
        page.masterChoice.transform.SetParent(card, false);
        var master = page.masterChoice;
        MobileTheme.Surface(master.image, 14, new Color32(255, 213, 122, 255));
        var inset = (RectTransform)master.transform.Find("CardInset");
        TaskUIBuilder.Stretch(inset, 2, 2, 2, 2);
        MobileTheme.Surface(inset.GetComponent<Image>(), 13, new Color32(255, 243, 212, 255));
        MobileTheme.Bounds(master.transform.Find("EmblemSlot"), .025f, .16f, .126f, .84f);
        MobileTheme.Bounds(page.masterCaption.transform, .13f, 0, .44f, 1);
        MobileTheme.Bounds(page.masterDescription.transform, .43f, 0, .905f, 1);
        MobileTheme.Bounds(page.masterLock.transform, .915f, .28f, .97f, .72f);
        Text(page.masterCaption, 16, new Color32(128, 69, 16, 255));
        Text(page.masterDescription, 13, new Color32(128, 69, 16, 255));
        page.masterEntryLabel.gameObject.SetActive(false);
        for (int i = 0; i < 3; i++)
        {
            var b = page.stageChoices[i];
            b.transform.SetParent(tabs, false);
            MobileTheme.Bounds(b.transform, i / 3f, 0, (i + 1) / 3f, 1);
            b.image.color = Color.clear;
            if (b.TryGetComponent<Shadow>(out var shadow)) shadow.enabled = false;
            b.transform.Find("EquipmentProgress").gameObject.SetActive(false);
            var portrait = b.transform.Find("PortraitArea");
            MobileTheme.Bounds(portrait, .065f, .34f, .935f, .99f);
            portraits[i] = portrait.Find("BossPortrait").GetComponent<Image>();
            b.targetGraphic = portraits[i];
            MobileTheme.Lift(portraits[i], 3);
            if (!b.GetComponent<JuicyButton>()) b.gameObject.AddComponent<JuicyButton>();
            MobileTheme.Bounds(page.stageLocks[i].transform.Find("Lock"), .31f, .25f, .69f, .68f);
            var caption = page.stageCaptions[i];
            Text(caption, 17, Ink);
            MobileTheme.Bounds(caption.transform, 0, 0, 1, .32f);
            selectedMarks[i].transform.SetParent(b.transform, false);
            MobileTheme.Bounds(selectedMarks[i].transform, .65f, .34f, .88f, .51f);
            alerts[i].transform.SetParent(b.transform, false);
            MobileTheme.Bounds(alerts[i].transform, .72f, .84f, .88f, .96f);
        }
    }

    void ConfigureConfirmation()
    {
        dialog = (RectTransform)page.confirm.transform.parent;
        MobileTheme.Surface(dialog.GetComponent<Image>(), 26, Color.white);
        MobileTheme.Lift(dialog.GetComponent<Image>(), 5);
        dialog.Find("Header").gameObject.SetActive(false);
        Place(dialog.Find("PortraitArea"), 0, 109, 84, 84);
        Text(page.confirmationTitle, 24, Ink);
        Place(page.confirmationTitle.transform, 0, 47, 300, 39);
        Place(page.confirmationStatGroup.transform, 0, -6, 302, 58);
        var titles = new[] { "HP", "ATK", "DEF", "ASPD" };
        for (int i = 0; i < 4; i++)
        {
            var value = page.confirmationStats[i];
            var block = value.transform.parent;
            Place(block, (i - 1.5f) * 76, 0, 71, 58);
            MobileTheme.Surface(block.GetComponent<Image>(), 12, MobileTheme.Mist);
            block.Find("StatsIcon").gameObject.SetActive(false);
            var label = block.Find("Text").GetComponent<TMP_Text>();
            Text(label, 13, MobileTheme.Muted);
            label.text = titles[i];
            Text(value, 17, Ink);
            MobileTheme.Bounds(label.transform, 0, .5f, 1, .96f);
            MobileTheme.Bounds(value.transform, 0, .04f, 1, .56f);
        }
        Text(page.confirmationCost, 16, MobileTheme.Navy);
        Text(page.confirmText, 13, MobileTheme.Muted);
        Place(dialog.Find("TicketCost"), 0, -58, 172, 32);
        Place(page.confirmText.transform, 0, -85, 304, 22);
        Place(page.cancel.transform, -79, -127, 148, 50);
        Place(page.confirm.transform, 79, -127, 148, 50);
        ButtonFace(page.cancel, MobileTheme.Mist, 17, Ink, 17);
        ButtonFace(page.confirm, MobileTheme.Action, 17, Ink, 17);
    }

    public Vector2 HealthPosition { get; private set; }
    public float Unit { get; private set; }
    public void Resize()
    {
        var safe = Screen.safeArea;
        var size = root.rect.size;
        float density = MobileMainNavigation.DisplayDensity;
        if (safe.width <= 0 || safe.height <= 0 || size.x <= 0 || size.y <= 0) return;
        if (lastSafe == safe && lastSize == size && lastDensity == density) return;
        lastSize = size;
        lastSafe = safe;
        lastDensity = density;
        var center = (safe.center - new Vector2(Screen.width, Screen.height) * .5f) / canvas.scaleFactor;
        bool tall = safe.height > safe.width;
        var available = safe.size / canvas.scaleFactor;
        Unit = Mathf.Min(available.x / (tall ? 390 : 770), available.y / (tall ? 736 : 390),
            1.45f * density / canvas.scaleFactor);
        page.catHealth.sizeDelta = new Vector2(186, 30) * Unit;
        Place(catValue.transform, 0, 37 * Unit, 270 * Unit, 42 * Unit);
        Text(catValue, 30 * Unit, Color.white);
        var logical = available / Unit;
        Place(hud, center.x, center.y, logical.x, logical.y);
        hud.localScale = Vector3.one * Unit;
        float top = logical.y * .5f;
        float edge = logical.x * .45f;
        float y = top - (tall ? 58 : 39);
        Place(back.transform, -edge + 24, y, 48, 48);
        Place(tickets.transform, edge - 53, y, 106, 48);
        Place(page.skipUI.skip.transform, edge - 48, y, 96, 48);
        float titleY = top - (tall ? Mathf.Clamp(logical.y * .18f, 116, 158) : 50);
        Place(stageName.transform, 0, titleY + (tall ? 38 : 29), 200, 24);
        Text(page.bossTitle, tall ? 39 : 26, Color.white);
        Place(page.bossTitle.transform, 0, titleY, tall ? 316 : 245, tall ? 56 : 39);
        Place(page.bossBar.transform, 6, titleY - (tall ? 47 : 33), 520, 46);
        HealthPosition = ((RectTransform)page.bossBar.transform).anchoredPosition;
        float bottom = -top + (tall ? 68 : 50);
        Place(page.stageButton.transform, tall ? 0 : -158, bottom + (tall ? 84 : 0), 232, 55);
        Place(page.action.transform, tall ? 0 : 126, bottom, tall ? 346 : 294, tall ? 62 : 54);
        Place(page.message.transform, 0, bottom + (tall ? 143 : 57), Mathf.Min(logical.x - 32, 430), 48);
        FitWipe(page.startTransition, size);
        FitWipe(page.endTransition, size);
        Place(card, center.x, center.y, tall ? 358 : 774, tall ? 690 : 320);
        float fit = Mathf.Min(Unit, (available.x - 20 * Unit) / card.sizeDelta.x, (available.y - 20 * Unit) / card.sizeDelta.y);
        card.localScale = Vector3.one * fit;
        Place(heading, tall ? -20 : -212, tall ? 302 : 121, 280, 44);
        Place(page.closeStages.transform, tall ? 141 : 351, tall ? 302 : 126, 45, 45);
        float minHit = MobileDesignTokens.MinTouchTarget * density / canvas.scaleFactor;
        foreach (var button in new[] { back, tickets, page.action, page.stageButton, page.skipUI.skip })
            MobileDesignTokens.MinimumHitArea(button.image, minHit / Unit, 10);
        MobileDesignTokens.MinimumHitArea(page.closeStages.image, minHit / fit, 10);
        Place(tabs, tall ? 0 : -213, tall ? 208 : 7, 322, 139);
        Place(page.masterChoice.transform, tall ? 0 : -213, tall ? 98 : -112, 322, 50);
        Place(rewards, tall ? 0 : 160, tall ? -101 : 35, tall ? 322 : 396, tall ? 304 : 235);
        ArrangeRewards(tall);
        foreach (var item in items) MobileDesignTokens.MinimumHitArea(item.claim.image, minHit / fit, 9);

        Place(select.transform, tall ? 0 : 160, tall ? -291 : -119, tall ? 322 : 396, tall ? 57 : 48);
        MobileDesignTokens.MinimumHitArea(select.image, minHit / fit, 7);
        var popup = receipt.transform.GetChild(0);
        Place(popup, center.x, center.y, 310, 280);
        popup.localScale = Vector3.one * Unit;
        Place(dialog, center.x, center.y, 346, 346);
        dialog.localScale = Vector3.one * Unit;
        MobileDesignTokens.MinimumHitArea(page.confirm.image, minHit / Unit, 5);
        MobileDesignTokens.MinimumHitArea(page.cancel.image, minHit / Unit, 5);
        foreach (var panel in page.resultPanels)
        {
            var result = panel.transform.Find("Popup");
            result.localScale = Vector3.one * (tall ? .4f : .44f) * Unit;
            Place(result, center.x, center.y + 23 * Unit, 798, 537);
            var go = panel.transform.Find("Continue").GetComponent<Button>();
            Place(go.transform, center.x, center.y - (tall ? 194 : 142) * Unit, 186, 50);
            go.transform.localScale = Vector3.one * Unit;
            ButtonFace(go, MobileTheme.Action, 18, Ink, 18);
        }
    }

    static void FitWipe(Animator wipe, Vector2 size)
    {
        if (!wipe) return;
        // Same ninja wipe as mobile Focus. Its opaque centre is 228px at scale 1.
        var sprite = wipe.GetComponent<Image>().sprite.rect.size;
        var r = (RectTransform)wipe.transform;
        r.anchorMin = r.anchorMax = Vector2.one * .5f;
        r.pivot = new Vector2(509, 527) / sprite;
        r.sizeDelta = sprite * (1.06f * Mathf.Max(size.x, size.y) / 2280);
        r.anchoredPosition = Vector2.zero;
    }

    void ArrangeRewards(bool tall)
    {
        Place(gearTitle.transform, tall ? -53 : -90, tall ? 135 : 103, 216, 30);
        Place(wins.transform, tall ? 108 : 89, tall ? 135 : 103, 106, 28);
        Place(hint.transform, tall ? 0 : -23, tall ? 107 : 78, tall ? 322 : 350, 26);
        float step = tall ? 110 : 134;
        float trackY = tall ? 73 : 54;
        Place(progress.transform.parent, -step * .25f, trackY, step * 2.5f, 7);
        progress.type = Image.Type.Simple;
        for (int i = 0; i < items.Length; i++)
        {
            float x = step * (i - 1);
            var item = items[i];
            Place(item.threshold.transform, x, tall ? 48 : 33, 96, 21);
            Place(item.marker.transform, x, trackY, 16, 16);
            Place(item.tile.transform, x, tall ? -57 : -51, tall ? 100 : 124, tall ? 178 : 137);
            Place(item.icon.transform, 0, tall ? 47 : 42, tall ? 70 : 49, tall ? 70 : 49);
            Place(item.caption.transform, 0, tall ? 0 : 9, 98, 20);
            Place(item.effect.transform, 0, tall ? -21 : -9, 98, 20);
            Place(item.state.transform, 10, tall ? -57 : -40, 70, 28);
            Place(item.stateIcon.transform, -31, tall ? -57 : -40, 16, 17);
            Place(item.claim.transform, 0, tall ? -57 : -40, tall ? 86 : 108, 46);
        }
    }

    // The page inherits the safe container. Extend only the arena beneath cutouts.
    public void FitScreen()
    {
        bool showHud = !page.stagePicker.activeSelf;
        if (hud.gameObject.activeSelf != showHud) hud.gameObject.SetActive(showHud);
        var offset = (Vector2)screen.parent.InverseTransformPoint(root.position);
        if (screen.sizeDelta != root.rect.size || (Vector2)screen.localPosition != offset ||
            screen.anchorMin != Vector2.one * .5f || screen.anchorMax != screen.anchorMin)
        {
            Place(screen, 0, 0, root.rect.width, root.rect.height);
            screen.localPosition = offset;
        }
        Resize();
    }
}
