using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

/// <summary>
/// Adapts the Cat Home / Equipment page for both portrait and landscape phones
/// while preserving authored desktop hierarchy and restoring it when leaving compact mode.
/// </summary>
[DisallowMultipleComponent]
public sealed class EquipmentPortraitLayout : MonoBehaviour
{
    private sealed class Placement
    {
        public readonly RectTransform Rect;
        public readonly Transform Parent;
        public readonly int Index;
        private readonly Vector2 min, max, offsetMin, offsetMax, pivot;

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
        }

        public void Restore()
        {
            if (!Rect) return;
            if (Rect.parent != Parent) Rect.SetParent(Parent, false);
            Rect.SetSiblingIndex(Index);
            Rect.anchorMin = min;
            Rect.anchorMax = max;
            Rect.offsetMin = offsetMin;
            Rect.offsetMax = offsetMax;
            Rect.pivot = pivot;
        }
    }

    private RectTransform pageRect, equipmentSurface;
    private Canvas canvas;
    private MobileMainNavigation navigation;
    private EquipmentInventoryUI inventory;
    private EquipmentStatsUI stats;
    private CharacterHomePreview preview;
    private MobileWeaponPreview weaponPreview;
    private string queuedWeapon;
    private RectTransform previewSection, gearSection, statsSection, inventorySection;
    private ScrollRect portraitScroll;
    private RectTransform viewport, content, forest, header, handle;
    private TMP_Text handleLabel, autoLabel;
    private Color originalActionColor, originalAutoColor;
    private Color originalAutoFace;
    private ColorBlock originalAutoStates;
    private Button backpackTab, statsTab;
    private bool showStats;
    private RectTransform statusTint;
    private bool collapsed;
    private float originalZoom;
    private Rect lastSafe;
    private RectTransform heading, shop, placeholder;
    private readonly List<Placement> placements = new();
    private readonly Dictionary<RectTransform, Placement> controls = new();
    private readonly Dictionary<TMP_Text, (float size, float min, float max, bool auto)> fonts = new();

    private bool initialized;
    private bool mobileActive;
    private bool lastPortrait;
    private int lastItemCount = -1;
    private const float GridPadding = 12;
    private const float InventoryControlsHeight = 114;
    private float lastWidth, lastHeight, lastUnits;

    private void EnsureInitialized()
    {
        if (initialized) return;
        initialized = true;
        pageRect = (RectTransform)transform;
        equipmentSurface = transform.Find("EquipmentSurface") as RectTransform;
        var rootCanvas = GetComponentInParent<Canvas>();
        canvas = rootCanvas ? rootCanvas.rootCanvas : null;
        navigation = canvas ? canvas.GetComponentInChildren<MobileMainNavigation>(true) : null;

        inventory = GetComponentInChildren<EquipmentInventoryUI>(true);
        autoLabel = inventory.autoSelect.GetComponentInChildren<TMP_Text>(true);
        originalActionColor = inventory.emptyActionLabel.color;
        originalAutoColor = autoLabel.color;
        originalAutoFace = inventory.autoSelect.image.color;
        originalAutoStates = inventory.autoSelect.colors;
        stats = GetComponentInChildren<EquipmentStatsUI>(true);
        preview = GetComponentInChildren<CharacterHomePreview>(true);
        previewSection = preview ? FindTopLevelSection(preview.transform) : null;
        statsSection = stats ? FindTopLevelSection(stats.transform) : null;
        inventorySection = inventory ? FindTopLevelSection(inventory.transform) : null;
        var gearObj = equipmentSurface ? equipmentSurface.Find("Gear") : transform.Find("Gear");
        gearSection = gearObj ? gearObj as RectTransform : null;

        foreach (var section in new[] { previewSection, gearSection, statsSection, inventorySection })
        {
            if (section && !placements.Exists(p => p.Rect == section))
                placements.Add(new Placement(section));
        }

        var container = new GameObject("Equipment Mobile Viewport", typeof(RectTransform),
            typeof(RectMask2D), typeof(Image), typeof(ScrollRect));
        container.layer = gameObject.layer;
        viewport = (RectTransform)container.transform;
        viewport.SetParent(pageRect, false);
        viewport.SetAsFirstSibling();
        viewport.anchorMin = Vector2.zero;
        viewport.anchorMax = Vector2.one;
        viewport.offsetMin = viewport.offsetMax = Vector2.zero;
        container.GetComponent<Image>().color = Color.clear;

        portraitScroll = container.GetComponent<ScrollRect>();
        portraitScroll.horizontal = false;
        portraitScroll.movementType = ScrollRect.MovementType.Clamped;
        portraitScroll.scrollSensitivity = 28;
        portraitScroll.viewport = viewport;

        var contentGo = new GameObject("Equipment Mobile Content", typeof(RectTransform));
        contentGo.layer = gameObject.layer;
        content = (RectTransform)contentGo.transform;
        content.SetParent(viewport, false);
        content.anchorMin = Vector2.up;
        content.anchorMax = Vector2.one;
        content.pivot = new Vector2(0.5f, 1f);
        content.offsetMin = content.offsetMax = Vector2.zero;
        portraitScroll.content = content;
        // Place the forest below the shared balance header, not over its hit targets.
        forest = TaskUIBuilder.Rect(pageRect.parent, "Cat Home Forest");
        forest.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        statusTint = TaskUIBuilder.Rect(forest, "Status Contrast");
        var tint = statusTint.gameObject.AddComponent<Image>();
        tint.color = Color.white;
        tint.raycastTarget = false;
        forest.SetAsFirstSibling();
        forest.gameObject.SetActive(false);
        header = TaskUIBuilder.Rect(pageRect, "Cat Home Header");
        header.SetSiblingIndex(1);
        header.gameObject.AddComponent<Image>().raycastTarget = false;
        heading = (RectTransform)previewSection.Find("Title");
        shop = (RectTransform)previewSection.Find("ShopLauncher");
        placeholder = (RectTransform)previewSection.Find("CatPreview");
        originalZoom = preview.backgroundOrthographicSize;

        var builder = new TaskUIBuilder(heading.GetComponent<TMP_Text>().font, null);
        handle = TaskUIBuilder.Rect(pageRect, "Backpack Handle");
        handle.gameObject.AddComponent<Image>();
        handle.SetSiblingIndex(2);
        backpackTab = builder.Button(handle, "Backpack", "Backpack");
        statsTab = builder.Button(handle, "Stats", "Stats");
        var toggle = builder.Button(handle, "Toggle", "−");
        handleLabel = toggle.GetComponentInChildren<TMP_Text>();
        backpackTab.onClick.AddListener(() => ShowPanel(false));
        statsTab.onClick.AddListener(() => ShowPanel(true));
        toggle.onClick.AddListener(() => SetCollapsed(!collapsed));
        // Own the drag on each button so releasing a swipe never also clicks it.
        foreach (var button in new[] { backpackTab, statsTab, toggle })
            BindSwipe(button);
        header.gameObject.SetActive(false);
        handle.gameObject.SetActive(false);
        container.SetActive(false);
    }

    private void BindSwipe(Button button)
    {
        var events = button.gameObject.AddComponent<EventTrigger>();
        var drag = new EventTrigger.Entry { eventID = EventTriggerType.Drag };
        drag.callback.AddListener(data => ((PointerEventData)data).eligibleForClick = false);
        events.triggers.Add(drag);
        var release = new EventTrigger.Entry { eventID = EventTriggerType.EndDrag };
        release.callback.AddListener(data =>
        {
            var pointer = (PointerEventData)data;
            float delta = pointer.position.y - pointer.pressPosition.y;
            if (Mathf.Abs(delta) > 12 * MobileMainNavigation.DisplayDensity) SetCollapsed(delta < 0);
        });
        events.triggers.Add(release);
    }

    private RectTransform FindTopLevelSection(Transform child)
    {
        Transform current = child;
        var root = equipmentSurface ? equipmentSurface : transform;
        if (!child.IsChildOf(root)) return null;
        while (current && current.parent != root)
            current = current.parent;
        return current as RectTransform;
    }

    internal void PreviewWeapon(string id)
    {
        if (weaponPreview) weaponPreview.StopPreview();
        queuedWeapon = mobileActive && !UiMotion.Reduced ? id : null;
    }

    private void OnEnable()
    {
        if (forest && mobileActive) forest.gameObject.SetActive(true);
        lastWidth = -1;
    }

    private void OnDisable()
    {
        queuedWeapon = null;
        if (forest) forest.gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        if (forest) Destroy(forest.gameObject);
    }

    private void TryShowWeapon()
    {
        // A detail modal stays open for upgrades. Show one swing once the
        // player can see the cat, without dismissing it or moving the scroll.
        if (string.IsNullOrEmpty(queuedWeapon) || !preview || !preview.isActiveAndEnabled ||
            navigation.EquipmentDialogOpen()) return;
        string id = queuedWeapon;
        queuedWeapon = null;
        if (UiMotion.Reduced || GameDataManager.Instance.Service.EquippedItem(EquipmentSlot.Weapon) != id) return;
        if (!weaponPreview) weaponPreview = preview.gameObject.AddComponent<MobileWeaponPreview>();
        weaponPreview.Play(preview, id);
    }

    private void LateUpdate()
    {
        if (!MobileMainNavigation.UseAdaptiveLayout) return;
        EnsureInitialized();
        if (!navigation || !canvas) return;

        bool compact = navigation.IsCompact;
        if (compact != mobileActive)
            Switch(compact);
        if (!compact) return;
        TryShowWeapon();

        bool isPortrait = navigation.IsPortraitPhone;
        float units = MobileDesignTokens.Dp(1f, MobileMainNavigation.DisplayDensity, canvas.scaleFactor);
        var size = pageRect.rect.size;
        int itemCount = inventory ? inventory.VisibleItemCount : 0;
        if (lastSafe == Screen.safeArea && lastItemCount == itemCount && isPortrait == lastPortrait && Mathf.Approximately(size.x, lastWidth)
            && Mathf.Approximately(size.y, lastHeight) && Mathf.Approximately(units, lastUnits))
            return;

        if (lastPortrait != isPortrait)
        {
            portraitScroll.StopMovement();
            content.anchoredPosition = Vector2.zero;
        }
        lastSafe = Screen.safeArea;
        lastItemCount = itemCount;
        lastPortrait = isPortrait;
        lastWidth = size.x;
        lastHeight = size.y;
        lastUnits = units;

        LayoutCards(size, units, isPortrait);
        LayoutCharacter(units);
        LayoutInventory(units);
    }

    internal void ShowPanel(bool statsRequested)
    {
        if (showStats != statsRequested)
        {
            showStats = statsRequested;
            if (content) content.anchoredPosition = Vector2.zero;
            if (portraitScroll) portraitScroll.StopMovement();
            lastWidth = -1;
        }
        SetCollapsed(false);
    }

    private void SetCollapsed(bool value)
    {
        if (collapsed == value) return;
        collapsed = value;
        lastWidth = -1;
        if (portraitScroll) portraitScroll.StopMovement();
    }

    private void Mount(RectTransform child, RectTransform parent)
    {
        if (!child || child.parent == parent) return;
        if (!controls.ContainsKey(child)) controls.Add(child, new Placement(child));
        child.SetParent(parent, false);
    }

    private void LayoutCards(Vector2 size, float units, bool portrait)
    {
        foreach (var placement in placements)
            if (placement.Rect && placement.Rect.parent != content)
                placement.Rect.SetParent(content, false);

        // The forest extends behind the safe-area insets and dock. Keep controls
        // within the page while the character stays clear of the scrolling sheet.
        Mount(placeholder, forest);
        Mount((RectTransform)preview.transform, forest);
        Mount(heading, header);
        Mount(shop, header);
        var root = (RectTransform)canvas.transform;
        var parent = (RectTransform)forest.parent;
        Vector2 min = parent.InverseTransformPoint(root.TransformPoint(root.rect.min));
        Vector2 max = parent.InverseTransformPoint(root.TransformPoint(root.rect.max));
        forest.anchorMin = forest.anchorMax = Vector2.zero;
        forest.offsetMin = min - parent.rect.min;
        forest.offsetMax = max - parent.rect.min;
        if (placeholder) TaskUIBuilder.Stretch(placeholder);
        TaskUIBuilder.Stretch((RectTransform)preview.transform);
        statusTint.SetAsLastSibling();
        if (navigation.ProfileName is { } namePlate)
        {
            Vector2 low = forest.InverseTransformPoint(namePlate.TransformPoint(namePlate.rect.min));
            Vector2 high = forest.InverseTransformPoint(namePlate.TransformPoint(namePlate.rect.max));
            float height = high.y - low.y + 6 * units;
            MobilePopupLayout.Place(statusTint, low.x - forest.rect.xMin - 14 * units,
                forest.rect.yMax - high.y - 3 * units, high.x - low.x + 20 * units, height);
            MobileTheme.Pill(statusTint.GetComponent<Image>(), height, Color.white);
        }

        float pad = 10 * units;
        float width = portrait ? size.x - 2 * pad : LandscapePanelWidth(size.x, units);
        float left = size.x - width - pad;
        float top = portrait ? (collapsed ? size.y - 54 * units : size.y * .43f) : 0;
        float headerWidth = Mathf.Min(330 * units, portrait ? size.x - 2 * pad : left - 2 * pad);
        float headerX = portrait ? size.x * .5f : left * .5f;
        float centerY = portrait ? (top + 42 * units) * .5f : (size.y + 38 * units) * .5f;
        Vector2 focus = pageRect.rect.min + new Vector2(headerX, size.y - centerY);
        preview.ViewportFocus = Rect.PointToNormalized(forest.rect, forest.InverseTransformPoint(pageRect.TransformPoint(focus)));
        float zoom = portrait ? (collapsed ? 9.8f : 12.4f) : Mathf.Max(6.7f, 1100 * units / Mathf.Max(1, size.y));
        if (lastZoom != zoom)
        {
            if (weaponPreview) weaponPreview.StopPreview();
            preview.backgroundOrthographicSize = lastZoom = zoom;
        }

        header.gameObject.SetActive(true);
        handle.gameObject.SetActive(true);
        MobilePopupLayout.Place(header, headerX - headerWidth * .5f, 0, headerWidth, 50 * units);
        MobileTheme.Pill(header.GetComponent<Image>(), 50 * units, Color.white);
        MobilePopupLayout.Place(handle, left, top, width, 48 * units);
        MobileTheme.Pill(handle.GetComponent<Image>(), 48 * units, Color.white);
        float tabWidth = (width / units - 54) * .5f;
        FitTab(backpackTab, 4, tabWidth, !collapsed && !showStats);
        FitTab(statsTab, 4 + tabWidth, tabWidth, !collapsed && showStats);
        FitTab(handleLabel.GetComponentInParent<Button>(), width / units - 44, 40, false);
        handleLabel.text = collapsed ? "+" : "−";
        handleLabel.fontSize = 24 * units;
        MobileTheme.Circle(handleLabel.transform.parent.GetComponent<Image>(), MobileTheme.Mist);
        viewport.gameObject.SetActive(!collapsed);
        statsSection.gameObject.SetActive(showStats);
        inventorySection.gameObject.SetActive(!showStats);
        // Landscape uses the full right column alongside the left-hand dock.
        float bottom = portrait ? 0 : navigation.ContentBottom;
        MobilePopupLayout.Place(viewport, left, top + 54 * units, width, size.y + bottom - top - 58 * units);
        if (showStats)
        {
            Place(statsSection, 0, 164 * units, 0);
            content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 164 * units);
            return;
        }
        if (inventorySection)
        {
            float gridHeight = inventory.FitPhoneGrid(Mathf.Max(0, width - 2 * GridPadding * units), units);
            GetComponent<EquipmentPageUI>().RefreshEmptySlots();
            float panel = gridHeight + 2 * GridPadding * units;
            if (inventory.VisibleItemCount == 0)
            {
                // Fit the full footer when possible. On short screens, scroll to it below the empty state.
                const float minEmpty = 102;
                float available = viewport.rect.height - InventoryControlsHeight * units;
                float emptyHeight = available >= minEmpty * units ? available - pad : viewport.rect.height - 62 * units;
                panel = Mathf.Clamp(emptyHeight, minEmpty * units, 202 * units);
            }
            float h = panel + InventoryControlsHeight * units;
            Place(inventorySection, 0, h, 0);
            content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, h + pad);
        }
    }

    private void FitTab(Button button, float x, float width, bool active)
    {
        MobilePopupLayout.Place(button.transform, x * lastUnits, 4 * lastUnits, width * lastUnits, 40 * lastUnits);
        MobileTheme.Pill(button.image, 40 * lastUnits, active ? MobileTheme.Navy : Color.clear);
        var label = button.GetComponentInChildren<TMP_Text>(true);
        label.color = active ? Color.white : TaskUIBuilder.Ink;
        label.fontSize = 15 * lastUnits;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        MobileDesignTokens.MinimumHitArea(button.image, 48 * lastUnits, 4 * lastUnits);
    }

    internal static float LandscapePanelWidth(float width, float units) => Mathf.Min(width * .49f, 420 * units);

    private float lastZoom;

    void PlaceControl(Transform control, float x, float y, float width, float height)
    {
        if (!control) return;
        var rect = (RectTransform)control;
        if (!controls.ContainsKey(rect)) controls.Add(rect, new Placement(rect));
        MobilePopupLayout.Place(rect, x * lastUnits, y * lastUnits, width * lastUnits, height * lastUnits);
    }

    void Label(TMP_Text label, float size, float minimum)
    {
        if (!label) return;
        MobileDesignTokens.EnlargeText(label, size * lastUnits, fonts);
        label.fontSizeMin = minimum * lastUnits;
        label.fontSizeMax = size * lastUnits;
    }

    private void LayoutCharacter(float units)
    {
        if (!previewSection || statsSection != previewSection || !stats) return;
        float w = previewSection.rect.width / units;
        float titleWidth = header.rect.width / units;
        MobileTheme.Surface(previewSection.GetComponent<Image>(), 24 * units, Color.white);
        MobileTheme.Lift(previewSection.GetComponent<Image>(), 3 * units);
        MobileTheme.Pill(shop.GetComponent<Image>(), 44 * units, MobileTheme.Action);
        PlaceControl(heading, 14, 1, titleWidth - 106, 48);
        PlaceControl(shop, titleWidth - 84, 3, 80, 44);
        Label(heading.GetComponent<TMP_Text>(), 18, 12);
        Label(shop.GetComponentInChildren<TMP_Text>(true), 16, 14);
        if (!showStats) return;
        var gear = previewSection.Find("EquippedGear");
        // EquipmentPageUI centers its three square slots inside this strip.
        // Leave an independent area to the right for the power total.
        PlaceControl(gear, 10, 6, 162, 48);
        for (int i = 0; i < 3; i++)
        {
            var slot = gear.Find("Slot" + i);
            var face = slot.GetComponent<Image>();
            MobileTheme.Circle(face, face.color, true);
        }
        var sets = previewSection.Find("SetBonuses");
        PlaceControl(sets, 8, 55, w - 16, 19);
        Label(sets.GetComponent<TMP_Text>(), 14, 11);
        PlaceControl(stats.transform, 12, 73, w - 24, 89);
        for (int i = 0; i < stats.values.Length; i++)
            PlaceControl(stats.values[i].transform.parent.parent, 0, i * 22, w - 24, 22);
        foreach (var label in stats.GetComponentsInChildren<TMP_Text>(true))
            Label(label, 14, 11);
        var power = stats.totalPower.transform.parent;
        float badgeWidth = Mathf.Clamp(w - 196, 72, 138);
        PlaceControl(power, w - 24 - badgeWidth, -62, badgeWidth, 38);
        MobileTheme.Pill(power.GetComponent<Image>(), 38 * units, MobileTheme.Mist);
        Label(stats.totalPower, 18, 13);
    }

    private void LayoutInventory(float units)
    {
        if (!inventory || !inventorySection || showStats) return;
        float w = inventorySection.rect.width / units, h = inventorySection.rect.height / units;
        PlaceControl(inventorySection.Find("TabMenu"), 0, 0, w, 50);
        MobileTheme.Pill(inventorySection.Find("TabMenu").GetComponent<Image>(), 50 * units, Color.white);
        foreach (var filter in inventory.filters)
        {
            var rect = (RectTransform)filter.transform;
            if (!controls.ContainsKey(rect)) controls.Add(rect, new Placement(rect));
            rect.offsetMin = Vector2.one * (4 * units);
            rect.offsetMax = -rect.offsetMin;
            MobileTheme.Pill(filter.image, 42 * units, filter.image.color);
            MobileDesignTokens.MinimumHitArea(filter.image, 48 * units, 3 * units);
        }
        MobileTheme.Surface(inventorySection.Find("Inventory").GetComponent<Image>(), 22 * units, Color.white);
        MobileTheme.Pill(inventory.autoSelect.image, 50 * units, Color.white);
        MobileTheme.Pill(inventory.emptyAction.image, 52 * units, MobileTheme.Action);
        float panelHeight = h - InventoryControlsHeight;
        PlaceControl(inventorySection.Find("Inventory"), 0, 56, w, panelHeight);
        PlaceControl(inventory.scroll.viewport.parent, GridPadding, GridPadding,
            w - 2 * GridPadding, panelHeight - 2 * GridPadding);
        // Rebuild after resizing the viewport so centered rows use the new width on rotation.
        inventory.backpack.anchoredPosition = Vector2.zero;
        LayoutRebuilder.ForceRebuildLayoutImmediate(inventory.backpack);
        PlaceControl(inventorySection.Find("Bottom"), 0, h - 50, w, 50);
        PlaceControl(inventory.autoSelect.transform, w - 144, 0, 144, 50);
        PlaceControl(inventory.notice.transform, 0, 0, w - 150, 50);
        PlaceControl(inventory.autoSelectFeedback.transform, 0, 0, w - 150, 50);
        Label(inventory.notice, 14, 11);
        Label(autoLabel, 16, 13);
        autoLabel.color = inventory.emptyActionLabel.color = TaskUIBuilder.Ink;
        if (panelHeight < 184)
        {
            float side = Mathf.Min(80, w * .28f);
            float available = w - side - 36;
            PlaceControl(inventory.emptyState.transform, 10, (panelHeight - 88) / 2, w - 20, 88);
            PlaceControl(inventory.emptyIcon.transform, 4, (88 - side) / 2, side, side);
            PlaceControl(inventory.emptyHeading.transform, side + 10, 0, available, 30);
            PlaceControl(inventory.emptyAction.transform, side + 10, inventory.emptyHeading.gameObject.activeSelf ? 32 : 18, available, 52);
        }
        else
        {
            PlaceControl(inventory.emptyState.transform, 10, panelHeight / 2 - 90, w - 20, 180);
            PlaceControl(inventory.emptyIcon.transform, (w - 140) / 2, 0, 120, 84);
            PlaceControl(inventory.emptyHeading.transform, 0, 84, w - 20, 32);
            PlaceControl(inventory.emptyAction.transform, (w - 220) / 2, 124, 200, 52);
        }
        Label(inventory.emptyActionLabel, 16, 14);
        Label(inventory.emptyHeading, 16, 13);
    }

    private void Switch(bool enabled)
    {
        mobileActive = enabled;
        lastWidth = -1;
        if (inventory && inventory.scroll)
        {
            inventory.scroll.StopMovement();
            inventory.backpack.anchoredPosition = Vector2.zero;
            inventory.scroll.enabled = !enabled;
        }
        forest.gameObject.SetActive(enabled);
        if (enabled)
        {
            // Keep the disabled label legible over both dark and sunlit areas of the forest.
            var states = originalAutoStates;
            states.normalColor *= MobileTheme.Action;
            states.highlightedColor *= MobileTheme.Action;
            states.pressedColor *= MobileTheme.Action;
            states.selectedColor *= MobileTheme.Action;
            states.disabledColor = new Color32(173, 196, 219, 255);
            inventory.autoSelect.colors = states;
            return;
        }
        inventory.autoSelect.colors = originalAutoStates;
        inventory.autoSelect.image.color = originalAutoFace;
        statsSection.gameObject.SetActive(true);
        inventorySection.gameObject.SetActive(true);
        inventory.emptyActionLabel.color = originalActionColor;
        autoLabel.color = originalAutoColor;

        queuedWeapon = null;
        if (weaponPreview) weaponPreview.StopPreview();
        portraitScroll.StopMovement();
        preview.ViewportFocus = Vector2.one * .5f;
        preview.backgroundOrthographicSize = originalZoom;
        lastZoom = 0;
        header.gameObject.SetActive(false);
        handle.gameObject.SetActive(false);
        placements.Sort((a, b) => a.Index.CompareTo(b.Index));
        foreach (var placement in placements)
            placement.Restore();
        foreach (var control in controls.Values)
            control.Restore();
        controls.Clear();
        MobileDesignTokens.RestoreTextStyles(fonts);
        viewport.gameObject.SetActive(false);
    }

    private static void Place(RectTransform rect, float top, float height, float inset)
    {
        rect.anchorMin = Vector2.up;
        rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(0.5f, 1f);
        rect.offsetMin = new Vector2(inset, -top - height);
        rect.offsetMax = new Vector2(-inset, -top);
    }
}
